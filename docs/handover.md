# Project Atlas 项目交接文档

> 交接日期：2026-12-17
> 交接版本：`0.0.3`
> 当前目录：`G:\Demo\ProjectAtlas`
> GitHub：https://github.com/xiaowulai-s/ProjectAtlas

## 1. 项目定位

Project Atlas 是一个本地 Windows 工程管理桌面软件，用于管理多个根目录下的工程和子工程，自动发现工程结构、提取工程说明、展示 Git 与 GitHub 信息，并保存手动进度和备注。

当前核心使用规模：

| 指标 | 当前值 |
|---|---:|
| 根目录 | 2 个（`G:\Demo`、`D:\Demo`） |
| 工程记录 | 当前数据库仍保留历史记录；修正规则后真实一级工程约 73 个，旧误识别记录需在缺失筛选或重扫后清理 |
| GitHub 缓存记录 | 38 个 |
| GitHub 成功同步 | 31 个 |
| GitHub 同步失败 | 7 个（远程地址不存在或当前账号无权限，404） |
| SQLite schema 版本 | 8 |
| 数据库大小 | 约 7.1 MB（另有 WAL/SHM 文件） |
| 便携版压缩包 | 约 66.0 MB |

## 2. 当前技术栈

| 层级 | 选型 |
|---|---|
| 开发平台 | `.NET 10`、`C#`、`WPF` |
| 架构 | `MVVM`，分层为 `App / Core / Infrastructure / Tests` |
| 本地数据库 | `SQLite`、`Microsoft.Data.Sqlite`、`Dapper` |
| Git 读取 | `LibGit2Sharp` |
| Markdown 解析 | `Markdig` |
| TOML 解析 | `Tomlyn` |
| 日志 | `Serilog` 文件滚动日志 |
| 安装包 | `Inno Setup 7.1.1`（安装脚本已实际编译，安装/启动/卸载验证通过） |
| 测试 | `xUnit` |

目标运行环境为 Windows 10/11 64 位；发布版为 `win-x64` 自包含，不依赖目标电脑预装 .NET、Python、Node.js 或 Git。

## 3. 已完成功能

### 3.1 工程索引与资料

- 支持添加多个根目录，根目录下的一级文件夹默认视为工程。
- 自动递归识别子工程，支持父子层级。
- 启动时先显示本地缓存，再后台增量扫描；支持手动完整刷新。
- 新工程发现后弹出多选确认框，默认全选；取消加入的工程保存为“已排除”。
- 支持手动排除、恢复工程，以及移除根目录管理记录。
- 根目录离线时保留资料并标记路径缺失。
- 自动从 README、`package.json`、`pyproject.toml`、`Cargo.toml`、`pom.xml`、解决方案文件等提取描述、技术栈、脚本、入口和主要目录。
- 自动摘要和手动描述分离；手动描述优先；自动摘要变化时提示是否更新。
- 支持手动填写进度百分比和状态备注。
- 支持完整目录/文件树快照，默认忽略 `.git`、`node_modules`、`venv`、`build`、`dist`、缓存等目录。
- 忽略规则可编辑、启用、禁用、删除；支持根目录相对路径和 `!` 反选。
- 支持 SQLite 在线备份、自动备份策略、备份保留与恢复前安全备份。
- 支持数据目录设置；切换与恢复在下次启动生效，目标已有数据库不覆盖，工程根目录内禁止作为数据目录。
- 支持工程固定元数据：分类、标签、收藏、生命周期阶段、优先级、负责人和项目链接，并支持收藏/阶段/优先级筛选。
- 左侧根目录导航同时显示完整路径，用于区分同名根目录；筛选下拉框、滑块、进度条、复选框和滚动条统一使用浅色主题。
- 扫描器仅将含项目标记或 README 的一级目录纳入工程，并将子工程发现限制在工程下两层，减少示例/SDK/依赖目录造成的工程数量膨胀。
- 统计卡片可点击筛选全部、在线、路径缺失和待确认摘要；缺失记录不进入默认列表与工程总数，可在缺失筛选中查看并清理。
- 工程卡片优先显示项目可执行文件的真实 Windows 图标，无法解析时回退到 Project Atlas 应用图标。
- 支持将当前筛选工程清单导出为 Markdown、CSV（UTF-8 BOM）或 JSON，可选包含已排除工程和路径缺失记录，输出位置由用户选择。
- 启动扫描采用增量模式，复用签名未变化的工程资料与目录快照；手动刷新执行完整扫描。SQLite schema 当前为 `8`，包含 `project_scan_cache` 和 GitHub 限额缓存字段。
- 新增仪表盘视图，展示阶段、优先级、分类、技术栈、GitHub 语言和根目录分布；工程图标改为后台有界搜索并异步回填，避免启动卡死。
- Git 详情增强为 ahead/behind、上游分支、detached HEAD、最近提交时间线和 HTTP/HTTPS 远程仓库打开；SQLite schema 升级为 `6`。
- 自动进度信号、变更提醒、关联工程、Ctrl+K 命令面板和可选 AI 语义摘要设置已加入；AI 摘要默认关闭，本地占位实现不上传源码。SQLite schema 升级为 `7`。

