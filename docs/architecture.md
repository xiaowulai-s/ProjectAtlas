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
- Startup sync requests only `/repos/{owner}/{repo}/languages`, keeping the default 60 requests/hour limit usable for the expected 50-project workspace.
- Manual sync also requests repository metadata: description, default branch, topics, stars and forks.
- Responses use ETag conditional requests and are cached in `github_cache`.
- Tokens are stored through Windows DPAPI under the current user, not in SQLite.
- Local manifest extraction remains the source for framework technology stacks; GitHub language data is displayed separately.
