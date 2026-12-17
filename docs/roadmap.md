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

## Completed in 0.0.1

- GitHub remote URL parsing and cached language distribution.
- Language share bars on project cards.
- Dedicated GitHub detail tab with language breakdown and repository metadata.
- ETag conditional requests, rate-limit reporting and DPAPI-protected token storage.

## Phase 3

- Automatic progress signals: last commit, recent commit count, uncommitted changes and TODO count.
- Manual override merge rules.
- Optional AI summaries behind explicit opt-in, source preview and privacy controls.
- Installer/portable validation and release signing.
