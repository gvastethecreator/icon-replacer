# Changelog

All notable user-visible changes to Icon Replacer are recorded here. The project uses Semantic Versioning for GitHub tags and four-part numeric versions for MSIX packages.

## [Unreleased]

## [1.0.0-rc.2] - 2026-12-31

MSIX package version `1.0.0.7` for Windows x64. This preview includes .NET 11 and uses a new development certificate. The Explorer menu has not been tested after installation.

### Added

- Icon panel that opens next to the folder: search, collections, recent icons, one click to apply and undo.
- Change several folders and shortcuts at once.
- Library manager: create, rename and delete collections; import files and folders; move, copy, rename and delete icons, one or many; groups for duplicates and damaged files; what uses each icon.
- Undo for every library change. Deleted files also go to the Recycle Bin.
- Drag and drop for icons, folders and shortcuts, and keyboard shortcuts for every action.
- English and Spanish, in the app and in the Explorer menu.
- Two starter collections, Colors and Symbols, for an empty library.

### Changed

- One **Change icon** entry in the Explorer menus. It replaces the native file picker and the collection submenus.
- Changes and settings share the library window. The About page moved into settings.

### Removed

- The command host process and the CLI commands that described the old submenus.

### Fixed

- Restoring the first change of a folder now also closes its later changes in the history.

### Planned

- Complete clean-install/uninstall lifecycle proof.
- Complete the Windows Explorer target matrix and 200%/High Contrast accessibility proof.
- Replace development signing with a trusted distribution identity before a stable release.

## 1.0.0-rc.1 - 2026-07-15

MSIX package version: `1.0.0.6`.

### Added

- Gallery-first WinUI 3 app with Library, Recent, Settings, and About surfaces.
- Windows 11 modern and classic File Explorer commands for folders and `.lnk` shortcuts.
- Native icon picker, collection submenus, previews, and a zero-window command host.
- Reusable `%USERPROFILE%\.icons` library with imports, collections, search, and thumbnail caching.
- Restore history with compensated folder/shortcut mutations and per-target concurrency control.
- GitHub release update checks from the About page.
- Reproducible release bundle generation with MSIX, public certificate, SHA-256 checksums, release notes, and build evidence.

### Changed

- Replaced the previous split light/dark identity with one canonical app icon across the app, package, Explorer commands, and generated assets.
- Unified modern and classic Explorer integration inside the same MSIX lifecycle.
- Moved shell execution out of the management UI and into the command host.

### Security and reliability

- Hardened local path, reparse-point, icon parsing, `desktop.ini`, shortcut, and restore-state handling.
- Added guarded package lifecycle tooling that snapshots unrelated Explorer handlers and protects user icon/state data.
- Added managed, source-contract, native smoke, UI automation, package-signature, and artifact-integrity checks.

### Known limitations

- This is a release candidate signed with the public development certificate included in the release. Windows will not trust it until that certificate is explicitly imported.
- Clean uninstall, the remaining Explorer target matrix, and 200%/High Contrast accessibility proof are not yet complete.
- The repository has no source-code license yet; downloading the application does not grant permission to reuse or redistribute its source.

[Unreleased]: https://github.com/gvastethecreator/icon-replacer/compare/v1.0.0-rc.2...HEAD
[1.0.0-rc.2]: https://github.com/gvastethecreator/icon-replacer/releases/tag/v1.0.0-rc.2
