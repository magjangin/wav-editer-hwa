[한국어](../docs/architecture-and-rationale.md) · [English](../docs-en/architecture-and-rationale.md) · [日本語](../docs-ja/architecture-and-rationale.md) · [简体中文](../docs-zh-CN/architecture-and-rationale.md)

> 本文档为韩语原版的翻译。

# 架构与核心设计原则

## 1. 组件映射
- **Framework:** `.NET 10.0`（已在 SDK `10.0.401` 验证构建）+ `Avalonia UI 12.2.2`（Fluent Dark）+ `CommunityToolkit.Mvvm 8.4.2`

| 路径 | 职责 |
|---|---|
| `Models/RenameOptions.cs`, `Enums.cs` | 替换配置记录（`RenameOptions`）与单次成功移动记录（`RenamedPath`）。GUI 与 MCP 共用输入格式。 |
| `Services/RenameEngine.cs` | 通过 `Create(options)` 一次性编译规则后，反复调用 `Transform(name, isDirectory, out error)`。负责正则/字符串替换、大小写转换、范围（`Scope`）及文件名校验。 |
| `Services/FileScanner.cs` | GUI 与 MCP 共用的目录扫描选项（跳过无权访问的目录）。 |
| `Services/FileRenamer.cs` | 2-Pass 移动及支持链式/互换·深度波次的批量移动（`Move`、`MoveBatch`、`BatchMoveResult`）—— GUI 应用、撤销与 MCP 共用。 |
| `Services/BmsSyncService.cs` | 无目录重复的 BMS 自动检测（`DetectBmsFile`）、`#WAV` 定义读取（`ReadWavDefinitions`）、同步（`SyncBmsFile`）及编码判定。 |
| `ViewModels/MainViewModel.cs` | 列表状态、包含选项实时同步、过滤、实时预览、零分配冲突检测、`SelectedScopeIndex`/格式启用属性、基于 `MoveBatch` 的异步应用/Undo 栈。 |
| `ViewModels/RenameItemViewModel.cs` | 单个文件状态、状态显示色、`HasError`、`NewNameTooltip`、`TargetPath`、`MarkMovedTo`。 |
| `Views/MainWindow.axaml` | 深色 Fluent 主题双栏布局（网格隔离防止长韩文文件名重叠）、拖放、冲突/错误徽章与状态提示。 |
| `Mcp/McpServer.cs`, `McpTools.cs` | stdio JSON-RPC 2.0 服务器与 4 个工具（详见 [mcp-server.md](mcp-server.md)）。 |
| `Tests/SelfTests.cs`, `Tests/Benchmark.cs` | 在发布版中也可直接运行的自测试（170 项）与性能基准测试。 |

## 2. 重命名引擎·扫描·冲突规则
- **2-Phase 暂存移动（`FileRenamer.Move` / `MoveBatch`）：** 安全处理 Windows NTFS 不区分大小写的冲突（`file.wav` → `FILE.wav`）、链式重命名（`a → b, b → c`）以及互换（`a ↔ b`），若第 2 阶段失败则还原为原名。
- **深度波次前提：** `MoveBatch` 的深度波次依赖调用方（GUI·Undo）保证按路径深度降序传入。
- **正则编译与区域设置：** 每次预览仅通过 `RenameEngine.Create` 编译 1 次，并设置 1 秒匹配超时（防止灾难性回溯导致 UI 卡死）。大小写转换（`aa`/`AA`/`Aa`）与正则始终使用 `InvariantCulture`（防止土耳其语等用户区域设置导致文件名变形）。
- **新名称校验（预览阶段拦截）：** 拦截 OS 禁用字符、纯空白名、`.`/`..`、以 `.`/空格结尾的名称（Windows 会静默截断）以及保留设备名（`CON`、`NUL`、`COM1`…，带扩展名同样拦截）。与原名相同时不检查。
- **目录扫描（`FileScanner.Options`）：** 旧版 `SearchOption.AllDirectories` 遇到一个无权访问的子目录就会中断整个扫描。现通过 `IgnoreInaccessible=true` 跳过它们，同时保留原有行为（包含隐藏与系统文件，`AttributesToSkip=0`）；若改为默认值则会漏掉隐藏文件。
- **冲突规则（GUI·MCP 共用）：** `CheckConflicts()` 使用零分配 `(Dir, Name)` 比较器，不仅检测选中/修改项之间的冲突，还检测与未选中/未修改的现有文件（`stationarySet`）之间的冲突。但待移动源（`movingSources`）让出的位置（链式·互换·仅改大小写）不计为冲突。

