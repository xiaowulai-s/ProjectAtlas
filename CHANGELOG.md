# Changelog

## 0.0.3

- Added cached-first startup with background incremental scanning and preserved search, filter, selection, and unsaved-edit state.
- Added scan-difference confirmation for new, missing, recovered, exclusion, and root availability changes.
- Added full project paths to project cards and tree nodes for duplicate-name disambiguation.
- Added resizable three-column workspace splitters and keyboard view navigation.
- Added saved window-size restoration and safe close-time persistence.
- Added GitHub API rate-limit remaining/reset caching and stale-cache failure messaging.
- Added schema v8 migration for GitHub rate-limit cache fields while preserving existing data.
- Tightened project/subproject discovery to ignore cache, documentation, framework structure, and dependency folders while retaining explicit nested projects.
- Added profile-update undo conflict checks with backward compatibility for legacy snapshots.
- Added unsaved-change protection, close confirmation, and rollback-safe project switching.
- Added release validation for the self-contained portable build and Inno Setup installer.

## 0.0.2

- Added SQLite online database backup and restore with integrity and schema validation.
- Added automatic startup backup scheduling, configurable interval and retention count.
- Added safety backup before restore and atomic next-startup restore.
- Added configurable data directory with `data-location.json`, existing-database protection and next-startup switching.
- Added a Data and Backup settings window with backup list, manual backup, restore and directory selection.
- Added automated coverage for WAL backup/restore, retention, corrupt/future backups, directory switching and overwrite protection.
- Added fixed project metadata fields: category, tags, favorite, lifecycle stage, priority, owner and project URL.
- Added schema v4 migration with idempotent `profiles` column upgrades and preserved legacy data.
- Added favorite, lifecycle and priority filters plus expanded project search across metadata.
- Added metadata editing to the project overview and metadata badges to project cards.
- Added multi-selection and batch operations for exclude/restore, favorite, lifecycle stage, priority and tags.
- Added transactional batch repository updates and selected-root refresh without touching unrelated projects.
- Added root path display in the workspace sidebar to distinguish duplicate root names.
- Unified ComboBox, Slider, ProgressBar, CheckBox and ScrollBar styles with the light card theme.
- Reduced project over-discovery by requiring top-level project markers or README files and limiting nested subproject discovery to depth 2.
- Added default ignore rules for sample, example, test and site-packages directories.
- Made dashboard metric cards clickable filters for all, online, missing and pending-summary projects.
- Excluded missing-path records from the default project list and total count, with an explicit cleanup action on the missing filter.
- Added real project icon extraction from executables with the Project Atlas application icon fallback.
- Added project list export to Markdown, CSV and JSON with scope options for excluded and missing records.
- Added an export options dialog and save-file workflow that writes only to the user-selected destination.
- Added incremental startup scanning with persisted project signatures and schema v5 `project_scan_cache`.
- Added scan cache reuse for unchanged projects while manual refresh remains a full rescan.
- Added a dashboard view with project, stage, priority, category, tech-stack, GitHub-language and root-distribution analytics.
- Fixed startup responsiveness by loading project icons asynchronously with bounded executable search.
- Added enhanced Git state: ahead/behind counts, upstream branch, detached HEAD status, recent commit timeline and remote repository opening.
- Added automatic progress signals from Git activity, uncommitted changes and TODO/FIXME counts with manual override.
- Added change alerts for new projects, pending summaries, GitHub failures and inactive repositories.
- Added project relationship links, Ctrl+K command palette and opt-in AI semantic summary settings.
- Added category, tag and Git-status filters, clickable project links and unified theme color tokens.
- Added unsaved-change protection, persisted workspace startup/density settings, scan-difference confirmation and undoable profile edits.
- Added cached-first startup with background scanning and preserved search/filter/edit state.
- Added full project paths to project cards and tree nodes for duplicate-name disambiguation.
- Added resizable three-column workspace splitters and keyboard view navigation.
- Added GitHub API rate-limit caching, reset time display and stale-cache failure messaging.
- Tightened project/subproject discovery to ignore cache, documentation, framework structure and dependency folders.
- Added profile-update undo conflict checks with backward compatibility for legacy snapshots.
- Added schema v8 migration for GitHub rate-limit cache fields while preserving existing data.

## 0.0.1

- Added GitHub remote parsing for HTTPS, SSH and git protocol URLs.
- Added GitHub language distribution sync on startup and manual refresh.
- Added language share bars and legends to project cards.
- Added GitHub detail tab with repository metadata, topics, stars, forks and full language breakdown.
- Added manual metadata sync and ETag conditional requests.
- Added optional GitHub token configuration with DPAPI encryption.
- Added GitHub cache persistence and schema migration for existing databases.

## 0.5.0

- Redesigned the main workspace with a modern light visual system and softer card styling.
- Replaced the dense multi-column project table with a virtualized card list.
- Project cards show name, kind, status, path, tech stack, scripts, entry points, main directories, description, progress, Git state and last scan time.
- Added project initials, stronger hierarchy and clearer selected/hover states.
- Improved readability at high Windows DPI scaling.

## 0.4.0

- Added editable ignore-rule manager with custom rule creation, toggle and deletion.
- Added per-folder re-include from the folder tree using root-relative negated rules.
- Fixed negated ignore matching so a re-included folder no longer inherits the parent ignore rule.
- Added cross-root project moves with subtree root reassignment.

## 0.3.0

- Added safe project/subproject rename and move operations.
- Added transactional metadata path migration for project subtrees.
- Added Windows Recycle Bin deletion through `SHFileOperation`.
- Added "remove management record only" as a non-destructive deletion option.
- Added persistent file-operation history for 90 days or 200 operations.
- Added undo for rename, move and recycle-bin deletion with conflict checks.
- Added operation history UI and project rename/move/delete controls.

## 0.2.0

- Added new-project confirmation with select-all-by-default and per-project inclusion.
- Added persistent exclusion state, show-excluded filter and restore action.
- Added root removal that only deletes management records.
- Added editor auto-detection, custom executable persistence and open-in-editor.
- Added settings storage to SQLite.
- Fixed the portable crash caused by two-way binding to the read-only progress property.
- Added dispatcher-level exception logging and clearer startup/scan logs.

## 0.1.0

- Initial WPF application, SQLite repository, project scanner, description extraction, Git state and manual progress.
