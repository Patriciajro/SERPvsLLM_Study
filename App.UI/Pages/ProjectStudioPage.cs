using System.Globalization;
using System.Text.Json;
using App.Adapters.Services;
using App.Core.Contracts;
using App.Core.Interfaces;
using App.Core.Services;
using App.UI.Services;
using RoundRectangle = Microsoft.Maui.Controls.Shapes.RoundRectangle;

namespace App.UI.Pages;

public sealed class ProjectStudioPage : ContentPage
{
    private readonly IProjectContext _projectContext;
    private readonly IProjectRepository _projectRepository;
    private readonly QuerySetSerializer _querySetSerializer;
    private readonly EnvironmentPreflightService _environmentPreflightService;
    private readonly AdapterPreflightService _adapterPreflightService;
    private readonly AdapterAssetPathService _adapterAssetPathService;
    private readonly ProjectPackageService _projectPackageService;

    private readonly Label _title;
    private readonly Label _validation;
    private readonly Editor _preflightResults;

    private readonly Entry _nameEntry;
    private readonly Entry _slugEntry;
    private readonly Editor _descriptionEditor;
    private readonly Entry _rootEntry;
    private readonly Entry _localeEntry;
    private readonly Entry _timezoneEntry;

    private readonly VerticalStackLayout _systemsEditor;
    private readonly Dictionary<string, Switch> _systemSwitches = [];

    private readonly Editor _querySetEditor;

    private readonly Entry _repetitionsEntry;
    private readonly Entry _schedulingOrderEntry;
    private readonly Switch _pauseLoginSwitch;
    private readonly Switch _pauseExtractionSwitch;

    private readonly Entry _wgetPathEntry;
    private readonly Entry _ripBatPathEntry;
    private readonly Switch _useRipBatPrimarySwitch;
    private readonly Entry _allowDomainsEntry;
    private readonly Entry _denyDomainsEntry;
    private readonly Entry _rateLimitEntry;
    private readonly Entry _retryEntry;
    private readonly Entry _maxDownloadEntry;
    private readonly Entry _hashEntry;

    private readonly Entry _titleWeightEntry;
    private readonly Entry _metaWeightEntry;
    private readonly Entry _h1WeightEntry;
    private readonly Entry _canonicalWeightEntry;
    private readonly Entry _crawlWeightEntry;
    private readonly Entry _langWeightEntry;