## 3. BMS 同步 (`BmsSyncService`)
- **输入契约：** `SyncBmsFile(bms, IReadOnlyCollection<RenamedPath>, out error)` 仅接收磁盘上实际成功移动的列表。若让服务读取 ViewModel 状态（`IsModified` 等），应用后状态立即变化会导致同步错位。
- **按字节精确保留：** 保留原文件的 BOM 有无、换行符（LF/CRLF）以及 `#WAV` 后的分隔空白（含制表符），仅替换路径部分。非 UTF-8 文件按系统 ANSI 代码页（韩文 Windows=CP949）读取，但若重新编码后的字节与原文件不一致则不作修改并返回错误（防止损坏 Shift-JIS 谱面）。
- **防同名文件误匹配 & 目录段同步：** 优先按相对路径匹配；重命名文件夹时保持分隔符并更新路径段。若不同目录下的同名文件被改为不同名称，则从 `nameMap` 中排除；退化到按文件名匹配时，若该相对路径对应的原文件仍在磁盘上存在，也予以跳过。
- **自动检测（`DetectBmsFile`）：** 自 v1.1.1 起按**文件名序（忽略大小写）**选取目录中的第一个 `.bms`（v1.1.0 之前按文件系统顺序）。无法访问的上级目录按“无 BMS”处理。若目录中存在多个 `.bms`（`hwa.bms`/`hwa2.bms`），请通过 GUI 选择按钮或 MCP `bms_path` 显式指定。
- **同时更新同一文件夹中的所有谱面（`FilesBeside`、`SyncBmsFiles`，v1.1.12）：** 各难度谱面（`hwa.bms`、`hwa2.bms`）共用音效。以前只更新检测到的那一个，其余谱面会指向已不存在的文件名。现在 GUI 以及省略 `bms_path` 的 MCP 会更新该文件夹中的所有 `.bms`，撤销也会全部还原。指定 `bms_path` 时仍只更新该文件。
- **备份·原子保存·撤销：**
  - 仅在**实际存在修改行时**才生成 `.bak` 备份（避免无变更调用覆盖前一次备份）。
  - 对同一 BMS 连续同步时，`.bak` 会被覆盖为**上一次同步前**的状态（而非最初原版——如需保留初版请在首次同步后另行复制）。
  - 保存流程为先写 `.bak`，再写入 `.tmp`，最后通过 `File.Move(overwrite)` 原子替换（防止写入中断损坏 BMS，失败时清理残留 `.tmp`）。
  - GUI 撤销（Undo）不使用 `.bak`，而是从内存中保存的原始字节恢复（保留 BOM）。

## 4. GUI / MVVM 性能与绑定
- **`DisplayItems` 集合整替：** 过滤变更时不再逐项 Clear/Add，而是整集合替换（2,000 项时逐个添加会触发约 200 万次 ListBox 通知，呈 O(n²)）。仅单项删除时为保留滚动位置而使用 `Remove`。
- **预览时刷新过滤：** 若过滤器处于开启状态，`RefreshPreview` 会同时重新调用 `FilterList`（因为过滤也会检查 `NewName`，避免规则改变后显示列表陈旧）。
- **O(1) 计数与批量选择：** `UpdateCounts()` 单次循环计算 `OriginalCount`/`RenamedCount`/`WavFileCount` 并仅在变化时通知。批量勾选变更通过 `RunBatch` 包裹，在末尾仅重算 1 次。取消部分勾选时通过 `_suppressAllSelectedChanged` 标志双向同步 `IsAllSelected`。
- **包含选项实时生效：** 切换 `IncludeFiles`/`IncludeFolders`/`IncludeSubfolders`/`OnlyWavFiles` 时基于 `_sourceDirectories` 实时重扫列表并更新选择。
- **延迟预览与执行（v1.1.15）：** 输入在 100ms 后才反映到预览，因此 `ApplyRenameAsync` 会先调用 `FlushPendingPreview` 与当前输入对齐（以前输入后立即执行会按之前的文字改名）。关闭包含选项时不再等待重新扫描，而是立即取消选择；若扫描期间执行了改名（`_diskWorkVersion`），则丢弃结果并重新扫描。
- **取消订阅与线程隔离：** `ClearAll()`/`RemoveNonWavFiles()` 在 `ObservableCollection.Clear()`（`Reset` 会使 `OldItems == null`）之前显式解除 `PropertyChanged` 订阅后再单次重建（O(N)）。应用/Undo 的磁盘 I/O 在 `Task.Run` 中执行 `MoveBatch`，再回到 UI 线程刷新状态。
- **XAML 绑定：** `MainWindow.axaml` 中 `ComboBox.SelectedIndex` 不直接绑定 `RenameScope` 枚举，而是使用 `SelectedScopeIndex`（int 包装器）。
- **性能基准记录（2026-11-14，2,000 WAV）：** 添加列表 27ms·通知 3 次 / 正则按键 6 次 38ms / 全选切换 2 次 4ms·通知 4 次（重构前：433ms·通知 200 万次 / 66ms / 520ms）。按路径调用 `Directory.Exists` 在 2,000 项时也仅耗时 27~31ms，可忽略不计，故不作缓存。
