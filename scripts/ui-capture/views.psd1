# For an MP4, override -Scenario library -DurationSeconds 2 -Output .scratch/ui-capture/library.mp4
@{
    Project = 'src/IconReplacer.App/IconReplacer.App.csproj'
    Fixture = 'scripts/ui-capture/IconReplacer.targets'
    Width = 1280
    Height = 800
    Theme = 'dark'
    Scenario = @(
        'library', 'library-empty', 'library-no-results', 'library-warning', 'recent', 'recent-empty'
        'settings', 'about', 'about-update'
    )
    Output = '.scratch/ui-capture/views'
}
