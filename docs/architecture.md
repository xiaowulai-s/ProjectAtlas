# Architecture

## Layers

| Layer | Responsibility |
|---|---|
| Core | Domain entities, scan contracts and repository interfaces |
| Infrastructure | SQLite persistence, folder scanning, description extraction, Git inspection and logging |
| App | WPF views, MVVM view models, dialogs and Windows Shell integration |
| Tests | Unit and integration coverage for scanner, extraction, ignore rules and persistence |

## Indexing flow

1. A root is added and persisted in SQLite.
2. The scanner enumerates first-level folders as projects.
3. Nested project markers are discovered recursively.
4. Each project receives a folder snapshot with ignore rules applied.
5. README, JSON, TOML, XML and solution files feed the automatic summary.
6. Git state is read with LibGit2Sharp.
7. One transaction stores projects, profiles, Git cache, trees and scan history.

## Description precedence

- `AutoDescription` holds the last accepted extraction.
- `ManualDescription` always takes precedence in the UI.
- A changed fingerprint creates a pending automatic summary instead of overwriting content immediately.
- Applying the pending summary only changes automatic fields.

## Ignore behavior

The default rules exclude `.git`, dependency folders, build output and caches. Ignored directories remain visible as marked nodes and their children are not scanned. Rules support simple glob patterns, root-relative paths and `!` negation. A negated path such as `!ProjectA/node_modules/keep` re-includes that folder and its descendants.

## Safety boundaries

- Project metadata is stored only in the application database.
- SQLite backups use the Online Backup API, are integrity-checked before becoming visible, and restore is applied before the database is opened on the next startup.
- The active data directory is selected through `%LOCALAPPDATA%\ProjectAtlas\data-location.json`; existing target databases are never overwritten and managed project roots cannot be used as the data directory.
- Schema v4 extends `profiles` with fixed metadata columns using idempotent migrations; existing rows receive safe defaults and existing profile data is never rewritten during migration.
- Batch metadata and exclusion updates run inside one SQLite transaction; batch refresh rescans each selected project's root once and does not modify unrelated projects.
- Top-level folders are treated as projects only when they contain a project marker or README; nested subprojects are limited to one level below a project and must contain an explicit manifest, solution, or independent Git repository. Cache, documentation, tooling, and framework-structure directories are excluded from subproject discovery.
- Missing records remain persisted for recovery, but are excluded from the default project list and total; metric filters expose missing/online/pending subsets.
- Project icons are resolved from nearby executables through the Windows shell, with the application icon as fallback.
- Project exports are read-only snapshots of the current filtered records; Markdown groups by root, CSV uses UTF-8 BOM and RFC-style escaping, and JSON preserves structured metadata.
- Schema v5 adds `project_scan_cache`; startup scanning reuses projects with unchanged marker/directory/Git signatures, while manual refresh forces full extraction.
- Dashboard analytics are calculated in Core from existing project/profile/Git/GitHub records; project icon extraction is bounded and performed off the UI thread.
- Schema v6 extends `git_cache` with ahead/behind, upstream, detached-head and recent-commit fields; Git detail actions open only HTTP/HTTPS remotes.
- Schema v7 adds progress signals, project relationships and optional AI summaries; AI summaries remain disabled by default and the local implementation never uploads source code.
- Schema v8 extends `github_cache` with rate-limit remaining/reset fields using idempotent migrations; existing cache rows are preserved.
- Root folders cannot be renamed, moved or deleted from the application.
- Rename and move are limited to project/subproject folders; move destinations must be inside a managed root and may belong to a different root.
- File operations update the database path subtree transactionally; filesystem changes are rolled back when the database update fails.
- Deletes use Windows `SHFileOperation` with recycle-bin semantics and refuse non-NTFS volumes where the recycle bin is unavailable.
- Undo records are persisted for 90 days or the latest 200 operations, with path-conflict checks before execution.
- Recycle-bin restore depends on the deleted folder still being present in the Windows Recycle Bin.

## Planned next slices

- Installer and portable publishing validation on clean Windows VMs.
- Deferred: automatic progress signals and optional AI summaries.

## GitHub integration

- `GitHubService` parses HTTPS, SSH and git-protocol GitHub remote URLs.
- Startup sync requests repository metadata and languages with ETag conditional requests; cached data is shown first and the sync runs in the background.
- Manual sync also requests repository metadata: description, default branch, topics, stars and forks.
- Responses use ETag conditional requests and are cached in `github_cache`; failures keep prior cached data and display the last sync time plus the error state.
- Tokens are stored through Windows DPAPI under the current user, not in SQLite.
- Local manifest extraction remains the source for framework technology stacks; GitHub language data is displayed separately.
