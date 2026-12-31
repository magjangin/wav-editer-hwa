[한국어](../docs/mcp-server.md) · [English](../docs-en/mcp-server.md) · [日本語](../docs-ja/mcp-server.md) · [简体中文](../docs-zh-CN/mcp-server.md)

> This is a translation of the Korean document.

# MCP (Model Context Protocol) Server Guide

## 1. Launch & Protocol
- **Launch command:** `PowerRenameAvalonia.exe mcp`
- **Protocol:** stdio-based JSON-RPC 2.0
- **Exposed version:** `serverInfo.version` uses `AppInfo.Version` derived from `<Version>` in `PowerRenameAvalonia.csproj` (with `+hash` stripped).

## 2. Provided Tools (4 Tools)
| Tool | Role |
|---|---|
| `scan_wav_assets` | Diagnoses WAV files in a directory and BMS `#WAV` headers (including direct relative-path existence), reporting linked/missing status |
| `preview_rename` | Pre-simulates regex/replacement/case-formatting results (no disk writes, includes conflict list) |
| `apply_rename` | Performs actual batch file renaming via `MoveBatch` + automatic BMS `#WAV` synchronization (skips conflicts, updates BMS only for succeeded moves) |
| `sync_bms_chart` | Directly updates `#WAV` mapping definitions in a BMS chart file (key = filename or BMS-relative path; supports folder changes when the new name includes path separators) |

## 3. Concurrency, Conflicts & Parsing Rules
- **Async reads + serialized tool execution:** MCP requests run off the read loop via `Task.Run` so `notifications/cancelled` can still be read during a long `apply_rename`, while tool handlers (synchronous disk I/O) are serialized with `_toolLock` to prevent concurrent edits to the same folder.
- **Exception isolation:** Unhandled exceptions are logged without crashing the server as unobserved tasks.
- **Conflict rules (same as GUI):** Reports a conflict not only when multiple renames converge on the same target, but also when an unmodified existing file (`stationarySet`) already occupies the target slot. Slots vacated by pending moves (`movingSources` — chains, swaps, case-only changes) are not conflicts.
- **Names in a different Unicode form (v1.1.14):** Names created on macOS store Hangul and accented letters decomposed (NFD), so the game cannot open them even though they look identical. `search_text` treats both forms as the same text, and `scan_wav_assets` keeps such files in `missing_*` but also reports them in `unicode_form_mismatch_count` and `unicode_form_mismatch_samples`.
- **Folder traversal:** Just like the GUI, uses `FileScanner.Options` (`IgnoreInaccessible=true`, `AttributesToSkip=0`) so one inaccessible subfolder never fails the entire tool call.
- **Input/output leniency:**
  - If `method`, `protocolVersion` in `initialize`, or `name` in `tools/call` is not a string, handles it safely via `TryGetValue` instead of throwing a `GetValue<string>()` exception (`-32603`) (falling back to default version negotiation / `-32602` respectively).
  - Boolean arguments also accept the string `"true"`.
  - Output JSON does not escape non-ASCII / Korean characters.

## 4. Client Registration & Redeployment Notes
- **Registration locations (both reference `Publish\PowerRenameAvalonia.exe mcp`):**
  - Antigravity: `~/.gemini/config/mcp_config.json`
  - Claude Code: `~/.claude.json`
- **Redeploying around file locks:** If an MCP client is open, `Publish\PowerRenameAvalonia.exe` is running and `dotnet publish` may fail due to a file lock.
  1. Close Claude Code / Antigravity and run `dotnet publish -c Release -o Publish`, or
  2. Rename-aside the running `PowerRenameAvalonia.exe` (and any locked DLLs if needed) to `.old` on NTFS, run `dotnet publish -c Release -o Publish`, then clean up `.old` after the old process exits.
