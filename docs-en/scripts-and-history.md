[한국어](../docs/scripts-and-history.md) · [English](../docs-en/scripts-and-history.md) · [日本語](../docs-ja/scripts-and-history.md) · [简体中文](../docs-zh-CN/scripts-and-history.md)

> This is a translation of the Korean document.

# Additional Scripts, History & Dead Ends

## 1. Active PowerShell Scripts (`scripts/`)
- **Common rule:** All `.ps1` files (4 scripts) in `scripts/` are saved as **UTF-8 with BOM** for Windows PowerShell 5.1 compatibility. When appending Korean suffixes directly after a variable, isolate it as `"$($renamed)개"` (writing `"$renamed개"` parses the Hangul syllable as part of the variable name).

| Script | Purpose & Key Options |
|---|---|
| `scripts/Rename-DtSuffix.ps1` | **General standard (use this for any new `dt` changes).** Batch renames `_dt<From>.wav` → `_dt<To>.wav` in scene folders (`-FolderPattern`) + syncs BMS `#WAV`. Supports `-NamePattern` to filter UIDs and `-WhatIf` dry run. Aborts before any changes on conflicts, preserves BMS BOM & line endings (`Buffer.BlockCopy`), and backs up to `<bms>.<BackupTag>.bak`.<br>Example: `.\scripts\Rename-DtSuffix.ps1 -Root "H:\muse dash hwa\hwa\Star Trace" -FolderPattern '스피드3 wav폴더$' -From 1.16 -To 1.18 -WhatIf` |
| `scripts/apply_speed_tags_and_bms.ps1` | Supports `-Root`, `-BmsName`, `-WhatIf`. Organizes WAV keysounds in Muse Dash custom-chart scene folders (e.g., `Star Trace`) with Speed 1–3 tags and expands `*.bms` `#WAV` definitions to Speed 2 & 3 (preserving BOM, line endings, and separator whitespace). |
| `scripts/Remove-SpeedDuplicateWavs.ps1` | Supports `-Root` (song folder or parent folder, covering all nested `*.bms`) and `-WhatIf`. Among speed-independent keysounds with identical filenames (`xx=01`, `0004xx`), keeps only the first registered `#WAV` key and remaps chart data lines (excluding channels `02`, `03`, `08`, `09`). Preserves BOM & line endings, backs up to `<bms>.speed_dedupe.bak`, and leaves WAV files untouched. |
| `scripts/convert_star_trace_speeds.ps1` | Supports `-Root`, `-BmsName`, `-WhatIf`. Splits/duplicates scene folders into Speed 1–3 while applying live-verified `dt` specs (`1.48/1.28/1.18`, `1.47/1.26/1.10`, `0.8/0.76/0.6`) and preserving BMS BOM. |

## 2. Live-Verified `dt` Specs & Past Work Log
The 11 one-off `scripts/history/*.ps1` scripts were cleaned up and removed after execution and generalization (`Rename-DtSuffix.ps1`); the verified numeric basis is preserved below.

### Live-Verified `dt` Spec Summary
| Note Type | Speed 1 | Speed 2 | Speed 3 | Notes |
|---|---:|---:|---:|---|
| Normal note | `1.48` | `1.28` | `1.18` | Finalized |
| Hold (`xx0202`/`05`, `xx0203`/`06`) | `1.47` | `1.26` | `1.10` | Speed 2: 38f=`1.2667s`, Speed 3: Spine 33f=`1.100s` (fixes premature tail pass-through on hold bar render) |
| Boss projectile (`1006yy`~`1008yy`, etc.) | `0.8` | `0.76` | `0.6` | *summertime* Scene 5 boss projectiles 2 & 3 (`050701`/`04`, `050801`/`04`) are 31f (other scenes 23f +8f) → at Speed 1: `0.8 + 8/30 ≈ 1.07` |