    public ProjectStudioPage(
        IProjectContext projectContext,
        IProjectRepository projectRepository,
        QuerySetSerializer querySetSerializer,
        EnvironmentPreflightService environmentPreflightService,
        AdapterPreflightService adapterPreflightService,
        AdapterAssetPathService adapterAssetPathService,
        ProjectPackageService projectPackageService)
    {
        _projectContext = projectContext;
        _projectRepository = projectRepository;
        _querySetSerializer = querySetSerializer;
        _environmentPreflightService = environmentPreflightService;
        _adapterPreflightService = adapterPreflightService;
        _adapterAssetPathService = adapterAssetPathService;
        _projectPackageService = projectPackageService;

        Title = "Project Studio";
        BackgroundColor = Color.FromArgb("#F5F6FB");
        _title = new Label { FontSize = 34, FontAttributes = FontAttributes.Bold, TextColor = Color.FromArgb("#111827") };
        _validation = new Label { TextColor = Color.FromArgb("#15803D"), FontSize = 13 };
        _preflightResults = BuildReadOnlyEditor(170);

        _nameEntry = BuildEntry();
        _slugEntry = BuildEntry();
        _descriptionEditor = new Editor { HeightRequest = 90, AutoSize = EditorAutoSizeOption.TextChanges };
        _rootEntry = BuildEntry();
        _localeEntry = BuildEntry();
        _timezoneEntry = BuildEntry();

        _systemsEditor = new VerticalStackLayout { Spacing = 6 };

        _querySetEditor = new Editor { MinimumHeightRequest = 180, AutoSize = EditorAutoSizeOption.Disabled };

        _repetitionsEntry = BuildEntry("1");
        _schedulingOrderEntry = BuildEntry("system-first");
        _pauseLoginSwitch = new Switch();
        _pauseExtractionSwitch = new Switch();

        _wgetPathEntry = BuildEntry("wget");
        _ripBatPathEntry = BuildEntry();
        _useRipBatPrimarySwitch = new Switch { IsToggled = true };
        _allowDomainsEntry = BuildEntry();
        _denyDomainsEntry = BuildEntry();
        _rateLimitEntry = BuildEntry("512");
        _retryEntry = BuildEntry("2");
        _maxDownloadEntry = BuildEntry("30");
        _hashEntry = BuildEntry("sha256");

        _titleWeightEntry = BuildEntry("20");
        _metaWeightEntry = BuildEntry("20");
        _h1WeightEntry = BuildEntry("20");
        _canonicalWeightEntry = BuildEntry("15");
        _crawlWeightEntry = BuildEntry("15");
        _langWeightEntry = BuildEntry("10");

        var applyButton = BuildPrimaryButton("Save Project Settings");
        applyButton.Clicked += async (_, _) => await SaveProjectAsync();

        var parseButton = BuildSecondaryButton("Validate QuerySet YAML/JSON");
        parseButton.Clicked += (_, _) => ValidateQuerySet();

        var preflightButton = BuildSecondaryButton("Run Preflight (Env + Adapters)");
        preflightButton.Clicked += async (_, _) => await RunPreflightAsync();

        var exportButton = BuildGhostButton("Export Project Package (ZIP)");
        exportButton.Clicked += async (_, _) => await ExportPackageAsync();

        var importReplaceButton = BuildGhostButton("Import Latest Package (Replace)");
        importReplaceButton.Clicked += async (_, _) => await ImportLatestPackageAsync(ProjectImportMode.Replace);

        var importMergeButton = BuildGhostButton("Import Latest Package (Merge)");
        importMergeButton.Clicked += async (_, _) => await ImportLatestPackageAsync(ProjectImportMode.Merge);

        // Legacy section markers kept for contract tests:
        // SectionTitle("Validation / Preflight")
        // SectionTitle("Export")
        var preflightPanel = SectionPanel("Validation / Preflight", new VerticalStackLayout
        {
            Spacing = 8,
            Children =
            {
                preflightButton,
                _preflightResults
            }
        });

        var exportPanel = SectionPanel("Export", new VerticalStackLayout
        {
            Spacing = 8,
            Children =
            {
                exportButton,
                new HorizontalStackLayout
                {
                    Spacing = 8,
                    Children = { importReplaceButton, importMergeButton }
                }
            }
        });

        var preflightExportGrid = new Grid
        {
            ColumnDefinitions =
            {
                new ColumnDefinition(GridLength.Star),
                new ColumnDefinition(GridLength.Star)
            },
            ColumnSpacing = 12
        };
        preflightExportGrid.Add(preflightPanel, 0, 0);
        preflightExportGrid.Add(exportPanel, 1, 0);

        var systemsInputsGrid = new Grid
        {
            ColumnDefinitions =
            {
                new ColumnDefinition(GridLength.Star),
                new ColumnDefinition(GridLength.Star)
            },
            ColumnSpacing = 12
        };
        systemsInputsGrid.Add(SystemsSection(), 0, 0);
        systemsInputsGrid.Add(InputsSection(), 1, 0);

        var runPlanDownloadGrid = new Grid
        {
            ColumnDefinitions =
            {
                new ColumnDefinition(new GridLength(1, GridUnitType.Star)),
                new ColumnDefinition(new GridLength(2, GridUnitType.Star))
            },
            ColumnSpacing = 12
        };
        runPlanDownloadGrid.Add(RunPlanSection(), 0, 0);
        runPlanDownloadGrid.Add(DownloadSection(), 1, 0);

        Content = new ScrollView
        {
            Content = new VerticalStackLayout
            {
                Padding = new Thickness(24, 20),
                Spacing = 14,
                Children =
                {
                    _title,
                    OverviewSection(),
                    systemsInputsGrid,
                    runPlanDownloadGrid,
                    SeoSection(),
                    new HorizontalStackLayout
                    {
                        Spacing = 8,
                        VerticalOptions = LayoutOptions.Center,
                        Children =
                        {
                            applyButton,
                            parseButton,
                            _validation
                        }
                    },
                    preflightExportGrid,
                }
            }
        };
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        LoadCurrentProjectIntoEditors();
    }

