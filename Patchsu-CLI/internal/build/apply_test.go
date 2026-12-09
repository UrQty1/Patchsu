package build

import (
	"os"
	"os/exec"
	"path/filepath"
	"testing"
)

// TestApplyPatch: a patch folder copies files/ over the source (not tests/) and then applies edits.patch;
// a .patch file is applied as before.
func TestApplyPatch(t *testing.T) {
	gitPath, err := exec.LookPath("git")
	if err != nil {
		t.Skip("no git")
	}
	src := t.TempDir()
	git := func(args ...string) error {
		cmd := exec.Command(gitPath, args...)
		cmd.Dir = src
		out, err := cmd.CombinedOutput()
		if err != nil {
			t.Logf("git %v: %s", args, out)
		}
		return err
	}
	write := func(path, data string, perm os.FileMode) {
		t.Helper()
		if err := os.MkdirAll(filepath.Dir(path), 0o755); err != nil {
			t.Fatal(err)
		}
		if err := os.WriteFile(path, []byte(data), perm); err != nil {
			t.Fatal(err)
		}
	}
	write(filepath.Join(src, "a.txt"), "one\n", 0o644)
	write(filepath.Join(src, "b.txt"), "old\n", 0o644)
	for _, args := range [][]string{{"init", "-q"}, {"add", "-A"},
		{"-c", "user.name=t", "-c", "user.email=t@t", "commit", "-qm", "base"}} {
		if err := git(args...); err != nil {
			t.Fatal(err)
		}
	}

	patches := t.TempDir()
	folder := filepath.Join(patches, "0002-b")
	write(filepath.Join(folder, "files", "osu.Game", "New.cs"), "class New {}\n", 0o644)
	write(filepath.Join(folder, "files", "run.sh"), "#!/bin/sh\n", 0o755)
	write(filepath.Join(folder, "files", "b.txt"), "replaced\n", 0o644)
	write(filepath.Join(folder, "tests", "T.cs"), "test\n", 0o644)
	write(filepath.Join(folder, "edits.patch"), "diff --git a/a.txt b/a.txt\n--- a/a.txt\n+++ b/a.txt\n@@ -1 +1 @@\n-one\n+two\n", 0o644)
	legacy := filepath.Join(patches, "0003-c.patch")
	write(legacy, "diff --git a/a.txt b/a.txt\n--- a/a.txt\n+++ b/a.txt\n@@ -1 +1 @@\n-two\n+three\n", 0o644)
	line := func(string) {}

	if err := applyPatch(src, folder, git, line); err != nil {
		t.Fatal(err)
	}
	for path, want := range map[string]string{"a.txt": "two\n", "b.txt": "replaced\n", "osu.Game/New.cs": "class New {}\n"} {
		if got, _ := os.ReadFile(filepath.Join(src, filepath.FromSlash(path))); string(got) != want {
			t.Errorf("%s = %q, want %q", path, got, want)
		}
	}
	if fi, err := os.Stat(filepath.Join(src, "run.sh")); err != nil || fi.Mode().Perm()&0o100 == 0 {
		t.Errorf("run.sh lost its permissions: %v %v", fi, err)
	}
	if _, err := os.Stat(filepath.Join(src, "tests")); err == nil {
		t.Error("tests/ was copied")
	}
	if err := applyPatch(src, legacy, git, line); err != nil {
		t.Fatal(err)
	}
	if got, _ := os.ReadFile(filepath.Join(src, "a.txt")); string(got) != "three\n" {
		t.Errorf("legacy patch: a.txt = %q", got)
	}
	// Applying the legacy patch again fails: errNoApply.
	if err := applyPatch(src, legacy, git, line); err != errNoApply {
		t.Errorf("re-apply: %v", err)
	}
	// A folder with only files/ (no edits.patch) just copies them.
	only := filepath.Join(patches, "0004-d")
	write(filepath.Join(only, "files", "c.txt"), "c\n", 0o644)
	if err := applyPatch(src, only, git, line); err != nil {
		t.Fatal(err)
	}
	if got, _ := os.ReadFile(filepath.Join(src, "c.txt")); string(got) != "c\n" {
		t.Errorf("files-only folder: c.txt = %q", got)
	}
}
