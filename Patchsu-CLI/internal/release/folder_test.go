package release

import (
	"archive/zip"
	"context"
	"crypto/sha256"
	"encoding/hex"
	"fmt"
	"net/http"
	"net/http/httptest"
	"os"
	"path/filepath"
	"reflect"
	"strings"
	"testing"
	"testing/fstest"
)

const folderMeta = `{"osuCommit":"abc","patches":[{"id":"0001","file":"0001-a.patch","required":true},` +
	`{"id":"0002","dir":"0002-b","needs":["0001"]}],"presets":[{"name":"All","patches":"*"}]}`

// folderPatches: a legacy .patch file and a patch folder with files/, edits.patch and tests/ (not part of the patch).
func folderPatches() fstest.MapFS {
	return fstest.MapFS{
		MetaFile:                              {Data: []byte(folderMeta)},
		"0001-a.patch":                        {Data: []byte("one\n")},
		"0002-b/edits.patch":                  {Data: []byte("diff --git a/x b/x\n")},
		"0002-b/files/osu.Game/New.cs":        {Data: []byte("class New {}\n")},
		"0002-b/files/osu.Game/Deep/Logo.png": {Data: []byte{0x89, 'P', 'N', 'G', 0}},
		"0002-b/tests/SomeTest.cs":            {Data: []byte("test\n")},
		"0002-b/notes.txt":                    {Data: []byte("not part of the patch\n")},
	}
}

func writeFS(t *testing.T, fsys fstest.MapFS) string {
	t.Helper()
	dir := t.TempDir()
	for name, f := range fsys {
		p := filepath.Join(dir, filepath.FromSlash(name))
		if err := os.MkdirAll(filepath.Dir(p), 0o755); err != nil {
			t.Fatal(err)
		}
		if err := os.WriteFile(p, f.Data, 0o644); err != nil {
			t.Fatal(err)
		}
	}
	return dir
}

func TestPatchFolderHash(t *testing.T) {
	fsys := folderPatches()
	files, isDir, err := PatchFiles(fsys, "0002-b")
	want := []string{"0002-b/edits.patch", "0002-b/files/osu.Game/Deep/Logo.png", "0002-b/files/osu.Game/New.cs"}
	if err != nil || !isDir || !reflect.DeepEqual(files, want) {
		t.Fatalf("PatchFiles = %v %v %v", files, isDir, err)
	}
	// A .patch file: its plain SHA-256.
	sum := sha256.Sum256([]byte("one\n"))
	if h, err := PatchHash(fsys, "0001-a.patch"); err != nil || h != hex.EncodeToString(sum[:]) {
		t.Fatalf("file hash %s %v", h, err)
	}
	h1, err := PatchHash(fsys, "0002-b")
	if err != nil {
		t.Fatal(err)
	}
	// tests/ and other files don't count; files/ and edits.patch do.
	fsys["0002-b/tests/SomeTest.cs"] = &fstest.MapFile{Data: []byte("changed\n")}
	fsys["0002-b/tests/Other.cs"] = &fstest.MapFile{Data: []byte("new\n")}
	if h, _ := PatchHash(fsys, "0002-b"); h != h1 {
		t.Fatal("tests/ changed the hash")
	}
	fsys["0002-b/files/osu.Game/New.cs"] = &fstest.MapFile{Data: []byte("class New2 {}\n")}
	if h, _ := PatchHash(fsys, "0002-b"); h == h1 {
		t.Fatal("a changed file kept the hash")
	}
	// The same hash from a folder on disk (BuildManifest / FromDir) as from the built-in fs.FS (FromFS).
	fsys = folderPatches()
	b, err := FromFS(fsys)
	if err != nil {
		t.Fatal(err)
	}
	local, err := FromDir(writeFS(t, fsys))
	if err != nil {
		t.Fatal(err)
	}
	for i := range b.Manifest.Patches {
		if b.Manifest.Patches[i].SHA256 != local.Manifest.Patches[i].SHA256 {
			t.Errorf("patch %s: built-in %s, local %s", b.Manifest.Patches[i].ID, b.Manifest.Patches[i].SHA256,
				local.Manifest.Patches[i].SHA256)
		}
	}
	if fi, err := os.Stat(local.PatchPath("0002")); err != nil || !fi.IsDir() {
		t.Fatalf("PatchPath of a folder: %v", err)
	}
	// A folder with neither edits.patch nor files/ is refused.
	if _, _, err := PatchFiles(fstest.MapFS{"x/tests/a.cs": {}}, "x"); err == nil {
		t.Fatal("empty patch folder accepted")
	}
}