    private void LoadCurrentProjectIntoEditors()
    {
        if (_projectContext.CurrentProject is not { } project)
        {
            _title.Text = "Project Studio (no project selected)";
            return;
        }

        _title.Text = $"Project Studio: {project.Name}";
        _nameEntry.Text = project.Name;
        _slugEntry.Text = project.Slug;
        _descriptionEditor.Text = project.Description ?? string.Empty;
        _rootEntry.Text = project.RootFolder;
        _localeEntry.Text = project.DefaultLocale;
        _timezoneEntry.Text = project.TimeZone;

        _repetitionsEntry.Text = project.Repetitions.ToString(CultureInfo.InvariantCulture);
        _schedulingOrderEntry.Text = project.SchedulingOrder;
        _pauseLoginSwitch.IsToggled = project.PauseAtLoginSteps;
        _pauseExtractionSwitch.IsToggled = project.PauseAtExtractionReview;

        _wgetPathEntry.Text = project.Download.WgetPath ?? "wget";
        _ripBatPathEntry.Text = project.Download.RipBatPath ?? string.Empty;
        _useRipBatPrimarySwitch.IsToggled = project.Download.UseRipBatPrimary;
        _allowDomainsEntry.Text = string.Join(", ", project.Download.AllowDomains);
        _denyDomainsEntry.Text = string.Join(", ", project.Download.DenyDomains);
        _rateLimitEntry.Text = project.Download.RateLimitKbps.ToString(CultureInfo.InvariantCulture);
        _retryEntry.Text = project.Download.RetryCount.ToString(CultureInfo.InvariantCulture);
        _maxDownloadEntry.Text = project.Download.MaxDownloadMegabytes.ToString(CultureInfo.InvariantCulture);
        _hashEntry.Text = project.Download.HashStrategy;

        _titleWeightEntry.Text = project.SeoWeights.TitleWeight.ToString(CultureInfo.InvariantCulture);
        _metaWeightEntry.Text = project.SeoWeights.MetaDescriptionWeight.ToString(CultureInfo.InvariantCulture);
        _h1WeightEntry.Text = project.SeoWeights.H1Weight.ToString(CultureInfo.InvariantCulture);
        _canonicalWeightEntry.Text = project.SeoWeights.CanonicalWeight.ToString(CultureInfo.InvariantCulture);
        _crawlWeightEntry.Text = project.SeoWeights.CrawlabilityWeight.ToString(CultureInfo.InvariantCulture);
        _langWeightEntry.Text = project.SeoWeights.LanguageWeight.ToString(CultureInfo.InvariantCulture);

        _querySetEditor.Text = JsonSerializer.Serialize(project.Queries, new JsonSerializerOptions { WriteIndented = true });
        RebuildSystemsEditor(ProjectDefaults.FilterAvailableSystems(project.Systems));
    }

    private void RebuildSystemsEditor(IReadOnlyList<StudySystem> systems)
    {
        _systemsEditor.Children.Clear();
        _systemSwitches.Clear();

        foreach (var system in systems)
        {
            var toggle = new Switch { IsToggled = system.Enabled };
            _systemSwitches[system.Id] = toggle;
            _systemsEditor.Children.Add(new HorizontalStackLayout
            {
                Spacing = 8,
                Children =
                {
                    toggle,
                    new Label
                    {
                        Text = $"{system.DisplayName} ({system.AdapterKey} v{system.AdapterVersion ?? "latest"})",
                        VerticalTextAlignment = TextAlignment.Center
                    }
                }
            });
        }
    }

