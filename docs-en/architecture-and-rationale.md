[한국어](../docs/architecture-and-rationale.md) · [English](../docs-en/architecture-and-rationale.md) · [日本語](../docs-ja/architecture-and-rationale.md) · [简体中文](../docs-zh-CN/architecture-and-rationale.md)

> This is a translation of the Korean document.

# Architecture & Core Design Principles

## 1. Component Map
- **Framework:** `.NET 10.0` (verified build on SDK `10.0.401`) + `Avalonia UI 12.2.2` (Fluent Dark) + `CommunityToolkit.Mvvm 8.4.2`

| Path | Role |
|---|---|
| `Models/RenameOptions.cs`, `Enums.cs` | Rename configuration record (`RenameOptions`) and single successful move (`RenamedPath`). Shared input format for GUI & MCP. |
| `Services/RenameEngine.cs` | Compiles rules once via `Create(options)`, then repeatedly calls `Transform(name, isDirectory, out error)`. Handles regex/string replacement, case conversion, `Scope`, and filename validation. |
| `Services/FileScanner.cs` | Shared folder-traversal options for GUI & MCP (skips inaccessible folders). |
| `Services/FileRenamer.cs` | 2-Pass Move and batch move supporting chains/swaps and depth waves (`Move`, `MoveBatch`, `BatchMoveResult`) — shared by GUI apply, Undo, and MCP. |
| `Services/BmsSyncService.cs` | Deduplicated BMS auto-detection (`DetectBmsFile`), `#WAV` definition reader (`ReadWavDefinitions`), synchronization (`SyncBmsFile`), and encoding detection. |
| `ViewModels/MainViewModel.cs` | List state, live sync of inclusion options, filtering, live preview, zero-allocation conflict detection, `SelectedScopeIndex`/formatting active properties, `MoveBatch`-based async apply/Undo stack. |
| `ViewModels/RenameItemViewModel.cs` | Per-file state, status color, `HasError`, `NewNameTooltip`, `TargetPath`, `MarkMovedTo`. |
| `Views/MainWindow.axaml` | Dark Fluent 2-column split layout (isolated grid preventing overlap on long Korean filenames), drag & drop, conflict/error badges, and status tooltips. |
| `Mcp/McpServer.cs`, `McpTools.cs` | stdio JSON-RPC 2.0 server and 4 tools (details: [mcp-server.md](mcp-server.md)). |
| `Tests/SelfTests.cs`, `Tests/Benchmark.cs` | Self-contained test suite runnable even on published builds (170 tests) and performance benchmarks. |

## 2. Rename Engine, Traversal & Conflict Rules
- **2-Phase Staged Move (`FileRenamer.Move` / `MoveBatch`):** Safely handles Windows NTFS case-insensitive collisions (`file.wav` → `FILE.wav`), chains (`a → b, b → c`), and swaps (`a ↔ b`), reverting to original names if phase 2 fails.
- **Depth-Wave Assumption:** `MoveBatch` depth waves assume the caller (GUI / Undo) guarantees descending path-depth order.
- **Regex Compilation & Locale:** Compiles once per preview via `RenameEngine.Create` with a 1-second match timeout (preventing UI freezes from catastrophic backtracking). Case formatting (`aa`/`AA`/`Aa`) and regexes always use `InvariantCulture` (preventing filename corruption from user locales such as Turkish).
- **New Name Validation (Blocked at Preview):** Rejects OS-forbidden filename characters, whitespace-only names, `.`/`..`, names ending in `.` or space (silently trimmed by Windows), and reserved device names (`CON`, `NUL`, `COM1`…, blocked even with extensions). Skipped if identical to original name.
- **Folder Traversal (`FileScanner.Options`):** Legacy `SearchOption.AllDirectories` aborted the entire scan on a single inaccessible subfolder. Uses `IgnoreInaccessible=true` to skip them while preserving previous behavior (including hidden/system files, `AttributesToSkip=0`); switching to default would omit hidden files.
- **Conflict Rules (Shared by GUI & MCP):** `CheckConflicts()` uses a zero-allocation `(Dir, Name)` comparer to detect collisions not only among selected/modified items, but also against unselected/unmodified existing files (`stationarySet`). Slots vacated by pending moves (`movingSources`, e.g., chains, swaps, case-only changes) are excluded from conflicts.

