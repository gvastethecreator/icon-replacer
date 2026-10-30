# Code map: icon-replacer

Generated: 2026-10-10T23:05:36Z | Commit: `9042e10e86de` | Schema: 2
Generation: `94cb3ac8033211cd080a74289e41261418569fd15644d71d7be316e268a21b13`
Scope: . | Inventory: working-tree
Nodes: 291 | Edges: 1608 | Flows: 0

## Coverage

- Analysis: **partial**; 265 analyzed of 284 included files.
- Configuration files: 0; omitted untracked files: 0.
- Unresolved references and analysis limits: 73.
- Static references and call paths do not prove runtime execution or test coverage.

## Modules

- `BuildAndRun.ps1` | module | Repository | callers: none | callees: none | tests: 0 | entry: none
- `external:csharp:CommunityToolkit` | external | External | callers: src/IconReplacer.App/ViewModels/MainPageModels.cs, src/IconReplacer.App/ViewModels/MainPageViewModel.cs | callees: none | tests: 0 | entry: none
- `external:csharp:Microsoft` | external | External | callers: src/IconReplacer.App/App.xaml.cs, src/IconReplacer.App/IconThumbnailCache.cs, src/IconReplacer.App/MainPage.xaml.cs, src/IconReplacer.App/MainWindow.xaml.cs | callees: none | tests: 0 | entry: none
- `external:csharp:System` | external | External | callers: src/IconReplacer.App/IconThumbnailCache.cs, src/IconReplacer.App/MainWindow.xaml.cs, src/IconReplacer.App/ThemePreferenceStore.cs, src/IconReplacer.App/ViewModels/MainPageViewModel.cs | callees: none | tests: 7 | entry: none
- `external:csharp:Windows` | external | External | callers: src/IconReplacer.App/MainPage.xaml.cs, src/IconReplacer.App/MainWindow.xaml.cs, src/IconReplacer.App/ViewModels/MainPageViewModel.cs | callees: none | tests: 0 | entry: none
- `external:python:PIL` | external | External | callers: scripts/Build-AppIconAssets.py | callees: none | tests: 0 | entry: none
- `external:python:__future__` | external | External | callers: scripts/Build-AppIconAssets.py | callees: none | tests: 0 | entry: none
- `external:python:pathlib` | external | External | callers: scripts/Build-AppIconAssets.py, scripts/Build-AppIconAssets.py | callees: none | tests: 0 | entry: none
- `scripts/Build-AppIconAssets.ps1` | module | Build and release commands | callers: none | callees: none | tests: 0 | entry: none
- `scripts/Build-AppIconAssets.py` | interface | Build and release commands | callers: none | callees: external:python:PIL, external:python:__future__, external:python:pathlib, external:python:pathlib | tests: 0 | entry: scripts/Build-AppIconAssets.py:main
- `scripts/Build-MsixPackage.ps1` | module | Build and release commands | callers: none | callees: none | tests: 0 | entry: none
- `scripts/Build-NativeShellExtension.ps1` | module | Build and release commands | callers: none | callees: none | tests: 0 | entry: none
- `scripts/Build-StoreMsix.ps1` | module | Build and release commands | callers: none | callees: none | tests: 0 | entry: none
- `scripts/Initialize-NativeToolchain.ps1` | module | Build and release commands | callers: none | callees: none | tests: 0 | entry: none
- `scripts/Install-DevelopmentCertificate.ps1` | module | Build and release commands | callers: none | callees: none | tests: 0 | entry: none
- `scripts/New-ReleaseBundle.ps1` | module | Build and release commands | callers: none | callees: none | tests: 0 | entry: none
- `scripts/Set-StoreIdentity.ps1` | module | Build and release commands | callers: none | callees: none | tests: 0 | entry: none
- `scripts/Test-MsixLifecycle.ps1` | module | Build and release commands | callers: none | callees: none | tests: 0 | entry: none
- `scripts/Test-StoreReadiness.ps1` | module | Build and release commands | callers: none | callees: none | tests: 0 | entry: none
- `src/IconReplacer.App/App.xaml` | module | WinUI management app | callers: none | callees: none | tests: 0 | entry: none
- Showing 20 of 291 nodes. Query `impact --module <path>` or open the HTML hierarchy for the rest.

## Edges

