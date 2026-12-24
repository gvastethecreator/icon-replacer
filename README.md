<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="https://shieldcn.dev/header/document.svg?title=Icon+Replacer&subtitle=Change+and+restore+Windows+folder+icons+without+the+registry+detour&logo=windows&theme=blue&align=center&mode=dark" />
    <img alt="Icon Replacer — change and restore Windows folder icons without the registry detour" src="https://shieldcn.dev/header/document.svg?title=Icon+Replacer&subtitle=Change+and+restore+Windows+folder+icons+without+the+registry+detour&logo=windows&theme=blue&align=center&mode=light" />
  </picture>
</p>

<p align="center">
  <a href="https://github.com/gvastethecreator/icon-replacer/actions/workflows/ci.yml"><img alt="CI status" src="https://shieldcn.dev/github/ci/gvastethecreator/icon-replacer.svg?workflow=ci&branch=main&variant=secondary&size=xs" /></a>
  <a href="https://gvastethecreator.github.io/icon-replacer/"><img alt="Project site" src="https://shieldcn.dev/badge/site-pages-087f86.svg?logo=githubpages&variant=branded&size=xs" /></a>
  <a href="https://dotnet.microsoft.com/"><img alt=".NET 10" src="https://shieldcn.dev/badge/runtime-.NET%2010-512BD4.svg?logo=dotnet&variant=branded&size=xs" /></a>
  <a href="https://www.microsoft.com/windows"><img alt="Windows 10 and 11" src="https://shieldcn.dev/badge/platform-Windows%2010%20%2F%2011-0078D4.svg?logo=windows&variant=branded&size=xs" /></a>
  <a href="https://github.com/gvastethecreator/icon-replacer/stargazers"><img alt="GitHub stars" src="https://shieldcn.dev/github/stars/gvastethecreator/icon-replacer.svg?variant=secondary&size=xs" /></a>
</p>

A focused Windows utility for changing folder and shortcut icons from File Explorer, keeping a reusable local icon library, and restoring earlier choices.

[Project site](https://gvastethecreator.github.io/icon-replacer/) · [Build from source](#build-from-source) · [Report an issue](https://github.com/gvastethecreator/icon-replacer/issues)

- Change a folder or `.lnk` shortcut from the Windows 11 menu or **Show more options**.
- Browse and import local `.ico` files without sending them anywhere.
- Organize icons in one-level collections under `%USERPROFILE%\.icons`.
- Review recent changes and restore the previous icon safely.
- Keep normal use per-user. Administrator access is not required.

## Product tour

| Icon Library | Filtered search |
| --- | --- |
| <img src="docs/assets/screenshots/icon-library.webp" alt="Icon Replacer library showing four matte editorial icon examples" /> | <img src="docs/assets/screenshots/filtered-library.webp" alt="Icon Replacer filtering the local library for a field map icon" /> |
| **Appearance** | **About and updates** |
| <img src="docs/assets/screenshots/settings-appearance.webp" alt="Icon Replacer appearance settings with system, light, and dark choices" /> | <img src="docs/assets/screenshots/about.webp" alt="Icon Replacer About page with version and project links" /> |

The example icons in these screenshots were generated for the documentation session and are not bundled with the app.

## Download

No release has been published yet. Version 1.0.0 is being prepared for Microsoft Store; until then, [build from source](#build-from-source) and see [local package installation](docs/operations/RELEASE.md).

Requirements:

- Windows 10 version 1809 or later, x64.
- Windows 11 for the modern File Explorer menu and **Show more options**. Explorer integration on Windows 10 has not been verified.
- Local `.ico` files for custom imports.

## First minute

1. Open Icon Replacer from the Start menu.
2. Import a few `.ico` files or open the local Icon Library.
3. Right-click a folder or shortcut in File Explorer.
4. Choose **Change icon...** or pick an entry from **Icon collections**.
5. Open **Recent** when you want to restore an earlier icon.

## Build from source

Install the .NET 10 SDK, Visual Studio 2022 or later Build Tools with the Windows SDK and C++ workload, and the `winapp` CLI. Then run:

```powershell
dotnet restore IconReplacer.slnx --locked-mode
dotnet test tests\IconReplacer.Core.Tests\IconReplacer.Core.Tests.csproj --configuration Release --no-restore
.\BuildAndRun.ps1 src\IconReplacer.App\IconReplacer.App.csproj -SkipRun /p:Configuration=Release /p:Platform=x64
```

Setup, specs, testing, security, and release proof live in the [documentation index](docs/INDEX.md). Contributor expectations are in [CONTRIBUTING.md](CONTRIBUTING.md).

## Microsoft Store preparation

The Store release is a separate x64 package channel. It uses an exact Partner Center identity, Store-managed updates, package validation, an Explorer/COM lifecycle matrix, bilingual listing and privacy material, certification notes, and release evidence.

- [Microsoft Store submission runbook](docs/store/README.md)
- [Store listing source](docs/store/LISTING.md)
- [Certification notes](docs/store/CERTIFICATION-NOTES.md)
- [Release evidence template](docs/store/RELEASE-EVIDENCE-TEMPLATE.md)
- [Privacy policy](PRIVACY.md)
- [Source-license decision](docs/store/LICENSE-DECISION.md)

The final Store build stays blocked until Icon Replacer is reserved in Partner Center and the exact identity is applied. The first Store architecture remains x64 because the native Explorer extension and its lifecycle evidence must be produced separately for every architecture.

The Store build does not contain the GitHub Releases updater. Development-certificate packages are for local evaluation and are not the Store package.

Before uninstalling, restore any icons you want to revert: Windows removes the packaged app's restore history on uninstall, while `%USERPROFILE%\.icons` and already-applied icons stay.

## Release status

The core icon engine, restore path, WinUI app, command host, and Explorer extension are implemented and covered by automated tests. Stable-release readiness remains open until clean install, update, uninstall, Explorer modern/classic scenarios, accessibility, Store listing/privacy, and source-license decisions have complete evidence.

## Support the project

<p>
  <a href="https://github.com/sponsors/gvastethecreator/"><img src="https://shieldcn.dev/badge/%E2%9D%A4-sponsor%20this%20project-red.svg?animate=pulse" alt="Sponsor this project on GitHub" /></a>
  <a href="https://ko-fi.com/gvaste"><img src="https://shieldcn.dev/badge/Ko--fi-support%20development-ff5e5b.svg?logo=kofi&variant=branded" alt="Support development on Ko-fi" /></a>
  <a href="https://x.com/gvastebb"><img src="https://shieldcn.dev/x/mention/gvastebb.svg?variant=branded" alt="Follow on X" /></a>
</p>

## License

No source-code license has been selected yet. The repository is public for inspection, but it does not currently grant permission to reuse, modify, or redistribute the source code. Options and required follow-up are in the [source-license decision](docs/store/LICENSE-DECISION.md).
