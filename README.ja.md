[한국어](README.md) · [English](README.en.md) · [日本語](README.ja.md) · [简体中文](README.zh-CN.md)

> この文書は韓国語 README の翻訳です。

# PowerRename Avalonia (WAV Editor & BMS Sync Mode)

Windows PowerToys の **PowerRename** 機能を Avalonia UI（C# / .NET 10 / MVVM）でクリーンルーム再実装し、**リズムゲームのカスタム譜面（BMS）と大量の WAV アセット管理に特化した BMS 自動同期機能**を追加した一括リネームツールです。

---

## 🚀 主な機能

1. **WAV アセット特化 & 大型 UI レイアウト**
   - ウィンドウサイズを大幅に拡大（`1420 x 860`）し、長い韓国語ファイル名でも重ならない 1:1 対称グリッド
   - `🎵 WAV 파일만 대상 (*.wav)`（WAV ファイルのみ対象）をデフォルトで有効にし、BMS/PNG/OGG など譜面の中核ファイルを安全に保護
   - シーンのサブフォルダ（例：`1번 씬 wav폴더`（シーン 1 の wav フォルダ）、`2번 씬...`（シーン 2...））の再帰探索をデフォルトで有効化

2. **🎼 BMS 譜面同期（キラー機能）**
   - WAV ファイルがあるフォルダや上位フォルダの `*.bms` ファイル（例：`hwa2.bms`）を**自動検出して連携**
   - WAV ファイル・シーンフォルダの名前を変更すると、BMS 内部の `#WAVxxx <경로\파일명>`（パス\ファイル名）も**リアルタイムで自動置換・更新**
   - 複数のシーンフォルダにある同名ファイルの誤マッチングを防止（相対パス優先 + ディスク上の実在チェック）
   - 元の BMS ファイルのバックアップ（`*.bms.bak`）を自動作成し、元に戻す（Undo）と BMS まで復元
   - 元のエンコーディング（UTF-8 BOM の有無、CP949）と改行コード（LF/CRLF）をそのまま保持

3. **強力な正規表現・置換エンジン**
   - 正規表現のグループキャプチャ（`$1`、`$2`）、通常の置換、大文字・小文字の区別
   - 適用範囲：ファイル名 + 拡張子 / ファイル名のみ / 拡張子のみ
   - テキスト書式の変換（`aa`、`AA`、`Aa`、`Aa Aa`、`⟲`）
   - OS で禁止されたファイル名の文字・末尾のドット/空白・予約デバイス名（CON、NUL など）を事前に検証し、対象オプション（`WAV만`（WAV のみ）/`파일`（ファイル）/`폴더`（フォルダ）/`하위 폴더`（サブフォルダ））のトグルをリアルタイムで同期

4. **リアルタイムプレビュー & セーフティネット**
   - 変更後の新しいファイル名をリアルタイムで確認
   - 同じフォルダ内の名前の衝突や、未変更ファイルとの上書き衝突（Conflict）を事前に検出
   - NTFS 2-Pass Move と 2 段階の一括移動（`MoveBatch`）により、大文字・小文字のみの変更、連鎖（`a→b, b→c`）、入れ替え（`a↔b`）のリネームに対応
   - 操作の取り消し（Undo）

---

## 🤖 AI Agent & MCP (Model Context Protocol) 連携

Antigravity や Claude Code のような AI コーディングアシスタントが直接呼び出して、大量の WAV ファイルや BMS 譜面を点検・リネームできるよう、**MCP サーバー**を内蔵しています。

- **実行コマンド：** `PowerRenameAvalonia.exe mcp`（stdio JSON-RPC 2.0）
- **提供ツール（Tools）：**
  1. `scan_wav_assets`：対象フォルダ内のすべての WAV ファイルと、連携している BMS 譜面（#WAV 定義）の欠落・マッチング状態をスキャンして診断
  2. `preview_rename`：実際のファイルを変更せずに、正規表現/文字列の置換や大文字・小文字変換の結果を安全にシミュレーション
  3. `apply_rename`：ディスク上のファイルを一括リネーム（連鎖・入れ替えに対応）+ BMS 譜面ファイル（#WAV）内部の定義を一括で自動同期
  4. `sync_bms_chart`：BMS ファイルの #WAV 定義を、与えられた置換マップに従って直接更新

---

## 🛠️ ビルドと実行

```bash
# デバッグ実行
dotnet run

# 警告なしの厳格ビルド
dotnet build -warnaserror

# 自己整合性テスト（エンジン + 一括移動 + BMS 同期 + GUI フロー + MCP E2E、113 件）
dotnet run -- --test

# 大量 WAV のパフォーマンス測定（デフォルト 2,000 個）
dotnet run -c Release -- --bench

# リリース配布（MCP に登録するパス）
dotnet publish -c Release -o Publish
```

## 📜 dt 一括変更スクリプト

```powershell
# まず -WhatIf で対象ファイル / BMS の行数を確認してから実行
.\scripts\Rename-DtSuffix.ps1 -Root "H:\muse dash hwa\hwa\Star Trace" -FolderPattern '스피드3 wav폴더$' -From 1.16 -To 1.18 -WhatIf
```
