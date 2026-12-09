//go:build ignore

// sync.go copies the logo and the patches into this package, so they're built into the CLI.
// Run it with `go generate ./...` from Patchsu-CLI (install-dev.sh does) before building a release binary.
package main

import (
	"encoding/json"
	"fmt"
	"io"
	"io/fs"
	"os"
	"os/exec"
	"path/filepath"
	"strings"
	"time"
)

func main() {
	repo := filepath.Join("..", "..", "..")
	must(copyFile(filepath.Join(repo, "assets", "logo.png"), filepath.Join("logo", "patchsu.png")))
	must(copyFile(filepath.Join(repo, "assets", "patchsu.ico"), filepath.Join("logo", "patchsu.ico")))

	from := filepath.Join(repo, "Patchsu", "patches")
	if _, err := os.Stat(filepath.Join(from, "patches.meta.json")); err != nil {
		fmt.Fprintln(os.Stderr, "bundle: no patches.meta.json in", from, "- the CLI is built without patches")
		return
	}
	// Start clean, so patches removed from the repo don't stay in the binary. README.md stays.
	old, _ := filepath.Glob(filepath.Join("patches", "*"))
	for _, p := range old {
		if filepath.Base(p) != "README.md" {
			must(os.RemoveAll(p))
		}
	}
	// Local finishing patches (not in the repo), applied after the selected patches on every build.
	finish, _ := filepath.Glob(filepath.Join(repo, "Patchsu", "work", "rebrand", "*.patch"))
	for _, p := range finish {
		must(copyFile(p, filepath.Join("patches", "finish", filepath.Base(p))))
	}
	// The patches listed in patches.meta.json: a .patch file, or a patch folder's edits.patch and files/
	// (its tests/ are for development and stay out).
	data, err := os.ReadFile(filepath.Join(from, "patches.meta.json"))
	must(err)
	var meta struct {
		Patches []struct {
			ID   string `json:"id"`
			File string `json:"file"`
			Dir  string `json:"dir"`
		} `json:"patches"`
	}
	must(json.Unmarshal(data, &meta))
	must(copyFile(filepath.Join(from, "patches.meta.json"), filepath.Join("patches", "patches.meta.json")))
	n := 0
	for _, p := range meta.Patches {
		if p.Dir == "" {
			must(copyFile(filepath.Join(from, p.File), filepath.Join("patches", p.File)))
			n++
			continue
		}
		src, dst := filepath.Join(from, p.Dir), filepath.Join("patches", p.Dir)
		copied := false
		if _, err := os.Stat(filepath.Join(src, "edits.patch")); err == nil {
			must(copyFile(filepath.Join(src, "edits.patch"), filepath.Join(dst, "edits.patch")))
			copied = true
		}
		files := filepath.Join(src, "files")
		if _, err := os.Stat(files); err == nil {
			must(filepath.WalkDir(files, func(path string, d fs.DirEntry, err error) error {
				if err != nil || !d.Type().IsRegular() {
					return err
				}
				rel, err := filepath.Rel(src, path)
				if err != nil {
					return err
				}
				copied = true
				return copyFile(path, filepath.Join(dst, rel))
			}))
		}
		if !copied {
			must(fmt.Errorf("patch %s (%s) has neither edits.patch nor files/", p.ID, p.Dir))
		}
		n++
	}
	at := bundledAt(from)
	must(os.WriteFile(filepath.Join("patches", "bundled-at"), []byte(at.Format(time.RFC3339)+"\n"), 0o644))
	fmt.Printf("bundle: logo + %d patches from %s (changed %s)\n", n, from, at.Format(time.RFC3339))
}

// bundledAt is when the patches last changed: the last commit that touched them, or now when they have uncommitted
// changes (or git isn't there). The CLI uses a GitHub patch release instead only if it was published later.
func bundledAt(dir string) time.Time {
	if out, err := exec.Command("git", "-C", dir, "status", "--porcelain", "--", ".").Output(); err != nil || len(out) > 0 {
		return time.Now().UTC().Truncate(time.Second)
	}
	out, err := exec.Command("git", "-C", dir, "log", "-1", "--format=%cI", "--", ".").Output()
	if err != nil {
		return time.Now().UTC().Truncate(time.Second)
	}
	t, err := time.Parse(time.RFC3339, strings.TrimSpace(string(out)))
	if err != nil {
		return time.Now().UTC().Truncate(time.Second)
	}
	return t.UTC()
}

func copyFile(from, to string) error {
	in, err := os.Open(from)
	if err != nil {
		return err
	}
	defer in.Close()
	if err := os.MkdirAll(filepath.Dir(to), 0o755); err != nil {
		return err
	}
	out, err := os.Create(to)
	if err != nil {
		return err
	}
	if _, err := io.Copy(out, in); err != nil {
		out.Close()
		return err
	}
	return out.Close()
}

func must(err error) {
	if err != nil {
		fmt.Fprintln(os.Stderr, "bundle:", err)
		os.Exit(1)
	}
}
