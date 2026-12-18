[한국어](../docs/scripts-and-history.md) · [English](../docs-en/scripts-and-history.md) · [日本語](../docs-ja/scripts-and-history.md) · [简体中文](../docs-zh-CN/scripts-and-history.md)

> 本文档为韩语原版的翻译。

# 附加脚本、历史记录与 Dead Ends

## 1. 活跃 PowerShell 脚本 (`scripts/`)
- **通用规则：** `scripts/` 下的全部 `.ps1` 文件（4 个）均以 **UTF-8 BOM** 保存，以兼容 Windows PowerShell 5.1。变量后面紧跟韩文后缀时须以 `"$($renamed)개"` 形式隔离（直接写 `"$renamed개"` 会把韩文也解析进变量名）。

| 脚本 | 用途及主要选项 |
|---|---|
| `scripts/Rename-DtSuffix.ps1` | **通用标准（新的 `dt` 修改请使用此脚本）。** 对场景目录（`-FolderPattern`）中的 `_dt<From>.wav` → `_dt<To>.wav` 批量重命名 + 同步 BMS `#WAV`。支持 `-NamePattern` 限定 UID、`-WhatIf` 预检。冲突时在修改前中止，BMS 保留 BOM 与换行符（`Buffer.BlockCopy`），并备份为 `<bms>.<BackupTag>.bak`。<br>例：`.\scripts\Rename-DtSuffix.ps1 -Root "H:\muse dash hwa\hwa\Star Trace" -FolderPattern '스피드3 wav폴더$' -From 1.16 -To 1.18 -WhatIf` |
| `scripts/apply_speed_tags_and_bms.ps1` | 支持 `-Root`、`-BmsName`、`-WhatIf`。将 Muse Dash 自定义谱面场景目录（如 `Star Trace`）中的 WAV 键音按速度 1~3 标签整理，并将 `*.bms` 的 `#WAV` 定义扩展到速度 2·3（保留 BOM、换行符与分隔空白）。 |
| `scripts/Remove-SpeedDuplicateWavs.ps1` | 支持 `-Root`（曲包目录或上级目录，涵盖所有下级 `*.bms`）与 `-WhatIf`。在文件名为同名的无速度键音（`xx=01`、`0004xx`）`#WAV` 中仅保留首次注册的键，并替换谱面数据行（排除 02·03·08·09 通道）的键。保留 BOM 与换行符，备份为 `<bms>.speed_dedupe.bak`，不改动 WAV 文件。 |
| `scripts/convert_star_trace_speeds.ps1` | 支持 `-Root`、`-BmsName`、`-WhatIf`。将场景目录拆分·复制为速度 1~3，同时套用实机验证确定的 `dt` 规格（`1.48/1.28/1.18`、`1.47/1.26/1.10`、`0.8/0.76/0.6`）并保留 BMS BOM。 |

## 2. 实机验证确定的 `dt` 规格与历史工作记录
过去的一次性 `scripts/history/*.ps1` 脚本共 11 个，在执行完毕并通用化（`Rename-DtSuffix.ps1`）后已清理移除，确定数值的依据保存在下方。

### 实机验证确定的 `dt` 规格摘要
| 音符类型 | 速度 1 | 速度 2 | 速度 3 | 备注 |
|---|---:|---:|---:|---|
| 普通音符 | `1.48` | `1.28` | `1.18` | 最终确定 |
| 长条（`xx0202`/`05`, `xx0203`/`06`） | `1.47` | `1.26` | `1.10` | 速度 2：38f=`1.2667s`，速度 3：Spine 33f=`1.100s`（解决长条渲染尾部过早穿出问题） |
| Boss 投射物（`1006yy`~`1008yy` 等） | `0.8` | `0.76` | `0.6` | *summertime* 第 5 场景 Boss 投射物 2·3（`050701`/`04`, `050801`/`04`）为 31f（其他场景 23f +8f）→ 按速度 1 计 `0.8 + 8/30 ≈ 1.07` |