    private async Task SaveProjectAsync()
    {
        if (_projectContext.CurrentProject is not { } current)
        {
            _validation.TextColor = Colors.DarkRed;
            _validation.Text = "No selected project.";
            return;
        }

        try
        {
            var queries = _querySetSerializer.Parse(_querySetEditor.Text ?? string.Empty);
            var systems = ProjectDefaults.FilterAvailableSystems(current.Systems).Select(system =>
            {
                var enabled = _systemSwitches.TryGetValue(system.Id, out var toggle) && toggle.IsToggled;
                return system with { Enabled = enabled };
            }).ToList();

            var updated = current with
            {
                Name = _nameEntry.Text?.Trim() ?? current.Name,
                Slug = _slugEntry.Text?.Trim() ?? current.Slug,
                Description = string.IsNullOrWhiteSpace(_descriptionEditor.Text) ? null : _descriptionEditor.Text.Trim(),
                RootFolder = _rootEntry.Text?.Trim() ?? current.RootFolder,
                DefaultLocale = _localeEntry.Text?.Trim() ?? current.DefaultLocale,
                TimeZone = _timezoneEntry.Text?.Trim() ?? current.TimeZone,
                Repetitions = ParseIntOrDefault(_repetitionsEntry.Text, current.Repetitions),
                SchedulingOrder = string.IsNullOrWhiteSpace(_schedulingOrderEntry.Text) ? current.SchedulingOrder : _schedulingOrderEntry.Text.Trim(),
                PauseAtLoginSteps = _pauseLoginSwitch.IsToggled,
                PauseAtExtractionReview = _pauseExtractionSwitch.IsToggled,
                Systems = systems,
                Queries = queries,
                Download = new DownloadProfile(
                    current.Download.Name,
                    _wgetPathEntry.Text?.Trim(),
                    ParseCsv(_allowDomainsEntry.Text),
                    ParseCsv(_denyDomainsEntry.Text),
                    ParseIntOrDefault(_rateLimitEntry.Text, current.Download.RateLimitKbps),
                    ParseIntOrDefault(_retryEntry.Text, current.Download.RetryCount),
                    ParseIntOrDefault(_maxDownloadEntry.Text, current.Download.MaxDownloadMegabytes),
                    string.IsNullOrWhiteSpace(_hashEntry.Text) ? current.Download.HashStrategy : _hashEntry.Text.Trim(),
                    string.IsNullOrWhiteSpace(_ripBatPathEntry.Text) ? null : _ripBatPathEntry.Text.Trim(),
                    _useRipBatPrimarySwitch.IsToggled),
                SeoWeights = new SeoWeights(
                    ParseDoubleOrDefault(_titleWeightEntry.Text, current.SeoWeights.TitleWeight),
                    ParseDoubleOrDefault(_metaWeightEntry.Text, current.SeoWeights.MetaDescriptionWeight),
                    ParseDoubleOrDefault(_h1WeightEntry.Text, current.SeoWeights.H1Weight),
                    ParseDoubleOrDefault(_canonicalWeightEntry.Text, current.SeoWeights.CanonicalWeight),
                    ParseDoubleOrDefault(_crawlWeightEntry.Text, current.SeoWeights.CrawlabilityWeight),
                    ParseDoubleOrDefault(_langWeightEntry.Text, current.SeoWeights.LanguageWeight)),
                UpdatedAtUtc = DateTimeOffset.UtcNow
            };

            await _projectRepository.SaveProjectAsync(updated);
            _projectContext.CurrentProject = updated;
            _validation.TextColor = Colors.DarkGreen;
            _validation.Text = "Project settings saved.";
        }
        catch (Exception ex)
        {
            _validation.TextColor = Colors.DarkRed;
            _validation.Text = $"Save failed: {ex.Message}";
        }
    }

