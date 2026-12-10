package internal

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

const snapshotTestPassword = "synthetic-password-do-not-log-517"

func encryptSnapshotTestBytes(plain []byte, pad bool) []byte {
	if pad {
		padding := aes.BlockSize - len(plain)%aes.BlockSize
		plain = append(append([]byte(nil), plain...), bytes.Repeat([]byte{byte(padding)}, padding)...)
	}
	iv := []byte("0123456789abcdef")
	key := pbkdf2.Key([]byte(snapshotTestPassword), iv, 100, 16, sha1.New)
	block, _ := aes.NewCipher(key)
	out := append([]byte(nil), iv...)
	out = append(out, make([]byte, len(plain))...)
	cipher.NewCBCEncrypter(block, iv).CryptBlocks(out[16:], plain)
	return out
}

func encryptedSnapshotTestSave(t *testing.T, inner string) []byte {
	t.Helper()
	outer, err := json.Marshal(map[string]any{"PlayerSaveData": map[string]any{"__type": "ES3UserType_PlayerSaveData", "value": inner}, "ignored_account": "account-sentinel-never-return"})
	if err != nil {
		t.Fatal(err)
	}
	return encryptSnapshotTestBytes(outer, true)
}

func TestLiveSnapshotSyntheticRoundTripAndWhitelist(t *testing.T) {
	inner := `{"commonSaveData":{"arrangedHeroKey":[101],"playTime":80,"accountId":"account-sentinel-never-return"},"heroSaveDatas":[{"heroKey":101,"HeroLevel":4,"HeroExp":"10","IsUnLock":true,"equippedItemIds":[99]}],"itemSaveDatas":[{"ItemKey":301,"UniqueId":99}],"inventorySaveDatas":[{"Index":0,"ItemUniqueId":99,"IsUnlock":true,"accountId":"account-sentinel-never-return"}],"password":"synthetic-password-do-not-log-517"}`
	got, err := DecodeLiveSnapshot(encryptedSnapshotTestSave(t, inner), snapshotTestPassword)
	if err != nil {
		t.Fatal(err)
	}
	if got.Snapshot.HeroSaveDatas[0].HeroLevel != 4 || got.Inspection == nil || got.InspectionError != nil {
		t.Fatalf("mapped snapshot/inspection: %+v", got)
	}
	encoded, err := json.Marshal(got)
	if err != nil {
		t.Fatal(err)
	}
	if bytes.Contains(encoded, []byte(snapshotTestPassword)) || bytes.Contains(encoded, []byte("account-sentinel")) {
		t.Fatal("secret or unmodeled identity escaped the whitelist")
	}
	if got.Metadata.SourceCommit != "c5732bf" {
		t.Fatal("missing source provenance")
	}
}

func TestLiveSnapshotRetainsLockedLevelZero(t *testing.T) {
	inner := `{"commonSaveData":{"arrangedHeroKey":[101]},"heroSaveDatas":[{"heroKey":101,"HeroLevel":4,"HeroExp":8,"IsUnLock":true},{"heroKey":201,"HeroLevel":0,"HeroExp":0,"IsUnLock":false}]}`
	got, err := DecodeLiveSnapshot(encryptedSnapshotTestSave(t, inner), snapshotTestPassword)
	if err != nil {
		t.Fatal(err)
	}
	if len(got.Snapshot.HeroSaveDatas) != 2 || got.Snapshot.HeroSaveDatas[1].HeroLevel != 0 || got.Inspection != nil || got.InspectionError == nil || got.InspectionError.Reason == "" {
		t.Fatalf("must retain model even when legacy inspection fails: %+v", got)
	}
}