### 3.2 Git 与 GitHub

- 展示 Git 分支、最近提交、远程地址和工作区状态。
- GitHub 远程地址支持 HTTPS、SSH 和 `git://` 格式解析。
- 工程卡片显示 GitHub 语言占比条和 Top 语言。
- 详情页 GitHub 页签展示完整语言分布、框架技术栈、Stars、Forks、Topics、默认分支和仓库描述。
- 启动和后台同步会拉取仓库元数据与语言占比，并使用 ETag；界面显示剩余限额、重置时间、最后同步时间和缓存失败状态。
- “立即同步”同步完整仓库元数据，并使用 ETag 条件请求。
- 支持 GitHub Personal Access Token，通过 Windows DPAPI 加密保存到 `%LOCALAPPDATA%\ProjectAtlas\Secrets`，不写入数据库。
- 支持配置 GitHub Token；Token 输入使用密码框。
- 对私有、已删除或无权访问的仓库保存 404 错误状态，不影响其他仓库。

### 3.3 文件操作与撤销

- 支持工程/子工程重命名、移动、删除。
- 重命名和移动会事务性迁移数据库中的路径子树、父级关系和根目录归属。
- 移动支持跨根目录，但目标必须在某个已管理根目录内。
- 删除支持 Windows 回收站和“仅移除管理记录”两种模式。
- 回收站删除使用 `SHFileOperation`，非 NTFS 或不可用回收站的卷会拒绝删除并提示改用“仅移除管理记录”。
- 操作历史持久化保存最近 90 天或最近 200 次文件操作。
- 支持重启后撤销，撤销前检查路径冲突、工程是否被后续修改以及回收站条目是否存在。
- 文件系统操作失败时会尝试回滚磁盘操作。

### 3.4 界面与交互

- 浅色现代 Windows 11 风格主题。
- 左侧根目录导航、中间工程卡片/工程树、右侧工程详情三栏布局。
- 总览使用虚拟化卡片列表，支持高 DPI 显示。
- 工程卡片显示名称、类型、状态、路径、技术栈、脚本、入口、主要目录、描述、进度、Git 状态、扫描时间和 GitHub 语言占比。
- 支持工程树视图、搜索、根目录筛选、显示已排除工程。
- 支持打开目录、资源管理器定位、自动检测编辑器打开、自定义编辑器路径。
- 已加入新工程确认、删除模式选择、重命名输入、操作历史、忽略规则等对话框。
- 单实例运行，本地日志写入 `%LOCALAPPDATA%\ProjectAtlas\Logs`。

## 4. 代码结构

```text
ProjectAtlas/
├─ ProjectAtlas.sln
├─ Directory.Build.props
├─ global.json
├─ README.md
├─ CHANGELOG.md
├─ docs/
│  ├─ architecture.md
│  ├─ roadmap.md
│  └─ handover.md
├─ installer/
│  └─ ProjectAtlas.iss
├─ scripts/
│  └─ build-release.ps1
├─ src/
│  ├─ ProjectAtlas.App/             WPF 界面、MVVM、对话框、Windows 服务
│  ├─ ProjectAtlas.Core/            领域模型和接口契约
│  └─ ProjectAtlas.Infrastructure/  SQLite、扫描、提取、Git、GitHub、文件操作、日志
└─ tests/
   └─ ProjectAtlas.Tests/           xUnit 自动化测试
```

### 4.1 关键入口