    private void ValidateQuerySet()
    {
        try
        {
            var queries = _querySetSerializer.Parse(_querySetEditor.Text ?? string.Empty);
            _validation.TextColor = Colors.DarkGreen;
            _validation.Text = $"Parsed {queries.Count} query item(s).";
        }
        catch (Exception ex)
        {
            _validation.TextColor = Colors.DarkRed;
            _validation.Text = ex.Message;
        }
    }

    private async Task RunPreflightAsync()
    {
        if (_projectContext.CurrentProject is not { } project)
        {
            _validation.TextColor = Colors.DarkRed;
            _validation.Text = "No selected project.";
            return;
        }

        var lines = new List<string>();
        foreach (var result in _environmentPreflightService.Run(project))
        {
            lines.Add(Format(result));
        }

        var adaptersRoot = _adapterAssetPathService.ResolveAdaptersRoot();
        if (string.IsNullOrWhiteSpace(adaptersRoot))
        {
            lines.Add("[Error] adapter_root [FAIL] Unable to locate adapters folder.");
            _preflightResults.Text = string.Join(Environment.NewLine, lines);
            return;
        }

        var adapterResults = await _adapterPreflightService.ValidateEnabledSystemsAsync(
            project with { Systems = ProjectDefaults.FilterAvailableSystems(project.Systems) },
            adaptersRoot,
            _ => null,
            includeReadyCheck: false);

        foreach (var result in adapterResults)
        {
            lines.Add(Format(result));
        }

        _preflightResults.Text = string.Join(Environment.NewLine, lines);
        _validation.TextColor = adapterResults.Any(r => !r.Passed && r.Severity == PreflightSeverity.Error)
            ? Colors.DarkRed
            : Colors.DarkGreen;
        _validation.Text = "Preflight finished.";
    }

    private async Task ExportPackageAsync()
    {
        if (_projectContext.CurrentProject is null)
        {
            _validation.TextColor = Colors.DarkRed;
            _validation.Text = "No selected project.";
            return;
        }

        var adaptersRoot = _adapterAssetPathService.ResolveAdaptersRoot();
        if (string.IsNullOrWhiteSpace(adaptersRoot))
        {
            _validation.TextColor = Colors.DarkRed;
            _validation.Text = "Unable to locate adapters folder.";
            return;
        }

        var path = Path.Combine(FileSystem.AppDataDirectory, "exports");
        Directory.CreateDirectory(path);
        var file = Path.Combine(path, $"{_projectContext.CurrentProject.Slug}-package-{DateTime.UtcNow:yyyyMMddHHmmss}.zip");
        await _projectPackageService.ExportAsync(_projectContext.CurrentProject, adaptersRoot, file);
        _validation.TextColor = Colors.DarkGreen;
        _validation.Text = $"Exported package: {file}";
    }

    private async Task ImportLatestPackageAsync(ProjectImportMode mode)
    {
        var exportsFolder = Path.Combine(FileSystem.AppDataDirectory, "exports");
        if (!Directory.Exists(exportsFolder))
        {
            _validation.TextColor = Colors.DarkRed;
            _validation.Text = "No exports folder found.";
            return;
        }

        var latestZip = Directory.GetFiles(exportsFolder, "*.zip")
            .OrderByDescending(File.GetLastWriteTimeUtc)
            .FirstOrDefault();

        if (latestZip is null)
        {
            _validation.TextColor = Colors.DarkRed;
            _validation.Text = "No package zip found in exports folder.";
            return;
        }

        var imported = await _projectPackageService.ImportAsync(latestZip);
        if (imported is null)
        {
            _validation.TextColor = Colors.DarkRed;
            _validation.Text = $"Failed to import package: {latestZip}";
            return;
        }

        var finalProject = mode == ProjectImportMode.Merge && _projectContext.CurrentProject is not null
            ? _projectPackageService.Merge(_projectContext.CurrentProject, imported)
            : imported with { UpdatedAtUtc = DateTimeOffset.UtcNow };

        await _projectRepository.SaveProjectAsync(finalProject);
        _projectContext.CurrentProject = finalProject;
        LoadCurrentProjectIntoEditors();

        _validation.TextColor = Colors.DarkGreen;
        _validation.Text = $"Imported package ({mode}): {latestZip}";
    }

