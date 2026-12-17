// Patchsu portable self-extracting Windows launcher.
// A ZIP of the published Patchsu folder is appended to this executable. On first run it extracts once into
// %LOCALAPPDATA%\Patchsu-Portable\<fingerprint>\ (pruning older cached builds), then launches Patchsu.exe
// immediately. Subsequent runs launch Patchsu.exe directly with no extraction delay.
package main

import (
	"archive/zip"
	"crypto/sha256"
	"encoding/binary"
	"encoding/hex"
	"fmt"
	"io"
	"os"
	"os/exec"
	"path/filepath"
	"runtime"
	"strings"
)

//go:generate go run github.com/tc-hib/go-winres@v0.3.3 simply --icon ../../../assets/logo/patchsu.ico --arch amd64 --product-name Patchsu --file-description "Patchsu (osu!lazer patched portable launcher)" --original-filename Patchsu-win-x64.exe

const (
	cacheDirName = "Patchsu-Portable"
	markerName   = ".patchsu-extracted"
)

func main() {
	if err := run(os.Args[1:]); err != nil {
		showError("Patchsu", err.Error())
		os.Exit(1)
	}
}

func run(args []string) error {
	extractOnly := false
	passArgs := make([]string, 0, len(args))
	for _, a := range args {
		if a == "--extract-only" {
			extractOnly = true
			continue
		}
		passArgs = append(passArgs, a)
	}

	selfPath, err := os.Executable()
	if err != nil {
		return fmt.Errorf("cannot locate launcher executable: %w", err)
	}
	if resolved, err := filepath.EvalSymlinks(selfPath); err == nil {
		selfPath = resolved
	}

	zr, err := zip.OpenReader(selfPath)
	if err != nil {
		return fmt.Errorf("this executable does not contain an embedded Patchsu archive: %w", err)
	}
	defer zr.Close()

	fp := payloadFingerprint(&zr.Reader)
	cacheRoot, err := portableCacheRoot()
	if err != nil {
		return fmt.Errorf("cannot find local app data folder: %w", err)
	}

	targetDir := filepath.Join(cacheRoot, fp)
	gameExe := filepath.Join(targetDir, gameExeName())
	markerPath := filepath.Join(targetDir, markerName)

	if _, err := os.Stat(markerPath); err != nil {
		if err := extractAtomically(&zr.Reader, cacheRoot, targetDir, markerPath); err != nil {
			return fmt.Errorf("failed to extract Patchsu: %w", err)
		}
		pruneOldCaches(cacheRoot, fp)
	} else if _, err := os.Stat(gameExe); err != nil {
		if err := extractAtomically(&zr.Reader, cacheRoot, targetDir, markerPath); err != nil {
			return fmt.Errorf("failed to repair Patchsu cache: %w", err)
		}
	}

	if extractOnly {
		fmt.Println(targetDir)
		return nil
	}

	cmd := exec.Command(gameExe, passArgs...)
	cmd.Dir = targetDir
	cmd.Stdin = os.Stdin
	cmd.Stdout = os.Stdout
	cmd.Stderr = os.Stderr
	if err := cmd.Start(); err != nil {
		return fmt.Errorf("failed to launch %s: %w", gameExe, err)
	}
	return nil
}

func gameExeName() string {
	if runtime.GOOS == "windows" {
		return "Patchsu.exe"
	}
	return "Patchsu"
}

func portableCacheRoot() (string, error) {
	if d := os.Getenv("PATCHSU_PORTABLE_CACHE"); d != "" {
		return d, nil
	}
	if d := os.Getenv("LOCALAPPDATA"); d != "" {
		return filepath.Join(d, cacheDirName), nil
	}
	base, err := os.UserCacheDir()
	if err != nil {
		return "", err
	}
	return filepath.Join(base, cacheDirName), nil
}

// payloadFingerprint hashes the ZIP central directory metadata (names, sizes, CRCs) in <1 ms.
func payloadFingerprint(zr *zip.Reader) string {
	h := sha256.New()
	var buf [12]byte
	for _, f := range zr.File {
		h.Write([]byte(f.Name))
		binary.LittleEndian.PutUint32(buf[0:4], f.CRC32)
		binary.LittleEndian.PutUint64(buf[4:12], f.UncompressedSize64)
		h.Write(buf[:])
	}
	return hex.EncodeToString(h.Sum(nil))[:16]
}

func extractAtomically(zr *zip.Reader, cacheRoot, targetDir, markerPath string) error {
	if err := os.MkdirAll(cacheRoot, 0o755); err != nil {
		return err
	}
	tmpDir, err := os.MkdirTemp(cacheRoot, ".extract-*")
	if err != nil {
		return err
	}
	cleanupTmp := true
	defer func() {
		if cleanupTmp {
			_ = os.RemoveAll(tmpDir)
		}
	}()

	cleanRoot := filepath.Clean(tmpDir) + string(os.PathSeparator)
	for _, f := range zr.File {
		name := filepath.FromSlash(f.Name)
		dest := filepath.Clean(filepath.Join(tmpDir, name))
		if !strings.HasPrefix(dest, cleanRoot) {
			return fmt.Errorf("invalid archive path: %s", f.Name)
		}
		if f.FileInfo().IsDir() {
			if err := os.MkdirAll(dest, 0o755); err != nil {
				return err
			}
			continue
		}
		if err := os.MkdirAll(filepath.Dir(dest), 0o755); err != nil {
			return err
		}
		if err := extractFile(f, dest); err != nil {
			return err
		}
	}

	if err := os.WriteFile(filepath.Join(tmpDir, markerName), []byte("ok\n"), 0o644); err != nil {
		return err
	}

	// If another instance already finished extracting the exact same fingerprint, reuse it.
	if _, err := os.Stat(markerPath); err == nil {
		return nil
	}
	_ = os.RemoveAll(targetDir)
	if err := os.Rename(tmpDir, targetDir); err != nil {
		if _, statErr := os.Stat(markerPath); statErr == nil {
			return nil
		}
		return err
	}
	cleanupTmp = false
	return nil
}

func extractFile(f *zip.File, dest string) error {
	rc, err := f.Open()
	if err != nil {
		return err
	}
	defer rc.Close()

	mode := f.Mode().Perm()
	if mode == 0 {
		mode = 0o644
	}
	out, err := os.OpenFile(dest, os.O_CREATE|os.O_WRONLY|os.O_TRUNC, mode)
	if err != nil {
		return err
	}
	_, copyErr := io.Copy(out, rc)
	closeErr := out.Close()
	if copyErr != nil {
		return copyErr
	}
	return closeErr
}

// pruneOldCaches removes older extracted Patchsu versions so updates don't accumulate disk space.
func pruneOldCaches(cacheRoot, keep string) {
	entries, err := os.ReadDir(cacheRoot)
	if err != nil {
		return
	}
	for _, e := range entries {
		name := e.Name()
		if !e.IsDir() || name == keep || strings.HasPrefix(name, ".extract-") {
			continue
		}
		_ = os.RemoveAll(filepath.Join(cacheRoot, name))
	}
}