| 文件 | 作用 |
|---|---|
| `src/ProjectAtlas.App/App.xaml.cs` | 应用启动、依赖注入、单实例、全局异常捕获 |
| `src/ProjectAtlas.App/MainWindow.xaml` | 主界面布局、工程卡片、详情页、GitHub 页签 |
| `src/ProjectAtlas.App/ViewModels/MainViewModel.cs` | 主流程状态、扫描、GitHub 同步、文件操作、设置 |
| `src/ProjectAtlas.Infrastructure/Data/SqliteProjectRepository.cs` | 数据库初始化、迁移、扫描持久化、GitHub 缓存、操作历史 |
| `src/ProjectAtlas.Infrastructure/Scanning/ProjectScanner.cs` | 工程/子工程发现和目录快照 |
| `src/ProjectAtlas.Infrastructure/Scanning/ProjectDescriptionExtractor.cs` | README/配置/目录结构摘要提取 |
| `src/ProjectAtlas.Infrastructure/Scanning/IgnoreMatcher.cs` | 忽略规则匹配和反选 |
| `src/ProjectAtlas.Infrastructure/GitHub/GitHubService.cs` | GitHub URL 解析、REST API、ETag 和语言占比 |
| `src/ProjectAtlas.Infrastructure/FileSystem/WindowsProjectFileService.cs` | Windows 重命名、移动、回收站删除和恢复 |
| `src/ProjectAtlas.Infrastructure/FileSystem/ProjectFileOperationCoordinator.cs` | 文件系统操作与数据库迁移、历史记录、撤销协调 |
| `src/ProjectAtlas.Infrastructure/Security/DpapiSecretStore.cs` | GitHub Token 的 DPAPI 加密存储 |
| `src/ProjectAtlas.Infrastructure/Logging/AppLog.cs` | Serilog 文件日志 |

## 5. 本地数据与迁移

### 5.1 当前数据位置

```text
%LOCALAPPDATA%\ProjectAtlas\
├─ Data\
│  ├─ projectatlas.db
│  ├─ projectatlas.db-wal
│  └─ projectatlas.db-shm
├─ Logs\
├─ Backups\
└─ Secrets\
```

当前数据库路径：

```text
C:\Users\wo\AppData\Local\ProjectAtlas\Data\projectatlas.db
```

### 5.2 移到新目录时的处理

程序代码和本地数据库是分离的：

- 移动程序目录不会自动移动 `%LOCALAPPDATA%\ProjectAtlas` 数据。
- 新目录首次启动时如果仍指向同一个 Windows 用户，默认会继续读取同一份 `%LOCALAPPDATA%` 数据。
- 如需真正隔离数据，先关闭程序，复制整个 `%LOCALAPPDATA%\ProjectAtlas` 到目标数据目录，再在“数据与备份”设置中切换；切换在下次启动生效。
- 迁移前必须关闭 Project Atlas，避免复制正在写入的 WAL 数据库；推荐同时复制 `.db`、`.db-wal`、`.db-shm`。
- 不要在迁移时只复制 `.db` 而遗漏 WAL 文件。

当前根目录配置已持久化在数据库中，与程序目录无关：

```text
G:\Demo
D:\Demo
```

### 5.3 备份状态

- `AppPaths` 已创建 `Backups` 目录；F-01 的自动备份、恢复和数据目录切换已实现。移交前仍建议手动复制整个 `%LOCALAPPDATA%\ProjectAtlas` 作为额外保险。

## 6. 新目录接手步骤

### 6.1 仅移动源码目录

1. 将 `ProjectAtlas` 整个目录复制到新位置，保留 `.git`。
2. 在新位置打开终端并确认 `git status`。
3. 执行：

```powershell
dotnet restore ProjectAtlas.sln
dotnet build ProjectAtlas.sln -c Debug
dotnet test ProjectAtlas.sln -c Debug --no-build
dotnet run --project src/ProjectAtlas.App/ProjectAtlas.App.csproj
```

### 6.2 同时迁移数据

1. 关闭所有 `ProjectAtlas` 进程。
2. 备份：

```powershell
$src = "$env:LOCALAPPDATA\ProjectAtlas"
$dst = "D:\Backup\ProjectAtlas-Data-20261217"
Copy-Item -LiteralPath $src -Destination $dst -Recurse -Force
```

3. 将备份恢复到新机器或新 Windows 用户下的 `%LOCALAPPDATA%\ProjectAtlas`。
4. 确认根目录路径仍然存在；根目录离线时程序会保留资料并标记缺失，不会自动删除。
5. 启动程序并检查根目录数量、工程数量、GitHub 缓存和操作历史。

## 7. 开发与验证命令

```powershell
# 还原
dotnet restore ProjectAtlas.sln

# Debug 编译
dotnet build ProjectAtlas.sln -c Debug

# 测试
dotnet test ProjectAtlas.sln -c Debug --no-build

# 格式化
dotnet format ProjectAtlas.sln --no-restore --verbosity minimal

# Release 编译
dotnet build ProjectAtlas.sln -c Release --nologo --no-restore

# 自包含便携版
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\build-release.ps1 -SkipTests
```

当前验证基线：

- `dotnet --version`：`10.0.401`
- Release 编译：`0` 警告、`0` 错误
- 自动化测试：`64` 项通过，`1` 项回收站桌面交互测试在非交互/沙箱环境跳过
- 便携版版本：`0.0.3`
- 便携版 ZIP：`artifacts\ProjectAtlas-portable-win-x64.zip`
- ZIP SHA-256：`FE808C2D7D636DBA9360FB83D4F3665AE5A428F69ADF81BBC3D237D8A0147BC4`