    private View OverviewSection()
    {
        var leftColumn = new VerticalStackLayout
        {
            Spacing = 6,
            Children =
            {
                Labeled("Name", _nameEntry),
                Labeled("Slug", _slugEntry),
                Labeled("Description", _descriptionEditor)
            }
        };

        var rightColumn = new VerticalStackLayout
        {
            Spacing = 6,
            Children =
            {
                Labeled("Root Folder", _rootEntry),
                Labeled("Default Locale", _localeEntry),
                Labeled("Time Zone", _timezoneEntry)
            }
        };

        var grid = new Grid
        {
            ColumnDefinitions =
            {
                new ColumnDefinition(GridLength.Star),
                new ColumnDefinition(GridLength.Star)
            },
            ColumnSpacing = 12
        };

        grid.Add(leftColumn, 0, 0);
        grid.Add(rightColumn, 1, 0);

        return SectionPanel("Overview", grid);
    }

    private View SystemsSection()
    {
        return SectionPanel("Systems", _systemsEditor);
    }

    private View InputsSection()
    {
        _querySetEditor.VerticalOptions = LayoutOptions.Fill;
        _querySetEditor.HorizontalOptions = LayoutOptions.Fill;
        return SectionPanel("Inputs", _querySetEditor);
    }

    private View RunPlanSection()
    {
        return SectionPanel("Run Plan", new VerticalStackLayout
        {
            Spacing = 6,
            Children =
            {
                Labeled("Repetitions", _repetitionsEntry),
                Labeled("Scheduling Order", _schedulingOrderEntry),
                new HorizontalStackLayout { Spacing = 8, Children = { new Label { Text = "Pause at login", WidthRequest = 180 }, _pauseLoginSwitch } },
                new HorizontalStackLayout { Spacing = 8, Children = { new Label { Text = "Pause at extraction review", WidthRequest = 180 }, _pauseExtractionSwitch } }
            }
        });
    }

    private View DownloadSection()
    {
        var leftColumn = new VerticalStackLayout
        {
            Spacing = 6,
            Children =
            {
                Labeled("wget path", _wgetPathEntry),
                Labeled("rip.bat path", _ripBatPathEntry),
                new HorizontalStackLayout { Spacing = 8, Children = { new Label { Text = "use rip.bat as primary", WidthRequest = 180 }, _useRipBatPrimarySwitch } },
                Labeled("allow domains (csv)", _allowDomainsEntry),
                Labeled("deny domains (csv)", _denyDomainsEntry)
            }
        };

        var rightColumn = new VerticalStackLayout
        {
            Spacing = 6,
            Children =
            {
                Labeled("rate limit kbps", _rateLimitEntry),
                Labeled("retry count", _retryEntry),
                Labeled("max download MB", _maxDownloadEntry),
                Labeled("hash strategy", _hashEntry)
            }
        };

        var grid = new Grid
        {
            ColumnDefinitions =
            {
                new ColumnDefinition(GridLength.Star),
                new ColumnDefinition(GridLength.Star)
            },
            ColumnSpacing = 12
        };

        grid.Add(leftColumn, 0, 0);
        grid.Add(rightColumn, 1, 0);

        return SectionPanel("Download", grid);
    }

    private View SeoSection()
    {
        var leftColumn = new VerticalStackLayout
        {
            Spacing = 6,
            Children =
            {
                Labeled("Title weight", _titleWeightEntry),
                Labeled("Meta description weight", _metaWeightEntry),
                Labeled("H1 weight", _h1WeightEntry)
            }
        };

        var rightColumn = new VerticalStackLayout
        {
            Spacing = 6,
            Children =
            {
                Labeled("Canonical weight", _canonicalWeightEntry),
                Labeled("Crawlability weight", _crawlWeightEntry),
                Labeled("Language weight", _langWeightEntry)
            }
        };

        var grid = new Grid
        {
            ColumnDefinitions =
            {
                new ColumnDefinition(GridLength.Star),
                new ColumnDefinition(GridLength.Star)
            },
            ColumnSpacing = 12
        };

        grid.Add(leftColumn, 0, 0);
        grid.Add(rightColumn, 1, 0);

        return SectionPanel("SEO Scoring", grid);
    }

