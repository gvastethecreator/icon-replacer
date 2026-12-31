using System.Security.Cryptography;
using System.Xml.Linq;
using IconReplacer.AppModel;

namespace IconReplacer.Core.Tests;

public sealed class WinUiSourceContractTests
{
    private static readonly HashSet<string> InteractiveControlNames =
    [
        "AutoSuggestBox",
        "Button",
        "GridView",
        "HyperlinkButton",
        "ListView",
        "NavigationView",
        "NavigationViewItem",
        "RadioButtons",
        "Slider",
        "TextBox",
        "Thumb",
        "ToggleButton"
    ];

    [Fact]
    public void InteractiveControlsHaveStableAutomationIds()
    {
        var document = XDocument.Load(SourcePath("src", "IconReplacer.App", "Views", "IconPage.xaml"));
        var controls = document
            .Descendants()
            .Where(element => InteractiveControlNames.Contains(element.Name.LocalName))
            .ToArray();

        Assert.NotEmpty(controls);
        var missing = controls
            .Where(element => string.IsNullOrWhiteSpace(Attribute(element, "AutomationProperties.AutomationId")))
            .Select(Describe)
            .ToArray();

        Assert.True(missing.Length == 0, $"Interactive controls without AutomationId: {string.Join(", ", missing)}");
    }

    [Fact]
    public void HighContrastResourcesAliasSystemBrushes()
    {
        var document = XDocument.Load(SourcePath("src", "IconReplacer.App", "App.xaml"));
        var highContrast = Assert.Single(
            document.Descendants(),
            element =>
                element.Name.LocalName == "ResourceDictionary" &&
                Attribute(element, "Key") == "HighContrast");
        var resources = highContrast.Elements().ToArray();
        var brushResources = resources
            .Where(resource => resource.Name.LocalName == "StaticResource")
            .ToArray();

        Assert.Equal(10, brushResources.Length);
        var selectedText = Assert.Single(brushResources, resource => Attribute(resource, "Key") == "SelectedInkBrush");
        Assert.Equal("SystemColorHighlightTextColorBrush", Attribute(selectedText, "ResourceKey"));
        Assert.All(brushResources, resource =>
        {
            var resourceKey = Attribute(resource, "ResourceKey");
            Assert.StartsWith("SystemColor", resourceKey, StringComparison.Ordinal);
            Assert.EndsWith("Brush", resourceKey, StringComparison.Ordinal);
        });
    }

    [Fact]
    public void OfficialIconIsGeneratedPackagedAndUsedByExplorer()
    {
        var iconSource = SourcePath("assets", "icon.png");
        Assert.Equal(
            "B09AABDB6B370985C6463F2A93CBDB08AF47919AB9D4715FBC7550283B331A8F",
            Sha256(iconSource));

        var project = File.ReadAllText(SourcePath(
            "src",
            "IconReplacer.App",
            "IconReplacer.App.csproj"));
        var shellSource = File.ReadAllText(SourcePath(
            "src",
            "IconReplacer.ShellExtension",
            "IconReplacer.ShellExtension.cpp"));
        var assetScript = File.ReadAllText(SourcePath("scripts", "Build-AppIconAssets.py"));
        var packageScript = File.ReadAllText(SourcePath("scripts", "Build-MsixPackage.ps1"));

        Assert.Contains("Assets\\AppIcon.ico", project, StringComparison.Ordinal);
        Assert.Contains("Assets\\AppIcon.png", project, StringComparison.Ordinal);
        Assert.DoesNotContain("AppIcon.Light", project, StringComparison.Ordinal);
        Assert.DoesNotContain("AppIcon.Dark", project, StringComparison.Ordinal);
        Assert.Contains("AppIcon.ico", shellSource, StringComparison.Ordinal);
        Assert.DoesNotContain("AppsUseLightTheme", shellSource, StringComparison.Ordinal);
        Assert.Contains("icon.png", assetScript, StringComparison.Ordinal);
        Assert.Contains("AppIcon.png", assetScript, StringComparison.Ordinal);
        Assert.DoesNotContain("icon-light.png", assetScript, StringComparison.Ordinal);
        Assert.DoesNotContain("icon-dark.png", assetScript, StringComparison.Ordinal);
        Assert.Contains("AppIcon.ico", packageScript, StringComparison.Ordinal);
        Assert.Contains("AppIcon.png", packageScript, StringComparison.Ordinal);

        var generatedIcon = File.ReadAllBytes(SourcePath(
            "src", "IconReplacer.App", "Assets", "AppIcon.ico"));
        Assert.NotEmpty(generatedIcon);
        Assert.False(File.Exists(SourcePath(
            "src", "IconReplacer.App", "Assets", "AppIcon.Light.ico")));
        Assert.False(File.Exists(SourcePath(
            "src", "IconReplacer.App", "Assets", "AppIcon.Dark.ico")));
        Assert.False(File.Exists(SourcePath(
            "src", "IconReplacer.App", "Assets", "AppIcon.Light.png")));
        Assert.False(File.Exists(SourcePath(
            "src", "IconReplacer.App", "Assets", "AppIcon.Dark.png")));
    }

