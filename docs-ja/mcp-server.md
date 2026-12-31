[한국어](../docs/mcp-server.md) · [English](../docs-en/mcp-server.md) · [日本語](../docs-ja/mcp-server.md) · [简体中文](../docs-zh-CN/mcp-server.md)

> このドキュメントは韓国語版の翻訳です。

# MCP (Model Context Protocol) サーバーガイド

## 1. 実行およびプロトコル
- **実行コマンド:** `PowerRenameAvalonia.exe mcp`
- **プロトコル:** stdio ベースの JSON-RPC 2.0
- **バージョン公開:** `serverInfo.version` は `PowerRenameAvalonia.csproj` の `<Version>` に基づく `AppInfo.Version`（`+ハッシュ` 除去）を使用。

## 2. 提供ツール（4 種）
| ツール | 役割 |
|---|---|
| `scan_wav_assets` | ディレクトリ内の WAV ファイルおよび BMS `#WAV` ヘッダー（相対パスの直接存在有無を含む）の連動/欠損状態を診断 |
| `preview_rename` | 正規表現/置換/書式変換結果を事前シミュレーション（ディスク未変更、衝突一覧含む） |
| `apply_rename` | `MoveBatch` ベースの実ファイル一括リネーム + BMS `#WAV` 自動同期（衝突はスキップ、成功した移動のみ BMS 反映） |
| `sync_bms_chart` | BMS 譜面ファイルの `#WAV` 定義を直接マッピング更新（キー = ファイル名または BMS 基準の相対パス、新しい名前にパス区切り文字があればフォルダ変更にも対応） |

## 3. 同時実行・衝突・パースルール
- **非同期読み取り + 直列ツール実行:** MCP リクエストは `Task.Run` で読み取りループから分離し、長い `apply_rename` 実行中でも `notifications/cancelled` を読めるようにしつつ、ツールハンドラ（同期ディスク I/O）の実行は `_toolLock` で直列化して同一フォルダの同時変更を防ぐ。
- **例外隔離:** 未処理の例外は未観測 Task としてサーバーを落とさないようログのみ記録。
- **衝突ルール（GUI と同一）:** 同じ宛先に集まる変更だけでなく、宛先の場所に名前の変わらない既存ファイル（`stationarySet`）があっても衝突として報告。移動予定元（`movingSources`）が退く場所（連鎖・入れ替え・大文字小文字変更）は衝突ではない。
- **文字の形が違う名前（v1.1.14）:** macOS で作った名前は濁点やハングルが分解されており（NFD）、見た目が同じでもゲームは開けない。`search_text` は両方の形を同じ文字として扱い、`scan_wav_assets` は `missing_*` に入れたまま `unicode_form_mismatch_count`・`unicode_form_mismatch_samples` でも知らせる。
- **フォルダ探索:** GUI と同じく `FileScanner.Options`（`IgnoreInaccessible=true`、`AttributesToSkip=0`）を使用し、アクセス不可サブフォルダ 1 つでツール全体が失敗しないよう防御。
- **入出力の寛容性:**
  - `method`、`initialize` の `protocolVersion`、`tools/call` の `name` が文字列でなくても、`GetValue<string>()` 例外（-32603）の代わりに `TryGetValue` で安全処理（それぞれデフォルトバージョン交渉 / `-32602` 応答）。
  - ブール値引数は `"true"` 文字列も許容。
  - 出力 JSON は非 ASCII（ハングル等）をエスケープしない。

## 4. クライアント登録および再デプロイ時の注意
- **登録場所（いずれも `Publish\PowerRenameAvalonia.exe mcp` を参照）:**
  - Antigravity: `~/.gemini/config/mcp_config.json`
  - Claude Code: `~/.claude.json`
- **ファイルロック回避再デプロイ:** MCP クライアントが起動していると `Publish\PowerRenameAvalonia.exe` が実行中のため、`dotnet publish` がファイルロックで失敗することがある。
  1. Claude Code / Antigravity を閉じて `dotnet publish -c Release -o Publish` を実行、または
  2. NTFS 上で実行中の `PowerRenameAvalonia.exe`（必要に応じロックされた DLL を含む）を `.old` へ rename-aside してから `dotnet publish -c Release -o Publish` を実行し、既存プロセス終了後に `.old` を整理。