### Per-Script Execution Log
- `update_speed_dt.ps1`: Synced specs for normal (`1.48`/`1.28`/`1.18`), hold (`1.47`/`1.26`/`1.10`), and boss projectiles (`0.8`/`0.76`/`0.6`).
- `update_speed3_normal_dt118.ps1` (+ `inspect_speed3_dt116.ps1`, `verify_dt118.ps1`): Changed 374 Speed 3 normal notes from `dt1.16` → `dt1.18` and synced `hwa2.bms` (finalized).
- `update_speed3_hold_dt.ps1`: Changed 44 Speed 3 hold notes (`xx0203`, `xx0206`) from `dt1.07` → `dt1.10` and synced `hwa2.bms`.
- `update_speed2_hold_dt.ps1`: Changed 44 Speed 2 hold notes (`xx0202`, `xx0205`) to `dt1.26` and synced `hwa2.bms`.
- `update_boss_projectile_dt.ps1`: Batch updated per-speed `dt` for boss projectiles and synced `hwa2.bms`.
- `update_summertime_boss_dt107.ps1`: Renamed 8 files for *summertime (Arrange ver.)* Scene 5 boss projectiles 2 & 3 from `dt0.8` → `dt1.07` and synced `hwa2.bms`.
- `update_speed3_normal_dt.ps1`, `update_normal_dt.ps1`, `apply_normal_revert_and_boss_08_06_04.ps1`: Recorded intermediate trial values prior to finalization (`1.13`/`1.16`, `1.27`/`1.11`, `0.6`/`0.4`, etc.).

## 3. Failed Attempts & Resolved Bugs (Dead Ends)
1. **Bug where GUI BMS sync updated 0 rows (fixed 2026-11):** Earlier `ApplyRenameAsync` overwrote `item.OriginalName = item.NewName` right after moving and passed items to `SyncBmsFile`, which skipped `!item.IsModified` items → every succeeded item was ignored and **only failed items** were written to the BMS. Now it passes only the succeeded `RenamedPath` list, and `--test` GUI flow tests guard against regression.
2. **MCP `apply_rename` polluting BMS with failed moves (fixed):** Previously wrote failed moves into the BMS so it could point to nonexistent files → now writes only succeeded moves.
3. **BMS BOM lost on Undo (fixed):** Restoring via `ReadAllText`/`WriteAllText` stripped the BOM → changed to storing and restoring raw bytes in memory.
4. **PowerShell variable interpolation & encoding pitfall:** `"$renamed개"` parse error and UTF-8 without BOM garbling Hangul → established `"$($renamed)개"` and UTF-8 with BOM rules.
5. **5 bugs resolved in the 2026-11 deep audit:**
   - After partial deselection, `IsAllSelected` remained `true` and broke `SelectAll()` → bidirectional sync in `OnSelectionChanged` via `_suppressAllSelectedChanged`.
   - `ClearAll()`/`RemoveNonWavFiles()` leaked `PropertyChanged` subscriptions on `ObservableCollection.Clear()` or ran O(N²) individual `Remove` calls → explicit unsubscribe + single rebuild (O(N)).
   - `MainWindow.axaml` `ComboBox.SelectedIndex` bound directly to `RenameScope` enum → introduced `SelectedScopeIndex` int wrapper.
   - Renaming a shared-name WAV in only one scene folder overwrote BMS rows for other scenes via filename fallback → blocked by checking disk existence and excluding ambiguous filenames.
   - `apply_speed_tags_and_bms.ps1` `-replace '\D'` scene sorting bug and `ReadAllLines`/`WriteAllLines` BOM/LF corruption → fixed via regex numeric sorting and byte-level BOM/newline preservation.
6. **Assumptions intentionally kept in the audit (2026-11-23, reflected in v1.1.1):**
   - When multiple `.bms` files exist, `DetectBmsFile` picks the first alphabetically (case-insensitive) as of v1.1.1 (filesystem order prior to v1.1.0). Use the GUI picker button or MCP `bms_path` if auto-selection picks the wrong file.
   - Per-path `Directory.Exists` takes 27–31ms even across 2,000 items and is not cached.
   - `MoveBatch` depth waves rely on the caller passing items in descending depth order.
7. **Bug where speed-independent keysounds registered as duplicate sets (fixed 2026-11-14):** `convert_star_trace_speeds.ps1` copied boss enter/exit/ranged actions (`xx=01`) and scene transitions (`0004xx`) into Speed 2 & 3 folders, and `apply_speed_tags_and_bms.ps1` registered duplicate `#WAV` keys because their folders differed → showed as two sets (`#0BA`/`#0SV`) in the BMS editor palette and mixed Ranged 2 start/end keys. Fixed by excluding them in the copy step and deduplicating by filename during registration; existing charts (ADDICTED, Looks Can Kill, Star Trace, With — 132 rows each) were cleaned with `Remove-SpeedDuplicateWavs.ps1`, and 528 unreferenced duplicate WAVs (132 per song) were moved to the Recycle Bin.