## 8. 发布与 GitHub 状态

### 8.1 Git

- 本地分支：`main`
- 远端：`origin` → `https://github.com/xiaowulai-s/ProjectAtlas.git`
- 当前版本：`0.0.3`（本次提交）
- 回退标签：`v0.0.1`
- 本地存在未提交修改：本轮发布准备改动，尚未提交
- 本地有 `.gitignore`，`bin/`、`obj/`、`artifacts/`、`*.db`、`*.log` 不会提交

### 8.2 GitHub Release

- Release：`v0.0.3`
- 地址：https://github.com/xiaowulai-s/ProjectAtlas/releases/tag/v0.0.3
- 附件：`ProjectAtlas-portable-win-x64.zip`
- 仓库公开，默认分支 `main`

### 8.3 发布流程

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\build-release.ps1
git add -A
git commit -m "Describe the change"
git tag v0.0.3
git push origin main
git push origin v0.0.3
```

安装包构建需要本机安装 Inno Setup 6 或 7，再执行：

```powershell
& "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe" .\installer\ProjectAtlas.iss
```

当前安装器产物：

- `artifacts\installer\ProjectAtlas-Setup-0.0.3-win-x64.exe`
- 大小：`51,176,668` 字节
- SHA-256：`CF6C9DB0A2A4683995021ADED3E29CD6711F69D560C5F00C40CBED929225274B`
- 已验证：静默安装、安装后启动、数据库创建、静默卸载和安装目录清理

## 9. 已知问题与技术债

| 项目 | 当前状态 | 影响 | 建议 |
|---|---|---|---|
| 全量扫描耗时 | 旧数据库存在历史误识别记录；修正规则后真实一级工程约 73 个 | 全量刷新仍可能较慢 | 继续以增量扫描为主，手动刷新才完整扫描 |
| 回收站测试 | 沙箱中跳过 | 桌面交互验证不足 | 在真实 Windows 桌面手工验证删除/撤销 |
| 回收站恢复 | 依赖 `Shell.Application` 和 `$I/$R` 条目 | 回收站清空后不可恢复 | 保持提示并做失败冲突检查 |
| GitHub 私有仓库 | 无 Token 时 404 | 7 个仓库当前显示失败 | 配置只读 Token 后重试 |
| GitHub 启动同步 | 缓存优先，后台同步元数据与语言 | 首次启动后需等待同步完成 | 已显示限额、最后同步时间和失败详情 |
| 安装包 | 已编译并完成安装/启动/卸载验证 | 暂无已知阻塞 | 发布前按版本更新 `MyAppVersion` 后重新编译 |
| 自动备份 | 已实现 | 已降低数据库误删风险 | 继续在真实 Windows 环境验证恢复流程 |
| 自动进度 | 已实现自动信号与手动覆盖 | 进度判断仍需人工确认 | 观察实际项目反馈 |
| 实时文件监听 | 明确不做首版 | 外部改动需手动刷新 | 保持启动扫描 + 手动刷新 |
| 数据目录切换 | 已提供设置界面 | 切换在下次启动生效 | 保留现有数据库不覆盖保护 |

## 10. 后续开发计划

详细计划见 `docs/roadmap.md`。当前建议顺序：

1. `0.0.2`：数据备份与数据目录设置、标签/分类/收藏、批量操作、生命周期阶段、清单导出。
2. `0.0.3`：增量扫描、统计仪表盘、Git 状态增强、自动进度信号与手动覆盖。
3. `0.0.4`：变更提醒、关联工程/依赖、快捷键与命令面板。
4. `0.0.5`：可选 AI 语义摘要。
5. 待确认：多机同步或云端备份。

需要在新对话中优先确认的产品取舍：

- 自动进度是否恢复为近期功能，以及自动信号和手动百分比的融合规则。
- 标签和自定义字段先采用固定字段还是自由字段设计器。
- 是否继续保持“启动扫描 + 手动刷新”，不引入实时文件监听。
- 安装版与便携版的数据目录切换和备份保留策略。

## 11. 新对话交接提示词

将下面这段直接发给新目录中的助手：

```text
项目位于 <新目录>\ProjectAtlas。请先阅读 docs/handover.md、docs/architecture.md、docs/roadmap.md 和 README.md。

当前版本 0.0.3，已完成多根目录工程索引、子工程、资料提取、手动进度、Git/GitHub 同步、安全文件操作与撤销、忽略规则和现代 WPF 界面。

请先检查 git status、dotnet --version、最近提交和测试结果，不要覆盖本地未提交修改。F-01～F-13 已完成，F-14 多机同步/云端备份待产品确认；后续继续做质量审计、安装器验证和真实桌面交互验证，并保持本地数据目录不写入工程目录。
```
