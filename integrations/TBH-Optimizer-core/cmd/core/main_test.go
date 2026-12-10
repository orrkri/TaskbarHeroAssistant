package main

import (
	"bytes"
	"crypto/aes"
	"crypto/cipher"
	"crypto/sha1"
	"encoding/json"
	"os"
	"path/filepath"
	"strings"
	"testing"

	"golang.org/x/crypto/pbkdf2"
)

func TestCoreCLIInfo(t *testing.T) {
	var out, errout bytes.Buffer
	if code := runCLI(nil, strings.NewReader("not consumed"), &out, &errout); code != 0 {
		t.Fatalf("code=%d stderr=%s", code, &errout)
	}
	var info map[string]any
	if err := json.Unmarshal(out.Bytes(), &info); err != nil || !strings.Contains(out.String(), "c5732bf") {
		t.Fatalf("not a single provenance JSON document: %s (%v)", &out, err)
	}
}

func TestCoreCLIHelpListsSnapshot(t *testing.T) {
	for _, command := range []string{"help", "-h", "--help"} {
		var out, errout bytes.Buffer
		if code := runCLI([]string{command}, strings.NewReader("not consumed"), &out, &errout); code != 0 {
			t.Fatalf("help code=%d stderr=%s", code, &errout)
		}
		if !json.Valid(out.Bytes()) || !strings.Contains(out.String(), `"name": "snapshot"`) || !strings.Contains(out.String(), "stdin only") || errout.Len() != 0 {
			t.Fatalf("help must describe snapshot and its stdin-only boundary: %s %s", &out, &errout)
		}
	}
}

func TestCoreCLIRatesFileAndFailure(t *testing.T) {
	path := filepath.Join(t.TempDir(), "explicit.json")
	data := `{"rounds":[{"stage_key":1,"duration_seconds":60,"gold_gained":10,"team_xp_gained":30,"hero_count":3,"hero_level":20,"drops":{"100":1}},{"stage_key":1,"duration_seconds":60,"gold_gained":0,"team_xp_gained":0,"hero_count":3,"hero_level":20,"drops":{}}]}`
	if err := os.WriteFile(path, []byte(data), 0600); err != nil {
		t.Fatal(err)
	}
	var out, errout bytes.Buffer
	if code := runCLI([]string{"rates", "-input", path}, strings.NewReader(""), &out, &errout); code != 0 {
		t.Fatalf("code=%d stderr=%s", code, &errout)
	}
	if !strings.Contains(out.String(), `"avg_gold_per_hour": 300`) {
		t.Fatalf("zero-return interval omitted: %s", &out)
	}
	for _, args := range [][]string{{"rates"}, {"bogus"}, {"info", "-input", path}} {
		out.Reset()
		errout.Reset()
		if code := runCLI(args, strings.NewReader(`{"rounds":[]} {}`), &out, &errout); code == 0 || out.Len() != 0 || errout.Len() == 0 {
			t.Fatalf("invalid input must only write stderr: code=%d stdout=%s stderr=%s", code, &out, &errout)
		}
	}
}

func TestCoreCLIInspectAcceptsExplicitUTF8BOM(t *testing.T) {
	var out, errout bytes.Buffer
	input := "\xef\xbb\xbf" + `{"commonSaveData":{},"inventorySaveDatas":[{"Index":4,"ItemUniqueId":0,"futureFlag":true}]}`
	if code := runCLI([]string{"inspect"}, strings.NewReader(input), &out, &errout); code != 0 {
		t.Fatalf("code=%d stderr=%s", code, &errout)
	}
	if !strings.Contains(out.String(), `"futureFlag": true`) {
		t.Fatalf("raw slot fields lost: %s", &out)
	}
}

func TestCoreCLISnapshotSanitizesInputErrors(t *testing.T) {
	secret := "snapshot-secret-sentinel-193"
	inputs := []string{`{"` + secret + `":"x","save_path":"missing.es3","password":"` + secret + `"}`, `{"save_path":"missing.es3","password":"` + secret + `"}`, `{"password":"` + secret + `"} {}`}
	for _, input := range inputs {
		var out, errout bytes.Buffer
		code := runCLI([]string{"snapshot"}, strings.NewReader(input), &out, &errout)
		if code == 0 || out.Len() != 0 || errout.Len() == 0 || strings.Contains(errout.String(), secret) {
			t.Fatalf("unsafe error handling code=%d stdout=%s stderr=%s", code, &out, &errout)
		}
	}
	for _, args := range [][]string{{"snapshot", "-password", secret}, {"snapshot", "-input", secret}, {"snapshot", "-" + secret}} {
		var out, errout bytes.Buffer
		if code := runCLI(args, strings.NewReader(""), &out, &errout); code == 0 || strings.Contains(errout.String(), secret) {
			t.Fatal("snapshot must reject command-line secrets without echoing arguments")
		}
	}
}

func TestCoreCLISnapshotSyntheticSuccess(t *testing.T) {
	password := "synthetic-cli-password-203"
	plain := []byte(`{"PlayerSaveData":{"value":"{\"commonSaveData\":{\"playTime\":3},\"extraAccountId\":\"do-not-return\"}"}}`)
	padding := aes.BlockSize - len(plain)%aes.BlockSize
	plain = append(plain, bytes.Repeat([]byte{byte(padding)}, padding)...)
	iv := []byte("0123456789abcdef")
	key := pbkdf2.Key([]byte(password), iv, 100, 16, sha1.New)
	block, err := aes.NewCipher(key)
	if err != nil {
		t.Fatal(err)
	}
	encrypted := append(append([]byte(nil), iv...), make([]byte, len(plain))...)
	cipher.NewCBCEncrypter(block, iv).CryptBlocks(encrypted[16:], plain)
	path := filepath.Join(t.TempDir(), "explicit.es3")
	if err = os.WriteFile(path, encrypted, 0600); err != nil {
		t.Fatal(err)
	}
	request, err := json.Marshal(map[string]string{"save_path": path, "password": password})
	if err != nil {
		t.Fatal(err)
	}
	var out, errout bytes.Buffer
	if code := runCLI([]string{"snapshot"}, bytes.NewReader(request), &out, &errout); code != 0 {
		t.Fatalf("snapshot failed code=%d stderr=%s", code, &errout)
	}
	var result map[string]any
	if err = json.Unmarshal(out.Bytes(), &result); err != nil {
		t.Fatal(err)
	}
	if result["snapshot"].(map[string]any)["commonSaveData"].(map[string]any)["playTime"] != float64(3) {
		t.Fatal("mapped snapshot not returned")
	}
	if strings.Contains(out.String(), password) || strings.Contains(out.String(), "do-not-return") || errout.Len() != 0 {
		t.Fatal("unexpected sensitive output")
	}
}
