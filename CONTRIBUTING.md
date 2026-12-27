# Contributing

Icon Replacer is a Windows-focused .NET, WinUI, and native shell project. Keep changes small, preserve unrelated work, and include evidence for behavior that touches Explorer or the filesystem.

## Development setup

VS Code tasks use the same commands described below; run Restore before Test on a new checkout.

1. Install the prerequisites in [Installation and packaging](docs/operations/INSTALLATION.md).
2. Restore and run the managed tests:

   ```powershell
   dotnet restore tests\IconReplacer.Core.Tests\IconReplacer.Core.Tests.csproj --locked-mode
   dotnet test tests\IconReplacer.Core.Tests\IconReplacer.Core.Tests.csproj --configuration Release --no-restore
   ```

3. For native shell work, run the focused build and smoke test:

   ```powershell
   .\scripts\Build-NativeShellExtension.ps1 -Configuration Debug -Platform x64
   .\artifacts\native\x64\Debug\IconReplacer.ShellExtension.Smoke.exe .\artifacts\native\x64\Debug\IconReplacer.ShellExtension.dll
   ```

4. Launch the packaged app through `BuildAndRun.ps1` or `winapp`. Do not run the packaged executable directly.

## Pull requests

- Explain the user-visible behavior and risk.
- Reuse focused tests. Add a case only for a meaningful failure that existing tests do not cover.
- Keep Explorer registration behind the approval-gated lifecycle script.
- Update security, spec, or verification docs when their contracts change.
- Do not commit generated output under `artifacts/`, local reports, credentials, or personal test data.

## Reporting security issues

Do not open a public issue for a vulnerability. Follow [SECURITY.md](SECURITY.md).

## License

By contributing to Icon Replacer, you agree that your contributions will be licensed under the [GPL-3.0 license](LICENSE) with the [Windows App SDK additional permission](COPYRIGHT.md).
