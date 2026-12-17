# Project Atlas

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

Compile the installer after installing Inno Setup 6:

```powershell
& "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe" .\installer\ProjectAtlas.iss
```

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