    [Fact]
    public void ExplorerAndTheAppAgreeOnTheCommandLine()
    {
        var shellSource = File.ReadAllText(SourcePath(
            "src", "IconReplacer.ShellExtension", "IconReplacer.ShellExtension.cpp"));
        Assert.All(
            new[] { "L\"change-icon\"", "L\" --at \"", "L\" --target \"", "L\" --target-kind \"" },
            part => Assert.Contains(part, shellSource, StringComparison.Ordinal));

        using var temp = new TempDirectory();
        var request = ChangeIconRequest.Parse(
        [
            "change-icon", "--at", "-120,45",
            "--target", temp.FullPath, "--target-kind", "folder",
            "--target", temp.PathFor("gone.lnk"), "--target-kind", "shortcut"
        ]).Value!;

        Assert.Equal((-120, 45), (request.PointerX, request.PointerY));
        Assert.Equal(temp.FullPath, Assert.Single(request.Targets).FullPath);
        Assert.Equal(ErrorCode.PathNotFound, Assert.Single(request.Rejected).Code);
    }

    [Fact]
    public void PackageManifestRegistersBothExplorerSurfaces()
    {
        var document = XDocument.Load(SourcePath(
            "src",
            "IconReplacer.App",
            "Package.appxmanifest"));
        var extensionCategories = document
            .Descendants()
            .Where(element => element.Name.LocalName == "Extension")
            .Select(element => Attribute(element, "Category"))
            .Where(category => !string.IsNullOrWhiteSpace(category))
            .ToArray();

        Assert.Contains("windows.comServer", extensionCategories);
        Assert.Contains("windows.fileExplorerContextMenus", extensionCategories);
        Assert.Contains("windows.fileExplorerClassicContextMenuHandler", extensionCategories);

        var modernItemTypes = document
            .Descendants()
            .Where(element => element.Name.LocalName == "ItemType")
            .Select(element => Attribute(element, "Type"))
            .ToArray();
        var classicItemTypes = document
            .Descendants()
            .Where(element => element.Name.LocalName == "ExtensionHandler")
            .Select(element => Attribute(element, "Type"))
            .ToArray();

        Assert.Contains("Directory", modernItemTypes);
        Assert.Contains(".lnk", modernItemTypes);
        Assert.Contains("Directory", classicItemTypes);
        Assert.Contains(".lnk", classicItemTypes);
    }

    [Fact]
    public void PackageScriptsDeriveCandidateNameFromManifestIdentity()
    {
        var packageScript = File.ReadAllText(SourcePath("scripts", "Build-MsixPackage.ps1"));
        var lifecycleScript = File.ReadAllText(SourcePath("scripts", "Test-MsixLifecycle.ps1"));

        Assert.Contains("$sourceIdentity = $sourceManifestXml.Package.Identity", packageScript, StringComparison.Ordinal);
        Assert.Contains("${packageName}_${packageVersion}_$Platform.msix", packageScript, StringComparison.Ordinal);
        Assert.Contains("$sourceIdentity = $sourceManifestXml.Package.Identity", lifecycleScript, StringComparison.Ordinal);
        Assert.Contains("$($sourceIdentity.Name)_$($sourceIdentity.Version)_x64.msix", lifecycleScript, StringComparison.Ordinal);
        Assert.DoesNotContain("IconReplacer_1.0.0.0_x64.msix", packageScript, StringComparison.Ordinal);
        Assert.DoesNotContain("IconReplacer_1.0.0.0_x64.msix", lifecycleScript, StringComparison.Ordinal);
    }

