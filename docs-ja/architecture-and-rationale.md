[한국어](../docs/architecture-and-rationale.md) · [English](../docs-en/architecture-and-rationale.md) · [日本語](../docs-ja/architecture-and-rationale.md) · [简体中文](../docs-zh-CN/architecture-and-rationale.md)

> このドキュメントは韓国語版の翻訳です。

# アーキテクチャおよびコア設計原則

## 1. コンポーネントマップ
- **Framework:** `.NET 10.0` (SDK `10.0.401` ビルド確認) + `Avalonia UI 12.2.2` (Fluent Dark) + `CommunityToolkit.Mvvm 8.4.2`

| パス | 役割 |
|---|---|
| `Models/RenameOptions.cs`, `Enums.cs` | 置換設定レコード（`RenameOptions`）と成功した移動 1 件（`RenamedPath`）。GUI・MCP 共用の入力形式。 |
| `Services/RenameEngine.cs` | `Create(options)` でルールを 1 回コンパイルした後、`Transform(name, isDirectory, out error)` を反復呼び出し。正規表現/文字列置換、大文字小文字変換、範囲（`Scope`）、ファイル名妥当性検証。 |
| `Services/FileScanner.cs` | GUI・MCP 共用のフォルダ探索オプション（アクセス不可フォルダをスキップ）。 |
| `Services/FileRenamer.cs` | 2-Pass Move および連鎖/交換・深度ウェーブ対応の一括移動（`Move`, `MoveBatch`, `BatchMoveResult`）— GUI 適用・元に戻す・MCP 共用。 |
| `Services/BmsSyncService.cs` | ディレクトリ重複なしの BMS 自動検知（`DetectBmsFile`）、`#WAV` 定義読み取り（`ReadWavDefinitions`）、同期（`SyncBmsFile`）、エンコーディング判別。 |
| `ViewModels/MainViewModel.cs` | リスト状態、包含オプションのリアルタイム同期、フィルタリング、リアルタイムプレビュー、ゼロアロケーション衝突検知、`SelectedScopeIndex`/書式アクティブプロパティ、`MoveBatch` ベースの非同期適用/Undo スタック。 |
| `ViewModels/RenameItemViewModel.cs` | 個別ファイル状態、状態表示色、`HasError`、`NewNameTooltip`、`TargetPath`、`MarkMovedTo`。 |
| `Views/MainWindow.axaml` | ダーク Fluent テーマ 2 列分割レイアウト（長い韓国語ファイル名の重なり防止グリッド隔離）、ドラッグ＆ドロップ、衝突・エラーバッジおよび状態ツールチップ。 |
| `Mcp/McpServer.cs`, `McpTools.cs` | stdio JSON-RPC 2.0 サーバーと 4 つのツール（詳細: [mcp-server.md](mcp-server.md)）。 |
| `Tests/SelfTests.cs`, `Tests/Benchmark.cs` | 配布版でも実行可能な自己テスト（170 件）と性能計測。 |

## 2. リネームエンジン・探索・衝突ルール
- **2-Phase ステージング移動 (`FileRenamer.Move` / `MoveBatch`):** Windows NTFS の大文字小文字非区別衝突（`file.wav` → `FILE.wav`）、連鎖（`a → b, b → c`）、入れ替え（`a ↔ b`）を安全に処理し、第 2 段階失敗時は元の名前へ復元。
- **深度ウェーブの前提:** `MoveBatch` の深度ウェーブは、呼び出し元（GUI・Undo）がパス深度の降順で渡すことを保証するという前提に依存。
- **正規表現コンパイル & ロケール:** プレビュー 1 回につき `RenameEngine.Create` で 1 回のみコンパイルし、マッチタイムアウト 1 秒を適用（破滅的バックトラッキングによる UI フリーズ防止）。書式変換（`aa`/`AA`/`Aa`）と正規表現は常に `InvariantCulture`（トルコ語などユーザーロケールによるファイル名歪み防止）。
- **新しい名前の妥当性検証（プレビュー段階で遮断）:** OS 禁止文字、空白のみの名前、`.`/`..`、末尾が `.`/空白の名前（Windows が黙って切り落とす）、予約デバイス名（`CON`, `NUL`, `COM1`…、拡張子付きでも遮断）を拒否。元の名前と同一なら検査しない。
- **フォルダ探索 (`FileScanner.Options`):** 従来の `SearchOption.AllDirectories` はアクセス不可サブフォルダ 1 つで探索全体が中断していた。`IgnoreInaccessible=true` でスキップしつつ既存動作（隠し・システムファイル含む、`AttributesToSkip=0`）を維持。デフォルトに変えると隠しファイルが漏れる。
- **衝突ルール（GUI・MCP 共通）:** `CheckConflicts()` はゼロアロケーション `(Dir, Name)` 比較子で、選択・修正項目同士の衝突だけでなく未選択・未修正の既存ファイル（`stationarySet`）との衝突も探知。ただし移動予定元（`movingSources`）が退く場所（連鎖・入れ替え・大文字小文字のみ変更）は衝突から除外。