- `scripts/Build-AppIconAssets.py` -> `external:python:PIL` | imports
- `scripts/Build-AppIconAssets.py` -> `external:python:__future__` | imports
- `scripts/Build-AppIconAssets.py` -> `external:python:pathlib` | calls
- `scripts/Build-AppIconAssets.py` -> `external:python:pathlib` | imports
- `src/IconReplacer.App/App.xaml.cs` -> `external:csharp:Microsoft` | imports (type only)
- `src/IconReplacer.App/App.xaml.cs` -> `src/IconReplacer.App/MainWindow.xaml.cs` | calls
- `src/IconReplacer.App/App.xaml.cs` -> `src/IconReplacer.App/MainWindow.xaml.cs` | imports (type only)
- `src/IconReplacer.App/IconReplacer.App.csproj` -> `src/IconReplacer.AppModel/IconReplacer.AppModel.csproj` | imports
- `src/IconReplacer.App/IconReplacer.App.csproj` -> `src/IconReplacer.CommandHost/IconReplacer.CommandHost.csproj` | imports
- `src/IconReplacer.App/IconThumbnailCache.cs` -> `external:csharp:Microsoft` | imports (type only)
- `src/IconReplacer.App/IconThumbnailCache.cs` -> `external:csharp:System` | imports (type only)
- `src/IconReplacer.App/MainPage.xaml.cs` -> `external:csharp:Microsoft` | imports (type only)
- `src/IconReplacer.App/MainPage.xaml.cs` -> `external:csharp:Windows` | imports (type only)
- `src/IconReplacer.App/MainPage.xaml.cs` -> `src/IconReplacer.App/App.xaml.cs` | imports (type only)
- `src/IconReplacer.App/MainPage.xaml.cs` -> `src/IconReplacer.App/IconThumbnailCache.cs` | calls
- `src/IconReplacer.App/MainPage.xaml.cs` -> `src/IconReplacer.App/IconThumbnailCache.cs` | imports (type only)
- `src/IconReplacer.App/MainPage.xaml.cs` -> `src/IconReplacer.App/MainWindow.xaml.cs` | imports (type only)
- `src/IconReplacer.App/MainPage.xaml.cs` -> `src/IconReplacer.App/ViewModels/MainPageModels.cs` | imports (type only)
- `src/IconReplacer.App/MainPage.xaml.cs` -> `src/IconReplacer.App/ViewModels/MainPageViewModel.cs` | calls
- `src/IconReplacer.App/MainPage.xaml.cs` -> `src/IconReplacer.App/ViewModels/MainPageViewModel.cs` | imports (type only)
- `src/IconReplacer.App/MainWindow.xaml.cs` -> `external:csharp:Microsoft` | imports (type only)
- `src/IconReplacer.App/MainWindow.xaml.cs` -> `external:csharp:System` | imports (type only)
- `src/IconReplacer.App/MainWindow.xaml.cs` -> `external:csharp:Windows` | imports (type only)
- `src/IconReplacer.App/MainWindow.xaml.cs` -> `src/IconReplacer.App/MainPage.xaml.cs` | imports (type only)
- `src/IconReplacer.App/ThemePreferenceStore.cs` -> `external:csharp:System` | imports (type only)
- `src/IconReplacer.App/ThemePreferenceStore.cs` -> `src/IconReplacer.App/ViewModels/MainPageModels.cs` | imports (type only)
- `src/IconReplacer.App/ViewModels/MainPageModels.cs` -> `external:csharp:CommunityToolkit` | imports (type only)
- `src/IconReplacer.App/ViewModels/MainPageViewModel.cs` -> `external:csharp:CommunityToolkit` | imports (type only)
- `src/IconReplacer.App/ViewModels/MainPageViewModel.cs` -> `external:csharp:Microsoft` | imports (type only)
- `src/IconReplacer.App/ViewModels/MainPageViewModel.cs` -> `external:csharp:System` | imports (type only)
- `src/IconReplacer.App/ViewModels/MainPageViewModel.cs` -> `external:csharp:Windows` | imports (type only)
- `src/IconReplacer.App/ViewModels/MainPageViewModel.cs` -> `src/IconReplacer.App/App.xaml.cs` | imports (type only)
- `src/IconReplacer.App/ViewModels/MainPageViewModel.cs` -> `src/IconReplacer.App/ThemePreferenceStore.cs` | calls
- `src/IconReplacer.App/ViewModels/MainPageViewModel.cs` -> `src/IconReplacer.App/ThemePreferenceStore.cs` | imports (type only)
- `src/IconReplacer.App/ViewModels/MainPageViewModel.cs` -> `src/IconReplacer.App/ViewModels/MainPageModels.cs` | calls
- `src/IconReplacer.App/ViewModels/MainPageViewModel.cs` -> `src/IconReplacer.App/ViewModels/MainPageModels.cs` | imports (type only)
- `src/IconReplacer.App/ViewModels/MainPageViewModel.cs` -> `src/IconReplacer.AppModel/AppLocationKind.cs` | imports (type only)
- `src/IconReplacer.App/ViewModels/MainPageViewModel.cs` -> `src/IconReplacer.AppModel/AppLocationService.cs` | calls
- `src/IconReplacer.App/ViewModels/MainPageViewModel.cs` -> `src/IconReplacer.AppModel/AppLocationService.cs` | imports (type only)
- `src/IconReplacer.App/ViewModels/MainPageViewModel.cs` -> `src/IconReplacer.AppModel/AppOperationFeedbackService.cs` | calls
- `src/IconReplacer.App/ViewModels/MainPageViewModel.cs` -> `src/IconReplacer.AppModel/AppOperationFeedbackService.cs` | imports (type only)
- `src/IconReplacer.App/ViewModels/MainPageViewModel.cs` -> `src/IconReplacer.AppModel/AppOperationFeedbackSeverity.cs` | imports (type only)
- `src/IconReplacer.App/ViewModels/MainPageViewModel.cs` -> `src/IconReplacer.AppModel/GitHubReleaseUpdateService.cs` | calls
- `src/IconReplacer.App/ViewModels/MainPageViewModel.cs` -> `src/IconReplacer.AppModel/GitHubReleaseUpdateService.cs` | imports (type only)
- `src/IconReplacer.App/ViewModels/MainPageViewModel.cs` -> `src/IconReplacer.AppModel/IconImportPickerRequestService.cs` | calls
- `src/IconReplacer.App/ViewModels/MainPageViewModel.cs` -> `src/IconReplacer.AppModel/IconImportPickerRequestService.cs` | imports (type only)
- `src/IconReplacer.App/ViewModels/MainPageViewModel.cs` -> `src/IconReplacer.AppModel/IconLibraryService.cs` | calls
- `src/IconReplacer.App/ViewModels/MainPageViewModel.cs` -> `src/IconReplacer.AppModel/IconLibraryService.cs` | imports (type only)
- `src/IconReplacer.App/ViewModels/MainPageViewModel.cs` -> `src/IconReplacer.AppModel/IconRestoreService.cs` | calls
- `src/IconReplacer.App/ViewModels/MainPageViewModel.cs` -> `src/IconReplacer.AppModel/IconRestoreService.cs` | imports (type only)
- Showing 50 of 1608 edges; JSON contains every edge and its evidence.