### 按文件的执行记录
- `update_speed_dt.ps1`：同步普通（`1.48`/`1.28`/`1.18`）、长条（`1.47`/`1.26`/`1.10`）、Boss 投射物（`0.8`/`0.76`/`0.6`）规格。
- `update_speed3_normal_dt118.ps1`（+ `inspect_speed3_dt116.ps1`、`verify_dt118.ps1`）：将 374 个速度 3 普通音符从 `dt1.16` 改为 `dt1.18` 并同步 `hwa2.bms`（最终确定）。
- `update_speed3_hold_dt.ps1`：将 44 个速度 3 长条（`xx0203`、`xx0206`）从 `dt1.07` 改为 `dt1.10` 并同步 `hwa2.bms`。
- `update_speed2_hold_dt.ps1`：将 44 个速度 2 长条（`xx0202`、`xx0205`）改为 `dt1.26` 并同步 `hwa2.bms`。
- `update_boss_projectile_dt.ps1`：按速度批量修改 Boss 投射物 `dt` 并同步 `hwa2.bms`。
- `update_summertime_boss_dt107.ps1`：将 *summertime (Arrange ver.)* 第 5 场景 Boss 投射物 2·3 的 8 个文件从 `dt0.8` 重命名为 `dt1.07` 并同步 `hwa2.bms`。
- `update_speed3_normal_dt.ps1`、`update_normal_dt.ps1`、`apply_normal_revert_and_boss_08_06_04.ps1`：记录确定前的中间尝试数值（`1.13`/`1.16`、`1.27`/`1.11`、`0.6`/`0.4` 等）。

## 3. 尝试失败的方案 / 已修复的 Bug (Dead Ends)
1. **GUI BMS 同步始终为 0 行的 Bug（2026-11 修复）：** 过去的 `ApplyRenameAsync` 在移动后立即用 `item.OriginalName = item.NewName` 覆盖，再把条目传给 `SyncBmsFile`，而服务会跳过 `!item.IsModified` 的条目 → 成功的条目全被忽略，**反而只把失败的条目**写入了 BMS。现在仅传入成功的 `RenamedPath` 列表，并由 `--test` 的 GUI 流程测试防止回归。
2. **MCP `apply_rename` 失败项污染 BMS（已修复）：** 曾把移动失败的条目也写入 BMS，可能指向不存在的文件 → 改为仅写入成功项。
3. **Undo 时丢失 BMS BOM（已修复）：** 之前用 `ReadAllText`/`WriteAllText` 恢复导致 BOM 消失 → 改为在内存中保存并还原原始字节。
4. **PowerShell 变量插值与编码陷阱：** `"$renamed개"` 解析报错及无 BOM UTF-8 中文/韩文乱码 → 确立 `"$($renamed)개"` 与 UTF-8 BOM 保存规范。
5. **2026-11 深度审计中修复的 5 个 Bug：**
   - 取消部分勾选后 `IsAllSelected` 仍保持 `true` 导致 `SelectAll()` 失效的问题 → 在 `OnSelectionChanged` 中通过 `_suppressAllSelectedChanged` 标志双向同步。
   - `ClearAll()`/`RemoveNonWavFiles()` 在 `ObservableCollection.Clear()` 时漏解除 `PropertyChanged` 订阅或跑 O(N²) 逐个 `Remove` → 显式解除订阅并单次重建（O(N)）。
   - `MainWindow.axaml` 中 `ComboBox.SelectedIndex` 直接绑定 `RenameScope` 枚举 → 引入 `SelectedScopeIndex` int 包装器。
   - 多场景目录同名 WAV 仅修改其中 1 个场景时，通过文件名退化匹配把其他场景的 BMS 行也覆盖的问题 → 通过磁盘存在性检查与排除歧义文件名加以拦截。
   - `apply_speed_tags_and_bms.ps1` 的 `-replace '\D'` 场景排序 Bug 以及 `ReadAllLines`/`WriteAllLines` 破坏 BOM/LF → 通过正则数值排序与字节级 BOM/换行保留解决。
6. **审计中有意保留的前提（2026-11-23，已反映于 v1.1.1）：**
   - 当存在多个 `.bms` 时，`DetectBmsFile` 自 v1.1.1 起按不区分大小写的名称顺序选取第一个文件（v1.1.0 之前按文件系统顺序）。若自动选中的不是目标文件，可通过 GUI 选择按钮或 MCP `bms_path` 指定。
   - 按路径调用 `Directory.Exists` 在 2,000 项下也仅耗时 27~31ms，可忽略不计，故不缓存。
   - `MoveBatch` 深度波次依赖调用方按深度降序传入。
7. **无速度键音被重复识别为两套的 Bug（2026-11-14 修复）：** `convert_star_trace_speeds.ps1` 将 Boss 出场·退场·远程动作（`xx=01`）与场景切换（`0004xx`）也复制到了速度 2·3 目录，而 `apply_speed_tags_and_bms.ps1` 因目录不同将其重复注册为新的 `#WAV` 键 → 在 BMS 编辑器键音面板中显示为 `#0BA`/`#0SV` 两套，并混杂了远程 2 的起止键。已在复制阶段排除并在注册阶段按文件名去重，旧谱面（ADDICTED·Looks Can Kill·Star Trace·With 各 132 行）已用 `Remove-SpeedDuplicateWavs.ps1` 清理，未被引用的 528 个副本 WAV（每首 132 个）已移至回收站。
