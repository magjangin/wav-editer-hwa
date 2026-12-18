[한국어](../docs/scripts-and-history.md) · [English](../docs-en/scripts-and-history.md) · [日本語](../docs-ja/scripts-and-history.md) · [简体中文](../docs-zh-CN/scripts-and-history.md)

> このドキュメントは韓国語版の翻訳です。

# 追加スクリプト、履歴および Dead Ends

## 1. 有効な PowerShell スクリプト (`scripts/`)
- **共通ルール:** `scripts/` 内のすべての `.ps1` ファイル（4 本）は Windows PowerShell 5.1 互換のため **UTF-8 BOM** で保存。変数の後ろにハングルを連結する際は `"$($renamed)개"` の形で隔離する（`"$renamed개"` と書くとハングルまで変数名としてパースされる）。

| スクリプト | 用途および主なオプション |
|---|---|
| `scripts/Rename-DtSuffix.ps1` | **汎用標準（新規の `dt` 変更にはこれを使用）。** シーンフォルダ（`-FolderPattern`）内の `_dt<From>.wav` → `_dt<To>.wav` 一括リネーム + BMS `#WAV` 同期。`-NamePattern` で UID 限定、`-WhatIf` 事前点検に対応。衝突時は変更前に中断、BMS は BOM・改行を保持（`Buffer.BlockCopy`）、`<bms>.<BackupTag>.bak` へバックアップ。<br>例: `.\scripts\Rename-DtSuffix.ps1 -Root "H:\muse dash hwa\hwa\Star Trace" -FolderPattern '스피드3 wav폴더$' -From 1.16 -To 1.18 -WhatIf` |
| `scripts/apply_speed_tags_and_bms.ps1` | `-Root`、`-BmsName`、`-WhatIf` 対応。Muse Dash カスタム譜面用シーンフォルダ（例: `Star Trace`）の WAV キー音をスピード 1〜3 タグで整理し、`*.bms` の `#WAV` 定義をスピード 2・3 まで拡張（BOM・改行・区切り空白を維持）。 |
| `scripts/Remove-SpeedDuplicateWavs.ps1` | `-Root`（曲フォルダまたは上位フォルダ、配下 `*.bms` すべて）、`-WhatIf` 対応。ファイル名が同じスピードなしキー音（`xx=01`, `0004xx`）の `#WAV` のうち最初に登録されたキーのみを残し、譜面データ行（02・03・08・09 チャンネル除外）のキーを置換。BOM・改行を保持、`<bms>.speed_dedupe.bak` バックアップ、WAV ファイル未変更。 |
| `scripts/convert_star_trace_speeds.ps1` | `-Root`、`-BmsName`、`-WhatIf` 対応。シーンフォルダをスピード 1〜3 へ分割・複製しつつ、実機検証確定 `dt` 規格（`1.48/1.28/1.18`, `1.47/1.26/1.10`, `0.8/0.76/0.6`）および BMS BOM 保持を適用。 |

## 2. 実機検証確定 `dt` 規格および過去作業記録
過去の一回限り `scripts/history/*.ps1` スクリプト 11 本は実行完了および汎用化（`Rename-DtSuffix.ps1`）後に整理・削除され、確定数値の根拠を以下に保存する。

### 実機検証確定 `dt` 規格要約
| ノーツ種別 | スピード 1 | スピード 2 | スピード 3 | 備考 |
|---|---:|---:|---:|---|
| 通常ノーツ | `1.48` | `1.28` | `1.18` | 最終確定 |
| ホールド (`xx0202`/`05`, `xx0203`/`06`) | `1.47` | `1.26` | `1.10` | スピード 2: 38f=`1.2667s`、スピード 3: Spine 33f=`1.100s`（棒レンダー末尾の早期通過を解消） |
| ボス発射体 (`1006yy`~`1008yy` 等) | `0.8` | `0.76` | `0.6` | *summertime* 5 番シーンのボス発射体 2・3（`050701`/`04`, `050801`/`04`）は 31f（他シーン 23f +8f）→ 速度 1 基準 `0.8 + 8/30 ≈ 1.07` |