## Unknown

- `BuildAndRun.ps1:1`: unsupported-language (.ps1)
- `scripts/Build-AppIconAssets.ps1:1`: unsupported-language (.ps1)
- `scripts/Build-MsixPackage.ps1:1`: unsupported-language (.ps1)
- `scripts/Build-NativeShellExtension.ps1:1`: unsupported-language (.ps1)
- `scripts/Build-StoreMsix.ps1:1`: unsupported-language (.ps1)
- `scripts/Initialize-NativeToolchain.ps1:1`: unsupported-language (.ps1)
- `scripts/Install-DevelopmentCertificate.ps1:1`: unsupported-language (.ps1)
- `scripts/New-ReleaseBundle.ps1:1`: unsupported-language (.ps1)
- `scripts/Set-StoreIdentity.ps1:1`: unsupported-language (.ps1)
- `scripts/Test-MsixLifecycle.ps1:1`: unsupported-language (.ps1)
- `scripts/Test-StoreReadiness.ps1:1`: unsupported-language (.ps1)
- `src/IconReplacer.App/App.xaml:1`: unsupported-language (.xaml)

## Flows

- no source-backed call path from a recognized trigger

## Architecture changes

- Nodes: +0 / -0; edges: +0 / -0.
- Boundary changes: 0; new cycles: 0.

## Read next

- Use `status` before relying on this generation.
- Use `impact --changed` for possible impact and related test evidence.
- Use `diff --before <model> --after <model>` for architecture changes.