func TestBuiltinFolderPatches(t *testing.T) {
	src, err := FromFS(folderPatches())
	if err != nil {
		t.Fatal(err)
	}
	cache := t.TempDir()
	if err := src.Ensure(context.Background(), cache, nil); err != nil {
		t.Fatal(err)
	}
	dir := src.PatchPath("0002")
	if got, _ := os.ReadFile(filepath.Join(dir, "files", "osu.Game", "New.cs")); string(got) != "class New {}\n" {
		t.Fatalf("unpacked file: %q", got)
	}
	for _, skip := range []string{"tests", "notes.txt"} {
		if _, err := os.Stat(filepath.Join(dir, skip)); err == nil {
			t.Errorf("%s was unpacked", skip)
		}
	}
	// A damaged file is unpacked again.
	if err := os.WriteFile(filepath.Join(dir, "edits.patch"), []byte("changed"), 0o644); err != nil {
		t.Fatal(err)
	}
	again, _ := FromFS(folderPatches())
	if err := again.Ensure(context.Background(), cache, nil); err != nil {
		t.Fatal(err)
	}
	if got, _ := os.ReadFile(filepath.Join(again.PatchPath("0002"), "edits.patch")); !strings.HasPrefix(string(got), "diff --git") {
		t.Fatalf("damaged edits.patch not replaced: %q", got)
	}
}

// TestReleaseZipFolders: patches.zip keeps the patch folders (and still works with a flat legacy zip).
func TestReleaseZipFolders(t *testing.T) {
	fsys := folderPatches()
	local := writeFS(t, fsys)
	m, err := BuildManifest(local, "v30")
	if err != nil {
		t.Fatal(err)
	}
	zipPath := filepath.Join(t.TempDir(), PatchesAsset)
	zf, _ := os.Create(zipPath)
	zw := zip.NewWriter(zf)
	for _, entry := range []string{"0001-a.patch", "0002-b"} {
		files, _, _ := PatchFiles(fsys, entry)
		for _, name := range files {
			w, _ := zw.Create(name)
			w.Write(fsys[name].Data)
		}
	}
	zw.Close()
	zf.Close()
	srv := httptest.NewServer(http.HandlerFunc(func(w http.ResponseWriter, r *http.Request) { http.ServeFile(w, r, zipPath) }))
	defer srv.Close()

	cache := t.TempDir()
	s := &Source{Manifest: m, Tag: "v30", Origin: "github", patchesURL: srv.URL + "/patches.zip"}
	if err := s.Ensure(context.Background(), cache, nil); err != nil {
		t.Fatal(err)
	}
	if _, err := os.Stat(filepath.Join(s.PatchPath("0002"), "files", "osu.Game", "Deep", "Logo.png")); err != nil {
		t.Fatal(err)
	}
	cached, err := loadCached(filepath.Join(cache, "v30"))
	if err != nil || cached.Manifest.Patch("0002").Dir != "0002-b" {
		t.Fatalf("cached: %+v %v", cached, err)
	}
}

