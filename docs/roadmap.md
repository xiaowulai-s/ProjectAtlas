# Roadmap

## Phase 1

- Root management and startup scanning.
- Project and subproject discovery.
- Folder tree snapshots and ignore rules.
- Automatic/Manual descriptions and manual progress.
- Git state and WPF workspace shell.

## Completed in 0.2.0

- New-project confirmation with checkboxes and persistent exclusions.
- Show excluded projects and restore them to the active index.
- Root removal without touching disk contents.
- Editor detection, custom editor path and open-in-editor action.

## Completed in 0.3.0

- Safe rename and move with project-subtree path migration.
- Windows Recycle Bin deletion with explicit non-destructive alternative.
- Persistent operation history and undo with conflict checks.
- File-system rollback when database path migration fails.

## Completed in 0.4.0

- Editable ignore-rule manager with enable/disable and custom rules.
- Per-folder re-include action from the folder tree.
- Root-relative ignore semantics for re-including nested dependency folders.
- Cross-root project moves with root reassignment.

## Completed in 0.5.0

- Modern light visual redesign.
- High-DPI-friendly card-based project overview.

## Completed in 0.0.3

- Cached-first startup with background incremental scanning.
- Dashboard analytics with click-through filters.
- Enhanced Git state with ahead/behind, upstream, detached HEAD, and recent commits.
- Automatic progress signals with manual override.
- Scan-difference confirmation and project path disambiguation.
- GitHub rate-limit caching, stale-cache messaging, and tighter project discovery.

## Completed in 0.0.2

- SQLite backup/restore and configurable data directory.
- Tags, categories, favorites, fixed metadata, and batch operations.
- Lifecycle stages, exports, and advanced filtering.
- Unified theme controls and project icon extraction.

## Completed in 0.0.1

- GitHub remote URL parsing and cached language distribution.
- Language share bars on project cards.
- Dedicated GitHub detail tab with language breakdown and repository metadata.
- ETag conditional requests, rate-limit reporting and DPAPI-protected token storage.

## Phase 3

- Optional AI summaries behind explicit opt-in, source preview and privacy controls.
- Installer/portable validation and release signing.
- Deferred: multi-machine sync or cloud backup after privacy and conflict policy confirmation.

## 产品功能补充建议

以下是基于当前 5 个根目录、50 个主工程、子工程和大量历史项目的使用场景提出的补充计划。状态说明：`已完成` 表示当前版本已具备；`下一阶段` 表示建议优先实现；`待确认` 表示需要先确定产品取舍。

| ID | 功能 | 解决的问题 | 优先级 | 复杂度 | 建议计划 |
|---|---|---|---|---|---|
| F-01 | 数据库自动备份、恢复和数据目录设置 | 防止误操作或升级丢失资料；让安装版与便携版可配置共享目录 | P0 | 小 | 0.0.2 |
| F-02 | 工程标签、分类、收藏和自定义字段 | 工程数量多时仅靠名称、路径和描述难以组织 | P0 | 中 | 0.0.2 |
| F-03 | 工程多选与批量操作 | 批量排除、恢复、刷新、打标签、修改阶段 | P0 | 中 | 0.0.2 |
| F-04 | 工程生命周期阶段 | 在百分比之外明确规划、开发、测试、完成、归档状态 | P0 | 小 | 0.0.2 |
| F-05 | 项目清单导出 | 导出 Markdown、CSV、JSON 清单用于汇报、迁移和人工审阅 | P1 | 小 | 0.0.2 |
| F-06 | 增量扫描与扫描性能优化 | 当前 358 个工程全量扫描约需 58 秒，启动等待偏长 | P1 | 中 | 0.0.3 |
| F-07 | 仪表盘与统计分析 | 查看技术栈分布、GitHub 语言分布、阶段分布、活跃度和缺失路径 | P1 | 中 | 0.0.3 |
| F-08 | Git 状态增强 | 增加 ahead/behind、最近提交时间线、远程仓库打开和分支状态 | P1 | 中 | 0.0.3 |
| F-09 | 自动进度信号与手动覆盖 | 用最近提交、近 30 天提交数、未提交改动和 TODO 数量辅助进度估算 | P1 | 中 | 0.0.3 |
| F-10 | 变更提醒与可选定时扫描 | 新工程、过期摘要、GitHub 同步失败和长时间无活动项目提醒 | P2 | 中 | 0.0.4 |
| F-11 | 关联工程与依赖关系 | 标记共享库、上下游工程和跨工程依赖，辅助多子工程管理 | P2 | 大 | 0.0.4 |
| F-12 | 快捷键、命令面板和紧凑模式 | 提升高频浏览、搜索、打开和编辑效率 | P2 | 小 | 0.0.4 |
| F-13 | 可选 AI 语义摘要 | 在无 README 时补充功能说明，默认关闭并显示源码范围与费用提示 | P2 | 中 | 0.0.5 |
| F-14 | 多机同步或云端备份 | 跨设备共享工程资料；涉及隐私、冲突和同步策略 | P3 | 大 | 待确认 |

### 推荐优先级

1. **已完成 0.0.2**：F-01 数据安全、F-02 标签分类、F-03 批量操作、F-04 生命周期阶段、F-05 清单导出。
2. **已完成 0.0.3**：F-06 增量扫描、F-07 统计仪表盘、F-08 Git 增强、F-09 自动进度信号。
3. **后续 0.0.4/0.0.5**：提醒、关联关系、快捷键和可选 AI。F-14 多机同步/云端备份暂缓。

### 需要讨论的取舍

- **自动进度是否恢复为近期功能**：目前只做手动百分比；自动信号能减少维护成本，但需要定义“提交多不等于进度高”的规则，并始终允许手动覆盖。
- **标签与自定义字段的边界**：建议先做固定字段（分类、标签、收藏、阶段、优先级、负责人、链接），暂不开放完全自由的字段设计器。
- **扫描策略**：建议保留“启动扫描 + 手动刷新”，把增量扫描作为性能优化实现，不默认引入实时文件监听。
- **云端能力**：AI、多机同步和云备份都应作为明确开启的独立能力，默认本地离线运行。
