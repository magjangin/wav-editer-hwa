[한국어](../docs/mcp-server.md) · [English](../docs-en/mcp-server.md) · [日本語](../docs-ja/mcp-server.md) · [简体中文](../docs-zh-CN/mcp-server.md)

> 本文档为韩语原版的翻译。

# MCP (Model Context Protocol) 服务器指南

## 1. 运行与协议
- **启动命令：** `PowerRenameAvalonia.exe mcp`
- **协议：** 基于 stdio 的 JSON-RPC 2.0
- **暴露版本：** `serverInfo.version` 使用基于 `PowerRenameAvalonia.csproj` `<Version>` 的 `AppInfo.Version`（去除 `+哈希`）。

## 2. 提供的工具（4 种）
| 工具 | 职责 |
|---|---|
| `scan_wav_assets` | 诊断目录内 WAV 文件与 BMS `#WAV` 头部（含相对路径是否直接存在）的联动/缺失状态 |
| `preview_rename` | 预先模拟正则/替换/大小写格式转换结果（不写磁盘，含冲突列表） |
| `apply_rename` | 基于 `MoveBatch` 执行实际文件批量重命名 + BMS `#WAV` 自动同步（跳过冲突，仅将成功移动的项写入 BMS） |
| `sync_bms_chart` | 直接更新 BMS 谱面文件中的 `#WAV` 定义映射（键 = 文件名或相对 BMS 的路径；若新名称含路径分隔符则同样支持目录变更） |

## 3. 并发·冲突·解析规则
- **异步读取 + 串行工具执行：** MCP 请求通过 `Task.Run` 从读取循环中分离，使耗时的 `apply_rename` 执行期间仍可读取 `notifications/cancelled`；同时用 `_toolLock` 将工具处理器（同步磁盘 I/O）串行化，防止并发修改同一目录。
- **异常隔离：** 未处理异常仅记录日志，避免作为未观察 Task 导致服务器崩溃。
- **冲突规则（与 GUI 一致）：** 不仅多条修改汇入同一目标会报冲突，目标位置上已存在未改名的既有文件（`stationarySet`）时同样报冲突。待移动源（`movingSources`）让出的位置（链式·互换·大小写变更）不算冲突。
- **字形不同的名称（v1.1.14）：** 在 macOS 上创建的名称会把韩文和带符号的字母拆开存储（NFD），看起来相同但游戏无法打开。`search_text` 将两种形式视为同一文字；`scan_wav_assets` 仍把这类文件计入 `missing_*`，同时通过 `unicode_form_mismatch_count`、`unicode_form_mismatch_samples` 单独提示。
- **目录扫描：** 与 GUI 相同，使用 `FileScanner.Options`（`IgnoreInaccessible=true`、`AttributesToSkip=0`），避免因单个无权限子目录导致整个工具失败。
- **输入/输出宽容度：**
  - 当 `method`、`initialize` 的 `protocolVersion` 或 `tools/call` 的 `name` 不是字符串时，使用 `TryGetValue` 安全处理而非抛出 `GetValue<string>()` 异常（-32603）（分别按默认版本协商 / 返回 `-32602`）。
  - 布尔参数也允许传入字符串 `"true"`。
  - 输出 JSON 不转义韩文等非 ASCII 字符。

## 4. 客户端注册与重新部署注意事项
- **注册位置（均引用 `Publish\PowerRenameAvalonia.exe mcp`）：**
  - Antigravity：`~/.gemini/config/mcp_config.json`
  - Claude Code：`~/.claude.json`
- **绕过文件锁重新部署：** 若 MCP 客户端处于打开状态，`Publish\PowerRenameAvalonia.exe` 正在运行，`dotnet publish` 可能因文件锁定而失败。
  1. 关闭 Claude Code / Antigravity 后执行 `dotnet publish -c Release -o Publish`，或者
  2. 在 NTFS 上将正在运行的 `PowerRenameAvalonia.exe`（必要时包括被锁定的 DLL）重命名退让（rename-aside）为 `.old`，然后执行 `dotnet publish -c Release -o Publish`，待旧进程退出后清理 `.old`。