// TestBranchFolderPatches: patch folders on the main branch are listed from the git tree (tests/ left out),
// compared with the built-in ones and downloaded.
func TestBranchFolderPatches(t *testing.T) {
	builtin := folderPatches()
	builtin[BundledAtFile] = &fstest.MapFile{Data: []byte("2026-11-20T10:00:00Z\n")}
	b, err := FromFS(builtin)
	if err != nil {
		t.Fatal(err)
	}
	remote := folderPatches()
	commit := strings.Repeat("a", 40)
	apiLimited := false
	var fetched []string
	srv := httptest.NewServer(http.HandlerFunc(func(w http.ResponseWriter, r *http.Request) {
		switch {
		case r.URL.Path == "/feed":
			fmt.Fprintf(w, `<?xml version="1.0" encoding="UTF-8"?><feed xmlns="http://www.w3.org/2005/Atom">
<entry><id>tag:github.com,2008:Grit::Commit/%s</id><updated>2026-11-25T00:00:00Z</updated></entry></feed>`, commit)
		case r.URL.Path == "/api/git/trees/"+commit && !apiLimited:
			var entries []string
			for name, f := range remote {
				entries = append(entries, fmt.Sprintf(`{"path":%q,"type":"blob","sha":%q,"size":%d}`,
					PatchesPath+"/"+name, gitBlob(f.Data), len(f.Data)))
			}
			entries = append(entries, `{"path":"Patchsu/osu-lazer","type":"commit","sha":"z"}`)
			fmt.Fprintf(w, `{"tree":[%s],"truncated":false}`, strings.Join(entries, ","))
		case strings.HasPrefix(r.URL.Path, "/raw/"+commit+"/"+PatchesPath+"/"):
			name := strings.TrimPrefix(r.URL.Path, "/raw/"+commit+"/"+PatchesPath+"/")
			f, ok := remote[name]
			if !ok {
				http.NotFound(w, r)
				return
			}
			fetched = append(fetched, name)
			w.Write(f.Data)
		default:
			http.NotFound(w, r)
		}
	}))
	defer srv.Close()
	oldAPI, oldRaw, oldRel, oldFeed := apiURL, rawURL, releasesURL, feedURL
	apiURL, rawURL, releasesURL, feedURL = srv.URL+"/api", srv.URL+"/raw", srv.URL+"/releases", srv.URL+"/feed"
	defer func() { apiURL, rawURL, releasesURL, feedURL = oldAPI, oldRaw, oldRel, oldFeed }()
	ctx := context.Background()

	// Same patches (a different tests/ doesn't matter): no update.
	remote["0002-b/tests/SomeTest.cs"] = &fstest.MapFile{Data: []byte("changed\n")}
	if up, notice := Update(ctx, b, t.TempDir(), "1.5"); up != nil {
		t.Fatalf("same patches: update %+v %q", up, notice)
	}
	// A file removed from the folder on the branch is a change.
	delete(remote, "0002-b/files/osu.Game/Deep/Logo.png")
	if up, _ := Update(ctx, b, t.TempDir(), "1.5"); up == nil {
		t.Fatal("removed file: no update")
	}
	// A changed file: downloaded without tests/, hashed like a local folder.
	remote = folderPatches()
	remote["0002-b/files/osu.Game/New.cs"] = &fstest.MapFile{Data: []byte("class Newer {}\n")}
	cache := t.TempDir()
	up, _ := Update(ctx, b, cache, "1.5")
	if up == nil || !up.NeedsDownload() {
		t.Fatalf("changed file: %+v", up)
	}
	if err := up.Ensure(ctx, cache, nil); err != nil {
		t.Fatal(err)
	}
	for _, name := range fetched {
		if strings.Contains(name, "/tests/") || strings.HasSuffix(name, "notes.txt") {
			t.Errorf("downloaded %s", name)
		}
	}
	if got, _ := os.ReadFile(filepath.Join(up.PatchPath("0002"), "files", "osu.Game", "New.cs")); string(got) != "class Newer {}\n" {
		t.Fatalf("downloaded file: %q", got)
	}
	want, _ := PatchHash(remote, "0002-b")
	if up.Manifest.Patch("0002").SHA256 != want {
		t.Fatal("downloaded folder hash differs from PatchHash")
	}
	if again, _ := Update(ctx, b, cache, "1.5"); again == nil || again.NeedsDownload() {
		t.Fatalf("cached: %+v", again)
	}
	// Without the API, patch folders can't be listed from the raw files: no update rather than a broken one.
	apiLimited = true
	if up, _ := Update(ctx, b, t.TempDir(), "1.5"); up != nil {
		t.Fatal("API limited: folder patches listed from raw files")
	}
}
