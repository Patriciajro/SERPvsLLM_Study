namespace App.Tests;

public sealed class UiRequirementsContractTests
{
    [Fact]
    public void RunnerWorkspace_DefinesRequiredInspectorPanels_AndControls()
    {
        var content = ReadFile("App.UI", "Pages", "RunnerWorkspacePage.cs");

        Assert.Contains("InspectorPanel(\"Queue\"", content, StringComparison.Ordinal);
        Assert.Contains("InspectorPanel(\"Run Steps\"", content, StringComparison.Ordinal);
        Assert.Contains("InspectorPanel(\"Outputs\"", content, StringComparison.Ordinal);
        Assert.Contains("InspectorPanel(\"Links\"", content, StringComparison.Ordinal);
        Assert.Contains("InspectorPanel(\"Downloads\"", content, StringComparison.Ordinal);
        Assert.Contains("InspectorPanel(\"SEO\"", content, StringComparison.Ordinal);
        Assert.Contains("InspectorPanel(\"Diff/History\"", content, StringComparison.Ordinal);
        Assert.Contains("InspectorPanel(\"Logs\"", content, StringComparison.Ordinal);
        Assert.Contains("InspectorPanel(\"Project\"", content, StringComparison.Ordinal);

        Assert.Contains("BuildActionButton(\"Run\"", content, StringComparison.Ordinal);
        Assert.Contains("BuildActionButton(\"1) Resume Checkpoint\"", content, StringComparison.Ordinal);
        Assert.Contains("BuildActionButton(\"2) Continue Step\"", content, StringComparison.Ordinal);
        Assert.Contains("BuildActionButton(\"3) Capture Snapshot\"", content, StringComparison.Ordinal);
        Assert.Contains("BuildActionButton(\"4) Run Download\"", content, StringComparison.Ordinal);
        Assert.Contains("BuildActionButton(\"Abort + Reset\"", content, StringComparison.Ordinal);
    }

    [Fact]
    public void RunnerWorkspace_BuildsDedicatedTabs_ForEnabledSystems()
    {
        var content = ReadFile("App.UI", "Pages", "RunnerWorkspacePage.cs");

        Assert.Contains("foreach (var system in project.Systems.Where(s => s.Enabled))", content, StringComparison.Ordinal);
        Assert.Contains("_tabHost = new MauiWebTabHost(system.Id, _webView);", content, StringComparison.Ordinal);
        Assert.Contains("_systemTabs.Children.Add(button);", content, StringComparison.Ordinal);
    }

    [Fact]
    public void ProjectHub_DefinesRequiredManagementActions()
    {
        var content = ReadFile("App.UI", "Pages", "ProjectHubPage.cs");

        Assert.Contains("Create New Project", content, StringComparison.Ordinal);
        Assert.Contains("Clone Selected", content, StringComparison.Ordinal);
        Assert.Contains("Open In Project Studio", content, StringComparison.Ordinal);
        Assert.Contains("Open In Runner Workspace", content, StringComparison.Ordinal);
        Assert.Contains("Pin/Unpin Selected", content, StringComparison.Ordinal);
        Assert.Contains("Export Selected Package", content, StringComparison.Ordinal);
        Assert.Contains("Import Latest Package (Merge)", content, StringComparison.Ordinal);
        Assert.Contains("Recent + pinned projects", content, StringComparison.Ordinal);
    }

    [Fact]
    public void ProjectStudio_DefinesRequiredSections_AndValidationFlow()
    {
        var content = ReadFile("App.UI", "Pages", "ProjectStudioPage.cs");

        Assert.Contains("SectionPanel(\"Overview\"", content, StringComparison.Ordinal);
        Assert.Contains("SectionPanel(\"Systems\"", content, StringComparison.Ordinal);
        Assert.Contains("SectionPanel(\"Inputs\"", content, StringComparison.Ordinal);
        Assert.Contains("SectionPanel(\"Run Plan\"", content, StringComparison.Ordinal);
        Assert.Contains("SectionPanel(\"Download\"", content, StringComparison.Ordinal);
        Assert.Contains("SectionPanel(\"SEO Scoring\"", content, StringComparison.Ordinal);
        Assert.Contains("SectionTitle(\"Validation / Preflight\")", content, StringComparison.Ordinal);
        Assert.Contains("SectionTitle(\"Export\")", content, StringComparison.Ordinal);
        Assert.Contains("Validate QuerySet YAML/JSON", content, StringComparison.Ordinal);
        Assert.Contains("Run Preflight (Env + Adapters)", content, StringComparison.Ordinal);
        Assert.Contains("Export Project Package (ZIP)", content, StringComparison.Ordinal);
    }

    private static string ReadFile(params string[] pathParts)
    {
        var root = FindRetrievalStudyRoot();
        var path = Path.Combine([root, .. pathParts]);
        return File.ReadAllText(path);
    }

    private static string FindRetrievalStudyRoot()
    {
        var current = new DirectoryInfo(AppContext.BaseDirectory);
        while (current is not null)
        {
            var candidate = Path.Combine(current.FullName, "App.UI", "Pages", "RunnerWorkspacePage.cs");
            if (File.Exists(candidate))
            {
                return current.FullName;
            }

            current = current.Parent;
        }

        throw new DirectoryNotFoundException("Could not locate RetrievalStudy root from test execution directory.");
    }
}
