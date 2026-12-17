[한국어](README.md) · [English](README.en.md) · [日本語](README.ja.md) · [简体中文](README.zh-CN.md)

> 本文是韩文 README 的翻译。

# PowerRename Avalonia (WAV Editor & BMS Sync Mode)

这是一个批量重命名工具：用 Avalonia UI（C# / .NET 10 / MVVM）对 Windows PowerToys 的 **PowerRename** 功能进行了净室重新实现，并加入了**专为节奏游戏自制谱面（BMS）和大量 WAV 资源管理设计的 BMS 自动同步功能**。

---

## 🚀 主要功能

1. **专为 WAV 资源设计 & 大尺寸 UI 布局**
   - 大幅扩大窗口尺寸（`1420 x 860`），采用 1:1 对称网格，较长的韩文文件名也不会重叠
   - 默认启用 `🎵 WAV 파일만 대상 (*.wav)`（仅限 WAV 文件），安全保护 BMS/PNG/OGG 等谱面核心文件
   - 默认启用场景子文件夹（例：`1번 씬 wav폴더`（场景 1 的 wav 文件夹）、`2번 씬...`（场景 2...））的递归搜索

2. **🎼 BMS 谱面同步（杀手级功能）**
   - **自动检测并关联** WAV 文件所在文件夹或上级文件夹中的 `*.bms` 文件（例：`hwa2.bms`）
   - 修改 WAV 文件或场景文件夹的名称时，BMS 内部的 `#WAVxxx <경로\파일명>`（路径\文件名）也会**实时自动替换并更新**
   - 防止多个场景文件夹中的同名文件被错误匹配（相对路径优先 + 检查磁盘上是否实际存在）
   - 自动生成原始 BMS 文件的备份（`*.bms.bak`），撤销（Undo）时连同 BMS 一起还原
   - 原样保留原始编码（UTF-8 是否带 BOM、CP949）和换行符（LF/CRLF）

3. **强大的正则表达式与替换引擎**
   - 正则表达式分组捕获（`$1`、`$2`）、普通替换、区分大小写
   - 适用范围：文件名 + 扩展名 / 仅文件名 / 仅扩展名
   - 文本格式转换（`aa`、`AA`、`Aa`、`Aa Aa`、`⟲`）
   - 预先检查操作系统禁止的文件名字符、末尾的点/空格、保留设备名（CON、NUL 等），包含选项（`WAV만`（仅 WAV）/`파일`（文件）/`폴더`（文件夹）/`하위 폴더`（子文件夹））的开关实时同步

4. **实时预览 & 安全保障**
   - 实时查看将要变更的新文件名
   - 预先检测同一文件夹内的名称冲突，以及与未修改文件之间的覆盖冲突（Conflict）
   - 通过 NTFS 2-Pass Move 和两阶段批量移动（`MoveBatch`），支持仅大小写变化、链式（`a→b, b→c`）和互换（`a↔b`）重命名
   - 撤销操作（Undo）

---

## 🤖 AI Agent & MCP (Model Context Protocol) 集成

内置 **MCP 服务器**，让 Antigravity、Claude Code 等 AI 编程助手可以直接调用，检查并重命名大量 WAV 文件和 BMS 谱面。

- **运行命令：** `PowerRenameAvalonia.exe mcp`（stdio JSON-RPC 2.0）
- **提供的工具（Tools）：**
  1. `scan_wav_assets`：扫描并诊断目标文件夹内所有 WAV 文件，以及关联的 BMS 谱面（#WAV 定义）的缺失/匹配状态
  2. `preview_rename`：不修改实际文件，安全地模拟正则表达式/字符串替换和大小写转换的结果
  3. `apply_rename`：批量重命名磁盘上的文件（支持链式/互换）+ 批量自动同步 BMS 谱面文件（#WAV）内部的定义
  4. `sync_bms_chart`：根据提供的替换映射，直接更新 BMS 文件的 #WAV 定义

---

## 🛠️ 构建与运行

```bash
# 调试运行
dotnet run

# 无警告的严格构建
dotnet build -warnaserror

# 自带完整性测试（引擎 + 批量移动 + BMS 同步 + GUI 流程 + MCP E2E，共 113 项）
dotnet run -- --test

# 大量 WAV 的性能测量（默认 2,000 个）
dotnet run -c Release -- --bench

# 发布 Release 版本（MCP 注册路径）
dotnet publish -c Release -o Publish
```

## 📜 dt 批量修改脚本

```powershell
# 先用 -WhatIf 确认目标文件 / BMS 行数，然后再执行
.\scripts\Rename-DtSuffix.ps1 -Root "H:\muse dash hwa\hwa\Star Trace" -FolderPattern '스피드3 wav폴더$' -From 1.16 -To 1.18 -WhatIf
```