## 3. BMS Synchronization (`BmsSyncService`)
- **Input Contract:** `SyncBmsFile(bms, IReadOnlyCollection<RenamedPath>, out error)` receives only moves that actually succeeded on disk. Reading ViewModel state (`IsModified`, etc.) inside the service would cause sync drift because state changes right after apply.
- **Byte-Exact Preservation:** Preserves original BOM presence, line endings (`LF`/`CRLF`), and separator whitespace (including tabs) after `#WAV`, replacing only the path segment. Non-UTF-8 files are read with the system ANSI code page (CP949 on Korean Windows), but if re-encoding alters bytes vs. the original, the file is left untouched and an error is returned (protecting Shift-JIS charts from corruption).
- **Preventing Same-Name Mismatches & Folder Segment Sync:** Prioritizes relative-path matching and updates path segments while preserving separators when folders are renamed. If same-named files in different folders are renamed to different names, they are excluded from `nameMap`, and filename fallback also skips entries whose original relative-path file still exists on disk.
- **Auto-Detection (`DetectBmsFile`):** Since v1.1.1, picks the first `.bms` in the folder in **case-insensitive alphabetical order** (prior to v1.1.0, filesystem order). Inaccessible parent folders are treated as "no BMS". When multiple `.bms` files exist in a folder (`hwa.bms`/`hwa2.bms`), select explicitly via the GUI picker button or MCP `bms_path`.
- **All Charts in the Folder Are Synced (`FilesBeside`, `SyncBmsFiles`, v1.1.12):** Difficulty charts (`hwa.bms`, `hwa2.bms`) share key sounds. Previously only the detected file was updated, leaving the others pointing at names that no longer exist. The GUI, and MCP calls that omit `bms_path`, now sync every `.bms` in that folder, and undo restores all of them. An explicit `bms_path` still updates only that file.
- **Backup, Atomic Save & Undo:**
  - `.bak` backup is created **only when at least one row actually changed** (so no-op calls don't overwrite the previous backup).
  - Syncing the same BMS consecutively overwrites `.bak` with the state **right before the previous sync** (not the very first original—make a separate copy after the first sync if needed).
  - Saves by writing `.bak`, writing to `.tmp`, and atomically replacing via `File.Move(overwrite)` (prevents BMS corruption on interrupted writes; cleans up leftover `.tmp` on failure).
  - GUI Undo restores from the original bytes kept in memory rather than `.bak` (preserving BOM).

## 4. GUI / MVVM Performance & Bindings
- **Replacing the `DisplayItems` Collection:** On filter changes, replaces the entire collection instead of per-item Clear/Add (for 2,000 items, individual adds fired ~2M ListBox notifications in O(n²)). Only single-item deletion uses `Remove` to preserve scroll position.
- **Refreshing Filter on Preview:** `RefreshPreview` also re-invokes `FilterList` when a filter is active (since the filter checks `NewName` too, avoiding stale display lists when rename rules change).
- **O(1) Counts & Batch Selection:** Single loop in `UpdateCounts()` computes `OriginalCount`/`RenamedCount`/`WavFileCount` and notifies only on changes. Bulk selection toggles wrap in `RunBatch` to recalculate once at the end. On partial deselection, `_suppressAllSelectedChanged` keeps `IsAllSelected` synced bidirectionally.
- **Live Inclusion Options:** Toggling `IncludeFiles`/`IncludeFolders`/`IncludeSubfolders`/`OnlyWavFiles` rescans and updates selection live from `_sourceDirectories`.
- **Deferred Preview vs. Apply (v1.1.15):** Typing reaches the preview 100ms later, so `ApplyRenameAsync` first calls `FlushPendingPreview` (previously, applying right after typing used the names from the earlier text). Turning an inclusion option off unselects items immediately instead of waiting for the rescan, and a rescan that overlaps a rename (`_diskWorkVersion`) is discarded and repeated.
- **Unsubscribe & Thread Isolation:** `ClearAll()`/`RemoveNonWavFiles()` explicitly unsubscribe `PropertyChanged` before `ObservableCollection.Clear()` (`Reset` gives `OldItems == null`) and rebuild in one pass (O(N)). Disk I/O for Apply/Undo runs `MoveBatch` inside `Task.Run`, then returns to the UI thread to update state.
- **XAML Binding:** `ComboBox.SelectedIndex` in `MainWindow.axaml` uses `SelectedScopeIndex` (int wrapper) instead of binding directly to the `RenameScope` enum.
- **Performance Benchmark (2026-11-14, 2,000 WAVs):** Add list 27ms / 3 notifications; 6 regex keystrokes 38ms; 2 select-all toggles 4ms / 4 notifications (before refactoring: 433ms / 2M notifications; 66ms; 520ms). Per-path `Directory.Exists` takes 27–31ms even for 2,000 items and is negligible, so it is not cached.