func TestLiveSnapshotStrictCipherAndPadding(t *testing.T) {
	inputs := [][]byte{nil, make([]byte, 16), make([]byte, 31), make([]byte, 33)}
	zero := make([]byte, 16)
	tooLarge := bytes.Repeat([]byte{17}, 16)
	inconsistent := bytes.Repeat([]byte{4}, 16)
	inconsistent[14] = 3
	for _, plain := range [][]byte{zero, tooLarge, inconsistent} {
		inputs = append(inputs, encryptSnapshotTestBytes(plain, false))
	}
	for i, data := range inputs {
		if _, err := DecodeLiveSnapshot(data, snapshotTestPassword); err == nil {
			t.Fatalf("accepted invalid encrypted input %d", i)
		} else if strings.Contains(err.Error(), snapshotTestPassword) {
			t.Fatal("password in error")
		}
	}
	valid := encryptedSnapshotTestSave(t, `{"commonSaveData":{}}`)
	if _, err := DecodeLiveSnapshot(valid, "incorrect-password-sentinel"); err == nil || strings.Contains(err.Error(), "incorrect-password-sentinel") {
		t.Fatal("wrong-password error must be sanitized")
	}
}

func TestLiveSnapshotStrictEnvelopeAndInnerJSON(t *testing.T) {
	for _, outer := range []string{
		`not json`, `null`, `[]`, `{}`, `{"PlayerSaveData":null}`, `{"PlayerSaveData":[]}`,
		`{"PlayerSaveData":{}}`, `{"PlayerSaveData":{"value":null}}`, `{"PlayerSaveData":{"value":3}}`,
		`{"PlayerSaveData":{"value":""}}`, `{"PlayerSaveData":{"value":"null"}}`,
		`{"PlayerSaveData":{"value":"[]"}}`, `{"PlayerSaveData":{"value":"{"}}`,
		`{"PlayerSaveData":{"value":"{}"}}`,
	} {
		if _, err := DecodeLiveSnapshot(encryptSnapshotTestBytes([]byte(outer), true), snapshotTestPassword); err == nil {
			t.Fatalf("accepted invalid envelope %s", outer)
		}
	}
	if _, err := DecodeLiveSnapshot(encryptedSnapshotTestSave(t, `{"commonSaveData":{},"heroSaveDatas":[{"heroKey":101,"HeroLevel":3,"HeroExp":"NaN"}]}`), snapshotTestPassword); err == nil {
		t.Fatal("accepted non-finite mapped number")
	}
}

func TestLiveSnapshotExplicitLocalFileOnly(t *testing.T) {
	dir := t.TempDir()
	path := filepath.Join(dir, "synthetic.es3")
	data := encryptedSnapshotTestSave(t, `{"commonSaveData":{"playTime":12}}`)
	if err := os.WriteFile(path, data, 0600); err != nil {
		t.Fatal(err)
	}
	got, err := ReadLiveSnapshot(LiveSnapshotRequest{SavePath: path, Password: snapshotTestPassword})
	if err != nil {
		t.Fatal(err)
	}
	if got.FileSize != int64(len(data)) || got.FileModifiedAt == "" || got.ObservedAt == "" {
		t.Fatalf("missing source timing: %+v", got)
	}
	for _, req := range []LiveSnapshotRequest{
		{}, {SavePath: path}, {SavePath: "relative.es3", Password: snapshotTestPassword},
		{SavePath: filepath.Join(dir, "wrong.txt"), Password: snapshotTestPassword},
		{SavePath: filepath.Join(dir, snapshotTestPassword+".es3"), Password: snapshotTestPassword},
		{SavePath: path, Password: strings.Repeat("x", 4097)},
	} {
		if _, err := ReadLiveSnapshot(req); err == nil {
			t.Fatal("accepted invalid file request")
		} else if strings.Contains(err.Error(), snapshotTestPassword) {
			t.Fatal("sensitive path/password in file error")
		}
	}
	oversize := filepath.Join(dir, "oversize.es3")
	f, err := os.Create(oversize)
	if err != nil {
		t.Fatal(err)
	}
	if err = f.Truncate(MaxLiveSnapshotBytes + 1); err != nil {
		t.Fatal(err)
	}
	if err = f.Close(); err != nil {
		t.Fatal(err)
	}
	if _, err = ReadLiveSnapshot(LiveSnapshotRequest{SavePath: oversize, Password: snapshotTestPassword}); err == nil {
		t.Fatal("accepted oversized file")
	}
}
