# Start a scenario with "es-" for Spanish. The panel is 376 x 520 and the library 1080 x 740 by default.
@{
    Project = 'src/IconReplacer.App/IconReplacer.App.csproj'
    Fixture = 'scripts/ui-capture/IconReplacer.targets'
    Width = 1080
    Height = 740
    Theme = 'dark'
    Scenario = @(
        'library', 'es-library-selected', 'library-target', 'library-duplicates', 'library-damaged'
        'library-in-use', 'collection-empty', 'library-empty', 'no-results', 'changes', 'changes-empty', 'es-settings'
    )
    Output = '.scratch/ui-capture/views'
}