## 3. BMS 同期 (`BmsSyncService`)
- **入力契約:** `SyncBmsFile(bms, IReadOnlyCollection<RenamedPath>, out error)` はディスク上で実際に成功した移動リストのみを受け取る。ViewModel 状態（`IsModified` 等）をサービスが読むと、適用直後の状態変化により同期がずれる。
- **バイト単位保存:** 原本 BOM の有無・改行コード（LF/CRLF）・`#WAV` 後ろの区切り空白（タブ含む）を維持し、パス部分のみ置換。UTF-8 でなければシステム ANSI コードページ（韓国語 Windows=CP949）で読むが、再エンコード結果が原本バイトと異なれば修正せずエラーを返す（Shift-JIS 譜面の破損防止）。
- **同名ファイル誤マッチ防止 & フォルダセグメント同期:** 相対パス一致を優先し、フォルダリネーム時は区切り文字を維持したままパスセグメントを更新する。異なるフォルダの同名ファイルが別々の名前に変わった場合は `nameMap` から除外し、ファイル名フォールバック時にも該当相対パスファイルがディスク上にそのまま残っていればスキップする。
- **自動検知 (`DetectBmsFile`):** v1.1.1 からフォルダ内で**名前順（大文字小文字無視）**最初の `.bms` を選ぶ（v1.1.0 以前はファイルシステム順）。アクセス不可の上位フォルダは「BMS なし」として処理。フォルダに `.bms` が複数（`hwa.bms`/`hwa2.bms`）ある場合は GUI 選択ボタンまたは MCP `bms_path` で明示指定する。
- **同じフォルダの譜面をまとめて更新 (`FilesBeside`・`SyncBmsFiles`、v1.1.12):** 難易度別の譜面（`hwa.bms`・`hwa2.bms`）は効果音を共有する。以前は検出した 1 つだけを更新し、残りの譜面が存在しない名前を指していた。GUI と、`bms_path` を省略した MCP は同じフォルダの `.bms` をすべて更新し、元に戻す操作もすべてに効く。`bms_path` を指定した場合はそのファイルだけを更新する。
- **バックアップ・原子的保存・元に戻す:**
  - `.bak` バックアップは**実際に変わった行があるときのみ**作成（変更のない呼び出しで直前のバックアップを上書きしないように）。
  - 同じ BMS を連続同期すると `.bak` は**直前の同期前**の状態へ上書きされる（初回原本の保持ではない — 必要なら初回同期直後に別途コピー）。
  - 保存は `.bak` 作成後に `.tmp` へ書き込み、`File.Move(overwrite)` で原子的に置換（書き込み中断時の BMS 破損防止、失敗時は残留 `.tmp` を整理）。
  - GUI の元に戻す（Undo）は `.bak` ではなくメモリに保持した原本バイトで復旧（BOM 保持）。

## 4. GUI / MVVM 性能およびバインディング
- **`DisplayItems` コレクション差し替え:** フィルタ変更時は項目ごとの Clear/Add の代わりにコレクションごと差し替え（2,000 件基準で個別追加時は ListBox 通知 ~200 万件の O(n²)）。単件削除のみスクロール位置維持のため `Remove` を使用。
- **フィルタプレビュー更新:** `RefreshPreview` はフィルタがオンなら `FilterList` も再呼び出し（フィルタが `NewName` まで検査するため、置換ルール変更時に表示一覧が古くなるのを防止）。
- **O(1) カウント & バッチ選択:** `UpdateCounts()` 単一ループで `OriginalCount`/`RenamedCount`/`WavFileCount` を計算し変更時のみ通知。大量選択変更は `RunBatch` でまとめて末尾で 1 回のみ再計算。部分選択解除時は `_suppressAllSelectedChanged` フラグで `IsAllSelected` を双方向同期。
- **包含オプションのリアルタイム反映:** `IncludeFiles`/`IncludeFolders`/`IncludeSubfolders`/`OnlyWavFiles` トグルは `_sourceDirectories` 基準で一覧をリアルタイム再スキャン・選択反映。
- **遅延プレビューと実行 (v1.1.15):** 入力は 100ms 後にプレビューへ反映されるため、`ApplyRenameAsync` は先に `FlushPendingPreview` で現在の入力に合わせる（以前は入力直後に実行すると前の文字列の名前になっていた）。包含オプションをオフにすると再スキャンを待たずに選択を外し、スキャン中に名前を変更した場合（`_diskWorkVersion`）は結果を捨てて再スキャンする。
- **購読解除 & スレッド分離:** `ClearAll()`/`RemoveNonWavFiles()` は `ObservableCollection.Clear()`（`Reset` は `OldItems == null`）前に明示的に `PropertyChanged` 購読を解除したあと単一再構成（O(N)）。適用/Undo のディスク I/O は `Task.Run` で `MoveBatch` を実行したのち UI スレッドへ戻って状態を更新。
- **XAML バインディング:** `MainWindow.axaml` の `ComboBox.SelectedIndex` は `RenameScope` enum 直接バインディングの代わりに `SelectedScopeIndex`（int ラッパー）を使用。
- **性能ベンチマーク記録（2026-11-14、2,000 WAV）:** 一覧追加 27ms・通知 3 件 / 正規表現キー入力 6 回 38ms / 全選択トグル 2 回 4ms・通知 4 件（リファクタリング前: 433ms・通知 200 万件 / 66ms / 520ms）。`Directory.Exists` パス別呼び出しは 2,000 件でも 27〜31ms と無視できるためキャッシュしない。
