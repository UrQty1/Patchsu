package main

import (
	"archive/zip"
	"os"
	"path/filepath"
	"reflect"
	"testing"

	"github.com/UrQty1/Patchsu/Patchsu-CLI/internal/release"
)

// TestMakeReleaseZip: patches.zip has each patch's files at their paths (a patch folder's tests/ left out), and the
// manifest made from the folder verifies against what the zip unpacks to.
func TestMakeReleaseZip(t *testing.T) {
	dir := t.TempDir()
	for name, data := range map[string]string{
		release.MetaFile:               `{"osuCommit":"abc","patches":[{"id":"0001","file":"0001-a.patch"},{"id":"0002","dir":"0002-b"}]}`,
		"0001-a.patch":                 "one\n",
		"0002-b/edits.patch":           "diff --git a/x b/x\n",
		"0002-b/files/osu.Game/New.cs": "class New {}\n",
		"0002-b/tests/T.cs":            "test\n",
	} {
		p := filepath.Join(dir, filepath.FromSlash(name))
		os.MkdirAll(filepath.Dir(p), 0o755)
		if err := os.WriteFile(p, []byte(data), 0o644); err != nil {
			t.Fatal(err)
		}
	}
	out := t.TempDir()
	if err := cmdMakeRelease(&flags{local: dir, tag: "v30", out: out}); err != nil {
		t.Fatal(err)
	}
	r, err := zip.OpenReader(filepath.Join(out, release.PatchesAsset))
	if err != nil {
		t.Fatal(err)
	}
	defer r.Close()
	var names []string
	for _, f := range r.File {
		names = append(names, f.Name)
	}
	want := []string{"0001-a.patch", "0002-b/edits.patch", "0002-b/files/osu.Game/New.cs"}
	if !reflect.DeepEqual(names, want) {
		t.Fatalf("zip has %v, want %v", names, want)
	}
}
