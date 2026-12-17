# Changelog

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