    [Fact]
    public void LifecycleScriptRequiresExplicitApprovalBeforePackageMutation()
    {
        var script = File.ReadAllText(SourcePath("scripts", "Test-MsixLifecycle.ps1"));
        var approvalGate = script.IndexOf(
            "if (!$SnapshotOnly -and !$ApproveExplorerRegistration)",
            StringComparison.Ordinal);
        var cleanBaselineGate = script.IndexOf(
            "if ($installedPackagesBefore.Count -gt 0)",
            StringComparison.Ordinal);
        var recoveryMutationStart = script.IndexOf(
            "$packageMutationStarted = $true",
            StringComparison.Ordinal);
        var normalMutationStart = script.LastIndexOf(
            "$packageMutationStarted = $true",
            StringComparison.Ordinal);

        Assert.True(approvalGate >= 0, "The lifecycle script is missing its explicit Explorer approval gate.");
        Assert.True(cleanBaselineGate >= 0, "The lifecycle script must reject a preinstalled package.");
        Assert.True(
            recoveryMutationStart > approvalGate,
            "The approval gate must run before interrupted-proof recovery mutation starts.");
        Assert.True(
            normalMutationStart > approvalGate && normalMutationStart > cleanBaselineGate,
            "Approval and clean-baseline gates must run before a new proof mutates the package.");
        Assert.Contains(
            "Refusing to modify Explorer registration without -ApproveExplorerRegistration.",
            script,
            StringComparison.Ordinal);
        Assert.Contains(
            "Refusing to replace an existing Icon Replacer package.",
            script,
            StringComparison.Ordinal);
    }

    [Fact]
    public void SnapshotOnlyLifecycleCapturesVersionedDeploymentReadiness()
    {
        var script = File.ReadAllText(SourcePath("scripts", "Test-MsixLifecycle.ps1"));

        Assert.Contains("function Get-MsixPackageSnapshot", script, StringComparison.Ordinal);
        Assert.Contains("function Get-PackageDeploymentReadiness", script, StringComparison.Ordinal);
        Assert.Contains("candidatePackage = $candidatePackage", script, StringComparison.Ordinal);
        Assert.Contains("deploymentReadiness = $deploymentReadiness", script, StringComparison.Ordinal);
        Assert.Contains("Candidate $candidateVersion is a signed update over installed $installedVersion.", script, StringComparison.Ordinal);

        var snapshotBranch = script.IndexOf("if ($SnapshotOnly)", StringComparison.Ordinal);
        var mutationStart = script.LastIndexOf("$packageMutationStarted = $true", StringComparison.Ordinal);
        Assert.True(snapshotBranch >= 0 && mutationStart > snapshotBranch);
    }

    [Fact]
    public void GuardedUpgradeRequiresApprovalNewerCandidateAndKeepInstalled()
    {
        var script = File.ReadAllText(SourcePath("scripts", "Test-MsixLifecycle.ps1"));

        Assert.Contains("[switch]$UpgradeInstalledPackage", script, StringComparison.Ordinal);
        Assert.Contains("UpgradeInstalledPackage requires KeepInstalled", script, StringComparison.Ordinal);
        Assert.Contains("UpgradeInstalledPackage requires ApproveExplorerRestart", script, StringComparison.Ordinal);
        Assert.Contains("if (!$UpgradeInstalledPackage)", script, StringComparison.Ordinal);
        Assert.Contains("$upgradeReadiness.mode -ne \"upgrade\"", script, StringComparison.Ordinal);
        Assert.Contains("$deploymentMode = \"upgrade\"", script, StringComparison.Ordinal);
        Assert.Contains("Add-AppxPackage -Path $PackagePath -ErrorAction Stop", script, StringComparison.Ordinal);
        Assert.Contains("deploymentMode = $deploymentMode", script, StringComparison.Ordinal);
        Assert.Contains("iconLibraryPreserved = $libraryPreservedAfterInstall", script, StringComparison.Ordinal);
        Assert.Contains("restoreStatePreserved = $restoreStatePreservedAfterInstall", script, StringComparison.Ordinal);

        var approvalGate = script.IndexOf(
            "if (!$SnapshotOnly -and !$ApproveExplorerRegistration)",
            StringComparison.Ordinal);
        var upgradeGate = script.IndexOf(
            "if (!$UpgradeInstalledPackage)",
            StringComparison.Ordinal);
        var mutationStart = script.LastIndexOf(
            "$packageMutationStarted = $true",
            StringComparison.Ordinal);
        Assert.True(approvalGate >= 0 && upgradeGate > approvalGate && mutationStart > upgradeGate);
    }

