<p align="center">
  <img src="docs/assets/app-icon.webp" alt="" width="72" height="72" />
</p>

<h1 align="center">Icon Replacer</h1>

<p align="center">Right-click a Windows folder or shortcut, pick an icon, undo it whenever you like.</p>

<p align="center">
  <a href="https://github.com/gvastethecreator/icon-replacer/actions/workflows/ci.yml"><img alt="CI status" src="https://shieldcn.dev/github/ci/gvastethecreator/icon-replacer.svg?workflow=ci&branch=main&variant=secondary&size=xs" /></a>
  <a href="https://github.com/gvastethecreator/icon-replacer/stargazers"><img alt="GitHub stars" src="https://shieldcn.dev/github/stars/gvastethecreator/icon-replacer.svg?variant=secondary&size=xs" /></a>
</p>

<p align="center">
  <img src="docs/assets/screenshots/panel.webp" alt="The icon panel, open for a folder, with search, collections and icons" width="376" />
</p>

[Project site](https://gvastethecreator.github.io/icon-replacer/) · [Releases](https://github.com/gvastethecreator/icon-replacer/releases) · [Report an issue](https://github.com/gvastethecreator/icon-replacer/issues)

- **Change icon** in the right-click menu opens a small panel next to the folder. Click an icon and it is applied.
- Works on several folders and `.lnk` shortcuts at once.
- Every change can be undone on the spot, or later from the list of changes.
- Organize icons into collections, import files or folders, and find duplicates and damaged files.
- Deleting an icon never leaves a folder without its icon. Deleted files go to the Recycle Bin.
- English and Spanish, light and dark. No account required. Your icons never leave your PC.

![The library window with its collections and icons](docs/assets/screenshots/library.webp)

## Download

**[Download Icon Replacer v1.0.0-rc.2](https://github.com/gvastethecreator/icon-replacer/releases/tag/v1.0.0-rc.2)**

This Windows x64 preview (MSIX 1.0.0.7) includes .NET 11. The Explorer menu has not been tested after installation. The preview uses a new self-signed development certificate. [Verify the files and trust the certificate](docs/operations/RELEASE.md) before installing. The trust step requires administrator rights.

Certificate thumbprint `3E2CB125C24FBE744A23C486AA010B9EA147213B`.

### Requirements

- Windows 10 version 1809 or later, x64.
- [Windows App Runtime 2](https://learn.microsoft.com/en-us/windows/apps/windows-app-sdk/downloads) for x64, version 2.7.2.0 or later in the same family.
- Windows 11 for the modern File Explorer menu. Windows 10 uses the classic menu.
- Local `.ico` files for custom imports.

## First minute

1. Right-click a folder or shortcut and choose **Change icon**.
2. Click an icon. Two starter collections are ready if your library is empty.
3. Click **Undo** if you change your mind.
4. Open Icon Replacer from the Start menu to organize the library. Drop `.ico` files or folders on the window to add them.

| Keys | Action |
| --- | --- |
| Type, or `Ctrl+F` | Search |
| Arrows, `Enter` | Choose and apply |
| `Ctrl+Z` | Undo |
| `Ctrl+O`, `Ctrl+Shift+O` | Add files, add a folder |
| `Ctrl+N` | New collection |
| `F2`, `Del` | Rename, delete |
| `Ctrl` + wheel | Icon size |
| `Esc` | Close the panel |

Your icons live in `%USERPROFILE%\.icons`, one folder per collection. If you delete the original of an icon a folder uses, its copy appears in **Added**. You can undo that change. Files needed for the current icon or a restore stay protected.

## Build from source

Install the .NET 11 SDK, Visual Studio 2026 or 2022 Build Tools with the Windows SDK, C++ desktop workload and CMake, and the `winapp` CLI. From the repository root, run the following commands.

```powershell
dotnet restore IconReplacer.slnx --locked-mode
dotnet test tests\IconReplacer.Core.Tests\IconReplacer.Core.Tests.csproj --configuration Release --no-restore
.\BuildAndRun.ps1 src\IconReplacer.App\IconReplacer.App.csproj -SkipRun /p:Configuration=Release /p:Platform=x64
```

To check packaging without signing or installing, run `.\scripts\Build-MsixPackage.ps1 -Unsigned`. See the [documentation index](docs/INDEX.md) for setup, testing, security, and release checks, and [CONTRIBUTING.md](CONTRIBUTING.md) for contributor guidance.

## Microsoft Store preparation

The Store release is a separate x64 package channel. It uses an exact Partner Center identity, Store-managed updates, package validation, an Explorer/COM lifecycle matrix, bilingual listing and privacy material, certification notes, and release evidence.

- [Microsoft Store submission runbook](docs/store/README.md)
- [Store listing source](docs/store/LISTING.md)
- [Certification notes](docs/store/CERTIFICATION-NOTES.md)
- [Release evidence template](docs/store/RELEASE-EVIDENCE-TEMPLATE.md)
- [Privacy policy](PRIVACY.md)
- [Source-license decision](docs/store/LICENSE-DECISION.md)

The final Store build stays blocked until Icon Replacer is reserved in Partner Center and the exact identity is applied. The first Store architecture remains x64 because the native Explorer extension and its lifecycle evidence must be produced separately for every architecture.

The Store build does not contact GitHub Releases for updates. The development-certificate release candidate remains a distinct evaluator channel and is not the stable Store package.

## Release status

The core icon engine, restore path, WinUI app, and Explorer extension are implemented and covered by automated tests. Stable-release readiness remains open until clean install, update, uninstall, Explorer modern/classic scenarios, accessibility, and Store listing/privacy have complete evidence.

## Support the project

<p>
  <a href="https://github.com/sponsors/gvastethecreator/"><img src="https://shieldcn.dev/badge/%E2%9D%A4-sponsor%20this%20project-red.svg?animate=pulse" alt="Sponsor this project on GitHub" /></a>
  <a href="https://ko-fi.com/gvaste"><img src="https://shieldcn.dev/badge/Ko--fi-support%20development-ff5e5b.svg?logo=kofi&variant=branded" alt="Support development on Ko-fi" /></a>
  <a href="https://x.com/gvastebb"><img src="https://shieldcn.dev/x/mention/gvastebb.svg?variant=branded" alt="Follow on X" /></a>
</p>

## License

Licensed under the [GPL-3.0 license](LICENSE), with a permission for the Windows App SDK in [COPYRIGHT.md](COPYRIGHT.md). See [docs/store/LICENSE-DECISION.md](docs/store/LICENSE-DECISION.md) for the recorded decision and Store licensing distinction.