### ファイル別実行記録
- `update_speed_dt.ps1`: 通常（`1.48`/`1.28`/`1.18`）、ホールド（`1.47`/`1.26`/`1.10`）、ボス発射体（`0.8`/`0.76`/`0.6`）規格の同期。
- `update_speed3_normal_dt118.ps1` (+ `inspect_speed3_dt116.ps1`, `verify_dt118.ps1`): スピード 3 通常ノーツ 374 個を `dt1.16` → `dt1.18` へ変更および `hwa2.bms` 同期（最終確定）。
- `update_speed3_hold_dt.ps1`: スピード 3 ホールド 44 個（`xx0203`, `xx0206`）を `dt1.07` → `dt1.10` へ変更および `hwa2.bms` 同期。
- `update_speed2_hold_dt.ps1`: スピード 2 ホールド 44 個（`xx0202`, `xx0205`）を `dt1.26` へ変更および `hwa2.bms` 同期。
- `update_boss_projectile_dt.ps1`: ボス発射体の速度別 `dt` 一括変更および `hwa2.bms` 同期。
- `update_summertime_boss_dt107.ps1`: *summertime (Arrange ver.)* 5 番シーンのボス発射体 2・3 の 8 ファイルを `dt0.8` → `dt1.07` へリネームおよび `hwa2.bms` 同期。
- `update_speed3_normal_dt.ps1`, `update_normal_dt.ps1`, `apply_normal_revert_and_boss_08_06_04.ps1`: 確定前段階の中間試行値（`1.13`/`1.16`, `1.27`/`1.11`, `0.6`/`0.4` 等）を記録。

## 3. 試して失敗したこと / 解決したバグ (Dead Ends)
1. **GUI BMS 同期が 0 行だったバグ（2026-11 修正）:** 以前の `ApplyRenameAsync` は移動直後に `item.OriginalName = item.NewName` で上書きしてから `SyncBmsFile` に項目を渡し、サービスは `!item.IsModified` の項目をスキップしていた → 成功した項目はすべて無視され、**失敗した項目だけ**が BMS に反映されていた。現在は成功した `RenamedPath` リストのみを渡し、`--test` の GUI フローテストで回帰を防ぐ。
2. **MCP `apply_rename` の失敗分による BMS 汚染（修正）:** 移動に失敗した項目まで BMS に入れて存在しないファイルを指す可能性があった → 成功分のみ反映。
3. **Undo 時の BMS BOM 消失（修正）:** `ReadAllText`/`WriteAllText` で復元していたため BOM が消えていた → メモリ上の原本バイト保持・復元へ変更。
4. **PowerShell 変数補間・エンコーディングの罠:** `"$renamed개"` のパースエラーおよび UTF-8 BOM なしでの文字化け → `"$($renamed)개"` と UTF-8 BOM 保存ルールを確立。
5. **2026-11 深層監査で解決したバグ 5 件:**
   - 部分選択解除後に `IsAllSelected` が `true` のまま残り `SelectAll()` が無効化されていた問題 → `_suppressAllSelectedChanged` フラグで `OnSelectionChanged` を双方向同期。
   - `ClearAll()`/`RemoveNonWavFiles()` が `ObservableCollection.Clear()` 時に `PropertyChanged` 購読解除を漏らしたり O(N²) 個別 `Remove` を回していた問題 → 明示的な購読解除および単一再構成（O(N)）。
   - `MainWindow.axaml` `ComboBox.SelectedIndex` が `RenameScope` enum に直接バインドされていた問題 → `SelectedScopeIndex` int ラッパー導入。
   - 複数シーンフォルダの同名 WAV のうち 1 シーンだけ変更した際、他シーンの BMS 行までファイル名フォールバックで上書きしていた問題 → ディスク実在確認および曖昧なファイル名除外で遮断。
   - `apply_speed_tags_and_bms.ps1` の `-replace '\D'` シーンソートバグおよび `ReadAllLines`/`WriteAllLines` による BOM・LF 破損 → 正規表現数値ソートおよびバイトベースの BOM・改行保持で解決。
6. **監査で意図的に維持した前提（2026-11-23、v1.1.1 反映）:**
   - `DetectBmsFile` は複数 `.bms` 存在時、v1.1.1 から大文字小文字無視の名前順先頭ファイルを選ぶ（v1.1.0 以前はファイルシステム順）。自動選択が望むファイルでなければ GUI 選択ボタンまたは MCP `bms_path` で指定。
   - `Directory.Exists` のパス別呼び出しは 2,000 件でも 27〜31ms と無視できるためキャッシュしない。
   - `MoveBatch` 深度ウェーブは呼び出し元の深度降順渡し前提に依存。
7. **スピードなしキー音が 2 セット登録されていたバグ（2026-11-14 修正）:** `convert_star_trace_speeds.ps1` がボス登場・退場・遠距離アクション（`xx=01`）とシーン切り替え（`0004xx`）までスピード 2・3 フォルダへコピーし、`apply_speed_tags_and_bms.ps1` がフォルダが違うという理由で新しい `#WAV` キーとして重複登録 → BMS エディタのキー音パレットに `#0BA`/`#0SV` のように 2 セット表示され、遠距離 2 の開始/終了キーが混在した。コピー段階での除外 + 登録段階でのファイル名比較で修正し、既存譜面（ADDICTED・Looks Can Kill・Star Trace・With 各 132 行）は `Remove-SpeedDuplicateWavs.ps1` で整理、未参照コピー WAV 528 個（1 曲あたり 132 個）はごみ箱へ移動完了。
