package internal

import (
	"bytes"
	"crypto/aes"
	"crypto/cipher"
	"crypto/sha1"
	"encoding/json"
	"errors"
	"io"
	"os"
	"path/filepath"
	"strings"
	"time"
	"unicode/utf8"

	"golang.org/x/crypto/pbkdf2"
)

const MaxLiveSnapshotBytes int64 = 32 << 20
const maxSnapshotPasswordBytes = 4096

// Password is supplied only by the caller. It is never taken from environment,
// build variables, discovered files, or cached process-global state.
type LiveSnapshotRequest struct {
	SavePath string `json:"save_path"`
	Password string `json:"password"`
}

type SnapshotInspectionError struct {
	Code   string `json:"code"`
	Reason string `json:"reason"`
}

type LiveSnapshotResponse struct {
	Metadata        ExtractedMetadata         `json:"metadata"`
	Snapshot        InnerSaveData             `json:"snapshot"`
	Inspection      *ExtractedInspectResponse `json:"inspection"`
	InspectionError *SnapshotInspectionError  `json:"inspection_error,omitempty"`
	ObservedAt      string                    `json:"observed_at,omitempty"`
	FileModifiedAt  string                    `json:"file_modified_at,omitempty"`
	FileSize        int64                     `json:"file_size,omitempty"`
}

// ReadLiveSnapshot is the explicit local-file boundary. It opens only the
// caller's absolute .es3 path; no default save path, discovery or updater runs.
// All errors are fixed messages so OS errors cannot expose paths or secrets.
func ReadLiveSnapshot(req LiveSnapshotRequest) (LiveSnapshotResponse, error) {
	var empty LiveSnapshotResponse
	if len(req.SavePath) == 0 || len(req.SavePath) > 32768 || strings.TrimSpace(req.SavePath) == "" || !filepath.IsAbs(req.SavePath) || !strings.EqualFold(filepath.Ext(req.SavePath), ".es3") {
		return empty, errors.New("snapshot requires an explicit absolute .es3 file path")
	}
	if len(req.Password) == 0 || len(req.Password) > maxSnapshotPasswordBytes {
		return empty, errors.New("snapshot password is missing or exceeds the supported length")
	}
	before, err := os.Stat(req.SavePath)
	if err != nil {
		return empty, errors.New("cannot inspect the specified save file")
	}
	if !before.Mode().IsRegular() {
		return empty, errors.New("snapshot input must be a regular file")
	}
	if before.Size() < 2*aes.BlockSize || before.Size() > MaxLiveSnapshotBytes {
		return empty, errors.New("save file size is outside the supported range")
	}
	file, err := os.Open(req.SavePath)
	if err != nil {
		return empty, errors.New("cannot open the specified save file")
	}
	defer file.Close()
	opened, err := file.Stat()
	if err != nil || !opened.Mode().IsRegular() {
		return empty, errors.New("cannot inspect the opened save file")
	}
	if !os.SameFile(before, opened) || before.Size() != opened.Size() || !before.ModTime().Equal(opened.ModTime()) {
		return empty, errors.New("save file changed before reading; retry the snapshot")
	}
	data, err := io.ReadAll(io.LimitReader(file, MaxLiveSnapshotBytes+1))
	if err != nil {
		return empty, errors.New("cannot read the specified save file")
	}
	if int64(len(data)) > MaxLiveSnapshotBytes {
		return empty, errors.New("save file exceeds the supported size")
	}
	defer clear(data)
	after, err := file.Stat()
	if err != nil || after.Size() != opened.Size() || after.Size() != int64(len(data)) || !after.ModTime().Equal(opened.ModTime()) {
		return empty, errors.New("save file changed during reading; retry the snapshot")
	}
	result, err := DecodeLiveSnapshot(data, req.Password)
	if err != nil {
		return empty, err
	}
	result.ObservedAt = time.Now().UTC().Format(time.RFC3339Nano)
	result.FileModifiedAt = after.ModTime().UTC().Format(time.RFC3339Nano)
	result.FileSize = int64(len(data))
	return result, nil
}

