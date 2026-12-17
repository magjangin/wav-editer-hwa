[한국어](README.md) · [English](README.en.md) · [日本語](README.ja.md) · [简体中文](README.zh-CN.md)

> This is a translation of the Korean README.

# PowerRename Avalonia (WAV Editor & BMS Sync Mode)

A batch renamer that is a clean-room reimplementation of the **PowerRename** feature of Windows PowerToys in Avalonia UI (C# / .NET 10 / MVVM), with an added **automatic BMS sync feature specialized for rhythm game custom charts (BMS) and managing large numbers of WAV assets**.

---

## 🚀 Key features

1. **WAV-asset focus & large UI layout**
   - Greatly enlarged window (`1420 x 860`) and a 1:1 symmetric grid where long Korean file names do not overlap
   - `🎵 WAV 파일만 대상 (*.wav)` (WAV files only) is on by default, safely protecting core chart files such as BMS/PNG/OGG
   - Recursive search of scene subfolders (e.g. `1번 씬 wav폴더` (scene 1 wav folder), `2번 씬...` (scene 2...)) is on by default

2. **🎼 BMS chart sync (killer feature)**
   - **Automatically detects and links** `*.bms` files (e.g. `hwa2.bms`) in the folder containing the WAV files or in a parent folder
   - When you rename WAV files or scene folders, the `#WAVxxx <경로\파일명>` (path\file name) entries inside the BMS are also **automatically replaced and updated in real time**
   - Prevents mismatching files with the same name across multiple scene folders (relative path first + check that the file actually exists on disk)
   - Automatically creates a backup of the original BMS file (`*.bms.bak`), and Undo restores the BMS as well
   - Preserves the original encoding (UTF-8 with or without BOM, CP949) and line endings (LF/CRLF) as-is

3. **Powerful regex and replace engine**
   - Regex group capture (`$1`, `$2`), plain replace, case sensitivity
   - Scope: file name + extension / file name only / extension only
   - Text case conversion (`aa`, `AA`, `Aa`, `Aa Aa`, `⟲`)
   - Up-front validation of characters forbidden in file names by the OS, trailing dots/spaces and reserved device names (CON, NUL, etc.); the include-option toggles (`WAV만` (WAV only) / `파일` (files) / `폴더` (folders) / `하위 폴더` (subfolders)) stay in sync in real time

4. **Live preview & safety net**
   - See the new file names in real time
   - Detects name collisions within the same folder and overwrite conflicts with unmodified files in advance
   - NTFS 2-pass move and two-stage batch move (`MoveBatch`) support case-only, chained (`a→b, b→c`) and swap (`a↔b`) renames
   - Undo

---

## 🤖 AI Agent & MCP (Model Context Protocol) integration

A built-in **MCP server** lets AI coding assistants such as Antigravity and Claude Code call the tool directly to inspect and rename large numbers of WAV files and BMS charts.

- **Run command:** `PowerRenameAvalonia.exe mcp` (stdio JSON-RPC 2.0)
- **Provided tools:**
  1. `scan_wav_assets`: scans and diagnoses all WAV files in the target folder and the missing/matching status of the linked BMS charts (#WAV definitions)
  2. `preview_rename`: safely simulates regex/string replacement and case conversion results without changing any actual files
  3. `apply_rename`: batch renames files on disk (chains/swaps supported) + automatically syncs the internal definitions (#WAV) in BMS chart files in one go
  4. `sync_bms_chart`: directly updates the #WAV definitions of a BMS file according to a given replacement map

---

## 🛠️ Build and run

```bash
# Debug run
dotnet run

# Strict build with no warnings
dotnet build -warnaserror

# Built-in integrity tests (engine + batch move + BMS sync + GUI flow + MCP E2E, 113 tests)
dotnet run -- --test

# Performance measurement with many WAVs (2,000 by default)
dotnet run -c Release -- --bench

# Release publish (path registered with MCP)
dotnet publish -c Release -o Publish
```

## 📜 dt batch rename script

```powershell
# First check the target files / number of BMS lines with -WhatIf, then run it
.\scripts\Rename-DtSuffix.ps1 -Root "H:\muse dash hwa\hwa\Star Trace" -FolderPattern '스피드3 wav폴더$' -From 1.16 -To 1.18 -WhatIf
```