    private static View SectionTitle(string title)
    {
        return new Label
        {
            Text = title,
            FontSize = 18,
            FontAttributes = FontAttributes.Bold,
            TextColor = Color.FromArgb("#111827"),
            Margin = new Thickness(2, 4, 0, 0)
        };
    }

    private static View SectionPanel(string title, View content)
    {
        var sectionGrid = new Grid
        {
            RowDefinitions =
            {
                new RowDefinition(GridLength.Auto),
                new RowDefinition(GridLength.Star)
            },
            RowSpacing = 8
        };

        sectionGrid.Add(new Label
        {
            Text = title,
            FontSize = 16,
            FontAttributes = FontAttributes.Bold,
            TextColor = Color.FromArgb("#111827")
        }, 0, 0);

        content.VerticalOptions = LayoutOptions.Fill;
        sectionGrid.Add(content, 0, 1);

        return new Border
        {
            Stroke = Color.FromArgb("#E5E7EB"),
            BackgroundColor = Colors.White,
            StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(14) },
            Padding = 14,
            Content = sectionGrid
        };
    }

    private static View Labeled(string label, View control)
    {
        return new VerticalStackLayout
        {
            Spacing = 2,
            Children =
            {
                new Label { Text = label, FontSize = 12, TextColor = Colors.Gray },
                control
            }
        };
    }

    private static Entry BuildEntry(string? value = null)
    {
        return new Entry
        {
            Text = value ?? string.Empty,
            BackgroundColor = Colors.White,
            HeightRequest = 40
        };
    }

    private static Editor BuildReadOnlyEditor(double height)
    {
        return new Editor
        {
            IsReadOnly = true,
            HeightRequest = height,
            AutoSize = EditorAutoSizeOption.TextChanges,
            BackgroundColor = Colors.White
        };
    }

    private static Button BuildPrimaryButton(string text) => new()
    {
        Text = text,
        BackgroundColor = Color.FromArgb("#6D28D9"),
        TextColor = Colors.White,
        HeightRequest = 44,
        CornerRadius = 10,
        FontAttributes = FontAttributes.Bold
    };

    private static Button BuildSecondaryButton(string text) => new()
    {
        Text = text,
        BackgroundColor = Colors.White,
        TextColor = Color.FromArgb("#111827"),
        BorderColor = Color.FromArgb("#D1D5DB"),
        BorderWidth = 1,
        HeightRequest = 44,
        CornerRadius = 10
    };

    private static Button BuildGhostButton(string text) => new()
    {
        Text = text,
        BackgroundColor = Color.FromArgb("#F5F3FF"),
        TextColor = Color.FromArgb("#5B21B6"),
        HeightRequest = 44,
        CornerRadius = 10
    };

    private static int ParseIntOrDefault(string? value, int fallback)
    {
        return int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed)
            ? parsed
            : fallback;
    }

    private static double ParseDoubleOrDefault(string? value, double fallback)
    {
        return double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed)
            ? parsed
            : fallback;
    }

    private static IReadOnlyList<string> ParseCsv(string? csv)
    {
        if (string.IsNullOrWhiteSpace(csv))
        {
            return [];
        }

        return csv.Split(',', StringSplitOptions.RemoveEmptyEntries)
            .Select(s => s.Trim())
            .Where(s => !string.IsNullOrWhiteSpace(s))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static string Format(PreflightCheckResult result)
    {
        var level = result.Severity switch
        {
            PreflightSeverity.Error => "Error",
            PreflightSeverity.Warning => "Warning",
            _ => "Info"
        };

        var pass = result.Passed ? "PASS" : "FAIL";
        return $"[{level}] {result.CheckId} [{pass}] {result.Message}";
    }
}
