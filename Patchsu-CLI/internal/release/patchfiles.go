package release

import (
	"crypto/sha256"
	"encoding/hex"
	"fmt"
	"io"
	"io/fs"
	"os"
	"path"
	"path/filepath"
	"sort"
)

// A patch folder holds FilesDir (files copied over the osu! source) and/or EditsFile (a diff applied after them).
// Anything else in it, like tests/, isn't part of the patch.
const (
	FilesDir  = "files"
	EditsFile = "edits.patch"
)

// PatchFiles lists the files a patch is made of, as slash paths in fsys, sorted: the entry itself for a .patch
// file; edits.patch and every regular file under files/ for a patch folder (tests/ and the rest left out).
func PatchFiles(fsys fs.FS, entry string) (files []string, isDir bool, err error) {
	info, err := fs.Stat(fsys, entry)
	if err != nil {
		return nil, false, err
	}
	if !info.IsDir() {
		return []string{entry}, false, nil
	}
	if fi, err := fs.Stat(fsys, path.Join(entry, EditsFile)); err == nil && fi.Mode().IsRegular() {
		files = append(files, path.Join(entry, EditsFile))
	}
	root := path.Join(entry, FilesDir)
	if fi, err := fs.Stat(fsys, root); err == nil && fi.IsDir() {
		err := fs.WalkDir(fsys, root, func(p string, d fs.DirEntry, err error) error {
			if err != nil {
				return err
			}
			if d.Type().IsRegular() {
				files = append(files, p)
			}
			return nil
		})
		if err != nil {
			return nil, true, err
		}
	}
	if len(files) == 0 {
		return nil, true, fmt.Errorf("%s has neither %s nor %s/", entry, EditsFile, FilesDir)
	}
	sort.Strings(files)
	return files, true, nil
}

// PatchHash is a patch's SHA-256: of the file's bytes for a .patch file; for a patch folder, of
// "<path in the folder>\x00<file's SHA-256>\n" for each of its PatchFiles in order.
func PatchHash(fsys fs.FS, entry string) (string, error) {
	files, isDir, err := PatchFiles(fsys, entry)
	if err != nil {
		return "", err
	}
	if !isDir {
		return fileSHA256(fsys, entry)
	}
	h := sha256.New()
	for _, f := range files {
		sum, err := fileSHA256(fsys, f)
		if err != nil {
			return "", err
		}
		io.WriteString(h, f[len(entry)+1:]+"\x00"+sum+"\n")
	}
	return hex.EncodeToString(h.Sum(nil)), nil
}

func fileSHA256(fsys fs.FS, name string) (string, error) {
	f, err := fsys.Open(name)
	if err != nil {
		return "", err
	}
	defer f.Close()
	h := sha256.New()
	if _, err := io.Copy(h, f); err != nil {
		return "", err
	}
	return hex.EncodeToString(h.Sum(nil)), nil
}

// copyPatch copies a patch's PatchFiles from fsys into dir, at the same paths.
func copyPatch(fsys fs.FS, entry, dir string) error {
	files, _, err := PatchFiles(fsys, entry)
	if err != nil {
		return err
	}
	for _, f := range files {
		b, err := fs.ReadFile(fsys, f)
		if err != nil {
			return err
		}
		dst := filepath.Join(dir, filepath.FromSlash(f))
		if err := os.MkdirAll(filepath.Dir(dst), 0o755); err != nil {
			return err
		}
		if err := os.WriteFile(dst, b, 0o644); err != nil {
			return err
		}
	}
	return nil
}
