// core defaults to offline explicit-input calculations. Only the opt-in
// snapshot command reads and decrypts an explicitly named local file.
package main

import (
	"bytes"
	"encoding/json"
	"flag"
	"fmt"
	"io"
	"os"

	"optimizer/internal"
)

const maxInputBytes = 32 << 20

func decodeRequest(data []byte, target any) error {
	d := json.NewDecoder(bytes.NewReader(data))
	d.DisallowUnknownFields()
	if err := d.Decode(target); err != nil {
		return err
	}
	var extra any
	if err := d.Decode(&extra); err != io.EOF {
		if err == nil {
			return fmt.Errorf("expected exactly one JSON document")
		}
		return err
	}
	return nil
}

func runCLI(args []string, stdin io.Reader, stdout, stderr io.Writer) int {
	command := "info"
	if len(args) > 0 {
		command = args[0]
		args = args[1:]
	}
	if command == "help" || command == "-h" || command == "--help" {
		command = "info"
	}
	// Handle this before flag parsing so a mistyped password argument or JSON
	// property can never be echoed by flag/json error formatting.
	if command == "snapshot" {
		return runSnapshotCLI(args, stdin, stdout, stderr)
	}
	if command != "info" && command != "rates" && command != "project" && command != "inspect" && command != "diff" {
		fmt.Fprintln(stderr, "unknown command; use info, rates, project, inspect, diff, or snapshot")
		return 2
	}
	flags := flag.NewFlagSet(command, flag.ContinueOnError)
	flags.SetOutput(stderr)
	input := flags.String("input", "", "explicit JSON input file; omitted or - reads stdin")
	if err := flags.Parse(args); err != nil {
		return 2
	}
	if flags.NArg() != 0 {
		fmt.Fprintln(stderr, "unexpected positional arguments")
		return 2
	}
	var result any
	var err error
	if command == "info" {
		if *input != "" {
			fmt.Fprintln(stderr, "info does not accept -input")
			return 2
		}
		info := internal.ExtractedInfo()
		info.Modules = append(info.Modules, internal.ExtractedModule{Name: "snapshot", UpstreamFunctions: []string{"explicit local ES3 AES-CBC/PBKDF2-SHA1 format", "ExtractedInspect on mapped fields"}})
		info.InputMode = "rates/project/inspect/diff are offline explicit-input commands. snapshot is opt-in local read-only access: save_path/password via stdin only. No discovery, monitoring, HTTP server, upload, or updater."
		result = info
	} else {
		reader := stdin
		if *input != "" && *input != "-" {
			file, openErr := os.Open(*input)
			if openErr != nil {
				fmt.Fprintln(stderr, "input:", openErr)
				return 1
			}
			defer file.Close()
			reader = file
		}
		data, readErr := io.ReadAll(io.LimitReader(reader, maxInputBytes+1))
		if readErr != nil {
			fmt.Fprintln(stderr, "input:", readErr)
			return 1
		}
		if len(data) > maxInputBytes {
			fmt.Fprintln(stderr, "input exceeds 32 MiB")
			return 2
		}
		data = bytes.TrimPrefix(data, []byte{0xef, 0xbb, 0xbf})
		switch command {
		case "rates":
			var req internal.ExtractedRatesRequest
			if err = decodeRequest(data, &req); err == nil {
				result, err = internal.ExtractedRates(req)
			}
		case "project":
			var req internal.ExtractedProjectRequest
			if err = decodeRequest(data, &req); err == nil {
				result, err = internal.ExtractedProject(req)
			}
		case "inspect":
			result, err = internal.ExtractedInspect(json.RawMessage(data))
		case "diff":
			var req internal.ExtractedDiffRequest
			if err = decodeRequest(data, &req); err == nil {
				result, err = internal.ExtractedDiff(req)
			}
		}
	}
	if err != nil {
		fmt.Fprintln(stderr, command+":", err)
		return 2
	}
	data, err := json.MarshalIndent(result, "", "  ")
	if err != nil {
		fmt.Fprintln(stderr, "encode:", err)
		return 1
	}
	if _, err = stdout.Write(append(data, '\n')); err != nil {
		fmt.Fprintln(stderr, "output:", err)
		return 1
	}
	return 0
}

func runSnapshotCLI(args []string, stdin io.Reader, stdout, stderr io.Writer) int {
	if len(args) != 0 {
		fmt.Fprintln(stderr, "snapshot accepts no command-line options; provide save_path and password as JSON on stdin")
		return 2
	}
	const maxRequestBytes = 64 << 10
	data, err := io.ReadAll(io.LimitReader(stdin, maxRequestBytes+1))
	if err != nil {
		fmt.Fprintln(stderr, "cannot read snapshot request")
		return 1
	}
	defer clear(data)
	if len(data) > maxRequestBytes {
		fmt.Fprintln(stderr, "snapshot request exceeds 64 KiB")
		return 2
	}
	data = bytes.TrimPrefix(data, []byte{0xef, 0xbb, 0xbf})
	var req internal.LiveSnapshotRequest
	if decodeRequest(data, &req) != nil {
		fmt.Fprintln(stderr, "invalid snapshot request JSON; require only save_path and password")
		return 2
	}
	result, err := internal.ReadLiveSnapshot(req)
	if err != nil {
		fmt.Fprintln(stderr, "snapshot:", err)
		return 2
	}
	encoded, err := json.Marshal(result)
	if err != nil {
		fmt.Fprintln(stderr, "cannot encode mapped snapshot")
		return 1
	}
	if _, err = stdout.Write(append(encoded, '\n')); err != nil {
		fmt.Fprintln(stderr, "cannot write snapshot output")
		return 1
	}
	return 0
}

func main() { os.Exit(runCLI(os.Args[1:], os.Stdin, os.Stdout, os.Stderr)) }
