# Icon Library Catalog

Status: living contract
Date: 2026-07-07

## Location

The Icon Library is `%USERPROFILE%\.icons`.

## Import Rules

- Create the library on first run.
- Copy external selected icons to `.icons\Imported`.
- Dedupe by content hash before honoring a requested display name; the same icon bytes must resolve to one imported file even when the user supplies a different display name.
- Sanitize display names and file names.
- Never depend on the original selected external icon path after import.

The current CLI import proof is:

```powershell
dotnet run --no-build --project src\IconReplacer.Cli -- import <icon.ico> [display-name]
```

The current collection-management proof is:

```powershell
dotnet run --no-build --project src\IconReplacer.Cli -- import-picker-request [collection]
dotnet run --no-build --project src\IconReplacer.Cli -- collections
dotnet run --no-build --project src\IconReplacer.Cli -- collection-create <name>
dotnet run --no-build --project src\IconReplacer.Cli -- collection-import <collection> <icon.ico> [icon2.ico ...]
```

## Discovery Rules

- Read local `.ico` files.
- Treat one-level subfolders as Icon Categories.
- Create one-level subfolders through a sanitized collection-create path when driven by app UI.
- Import-picker requests are multi-select `.ico` requests rooted at the Icon Library.
- Import selected local `.ico` files into a one-level collection through the collection-import path when the user is managing the library.
- Ignore deeper nesting.
- Do not follow reparse points or symlinks.
- Keep catalog scans bounded.

## Shelf

`IconShelfService` turns the catalog and the history into what the panel and the library window show:

- An applied icon that is identical to a library icon stays hidden. The library icon speaks for it.
- Recent icons come from the history, newest first.
- Duplicates are identical files in different places. Damaged files are those that Windows cannot read as icons.
- `UsedBy` lists the folders and shortcuts of every applied icon, also for the library icon with the same contents.

## Library Edits

`LibraryEditor` creates, renames and deletes collections, and imports, moves, copies, renames and deletes icons.

- Applying an icon copies it to `.icons\Imported`, and the target points at that copy. Library changes never reach it.
- A file that a change still in force uses, or would go back to, never moves and is never deleted. This also holds when the target is missing: a renamed folder still points at its icon.
- Moving such a file makes a copy in the new collection.
- Deleted files go to the Recycle Bin. Every edit also returns its own undo, which does not need the Recycle Bin.
- An edit that fails puts back what it had changed.
- Folders customized by hand in Windows, pointing straight at a library file, are unknown to the app.

## Starter Collections

`Colors` and `Symbols` are drawn by `scripts/Build-StarterIcons.py`. The app copies them once, and only into an empty library.