// DecodeLiveSnapshot is pure: ES3's first 16 bytes are both PBKDF2 salt and CBC
// IV, with SHA-1, 100 iterations and a 16-byte AES key. No upstream password or
// file-loading helper is invoked. CBC has no authentication in this format;
// strict padding, envelope and schema checks reject malformed input.
func DecodeLiveSnapshot(data []byte, password string) (LiveSnapshotResponse, error) {
	result := LiveSnapshotResponse{Metadata: extractedMetadata()}
	if len(password) == 0 || len(password) > maxSnapshotPasswordBytes {
		return result, errors.New("snapshot password is missing or exceeds the supported length")
	}
	if len(data) < 2*aes.BlockSize || int64(len(data)) > MaxLiveSnapshotBytes || (len(data)-aes.BlockSize)%aes.BlockSize != 0 {
		return result, errors.New("invalid ES3 ciphertext length")
	}
	iv := data[:aes.BlockSize]
	key := pbkdf2.Key([]byte(password), iv, 100, 16, sha1.New)
	defer clear(key)
	block, err := aes.NewCipher(key)
	if err != nil {
		return result, errors.New("cannot initialize ES3 decryption")
	}
	plain := make([]byte, len(data)-aes.BlockSize)
	defer clear(plain)
	cipher.NewCBCDecrypter(block, iv).CryptBlocks(plain, data[aes.BlockSize:])
	pad := int(plain[len(plain)-1])
	if pad < 1 || pad > aes.BlockSize || pad > len(plain) {
		return result, errors.New("ES3 decryption or padding validation failed")
	}
	var mismatch byte
	for _, b := range plain[len(plain)-pad:] {
		mismatch |= b ^ byte(pad)
	}
	if mismatch != 0 {
		return result, errors.New("ES3 decryption or padding validation failed")
	}
	clean := plain[:len(plain)-pad]
	if !utf8.Valid(clean) {
		return result, errors.New("invalid decrypted ES3 envelope")
	}
	var outer map[string]json.RawMessage
	if json.Unmarshal(clean, &outer) != nil || outer == nil {
		return result, errors.New("invalid decrypted ES3 envelope")
	}
	var player map[string]json.RawMessage
	if json.Unmarshal(outer["PlayerSaveData"], &player) != nil || player == nil {
		return result, errors.New("ES3 envelope is missing a valid PlayerSaveData object")
	}
	valueJSON := bytes.TrimSpace(player["value"])
	if len(valueJSON) == 0 || valueJSON[0] != '"' {
		return result, errors.New("PlayerSaveData.value must be a nonempty JSON string")
	}
	var value string
	if json.Unmarshal(valueJSON, &value) != nil || strings.TrimSpace(value) == "" {
		return result, errors.New("PlayerSaveData.value must be a nonempty JSON string")
	}
	inner := []byte(value)
	defer clear(inner)
	if !utf8.Valid(inner) {
		return result, errors.New("invalid inner save JSON")
	}
	var fields map[string]json.RawMessage
	if json.Unmarshal(inner, &fields) != nil || fields == nil {
		return result, errors.New("invalid inner save JSON object")
	}
	var common map[string]json.RawMessage
	if json.Unmarshal(fields["commonSaveData"], &common) != nil || common == nil {
		return result, errors.New("inner save is missing a valid commonSaveData object")
	}
	if json.Unmarshal(inner, &result.Snapshot) != nil {
		return result, errors.New("inner save does not match the supported field types")
	}
	// Re-encode the mapped struct before inspection. Unknown fields (including
	// account identifiers) are excluded from both snapshot and raw-slot inspection.
	mapped, err := json.Marshal(result.Snapshot)
	if err != nil {
		return result, errors.New("inner save contains unsupported numeric values")
	}
	defer clear(mapped)
	inspection, err := ExtractedInspect(mapped)
	if err != nil {
		result.InspectionError = &SnapshotInspectionError{Code: "legacy_inspection_validation", Reason: "Mapped snapshot retained unchanged; legacy inspection rejected one or more values (for example, a locked hero at level zero)."}
	} else {
		result.Inspection = &inspection
	}
	return result, nil
}