    [Fact]
    public void GuardedUpgradeRestartsOnlyTheExplorerShellAndVerifiesRecovery()
    {
        var script = File.ReadAllText(SourcePath("scripts", "Test-MsixLifecycle.ps1"));

        Assert.Contains("function Stop-ExplorerShell", script, StringComparison.Ordinal);
        Assert.Contains("function Start-ExplorerShell", script, StringComparison.Ordinal);
        Assert.Contains("function Assert-ExplorerRestartedHealthy", script, StringComparison.Ordinal);
        Assert.Contains("Stop-Process -Id $shellProcessId -Force", script, StringComparison.Ordinal);
        Assert.Contains("Start-Process -FilePath (Join-Path $env:WINDIR \"explorer.exe\")", script, StringComparison.Ordinal);
        Assert.Contains("Get-ExplorerModuleIdentities", script, StringComparison.Ordinal);
        Assert.Contains("function Get-IconReplacerPackageModuleHolders", script, StringComparison.Ordinal);
        Assert.Contains("function Stop-IconReplacerPackageProcesses", script, StringComparison.Ordinal);
        Assert.Contains("Add-AppxPackage -Path $PackagePath -ForceApplicationShutdown", script, StringComparison.Ordinal);
        Assert.Contains("explorerRestartApproved = [bool]$ApproveExplorerRestart", script, StringComparison.Ordinal);
        Assert.Contains("explorerRestarted = $explorerRestarted", script, StringComparison.Ordinal);
    }

    [Fact]
    public void InteractiveExplorerProofOwnsCleanup()
    {
        var script = File.ReadAllText(SourcePath("scripts", "Test-MsixLifecycle.ps1"));
        var cleanupStatus = script.IndexOf(
            "registration-removed-awaiting-evidence-review",
            StringComparison.Ordinal);
        var lifecycleEvidence = script.IndexOf("$evidence = [ordered]@{", StringComparison.Ordinal);

        Assert.Contains("[switch]$InteractiveProof", script, StringComparison.Ordinal);
        Assert.Contains("if ($KeepInstalled -and $InteractiveProof)", script, StringComparison.Ordinal);
        Assert.Contains("if (!$KeepInstalled)", script, StringComparison.Ordinal);
        Assert.True(cleanupStatus >= 0, "Interactive proof cleanup status is missing.");
        Assert.True(
            lifecycleEvidence > cleanupStatus,
            "Final interactive cleanup status must be included in lifecycle evidence.");
        Assert.Contains("restoreStateBaselineCaptured = $true", script, StringComparison.Ordinal);
        Assert.Contains("Restore-FileContent", script, StringComparison.Ordinal);
        Assert.Contains("restoreStateRestored = $true", script, StringComparison.Ordinal);
        Assert.Contains("Assert-ContextMenuStatePreserved", script, StringComparison.Ordinal);
        Assert.Contains("Assert-ExplorerSessionPreserved", script, StringComparison.Ordinal);
    }

    [Fact]
    public void InterruptedExplorerProofHasProtectedRecoveryPath()
    {
        var script = File.ReadAllText(SourcePath("scripts", "Test-MsixLifecycle.ps1"));
        var protectedBackupWrite = script.IndexOf(
            "WriteAllBytes($restoreStateRecoveryPath, $protectedRestoreState)",
            StringComparison.Ordinal);
        var normalMutationStart = script.LastIndexOf(
            "$packageMutationStarted = $true",
            StringComparison.Ordinal);

        Assert.Contains("[switch]$RecoverInterruptedProof", script, StringComparison.Ordinal);
        Assert.Contains("[string]$RecoverySessionPath", script, StringComparison.Ordinal);
        Assert.Contains("ProtectedData]::Protect", script, StringComparison.Ordinal);
        Assert.Contains("ProtectedData]::Unprotect", script, StringComparison.Ordinal);
        Assert.Contains("schemaVersion = 1", script, StringComparison.Ordinal);
        Assert.Contains("contextMenuBefore = $contextMenuBefore", script, StringComparison.Ordinal);
        Assert.Contains("explorerBefore = $explorerBefore", script, StringComparison.Ordinal);
        Assert.Contains("interrupted-proof-recovered", script, StringComparison.Ordinal);
        Assert.True(
            protectedBackupWrite >= 0 && normalMutationStart > protectedBackupWrite,
            "The protected recovery baseline must be persisted before normal package mutation.");
    }

    private static string Sha256(string path) =>
        Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));

    private static string SourcePath(params string[] segments)
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null &&
               !File.Exists(Path.Combine(directory.FullName, "IconReplacer.slnx")))
        {
            directory = directory.Parent;
        }

        Assert.NotNull(directory);
        return Path.Combine([directory.FullName, .. segments]);
    }

    private static string? Attribute(XElement element, string localName) =>
        element.Attributes().FirstOrDefault(attribute => attribute.Name.LocalName == localName)?.Value;

    private static string Describe(XElement element)
    {
        var name = Attribute(element, "Name");
        var content = Attribute(element, "Content");
        return string.IsNullOrWhiteSpace(name) && string.IsNullOrWhiteSpace(content)
            ? element.Name.LocalName
            : $"{element.Name.LocalName}({name ?? content})";
    }
}
