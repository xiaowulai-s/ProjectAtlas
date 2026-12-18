# Project Atlas

![Project Atlas](assets/brand/png/projectatlas-wordmark-1200.png)

Project Atlas is a local Windows engineering workspace manager. It indexes project folders across multiple roots, extracts project information from README and manifest files, displays folder structure and Git state, and keeps manual progress notes.

## Current scaffold

- WPF desktop shell with overview list and hierarchical project tree.
- Multiple root folders stored in a shared SQLite database.
- First-level folders treated as projects; nested projects discovered from common engineering markers.
- Full folder snapshots with built-in ignore patterns persisted in SQLite.
- New-project review dialog with select-all-by-default behavior.
- Persistent project exclusion and restore workflow.
- Root removal without deleting any files from disk.
- Automatic extraction of description, tech stack, scripts, entry points and main directories.
- Separate automatic and manual descriptions.
- Manual progress percentage and status notes.
- Git branch, last commit, remote and working-tree state through LibGit2Sharp.
- Open folder, locate-in-Explorer and editor launch actions with editor auto-detection and a custom executable path.
- Safe project rename and move with database path migration and rollback on failure.
- Delete to the Windows Recycle Bin or remove management records without touching files.
- Persistent file-operation history with in-app undo for the latest 90 days or 200 operations.
- Editable ignore rules with enable/disable and per-folder re-include.
- Cross-root project moves with root reassignment and subtree migration.
- Modern light workspace with a card-based project overview optimized for high-DPI displays.
- GitHub repository language distribution on project cards and full repository metadata in a dedicated GitHub tab.
- Optional DPAPI-protected GitHub token for higher API limits and private repositories.
- SQLite online database backups with automatic scheduling, retention, restore and safety backups.
- Configurable application data directory with safe next-startup switching and no database overwrite.
- Fixed project metadata: category, tags, favorite, lifecycle stage, priority, owner and project link, with filtering.
- Extended multi-selection with batch exclude/restore, metadata updates and selected-root refresh.
- Root sidebar entries show their full paths to distinguish identically named roots.
- Unified global ComboBox, Slider, ProgressBar, CheckBox and ScrollBar theming.
- Reduced false project discovery by requiring project markers or README for top-level folders and limiting nested discovery.
- Clickable metric cards filter the workspace by all, online, missing or pending-summary projects.
- Missing project records are excluded from the default list and total; missing records can be reviewed or explicitly cleaned up.
- Project cards load the real executable/application icon with the Project Atlas icon as fallback.
- Export the current filtered project list to Markdown, UTF-8 CSV or structured JSON, with optional excluded/missing records.
- Startup scans reuse unchanged projects through persisted scan signatures; manual refresh forces a full scan.
- Added a dashboard view with stage, priority, category, tech-stack, GitHub-language and root distributions plus click-through filters.
- Project icons are loaded asynchronously with bounded executable discovery so large workspaces do not block startup.
- Enhanced Git details with ahead/behind counts, upstream branch, detached HEAD state, recent commit timeline and open-remote action.
- Added automatic progress signals with manual override, change alerts, project relationships, Ctrl+K command palette and opt-in AI summary settings.
- Added category, tag and Git-status filters, clickable project links and unified theme color tokens.
- Added unsaved-change protection, persisted startup view and density settings, scan-difference confirmation and undoable profile updates.
- Added cached-first background startup scanning, full project paths on cards and tree nodes, resizable three-column workspace, GitHub rate-limit/status display and tighter subproject filtering.
- Single-instance guard and local rolling application log.

## Requirements

- Windows 10 22H2 or Windows 11, 64-bit.
- .NET 10 SDK for development.
- No runtime is required for published builds because they are self-contained.

## Build and run

```powershell
dotnet restore ProjectAtlas.sln
dotnet build ProjectAtlas.sln -c Debug
dotnet test ProjectAtlas.sln -c Debug --no-build
dotnet run --project src/ProjectAtlas.App/ProjectAtlas.App.csproj
```

The local database is stored at:

```text
%LOCALAPPDATA%\ProjectAtlas\Data\projectatlas.db
```

Logs are written to:

```text
%LOCALAPPDATA%\ProjectAtlas\Logs
```

Data and backup settings are available from the **数据与备份** sidebar action. The active data location is stored in `%LOCALAPPDATA%\ProjectAtlas\data-location.json`; SQLite data remains under the selected data directory, never inside managed project roots.

## Publish

Create the self-contained portable build:

```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\build-release.ps1
```

Outputs:

```text
artifacts\publish\win-x64\
artifacts\ProjectAtlas-portable-win-x64.zip
```

Compile the installer after installing Inno Setup 6 or 7:

```powershell
& "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe" .\installer\ProjectAtlas.iss
```

The generated installer is written to `artifacts\installer\ProjectAtlas-Setup-0.0.3-win-x64.exe`.

## Project layout

```text
src/ProjectAtlas.App             WPF shell, view models and Windows integration
src/ProjectAtlas.Core            Domain models and service contracts
src/ProjectAtlas.Infrastructure  SQLite, scanners, extraction, Git and logging
tests/ProjectAtlas.Tests         Automated tests
installer                        Inno Setup definition
scripts                          Build and packaging helpers
docs                             Product and architecture notes
```
