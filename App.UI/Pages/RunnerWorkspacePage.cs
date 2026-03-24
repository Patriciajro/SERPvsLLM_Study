using App.Core.Contracts;
using App.Core.Interfaces;
using App.Core.Services;
using App.Adapters.Services;
using App.Adapters.Contracts;
using App.Diagnostics.Services;
using App.Downloader.Services;
using App.SeoAudit.Services;
using App.UI.Services;
using RoundRectangle = Microsoft.Maui.Controls.Shapes.RoundRectangle;
using System.Text.RegularExpressions;

namespace App.UI.Pages;

public sealed class RunnerWorkspacePage : ContentPage
{
    private const double CompactFontSize = 12;
    private const double CompactHeaderFontSize = 16;

    private readonly IProjectContext _projectContext;
    private readonly IRunRepository _runRepository;
    private readonly RunScheduler _runScheduler;
    private readonly IRunOrchestrator _runOrchestrator;
    private readonly AdapterAssetPathService _adapterAssetPathService;
    private readonly ProjectAdapterResolver _projectAdapterResolver;
    private readonly AdapterExecutionEngine _adapterExecutionEngine;
    private readonly AdapterStepRunner _adapterStepRunner;
    private readonly LinkExtractionService _linkExtractionService;
    private readonly StudyUrlFilterService _studyUrlFilterService;
    private readonly ExtractionValidationService _extractionValidationService;
    private readonly WgetDownloadService _wgetDownloadService;
    private readonly OfflineSeoAnalyzer _offlineSeoAnalyzer;
    private readonly ArtifactCaptureService _artifactCaptureService;
    private readonly IDiagnosticSink _diagnosticSink;
    private readonly RunCsvExportService _runCsvExportService;
    private readonly RunExcelExportService _runExcelExportService;
    private readonly RunBackfillService _runBackfillService;
    private readonly PromptBuilder _promptBuilder;

    private readonly WebView _webView;
    private readonly Label _status;
    private readonly Label _step;
    private readonly Label _jobSummary;
    private readonly Label _nextAction;
    private readonly VerticalStackLayout _systemTabs;
    private readonly VerticalStackLayout _inspector;
    private readonly CollectionView _queueView;
    private readonly CollectionView _stepView;
    private readonly Editor _outputsView;
    private readonly Editor _promptView;
    private readonly Editor _linksView;
    private readonly Editor _downloadsView;
    private readonly Editor _seoView;
    private readonly Editor _historyView;
    private readonly Editor _logsView;
    private readonly Editor _projectView;
    private readonly Button _runToggleButton;
    private readonly Button _resumeCheckpointButton;
    private readonly Button _continueButton;
    private readonly Button _captureButton;
    private readonly Button _runDownloadButton;
    private readonly Button _readyCheckButton;
    private readonly Button _exportCsvButton;
    private readonly Button _exportExcelButton;
    private readonly Picker _modePicker;
    private readonly Picker _historicalRunPicker;
    private readonly Button _refreshHistoryButton;
    private readonly Button _backfillSavedLinksButton;
    private readonly Button _backfillFeaturesButton;
    private readonly Button _backfillReplayButton;
    private readonly Button _retryFailedStepButton;
    private readonly Picker _historicalJobFilterPicker;
    private readonly Button _selectFailedJobsButton;
    private readonly Button _selectAllHistoricalJobsButton;
    private readonly Button _clearHistoricalJobSelectionButton;
    private readonly Label _historicalJobsSummary;
    private readonly VerticalStackLayout _historicalJobsList;
    private readonly Button _redoButton;
    private readonly Button _abortButton;
    private readonly Dictionary<string, Button> _systemTabButtons = new(StringComparer.OrdinalIgnoreCase);

    private IReadOnlyList<RunJob> _jobs = [];
    private RunJob? _activeJob;
    private StudySystem? _activeSystem;
    private MauiWebTabHost? _tabHost;
    private Guid? _runId;
    private string? _runPath;
    private DateTimeOffset _runStartedAtUtc;
    private string? _lastFailureReason;
    private string? _lastExtractionRaw;
    private readonly List<string> _runtimeLogs = [];
    private readonly List<HistoricalRunOption> _historicalRuns = [];
    private readonly List<HistoricalJobOption> _historicalJobOptions = [];
    private readonly HashSet<Guid> _selectedHistoricalJobIds = [];
    private bool _historicalReplayLoaded;
    private bool _isAutoRunning;
    private RunnerViewMode _viewMode = RunnerViewMode.Live;
    private Guid? _selectedHistoricalRunId;
    private readonly SemaphoreSlim _downloadWorkers = new(2, 2);
    private int _queuedDownloadJobs;
    private int _activeDownloadJobs;
    private int _completedDownloadJobs;
    private int _failedDownloadJobs;

    public RunnerWorkspacePage(
        IProjectContext projectContext,
        IRunRepository runRepository,
        RunScheduler runScheduler,
        IRunOrchestrator runOrchestrator,
        AdapterAssetPathService adapterAssetPathService,
        ProjectAdapterResolver projectAdapterResolver,
        AdapterExecutionEngine adapterExecutionEngine,
        AdapterStepRunner adapterStepRunner,
        LinkExtractionService linkExtractionService,
        StudyUrlFilterService studyUrlFilterService,
        ExtractionValidationService extractionValidationService,
        WgetDownloadService wgetDownloadService,
        OfflineSeoAnalyzer offlineSeoAnalyzer,
        ArtifactCaptureService artifactCaptureService,
        IDiagnosticSink diagnosticSink,
        RunCsvExportService runCsvExportService,
        RunExcelExportService runExcelExportService,
        RunBackfillService runBackfillService,
        PromptBuilder promptBuilder)
    {
        _projectContext = projectContext;
        _runRepository = runRepository;
        _runScheduler = runScheduler;
        _runOrchestrator = runOrchestrator;
        _adapterAssetPathService = adapterAssetPathService;
        _projectAdapterResolver = projectAdapterResolver;
        _adapterExecutionEngine = adapterExecutionEngine;
        _adapterStepRunner = adapterStepRunner;
        _linkExtractionService = linkExtractionService;
        _studyUrlFilterService = studyUrlFilterService;
        _extractionValidationService = extractionValidationService;
        _wgetDownloadService = wgetDownloadService;
        _offlineSeoAnalyzer = offlineSeoAnalyzer;
        _artifactCaptureService = artifactCaptureService;
        _diagnosticSink = diagnosticSink;
        _runCsvExportService = runCsvExportService;
        _runExcelExportService = runExcelExportService;
        _runBackfillService = runBackfillService;
        _promptBuilder = promptBuilder;

        Title = "Runner Workspace";
        BackgroundColor = Color.FromArgb("#F5F6FB");

        _status = new Label { Text = "Status: Ready", FontSize = CompactFontSize, TextColor = Color.FromArgb("#374151") };
        _step = new Label { Text = "Current step: N/A", FontSize = CompactFontSize, TextColor = Color.FromArgb("#374151") };
        _jobSummary = new Label { Text = "Queue: 0 jobs", FontSize = CompactFontSize, TextColor = Color.FromArgb("#4B5563") };
        _nextAction = new Label
        {
            Text = "Next action: Select a system tab.",
            FontSize = CompactFontSize,
            FontAttributes = FontAttributes.Bold,
            TextColor = Color.FromArgb("#1D4ED8")
        };
        _systemTabs = new VerticalStackLayout { Spacing = 6 };
        _queueView = BuildListView();
        _stepView = BuildListView();
        _outputsView = BuildReadOnlyEditor(96);
        _promptView = BuildReadOnlyEditor(120);
        _linksView = BuildReadOnlyEditor(96);
        _downloadsView = BuildReadOnlyEditor(96);
        _seoView = BuildReadOnlyEditor(96);
        _historyView = BuildReadOnlyEditor(96);
        _logsView = BuildReadOnlyEditor(120);
        _projectView = BuildReadOnlyEditor(96);

        _webView = new WebView();
        _tabHost = new MauiWebTabHost("none", _webView);

        _runToggleButton = BuildActionButton("Run", ButtonTone.Run);
        _runToggleButton.Clicked += async (_, _) => await ExecuteActionAsync("RunToggle", ToggleRunPauseAsync);
        _resumeCheckpointButton = BuildActionButton("1) Resume Checkpoint", ButtonTone.Step);
        _resumeCheckpointButton.Clicked += async (_, _) => await ExecuteActionAsync("ResumeCheckpoint", ResumeCheckpointAsync);
        _continueButton = BuildActionButton("2) Continue Step", ButtonTone.Step);
        _continueButton.Clicked += async (_, _) => await ExecuteActionAsync("ContinueStep", ContinueJobAsync);
        _captureButton = BuildActionButton("3) Capture Snapshot", ButtonTone.Step);
        _captureButton.Clicked += async (_, _) => await ExecuteActionAsync("CaptureSnapshot", CaptureSnapshotAsync);
        _runDownloadButton = BuildActionButton("4) Run Download", ButtonTone.Step);
        _runDownloadButton.Clicked += async (_, _) => await ExecuteActionAsync("RunDownload", RunDownloadAsync);
        _readyCheckButton = BuildActionButton("Ready Check", ButtonTone.Utility);
        _readyCheckButton.Clicked += async (_, _) => await ExecuteActionAsync("ReadyCheckActive", RunReadyCheckActiveAsync);
        _exportCsvButton = BuildActionButton("Export CSV", ButtonTone.Utility);
        _exportCsvButton.Clicked += async (_, _) => await ExecuteActionAsync("ExportCsv", ExportCurrentRunCsvAsync);
        _exportExcelButton = BuildActionButton("Export Results Excel", ButtonTone.Utility);
        _exportExcelButton.Clicked += async (_, _) => await ExecuteActionAsync("ExportExcel", ExportCurrentRunExcelAsync);
        _modePicker = new Picker
        {
            Title = "Mode",
            WidthRequest = 100,
            ItemsSource = Enum.GetNames<RunnerViewMode>().ToList(),
            SelectedIndex = 0
        };
        _modePicker.SelectedIndexChanged += (_, _) => OnModeChanged();
        _historicalRunPicker = new Picker
        {
            Title = "Previous run",
            WidthRequest = 340
        };
        _historicalRunPicker.SelectedIndexChanged += (_, _) => OnHistoricalRunSelected();
        _refreshHistoryButton = BuildActionButton("Refresh Runs", ButtonTone.Utility);
        _refreshHistoryButton.Clicked += async (_, _) => await ExecuteActionAsync("RefreshHistoricalRuns", RefreshHistoricalRunsAsync);
        _backfillSavedLinksButton = BuildActionButton("Backfill Saved Links", ButtonTone.Utility);
        _backfillSavedLinksButton.Clicked += async (_, _) => await ExecuteActionAsync("BackfillSavedLinks", BackfillSavedLinksAsync);
        _backfillFeaturesButton = BuildActionButton("Backfill Features", ButtonTone.Utility);
        _backfillFeaturesButton.Clicked += async (_, _) => await ExecuteActionAsync("BackfillFeaturesFromMirror", BackfillFeaturesFromMirrorAsync);
        _backfillReplayButton = BuildActionButton("Replay Selected Jobs", ButtonTone.Utility);
        _backfillReplayButton.Clicked += async (_, _) => await ExecuteActionAsync("ReplaySelectedHistoricalJobs", ReplaySelectedHistoricalJobsAsync);
        _retryFailedStepButton = BuildActionButton("Retry Failed Step", ButtonTone.Utility);
        _retryFailedStepButton.Clicked += async (_, _) => await ExecuteActionAsync("RetryFailedStep", RetryFailedStepAsync);
        _historicalJobFilterPicker = new Picker
        {
            Title = "Job filter",
            WidthRequest = 140,
            ItemsSource = new List<string> { "All", "Failed", "Completed", "Waiting", "Pending/Running" },
            SelectedIndex = 0
        };
        _historicalJobFilterPicker.SelectedIndexChanged += (_, _) => RefreshHistoricalJobList();
        _selectFailedJobsButton = BuildActionButton("Select Failed", ButtonTone.Utility);
        _selectFailedJobsButton.Clicked += (_, _) => SelectHistoricalJobs(job => job.Job.Status == RunJobStatus.Failed);
        _selectAllHistoricalJobsButton = BuildActionButton("Select All", ButtonTone.Utility);
        _selectAllHistoricalJobsButton.Clicked += (_, _) => SelectHistoricalJobs(_ => true);
        _clearHistoricalJobSelectionButton = BuildActionButton("Clear", ButtonTone.Utility);
        _clearHistoricalJobSelectionButton.Clicked += (_, _) =>
        {
            _selectedHistoricalJobIds.Clear();
            RefreshHistoricalJobList();
            UpdateActionStates();
        };
        _historicalJobsSummary = new Label
        {
            FontSize = CompactFontSize,
            TextColor = Color.FromArgb("#4B5563")
        };
        _historicalJobsList = new VerticalStackLayout { Spacing = 6 };
        _redoButton = BuildActionButton("Redo", ButtonTone.Utility);
        _redoButton.Clicked += async (_, _) => await ExecuteActionAsync("RedoStep", RedoStepAsync);
        _abortButton = BuildActionButton("Abort + Reset", ButtonTone.Danger);
        _abortButton.Clicked += async (_, _) => await ExecuteActionAsync("AbortAndReset", AbortAndResetAsync);

        _inspector = new VerticalStackLayout
        {
            Spacing = 6,
            Children =
            {
                InspectorPanel("Queue", _queueView, true),
                InspectorPanel("Run Steps", _stepView, true),
                InspectorPanel("Outputs", _outputsView, false),
                InspectorPanel("Prompt", _promptView, true),
                InspectorPanel("Links", _linksView, false),
                InspectorPanel("Downloads", _downloadsView, false),
                InspectorPanel("SEO", _seoView, false),
                InspectorPanel("Diff/History", _historyView, false),
                InspectorPanel("Historical Jobs", new VerticalStackLayout
                {
                    Spacing = 6,
                    Children =
                    {
                        new HorizontalStackLayout
                        {
                            Spacing = 6,
                            Children = { _historicalJobFilterPicker, _selectFailedJobsButton, _selectAllHistoricalJobsButton, _clearHistoricalJobSelectionButton }
                        },
                        _historicalJobsSummary,
                        new ScrollView
                        {
                            HeightRequest = 220,
                            Content = _historicalJobsList
                        }
                    }
                }, true),
                InspectorPanel("Logs", _logsView, true),
                InspectorPanel("Project", _projectView, false)
            }
        };

        var leftTabs = new ScrollView
        {
            Content = _systemTabs
        };

        var leftContent = new Grid
        {
            RowDefinitions =
            {
                new RowDefinition(GridLength.Auto),
                new RowDefinition(GridLength.Star)
            }
        };

        var leftHeader = new Label
        {
            Text = "System Tabs",
            FontAttributes = FontAttributes.Bold,
            FontSize = CompactHeaderFontSize,
            TextColor = Color.FromArgb("#111827")
        };

        var leftToggle = new Button
        {
            Text = "Hide",
            FontSize = CompactFontSize,
            Padding = new Thickness(8, 2),
            HeightRequest = 28
        };

        leftToggle.Clicked += (_, _) =>
        {
            leftTabs.IsVisible = !leftTabs.IsVisible;
            leftToggle.Text = leftTabs.IsVisible ? "Hide" : "Show";
        };

        leftContent.Add(new HorizontalStackLayout
        {
            Spacing = 8,
            Children =
            {
                leftHeader,
                leftToggle
            }
        });
        Grid.SetRow(leftHeader, 0);
        leftContent.Add(leftTabs);
        Grid.SetRow(leftTabs, 1);

        var leftPane = new Border
        {
            Padding = 10,
            Stroke = Color.FromArgb("#E5E7EB"),
            StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(14) },
            BackgroundColor = Colors.White,
            Content = leftContent
        };

        var browserBorder = new Border
        {
            Stroke = Color.FromArgb("#E5E7EB"),
            StrokeThickness = 1,
            Padding = 0,
            StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(14) },
            BackgroundColor = Colors.White,
            HorizontalOptions = LayoutOptions.Fill,
            VerticalOptions = LayoutOptions.Fill,
            Content = _webView
        };

        var centerPane = new Grid
        {
            Padding = 8,
            RowDefinitions =
            {
                new RowDefinition(GridLength.Auto),
                new RowDefinition(GridLength.Star)
            }
        };

        var centerTop = new VerticalStackLayout
        {
            Spacing = 6,
            Children =
            {
                new HorizontalStackLayout { Spacing = 8, Children = { _status, _step } },
                new HorizontalStackLayout
                {
                    Spacing = 6,
                    Children =
                    {
                        _modePicker,
                        _historicalRunPicker,
                        _refreshHistoryButton,
                        _backfillSavedLinksButton,
                        _backfillFeaturesButton,
                        _backfillReplayButton
                    }
                },
                new VerticalStackLayout
                {
                    Spacing = 4,
                    Children =
                    {
                        new HorizontalStackLayout { Spacing = 6, Children = { _runToggleButton, _resumeCheckpointButton, _continueButton, _captureButton } },
                        new HorizontalStackLayout { Spacing = 6, Children = { _runDownloadButton, _readyCheckButton, _exportCsvButton, _exportExcelButton, _retryFailedStepButton, _redoButton, _abortButton } }
                    }
                },
                _nextAction,
                _jobSummary
            }
        };

        centerPane.Add(centerTop);
        Grid.SetRow(centerTop, 0);
        centerPane.Add(browserBorder);
        Grid.SetRow(browserBorder, 1);

        var inspectorScroll = new ScrollView { Content = _inspector };
        var inspectorToggle = new Button
        {
            Text = "Hide",
            FontSize = CompactFontSize,
            Padding = new Thickness(8, 2),
            HeightRequest = 28
        };
        inspectorToggle.Clicked += (_, _) =>
        {
            inspectorScroll.IsVisible = !inspectorScroll.IsVisible;
            inspectorToggle.Text = inspectorScroll.IsVisible ? "Hide" : "Show";
        };

        var rightPane = new Grid
        {
            Padding = 8,
            RowDefinitions =
            {
                new RowDefinition(GridLength.Auto),
                new RowDefinition(GridLength.Star)
            }
        };
        rightPane.Add(new HorizontalStackLayout
        {
            Spacing = 8,
            Children =
            {
                new Label { Text = "Inspector", FontAttributes = FontAttributes.Bold, FontSize = CompactHeaderFontSize, VerticalTextAlignment = TextAlignment.Center, TextColor = Color.FromArgb("#111827") },
                inspectorToggle
            }
        });
        Grid.SetRow(inspectorToggle, 0);
        rightPane.Add(inspectorScroll);
        Grid.SetRow(inspectorScroll, 1);

        var layoutGrid = new Grid
        {
            Padding = new Thickness(8),
            ColumnDefinitions =
            {
                new ColumnDefinition(new GridLength(220)),
                new ColumnDefinition(GridLength.Star),
                new ColumnDefinition(new GridLength(320))
            },
            ColumnSpacing = 8
        };

        layoutGrid.Add(leftPane);
        Grid.SetColumn(leftPane, 0);
        Grid.SetRow(leftPane, 0);

        layoutGrid.Add(centerPane);
        Grid.SetColumn(centerPane, 1);
        Grid.SetRow(centerPane, 0);

        layoutGrid.Add(rightPane);
        Grid.SetColumn(rightPane, 2);
        Grid.SetRow(rightPane, 0);

        Content = layoutGrid;
        UpdateActionStates();
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await BuildFromProjectAsync();
        await RefreshHistoricalRunsAsync();
    }

    private async Task BuildFromProjectAsync()
    {
        if (_projectContext.CurrentProject is null)
        {
            SetStatus("No project selected. Create/open one in Project Hub.");
            return;
        }

        var project = _projectContext.CurrentProject;
        var availableSystems = ProjectDefaults.FilterAvailableSystems(project.Systems);
        var runtimeProject = project with { Systems = availableSystems };
        _historicalReplayLoaded = false;
        _jobs = _runScheduler.BuildJobs(runtimeProject);
        _jobSummary.Text = $"Queue: {_jobs.Count} jobs";
        _projectView.Text =
            $"Project: {project.Name}{Environment.NewLine}" +
            $"Slug: {project.Slug}{Environment.NewLine}" +
            $"Systems enabled: {availableSystems.Count(s => s.Enabled)}{Environment.NewLine}" +
            $"Queries: {project.Queries.Count}{Environment.NewLine}" +
            $"Repetitions: {project.Repetitions}";
        RefreshQueueInspector();

        _runId = Guid.NewGuid();
        var startedAt = DateTimeOffset.UtcNow;
        _runStartedAtUtc = startedAt;
        _runPath = ArtifactPathConventions.RunRoot(_runId.Value, startedAt);

        var runConfigJson = System.Text.Json.JsonSerializer.Serialize(runtimeProject, new System.Text.Json.JsonSerializerOptions
        {
            WriteIndented = true
        });

        await _artifactCaptureService.CaptureRunConfigAsync(_runPath, runConfigJson);
        await _runRepository.SaveRunAsync(new RunRecord(
            _runId.Value,
            project.Id,
            startedAt,
            null,
            RunJobStatus.Pending.ToString(),
            ArtifactPathConventions.RunConfig(_runPath)));

        foreach (var job in _jobs)
        {
            await _runRepository.SaveRunJobAsync(new RunJobRecord(
                job.Id,
                _runId.Value,
                job.SystemId,
                job.QueryId,
                job.Lang,
                job.Status,
                job.CurrentStepIndex,
                job.LastFailedStepIndex,
                job.LastFailedStepName,
                job.LastFailureReason));
        }
        BuildSystemTabs(runtimeProject);
        await RefreshHistoricalRunsAsync();
    }

    private void BuildSystemTabs(ProjectDefinition project)
    {
        _systemTabs.Children.Clear();
        _systemTabButtons.Clear();

        foreach (var system in project.Systems.Where(s => s.Enabled))
        {
            if (!ProjectDefaults.IsSystemAvailable(system.Id))
            {
                continue;
            }

            var button = new Button
            {
                Text = CompactSystemLabel(system),
                HorizontalOptions = LayoutOptions.Start,
                FontSize = CompactFontSize,
                HeightRequest = 34,
                CornerRadius = 8,
                Padding = new Thickness(8, 4),
                WidthRequest = 200
            };

            button.Clicked += async (_, _) =>
            {
                await LogActionReactionAsync("ActivateSystemTab", "requested", $"system={system.Id}");
                await ActivateSystemTabAsync(system);
                await LogActionReactionAsync("ActivateSystemTab", "completed", $"system={system.Id};status={_activeJob?.Status}");
            };

            _systemTabs.Children.Add(button);
            _systemTabButtons[system.Id] = button;
        }

        RefreshSystemTabVisuals();
    }

    private async Task ActivateSystemTabAsync(StudySystem system)
    {
        _activeSystem = system;
        _tabHost = new MauiWebTabHost(system.Id, _webView);
        await _tabHost.NavigateAsync(system.DefaultUrl);
        SetStatus($"Ready: {system.DisplayName}");
        AddLog($"Activated system tab: {system.DisplayName}");

        _activeJob = _jobs.FirstOrDefault(j => j.SystemId == system.Id && j.Status == RunJobStatus.Failed)
            ?? _jobs.FirstOrDefault(j => j.SystemId == system.Id && !j.IsTerminal)
            ?? _jobs.FirstOrDefault(j => j.SystemId == system.Id);
        UpdateStepLabel();
        RefreshStepInspector();
        UpdateActionStates();
        RefreshSystemTabVisuals();
    }

    private async Task ContinueJobAsync()
    {
        if (_activeJob is null)
        {
            SetStatus("No active job for current tab.");
            UpdateActionStates();
            return;
        }

        var pauseAtExtractionReview = false;
        _lastFailureReason = null;
        var result = _runOrchestrator.ContinueJob(_activeJob, pauseAtExtractionReview);
        SetStatus(result.Message);
        AddLog($"Continue: {result.Message}");
        if (result.Status != RunJobStatus.WaitingForHuman && !string.IsNullOrWhiteSpace(result.ExecutedStepName))
        {
            await ExecuteRunStepAsync(result.ExecutedStepName!, pauseAtExtractionReview);
        }
        await PersistActiveJobStateAsync(result);
        await UpdateRunLifecycleFromJobsAsync();

        if (_activeJob.Status == RunJobStatus.Completed)
        {
            SetStatus(result.Message);
        }
        else
        {
            var query = _projectContext.CurrentProject?.Queries.FirstOrDefault(q => q.Id == _activeJob.QueryId);
            if (_activeSystem is not null && query is not null)
            {
                var prompt = _promptBuilder.BuildPrompt(query, _activeSystem);
                _jobSummary.Text = $"Queue: {_jobs.Count} jobs | Active prompt: {prompt}";
            }
        }

        UpdateStepLabel();
        RefreshQueueInspector();
        RefreshStepInspector();
        RefreshSystemTabVisuals();
        await RefreshHistoryAsync();
        UpdateActionStates();
    }

    private async Task ResumeCheckpointAsync()
    {
        if (_activeJob is null)
        {
            SetStatus("No active job for current tab.");
            UpdateActionStates();
            return;
        }

        var result = _runOrchestrator.ResumeCheckpoint(_activeJob);
        SetStatus(result.Message);
        AddLog($"Resume checkpoint: {result.Message}");
        await PersistActiveJobStateAsync(result);
        await UpdateRunLifecycleFromJobsAsync();
        UpdateStepLabel();
        RefreshQueueInspector();
        RefreshStepInspector();
        RefreshSystemTabVisuals();
        await RefreshHistoryAsync();
        UpdateActionStates();
    }

    private async Task RedoStepAsync()
    {
        if (_activeJob is null)
        {
            SetStatus("No active job for current tab.");
            UpdateActionStates();
            return;
        }

        var result = _runOrchestrator.RedoStep(_activeJob);
        SetStatus(result.Message);
        AddLog($"Redo step: {result.Message}");
        await PersistActiveJobStateAsync(result);
        await UpdateRunLifecycleFromJobsAsync();
        UpdateStepLabel();
        RefreshQueueInspector();
        RefreshStepInspector();
        RefreshSystemTabVisuals();
        await RefreshHistoryAsync();
        UpdateActionStates();
    }

    private async Task RetryFailedStepAsync()
    {
        if (_activeJob is null)
        {
            SetStatus("No active job for current tab.");
            UpdateActionStates();
            return;
        }

        var result = _runOrchestrator.RetryFailedStep(_activeJob);
        SetStatus(result.Message);
        AddLog($"Retry failed step: {result.Message}");
        await PersistActiveJobStateAsync(result);
        await UpdateRunLifecycleFromJobsAsync();
        UpdateStepLabel();
        RefreshQueueInspector();
        RefreshStepInspector();
        RefreshSystemTabVisuals();
        await RefreshHistoryAsync();
        UpdateActionStates();
    }

    private async Task AbortAndResetAsync()
    {
        _isAutoRunning = false;
        _historicalReplayLoaded = false;
        UpdateRunToggleVisual();

        if (_activeJob is null)
        {
            SetStatus("No active job to abort. Resetting runner.");
            await BuildFromProjectAsync();
            UpdateActionStates();
            return;
        }

        var result = _runOrchestrator.Abort(_activeJob);
        SetStatus(result.Message);
        AddLog($"Abort: {result.Message}");
        await PersistActiveJobStateAsync(result);
        await SaveRunLifecycleAsync("Aborted", endedAtUtc: DateTimeOffset.UtcNow);
        await BuildFromProjectAsync();
        _activeJob = null;
        _activeSystem = null;
        UpdateStepLabel();
        RefreshQueueInspector();
        RefreshStepInspector();
        RefreshSystemTabVisuals();
        await RefreshHistoryAsync();
        _nextAction.Text = "Next action: Select a system tab to start again.";
        UpdateActionStates();
    }

    private async Task CaptureSnapshotAsync()
    {
        if (_tabHost is null || _activeJob is null || string.IsNullOrWhiteSpace(_runPath))
        {
            SetStatus("No active browser tab or job.");
            UpdateActionStates();
            return;
        }

        string html;
        try
        {
            html = await _tabHost.CaptureHtmlAsync();
            if (IsNullJsResult(html))
            {
                await Task.Delay(350);
                html = await _tabHost.ExecuteScriptAsync("document.body ? document.body.outerHTML : document.documentElement.outerHTML");
            }
            if (IsNullJsResult(html))
            {
                html = "<!-- capture-html-null -->";
            }
        }
        catch (Exception ex)
        {
            AddLog($"Capture HTML failed: {ex.Message}");
            MarkJobFailed($"Capture HTML failed: {ex.Message}");
            SetStatus("Capture snapshot failed: unable to capture HTML.");
            UpdateActionStates();
            return;
        }

        byte[] screenshot = [];
        try
        {
            screenshot = await _tabHost.CaptureScreenshotAsync();
        }
        catch (Exception ex)
        {
            AddLog($"Capture screenshot failed (non-fatal): {ex.Message}");
            await _diagnosticSink.WriteAsync("runner-error", $"CaptureScreenshot non-fatal: {ex.Message}");
        }
        var stepSequence = _activeJob.CurrentStep?.Sequence ?? _activeJob.CurrentStepIndex;

        await _artifactCaptureService.CaptureJobHtmlAsync(_runPath, _activeJob.Id, stepSequence, html);
        await _artifactCaptureService.CaptureJobJsonAsync(_runPath, _activeJob.Id, "step", stepSequence, System.Text.Json.JsonSerializer.Serialize(_activeJob));
        if (screenshot.Length > 0)
        {
            await _artifactCaptureService.CaptureJobScreenshotAsync(_runPath, _activeJob.Id, stepSequence, screenshot);
        }

        _outputsView.Text = html.Length > 1200 ? html[..1200] + "..." : html;
        AddLog($"Snapshot captured at step {stepSequence}.");
        SetStatus("Snapshot captured.");
        UpdateActionStates();
    }

    private async Task PersistActiveJobStateAsync(RunOrchestratorResult result)
    {
        if (_activeJob is null || _runId is null)
        {
            return;
        }

        await _runRepository.SaveRunJobAsync(new RunJobRecord(
            _activeJob.Id,
            _runId.Value,
            _activeJob.SystemId,
            _activeJob.QueryId,
            _activeJob.Lang,
            _activeJob.Status,
            _activeJob.CurrentStepIndex,
            _activeJob.LastFailedStepIndex,
            _activeJob.LastFailedStepName,
            _activeJob.LastFailureReason));

        var eventType = _activeJob.Status switch
        {
            RunJobStatus.WaitingForHuman => "CheckpointReached",
            RunJobStatus.Aborted => "JobAborted",
            RunJobStatus.Failed => "JobFailed",
            RunJobStatus.Completed => "StepCompleted",
            _ => "StepProgressed"
        };

        var payload = _activeJob.Status == RunJobStatus.Failed && !string.IsNullOrWhiteSpace(_lastFailureReason)
            ? _lastFailureReason
            : result.Message;

        await _runRepository.AddStepEventAsync(new RunStepEventRecord(
            Guid.NewGuid(),
            _activeJob.Id,
            result.ExecutedStepName ?? _activeJob.CurrentStep?.Name ?? "N/A",
            _activeJob.CurrentStep?.Sequence ?? _activeJob.CurrentStepIndex,
            eventType,
            DateTimeOffset.UtcNow,
            payload));
    }

    private async Task RunReadyCheckActiveAsync()
    {
        var project = _projectContext.CurrentProject;
        if (project is null || _activeSystem is null || _tabHost is null)
        {
            SetStatus("Ready-check requires selected project/system/tab.");
            UpdateActionStates();
            return;
        }

        var adaptersRoot = _adapterAssetPathService.ResolveAdaptersRoot();
        if (string.IsNullOrWhiteSpace(adaptersRoot))
        {
            SetStatus("Unable to locate adapters folder.");
            UpdateActionStates();
            return;
        }

        var asset = await _projectAdapterResolver.ResolveForSystemAsync(adaptersRoot, _activeSystem);
        if (asset is null)
        {
            SetStatus($"Adapter not found for {_activeSystem.DisplayName}.");
            UpdateActionStates();
            return;
        }

        var diagnostics = await _adapterExecutionEngine.ReadyCheckAsync(_tabHost, asset);
        var failures = diagnostics.Count(d =>
            d.Contains("selector not found", StringComparison.OrdinalIgnoreCase) ||
            d.Contains("script execution error", StringComparison.OrdinalIgnoreCase));

        _logsView.Text = string.Join(Environment.NewLine, diagnostics.TakeLast(30));
        AddLog($"Ready-check for {_activeSystem.DisplayName}: {failures} issue(s).");
        _jobSummary.Text = $"Queue: {_jobs.Count} jobs | Ready-check issues: {failures}";
        SetStatus($"Ready-check finished for {_activeSystem.DisplayName}.");
        UpdateActionStates();
    }

    private async Task RunDownloadAsync()
    {
        var project = _projectContext.CurrentProject;
        if (project is null || _activeSystem is null || _activeJob is null || _tabHost is null || _runId is null || string.IsNullOrWhiteSpace(_runPath))
        {
            SetStatus("Download requires selected project/system/job/tab.");
            UpdateActionStates();
            return;
        }

        var adaptersRoot = _adapterAssetPathService.ResolveAdaptersRoot();
        if (string.IsNullOrWhiteSpace(adaptersRoot))
        {
            SetStatus("Unable to locate adapters folder.");
            UpdateActionStates();
            return;
        }

        var asset = await _projectAdapterResolver.ResolveForSystemAsync(adaptersRoot, _activeSystem);
        if (asset is null)
        {
            SetStatus($"Adapter not found for {_activeSystem.DisplayName}.");
            UpdateActionStates();
            return;
        }

        var query = project.Queries.FirstOrDefault(q => q.Id == _activeJob.QueryId);
        var configuredSerpPages = _activeSystem.Type == SystemType.Serp ? Math.Max(1, query?.SerpPages ?? 1) : 1;
        var expectedMinLinks = Math.Max(0, asset.Extraction.ExpectedMinLinks);
        var maxAutoTopUpPages = _activeSystem.Type == SystemType.Serp
            ? GetAutoTopUpPageCap(_activeSystem.Id)
            : 0;
        var maxSerpPages = configuredSerpPages + maxAutoTopUpPages;
        var plannedSerpPages = configuredSerpPages;
        var allExtracted = new List<(string Url, int PageNumber, int PagePosition)>();
        var serpPaginationExhausted = false;
        string? lastRaw = null;

        for (var page = 1; page <= plannedSerpPages; page++)
        {
            await WaitForExtractionSurfaceAsync(asset);
            await CapturePreExtractionDomAsync(asset, page);
            var extractionRaw = await ExtractCurrentPageLinksWithFallbackAsync(asset);
            _lastExtractionRaw = extractionRaw;
            lastRaw = extractionRaw;
            var pageLinks = ParseExtractedLinks(extractionRaw);
            allExtracted.AddRange(pageLinks.Select((url, index) => (url, page, index + 1)));
            AddLog($"Extraction page {page}/{plannedSerpPages}: {pageLinks.Count} links.");
            AddLog($"Extraction page {page}/{plannedSerpPages} raw length: {extractionRaw?.Length ?? 0}");
            var extractionStep = _activeJob.CurrentStep?.Sequence ?? _activeJob.CurrentStepIndex;
            await _artifactCaptureService.CaptureJobJsonAsync(
                _runPath,
                _activeJob.Id,
                $"extraction-raw-page-{page}",
                extractionStep,
                System.Text.Json.JsonSerializer.Serialize(new
                {
                    page,
                    raw = extractionRaw,
                    links_found = pageLinks.Count,
                    at_utc = DateTimeOffset.UtcNow
                }));

            // For SERPs, if we're below required minimum after filtering, automatically
            // extend pagination by a small capped amount before validating.
            if (_activeSystem.Type == SystemType.Serp &&
                expectedMinLinks > 0 &&
                page == plannedSerpPages &&
                plannedSerpPages < maxSerpPages)
            {
                var interimFiltered = FilterResultLinksForSystem(allExtracted.Select(x => x.Url), _activeSystem.Id);
                interimFiltered = ApplySerpLinkHeuristics(interimFiltered, _activeSystem.Id);
                if (interimFiltered.Count < expectedMinLinks)
                {
                    var remaining = expectedMinLinks - interimFiltered.Count;
                    var avgPerPage = Math.Max(1, (int)Math.Ceiling((double)Math.Max(1, interimFiltered.Count) / page));
                    var pagesNeeded = Math.Max(1, (int)Math.Ceiling((double)remaining / avgPerPage));
                    var room = Math.Max(0, maxSerpPages - plannedSerpPages);
                    var extraPages = Math.Min(room, pagesNeeded);
                    plannedSerpPages += extraPages;
                    AddLog(
                        $"Auto top-up pagination: {interimFiltered.Count}/{expectedMinLinks} links after page {page}. " +
                        $"Observed avg/page={avgPerPage}; extending by {extraPages} to page {plannedSerpPages}.");
                }
            }

            if (page < plannedSerpPages)
            {
                var moved = await MoveToNextSerpPageAsync(asset);
                AddLog(moved
                    ? $"Moved to SERP page {page + 1}."
                    : $"Could not move to SERP page {page + 1}; stopping multi-page extraction.");
                if (!moved)
                {
                    serpPaginationExhausted = true;
                    plannedSerpPages = page;
                    break;
                }

                await Task.Delay(500);
            }
        }

        _outputsView.Text = lastRaw ?? string.Empty;
        var sourceContext = _activeSystem.Type == SystemType.Serp ? "serp-result" : "response-body";
        var candidates = allExtracted.Select((item, index) =>
            new CandidateExtractedUrl(item.Url, sourceContext, index, null, _activeSystem.Id)).ToList();
        var accepted = _studyUrlFilterService.FilterAcceptedUrls(candidates, _activeSystem.Id);
        var rejected = _studyUrlFilterService.FilterRejectedUrls(candidates, _activeSystem.Id);
        var normalized = _linkExtractionService.DistinctHttpLinks(accepted.Select(url =>
            new ExtractionLink(url.CanonicalUrl, _activeSystem.Id, _activeJob.QueryId, _activeJob.Lang)));
        var observations = BuildObservedUrlRecords(allExtracted, accepted, _runId.Value, _activeJob.Id, _activeSystem, _activeJob, DateTimeOffset.UtcNow);
        _linksView.Text = string.Join(Environment.NewLine, normalized.Take(50));

        var validation = _extractionValidationService.Validate(
            normalized.Count,
            asset.Extraction.ExpectedMinLinks,
            query?.TargetResults ?? 0);

        if (!validation.Passed)
        {
            var message = validation.Message;
            await _runRepository.AddStepEventAsync(new RunStepEventRecord(
                Guid.NewGuid(),
                _activeJob.Id,
                _activeJob.CurrentStep?.Name ?? "extract",
                _activeJob.CurrentStep?.Sequence ?? _activeJob.CurrentStepIndex,
                "ExtractionValidationFailed",
                DateTimeOffset.UtcNow,
                message));
            _downloadsView.Text = message;
            if (!string.IsNullOrWhiteSpace(lastRaw))
            {
                var preview = lastRaw.Length > 300 ? lastRaw[..300] + "..." : lastRaw;
                _outputsView.Text = preview;
            }
            _downloadsView.Text += Environment.NewLine +
                                   "Recommended operator actions:" + Environment.NewLine +
                                   "1) Click Ready Check to inspect selector availability." + Environment.NewLine +
                                   "2) Click Redo then Continue Step to retry after page settles." + Environment.NewLine +
                                   "3) If persistent, update adapter selectors/scripts for this system.";
            AddLog(message);
            if (_activeSystem.Type == SystemType.Llm && normalized.Count > 0)
            {
                var warning =
                    $"{message} LLM mode will continue with available links ({normalized.Count}) for manual review.";
                AddLog(warning);
                SetStatus(warning);
            }
            else if (_activeSystem.Type == SystemType.Serp &&
                     string.Equals(_activeSystem.Id, "bing", StringComparison.OrdinalIgnoreCase) &&
                     normalized.Count >= Math.Max(1, validation.RequiredMinimum - 1))
            {
                var warning =
                    $"{message} Bing near-threshold acceptance enabled; continuing with {normalized.Count} links.";
                AddLog(warning);
                _downloadsView.Text += Environment.NewLine + warning;
                SetStatus(warning);
            }
            else if (_activeSystem.Type == SystemType.Serp && serpPaginationExhausted && normalized.Count > 0)
            {
                var warning =
                    $"{message} SERP pagination is exhausted; continuing with available links ({normalized.Count}).";
                AddLog(warning);
                _downloadsView.Text += Environment.NewLine + warning;
                SetStatus(warning);
            }
            else
            {
                MarkJobFailed(message, lastRaw);
                SetStatus(message);
                await RefreshHistoryAsync();
                UpdateActionStates();
                return;
            }
        }

        if (normalized.Count == 0)
        {
            AddLog("Download requested but no HTTP links were extracted.");
            MarkJobFailed("No HTTP links extracted for download.", lastRaw);
            _downloadsView.Text =
                "No HTTP links extracted for download." + Environment.NewLine +
                "Recommended operator actions:" + Environment.NewLine +
                "1) Click Ready Check to validate selectors on this page." + Environment.NewLine +
                "2) If page has visible results, click Redo then Continue Step once." + Environment.NewLine +
                "3) If still failing, calibrate this system adapter selectors/scripts in Project Studio.";
            SetStatus("No HTTP links extracted for download.");
            UpdateActionStates();
            return;
        }

        foreach (var observation in observations)
        {
            await _runRepository.SaveUrlObservationAsync(observation);
        }
        foreach (var rejectedUrl in rejected)
        {
            await _runRepository.SaveRejectedUrlObservationAsync(new RejectedUrlObservationRecord(
                Guid.NewGuid(),
                _runId.Value,
                _activeJob.Id,
                _activeSystem.Id,
                _activeJob.QueryId,
                _activeJob.Lang,
                rejectedUrl.RawUrl,
                rejectedUrl.CanonicalUrl,
                rejectedUrl.Domain,
                rejectedUrl.RejectionCategory,
                rejectedUrl.RejectionReason,
                rejectedUrl.SourceContext,
                DateTimeOffset.UtcNow));
        }

        var stepSequence = _activeJob.CurrentStep?.Sequence ?? _activeJob.CurrentStepIndex;
        var context = new DownloadWorkItem(
            _runId.Value,
            _runPath,
            _activeJob.Id,
            _activeJob.CurrentStep?.Name ?? "download",
            stepSequence,
            normalized.ToList(),
            query?.BaseQuery,
            project.Download,
            project.SeoWeights);
        QueueDownloadWork(context);
        _downloadsView.Text =
            $"Queued background download for job {_activeJob.Id:N}{Environment.NewLine}" +
            $"URLs: {context.Urls.Count}{Environment.NewLine}" +
            $"Queued: {_queuedDownloadJobs} | Active: {_activeDownloadJobs}";
        SetStatus("Download queued in background.");
        UpdateActionStates();
    }

    private async Task CapturePreExtractionDomAsync(SystemAdapterAsset asset, int page)
    {
        if (_tabHost is null || _activeJob is null || string.IsNullOrWhiteSpace(_runPath))
        {
            return;
        }

        var stepSequence = _activeJob.CurrentStep?.Sequence ?? _activeJob.CurrentStepIndex;
        string html;
        try
        {
            html = await _tabHost.CaptureHtmlAsync();
            if (IsNullJsResult(html))
            {
                await Task.Delay(250);
                html = await _tabHost.ExecuteScriptAsync("document.documentElement ? document.documentElement.outerHTML : (document.body ? document.body.outerHTML : '')");
            }
            if (IsNullJsResult(html))
            {
                html = "<!-- pre-extraction-dom-null -->";
            }
        }
        catch (Exception ex)
        {
            AddLog($"Pre-extraction DOM capture failed (page {page}): {ex.Message}");
            return;
        }

        var htmlPath = await _artifactCaptureService.CaptureJobHtmlAsync(_runPath, _activeJob.Id, stepSequence, html);

        var locationRaw = await _tabHost.ExecuteScriptAsync("location.href");
        var titleRaw = await _tabHost.ExecuteScriptAsync("document.title");
        var readyStateRaw = await _tabHost.ExecuteScriptAsync("document.readyState");
        var metadata = new
        {
            page,
            captured_at_utc = DateTimeOffset.UtcNow,
            system_id = asset.SystemId,
            adapter_id = asset.AdapterId,
            adapter_version = asset.Version,
            extraction_result_container_selector = asset.Extraction.ResultContainerSelector,
            extraction_link_selector = asset.Extraction.LinkSelector,
            extraction_next_page_selector = asset.Extraction.NextPageSelector,
            location = TryUnwrapJsString(locationRaw) ?? locationRaw,
            title = TryUnwrapJsString(titleRaw) ?? titleRaw,
            ready_state = TryUnwrapJsString(readyStateRaw) ?? readyStateRaw,
            html_artifact_path = htmlPath,
            html_length = html?.Length ?? 0
        };

        await _artifactCaptureService.CaptureJobJsonAsync(
            _runPath,
            _activeJob.Id,
            $"dom-pre-extraction-page-{page}",
            stepSequence,
            System.Text.Json.JsonSerializer.Serialize(metadata));

        AddLog($"Captured pre-extraction DOM for page {page}.");
    }

    private async Task<string> ExtractCurrentPageLinksAsync(SystemAdapterAsset asset)
    {
        var extractionScript = _adapterExecutionEngine.BuildExtractionScript(asset);
        return await _tabHost!.ExecuteScriptAsync(extractionScript);
    }

    private async Task<string> ExtractCurrentPageLinksWithFallbackAsync(SystemAdapterAsset asset)
    {
        var raw = await ExtractCurrentPageLinksAsync(asset);
        var parsed = ParseExtractedLinks(raw);
        if (parsed.Count > 0)
        {
            return raw;
        }

        // Retry once after short wait for lazy-rendered SERP DOM.
        await Task.Delay(700);
        raw = await ExtractCurrentPageLinksAsync(asset);
        parsed = ParseExtractedLinks(raw);
        if (parsed.Count > 0)
        {
            return raw;
        }

        // Generic fallback extraction for DOM variants not covered by adapter selectors.
        var fallbackRaw = await _tabHost!.ExecuteScriptAsync(
            "(() => {" +
            " const anchors = [...document.querySelectorAll('a[href]')];" +
            " const links = anchors.map(a => a.href).filter(Boolean).map(h => {" +
            "   try {" +
            "     const u = new URL(h, location.href);" +
            "     if (u.hostname.includes('google.') && u.pathname === '/url') return u.searchParams.get('q') || '';" +
            "     if (u.hostname.includes('google.') && (u.pathname.startsWith('/search') || u.pathname.startsWith('/preferences'))) return '';" +
            "     return u.href;" +
            "   } catch { return ''; }" +
            " }).filter(h => /^https?:\\/\\//i.test(h));" +
            " return JSON.stringify({ links:[...new Set(links)] });" +
            "})();");
        var fallbackParsed = ParseExtractedLinks(fallbackRaw);
        AddLog($"Fallback extraction links: {fallbackParsed.Count}");
        if (fallbackParsed.Count > 0)
        {
            return fallbackRaw;
        }

        // Last-resort fallback: capture full DOM HTML and extract href links from markup.
        var htmlRaw = await _tabHost!.CaptureHtmlAsync();
        var htmlLinks = ExtractLinksFromHtml(htmlRaw);
        AddLog($"HTML extraction fallback links: {htmlLinks.Count}");
        return System.Text.Json.JsonSerializer.Serialize(new { links = htmlLinks });
    }

    private async Task WaitForExtractionSurfaceAsync(SystemAdapterAsset asset)
    {
        if (_tabHost is null)
        {
            return;
        }

        var selectors = string.IsNullOrWhiteSpace(asset.Extraction.ResultContainerSelector)
            ? "main,#search,#rso,#b_results,#web,#links"
            : asset.Extraction.ResultContainerSelector;
        var escaped = EscapeForScript(selectors);

        for (var i = 0; i < 8; i++)
        {
            var present = await _tabHost.ExecuteScriptAsync(
                "(() => {" +
                $" const selectors = '{escaped}'.split(',').map(s => s.trim()).filter(Boolean);" +
                " for (const sel of selectors) { if (document.querySelector(sel)) return 'ready'; }" +
                " return 'waiting';" +
                "})();");
            if (present.Contains("ready", StringComparison.OrdinalIgnoreCase))
            {
                if (string.Equals(_activeSystem?.Id, "gemini", StringComparison.OrdinalIgnoreCase))
                {
                    await WaitForGeminiResponseSettledAsync();
                }
                else if (string.Equals(_activeSystem?.Id, "chatgpt", StringComparison.OrdinalIgnoreCase))
                {
                    await WaitForChatGptResponseSettledAsync();
                }
                else if (string.Equals(_activeSystem?.Id, "claude", StringComparison.OrdinalIgnoreCase))
                {
                    await WaitForClaudeResponseSettledAsync();
                }
                else if (string.Equals(_activeSystem?.Id, "grok", StringComparison.OrdinalIgnoreCase))
                {
                    await WaitForGrokResponseSettledAsync();
                }
                return;
            }

            await Task.Delay(350);
        }

    }

    private async Task WaitForClaudeResponseSettledAsync()
    {
        if (_tabHost is null)
        {
            return;
        }

        var stableTicks = 0;
        var lastSignature = string.Empty;
        for (var i = 0; i < 90; i++) // ~54s max
        {
            var raw = await _tabHost.ExecuteScriptAsync(
                "(() => {" +
                " const turns = [...document.querySelectorAll(\"div[data-testid='assistant-turn'], article[data-testid*='conversation-turn'], [data-is-streaming]\")];" +
                " const streamFlags = [...document.querySelectorAll(\"[data-is-streaming], [aria-busy='true']\")].map(n => (n.getAttribute('data-is-streaming') || n.getAttribute('aria-busy') || '').toLowerCase());" +
                " const busy = streamFlags.some(v => v === 'true');" +
                " const root = turns.length > 0 ? turns[turns.length - 1] : document.body;" +
                " const links = root ? root.querySelectorAll('a[href]').length : 0;" +
                " const textLen = root ? (root.innerText || '').length : 0;" +
                " return JSON.stringify({ busy, links, textLen, turns: turns.length });" +
                "})();");

            var unwrapped = TryUnwrapJsString(raw) ?? raw;
            var busy = unwrapped.Contains("\"busy\":true", StringComparison.OrdinalIgnoreCase);

            var links = 0;
            var textLen = 0;
            try
            {
                using var doc = System.Text.Json.JsonDocument.Parse(unwrapped);
                if (doc.RootElement.TryGetProperty("links", out var linksProp) && linksProp.ValueKind == System.Text.Json.JsonValueKind.Number)
                {
                    links = linksProp.GetInt32();
                }

                if (doc.RootElement.TryGetProperty("textLen", out var textProp) && textProp.ValueKind == System.Text.Json.JsonValueKind.Number)
                {
                    textLen = textProp.GetInt32();
                }
            }
            catch
            {
                // best effort wait; continue polling
            }

            var signature = $"{links}:{textLen}";
            if (!busy && (links > 0 || textLen > 200))
            {
                if (signature.Equals(lastSignature, StringComparison.Ordinal))
                {
                    stableTicks++;
                }
                else
                {
                    stableTicks = 1;
                    lastSignature = signature;
                }

                if (stableTicks >= 3)
                {
                    AddLog($"Claude response settled: links={links}, textLen={textLen}, polls={i + 1}.");
                    return;
                }
            }
            else
            {
                stableTicks = 0;
                lastSignature = signature;
            }

            await Task.Delay(600);
        }

        AddLog("Claude response wait timed out; proceeding with current DOM snapshot.");
    }

    private async Task WaitForGrokResponseSettledAsync()
    {
        if (_tabHost is null)
        {
            return;
        }

        var stableTicks = 0;
        var lastSignature = string.Empty;
        for (var i = 0; i < 90; i++) // ~54s max
        {
            var raw = await _tabHost.ExecuteScriptAsync(
                "(() => {" +
                " const responses = [...document.querySelectorAll(\"div.response-content-markdown\")];" +
                " const root = responses.length > 0 ? responses[responses.length - 1] : document.body;" +
                " const links = root ? root.querySelectorAll('a[href]').length : 0;" +
                " const textLen = root ? (root.innerText || '').length : 0;" +
                " const tc = document.querySelector('div.thinking-container');" +
                " const tcText = (tc?.innerText || '').trim().toLowerCase();" +
                " const thoughtCompleted = tcText.includes('thought for') || tcText.includes('pensou por');" +
                " const busySignals = !!document.querySelector('.animate-pulse, [data-testid*=\"typing\"], [aria-busy=\"true\"]');" +
                " const activeThinkingText = tcText.includes('thinking') || tcText.includes('pensando') || tcText.includes('searching') || tcText.includes('pesquisando');" +
                " const thinking = busySignals || (!!tcText && activeThinkingText && !thoughtCompleted);" +
                " return JSON.stringify({ thinking, links, textLen, thoughtCompleted, tcText });" +
                "})();");

            var unwrapped = TryUnwrapJsString(raw) ?? raw;
            var thinking = unwrapped.Contains("\"thinking\":true", StringComparison.OrdinalIgnoreCase);

            var links = 0;
            var textLen = 0;
            try
            {
                using var doc = System.Text.Json.JsonDocument.Parse(unwrapped);
                if (doc.RootElement.TryGetProperty("links", out var linksProp) && linksProp.ValueKind == System.Text.Json.JsonValueKind.Number)
                {
                    links = linksProp.GetInt32();
                }

                if (doc.RootElement.TryGetProperty("textLen", out var textProp) && textProp.ValueKind == System.Text.Json.JsonValueKind.Number)
                {
                    textLen = textProp.GetInt32();
                }
            }
            catch
            {
                // best effort wait; continue polling
            }

            var signature = $"{links}:{textLen}";
            if (!thinking && (links > 0 || textLen > 200))
            {
                if (signature.Equals(lastSignature, StringComparison.Ordinal))
                {
                    stableTicks++;
                }
                else
                {
                    stableTicks = 1;
                    lastSignature = signature;
                }

                if (stableTicks >= 3)
                {
                    AddLog($"Grok response settled: links={links}, textLen={textLen}, polls={i + 1}.");
                    return;
                }
            }
            else
            {
                stableTicks = 0;
                lastSignature = signature;
            }

            await Task.Delay(600);
        }

        AddLog("Grok response wait timed out; proceeding with current DOM snapshot.");
    }

    private async Task WaitForGeminiResponseSettledAsync()
    {
        if (_tabHost is null)
        {
            return;
        }

        var stableTicks = 0;
        var lastSignature = string.Empty;
        for (var i = 0; i < 90; i++) // ~54s max
        {
            var raw = await _tabHost.ExecuteScriptAsync(
                "(() => {" +
                " const root = document.querySelector('structured-content-container, message-content, .model-response-text') || document.body;" +
                " const busyNode = root ? root.querySelector('[aria-busy=\"true\"]') : null;" +
                " const busy = !!busyNode;" +
                " const links = root ? root.querySelectorAll('a[href]').length : 0;" +
                " const textLen = root ? (root.innerText || '').length : 0;" +
                " const processingVisible = !!document.querySelector('structured-content-container.processing-state-visible, .processing-state-visible');" +
                " return JSON.stringify({ busy, links, textLen, processingVisible });" +
                "})();");

            var unwrapped = TryUnwrapJsString(raw) ?? raw;
            var busy = unwrapped.Contains("\"busy\":true", StringComparison.OrdinalIgnoreCase);

            var links = 0;
            var textLen = 0;
            try
            {
                using var doc = System.Text.Json.JsonDocument.Parse(unwrapped);
                if (doc.RootElement.TryGetProperty("links", out var linksProp) && linksProp.ValueKind == System.Text.Json.JsonValueKind.Number)
                {
                    links = linksProp.GetInt32();
                }

                if (doc.RootElement.TryGetProperty("textLen", out var textProp) && textProp.ValueKind == System.Text.Json.JsonValueKind.Number)
                {
                    textLen = textProp.GetInt32();
                }
            }
            catch
            {
                // best effort wait; continue polling
            }

            var signature = $"{links}:{textLen}";
            if (!busy && (links > 0 || textLen > 200))
            {
                if (signature.Equals(lastSignature, StringComparison.Ordinal))
                {
                    stableTicks++;
                }
                else
                {
                    stableTicks = 1;
                    lastSignature = signature;
                }

                if (stableTicks >= 3)
                {
                    AddLog($"Gemini response settled: links={links}, textLen={textLen}, polls={i + 1}.");
                    return;
                }
            }
            else
            {
                stableTicks = 0;
                lastSignature = signature;
            }

            await Task.Delay(600);
        }

        AddLog("Gemini response wait timed out; proceeding with current DOM snapshot.");
    }

    private async Task EnsureBingSearchResultsContextAsync(string prompt)
    {
        if (_tabHost is null)
        {
            return;
        }

        for (var i = 0; i < 8; i++)
        {
            var locationRaw = await _tabHost.ExecuteScriptAsync("location.href");
            var location = TryUnwrapJsString(locationRaw) ?? locationRaw;
            if (IsBingSerpUrl(location))
            {
                return;
            }

            await Task.Delay(300);
        }

        var query = Uri.EscapeDataString(prompt ?? string.Empty);
        var forceUrl = $"https://www.bing.com/search?q={query}";
        AddLog($"Bing remained off-SERP after submit. Forcing navigation: {forceUrl}");
        await _tabHost.NavigateAsync(forceUrl);
    }

    private static bool IsBingSerpUrl(string? rawUrl)
    {
        if (string.IsNullOrWhiteSpace(rawUrl) || !Uri.TryCreate(rawUrl, UriKind.Absolute, out var uri))
        {
            return false;
        }

        if (!uri.Host.Contains("bing.com", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (!uri.AbsolutePath.Contains("/search", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return !string.IsNullOrWhiteSpace(GetQueryParam(uri, "q"));
    }

    private async Task EnsureYahooSearchResultsContextAsync(string prompt)
    {
        if (_tabHost is null)
        {
            return;
        }

        for (var i = 0; i < 8; i++)
        {
            var locationRaw = await _tabHost.ExecuteScriptAsync("location.href");
            var location = TryUnwrapJsString(locationRaw) ?? locationRaw;
            if (IsYahooSerpUrl(location))
            {
                return;
            }

            await Task.Delay(300);
        }

        var query = Uri.EscapeDataString(prompt ?? string.Empty);
        var forceUrl = $"https://search.yahoo.com/search?p={query}";
        AddLog($"Yahoo remained off-SERP after submit. Forcing navigation: {forceUrl}");
        await _tabHost.NavigateAsync(forceUrl);
    }

    private async Task EnsureChatGptSearchEnabledAsync()
    {
        if (_tabHost is null)
        {
            return;
        }

        try
        {
            var toggleResult = await _tabHost.ExecuteScriptAsync(
                "(() => {" +
                " const button = document.querySelector(\"button[data-testid='composer-button-search']\");" +
                " if (!button) return 'search-toggle-not-found';" +
                " const pressed = (button.getAttribute('aria-pressed') || '').toLowerCase();" +
                " if (pressed === 'true') return 'search-already-enabled';" +
                " button.click();" +
                " return 'search-enabled-clicked';" +
                "})();");
            AddLog($"ChatGPT search toggle result: {toggleResult}");

            await Task.Delay(200);
        }
        catch (Exception ex)
        {
            AddLog($"ChatGPT search toggle failed (continuing): {ex.Message}");
            await _diagnosticSink.WriteAsync("chatgpt-search-toggle-error", ex.ToString());
        }
    }

    private async Task WaitForChatGptResponseSettledAsync()
    {
        if (_tabHost is null)
        {
            return;
        }

        var stableTicks = 0;
        var lastSignature = string.Empty;
        for (var i = 0; i < 75; i++) // ~45s max
        {
            var raw = await _tabHost.ExecuteScriptAsync(
                "(() => {" +
                " const turns = [...document.querySelectorAll(\"article[data-turn='assistant'], article[data-testid^='conversation-turn'], div[data-message-author-role='assistant']\")];" +
                " const last = turns.length ? turns[turns.length - 1] : null;" +
                " const busy = !!document.querySelector(\"[aria-busy='true']\");" +
                " const links = last ? last.querySelectorAll(\"a[href]\").length : 0;" +
                " const textLen = last ? (last.innerText || '').length : 0;" +
                " return JSON.stringify({ busy, links, textLen, turns: turns.length });" +
                "})();");

            var unwrapped = TryUnwrapJsString(raw) ?? raw;
            var busy = unwrapped.Contains("\"busy\":true", StringComparison.OrdinalIgnoreCase);
            var links = 0;
            var textLen = 0;
            try
            {
                using var doc = System.Text.Json.JsonDocument.Parse(unwrapped);
                if (doc.RootElement.TryGetProperty("links", out var l) && l.ValueKind == System.Text.Json.JsonValueKind.Number)
                {
                    links = l.GetInt32();
                }

                if (doc.RootElement.TryGetProperty("textLen", out var t) && t.ValueKind == System.Text.Json.JsonValueKind.Number)
                {
                    textLen = t.GetInt32();
                }
            }
            catch
            {
                // best effort
            }

            var signature = $"{links}:{textLen}";
            if (!busy && (links > 0 || textLen > 200))
            {
                if (signature.Equals(lastSignature, StringComparison.Ordinal))
                {
                    stableTicks++;
                }
                else
                {
                    stableTicks = 1;
                    lastSignature = signature;
                }

                if (stableTicks >= 3)
                {
                    AddLog($"ChatGPT response settled: links={links}, textLen={textLen}, polls={i + 1}.");
                    return;
                }
            }
            else
            {
                stableTicks = 0;
                lastSignature = signature;
            }

            await Task.Delay(600);
        }

        AddLog("ChatGPT response wait timed out; proceeding with current DOM snapshot.");
    }

    private async Task<string> EnsureChatGptPromptInputAsync(string prompt)
    {
        if (_tabHost is null)
        {
            return "chatgpt-input-no-tabhost";
        }

        try
        {
            var escaped = EscapeForScript(prompt);
            var result = await _tabHost.ExecuteScriptAsync(
                "(() => {" +
                $" const value = '{escaped}';" +
                " const selectors = [" +
                "  \"#prompt-textarea[contenteditable='true']\"," +
                "  \"div#prompt-textarea[contenteditable='true']\"," +
                "  \"main div.ProseMirror[contenteditable='true']\"," +
                "  \"textarea[data-testid='prompt-textarea']\"," +
                "  \"textarea#prompt-textarea\"" +
                " ];" +
                " const isVisible = (el) => {" +
                "   if (!el) return false;" +
                "   if (el.hidden || el.disabled) return false;" +
                "   const style = window.getComputedStyle(el);" +
                "   if (style.display === 'none' || style.visibility === 'hidden' || style.opacity === '0') return false;" +
                "   const r = el.getBoundingClientRect();" +
                "   return r.width > 40 && r.height > 20;" +
                " };" +
                " const target = selectors.flatMap(s => [...document.querySelectorAll(s)].map(n => ({ s, n }))).find(x => isVisible(x.n));" +
                " if (!target) return 'chatgpt-input-target-not-found';" +
                " const el = target.n;" +
                " try { el.click(); } catch {}" +
                " el.focus();" +
                " if (el.isContentEditable) {" +
                "   el.innerHTML = '';" +
                "   const p = document.createElement('p');" +
                "   p.textContent = value;" +
                "   el.appendChild(p);" +
                " } else {" +
                "   const proto = Object.getPrototypeOf(el);" +
                "   const desc = Object.getOwnPropertyDescriptor(proto, 'value') || Object.getOwnPropertyDescriptor(HTMLTextAreaElement.prototype, 'value');" +
                "   if (desc && typeof desc.set === 'function') desc.set.call(el, value);" +
                "   else el.value = value;" +
                " }" +
                " try { el.dispatchEvent(new InputEvent('beforeinput', { bubbles: true, cancelable: true, inputType: 'insertText', data: value })); } catch {}" +
                " el.dispatchEvent(new Event('input', { bubbles: true }));" +
                " el.dispatchEvent(new Event('change', { bubbles: true }));" +
                " const len = el.isContentEditable ? (el.innerText || el.textContent || '').length : (el.value || '').length;" +
                " return 'chatgpt-input-typed:' + len + ':selector=' + target.s;" +
                "})();");
            AddLog($"ChatGPT prompt input guard result: {result}");
            return result;
        }
        catch (Exception ex)
        {
            AddLog($"ChatGPT prompt input guard failed: {ex.Message}");
            await _diagnosticSink.WriteAsync("chatgpt-input-guard-error", ex.ToString());
            return "chatgpt-input-guard-error";
        }
    }

    private async Task<string> EnsureGrokSubmitAsync()
    {
        if (_tabHost is null)
        {
            return "grok-submit-no-tabhost";
        }

        try
        {
            var result = await _tabHost.ExecuteScriptAsync(
                "(() => {" +
                " const isVisible = (el) => {" +
                "   if (!el) return false;" +
                "   if (el.hidden) return false;" +
                "   const style = window.getComputedStyle(el);" +
                "   if (style.display === 'none' || style.visibility === 'hidden' || style.opacity === '0') return false;" +
                "   const r = el.getBoundingClientRect();" +
                "   return r.width > 0 && r.height > 0;" +
                " };" +
                " const buttons = [...document.querySelectorAll(\"button[type='submit'][aria-label='Submit'], button[aria-label='Submit'], button[type='submit']\")];" +
                " const button = buttons.find(b => !b.disabled && isVisible(b));" +
                " if (button) { button.click(); return 'grok-submit-clicked'; }" +
                " const el = document.querySelector(\"div.query-bar div[contenteditable='true'].ProseMirror, div.query-bar [contenteditable='true'], textarea[aria-label='Ask Grok anything'], textarea[placeholder*='mind'], textarea[placeholder*='help'], textarea\");" +
                " if (!el) return 'grok-submit-target-not-found';" +
                " el.focus();" +
                " el.dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter', code: 'Enter', bubbles: true }));" +
                " el.dispatchEvent(new KeyboardEvent('keyup', { key: 'Enter', code: 'Enter', bubbles: true }));" +
                " const form = el.closest('form');" +
                " if (form) {" +
                "   if (typeof form.requestSubmit === 'function') { form.requestSubmit(); return 'grok-submit-form-requestSubmit'; }" +
                "   form.submit();" +
                "   return 'grok-submit-form-submit';" +
                " }" +
                " return 'grok-submit-enter-dispatched';" +
                "})();");
            AddLog($"Grok submit guard result: {result}");
            return result;
        }
        catch (Exception ex)
        {
            AddLog($"Grok submit guard failed: {ex.Message}");
            await _diagnosticSink.WriteAsync("grok-submit-guard-error", ex.ToString());
            return "grok-submit-guard-error";
        }
    }

    private async Task<string> EnsureClaudePromptInputAsync(string prompt)
    {
        if (_tabHost is null)
        {
            return "claude-input-no-tabhost";
        }

        try
        {
            var escaped = EscapeForScript(prompt);
            string result = "claude-input-not-attempted";
            for (var attempt = 1; attempt <= 10; attempt++)
            {
                result = await _tabHost.ExecuteScriptAsync(
                "(() => {" +
                $" const value = '{escaped}';" +
                " const targetValue = value + ' ';" +
                " const selectors = [" +
                "  \"fieldset:not([inert]) div[data-testid='chat-input'][contenteditable='true'].ProseMirror\"," +
                "  \"fieldset:not([inert]) div[data-testid='chat-input'][contenteditable='true']\"," +
                "  \"div[data-testid='chat-input'][contenteditable='true'].ProseMirror\"," +
                "  \"div[data-testid='chat-input'][contenteditable='true']\"," +
                "  \"fieldset:not([inert]) div[contenteditable='true'].ProseMirror\"," +
                "  \"fieldset:not([inert]) [contenteditable='true'][role='textbox']\"," +
                "  \"div[contenteditable='true'][role='textbox'][aria-label*='Claude']\"," +
                "  \"div[contenteditable='true'][role='textbox'][aria-label*='prompt']\"," +
                "  \"div[contenteditable='true'].tiptap\"," +
                "  \"div[contenteditable='true'].ProseMirror\"," +
                "  \"[contenteditable='true'][enterkeyhint='enter']\"" +
                " ];" +
                " const isVisible = (el) => {" +
                "   if (!el) return false;" +
                "   if (el.hidden) return false;" +
                "   if (el.closest('[hidden],[aria-hidden=\"true\"]')) return false;" +
                "   const style = window.getComputedStyle(el);" +
                "   if (style.display === 'none' || style.visibility === 'hidden' || style.opacity === '0') return false;" +
                "   const r = el.getBoundingClientRect();" +
                "   return r.width > 40 && r.height > 20;" +
                " };" +
                " const activeFieldset = [...document.querySelectorAll(\"div[data-testid='chat-input-grid-area'] fieldset:not([inert])\")].pop() || document.querySelector(\"fieldset:not([inert])\");" +
                " const scopedFound = activeFieldset ? selectors.flatMap(s => [...activeFieldset.querySelectorAll(s)].map(n => ({ s, n }))) : [];" +
                " const globalFound = selectors.flatMap(s => [...document.querySelectorAll(s)].map(n => ({ s, n })));" +
                " const found = scopedFound.length > 0 ? scopedFound : globalFound;" +
                " let target = found.find(x => isVisible(x.n));" +
                " if (!target && document.activeElement && document.activeElement.isContentEditable) {" +
                "   target = { s: 'activeElement', n: document.activeElement };" +
                " }" +
                " if (!target) {" +
                "   const totalEditable = document.querySelectorAll(\"[contenteditable='true']\").length;" +
                "   const totalTextbox = document.querySelectorAll(\"[contenteditable='true'][role='textbox']\").length;" +
                "   const nonInertFieldsets = document.querySelectorAll(\"fieldset:not([inert])\").length;" +
                "   return 'claude-input-target-not-found:editable=' + totalEditable + ':textbox=' + totalTextbox + ':fieldsets=' + nonInertFieldsets + ':selectorHits=' + found.length;" +
                " }" +
                " const el = target.n;" +
                " try { el.click(); } catch {}" +
                " el.focus();" +
                " const getLen = () => (el.innerText || el.textContent || '').length;" +
                " const dispatchInput = (data) => {" +
                "   try { el.dispatchEvent(new InputEvent('beforeinput', { bubbles: true, cancelable: true, inputType: 'insertText', data })); } catch {}" +
                "   el.dispatchEvent(new Event('input', { bubbles: true }));" +
                "   el.dispatchEvent(new Event('change', { bubbles: true }));" +
                " };" +
                " let mode = 'none';" +
                " try {" +
                "   const r = document.createRange();" +
                "   r.selectNodeContents(el);" +
                "   r.collapse(false);" +
                "   const sel = window.getSelection();" +
                "   if (sel) { sel.removeAllRanges(); sel.addRange(r); }" +
                " } catch {}" +
                " try { document.execCommand('selectAll', false, null); document.execCommand('delete', false, null); } catch {}" +
                " if (mode === 'none') {" +
                "   try {" +
                "     const dt = new DataTransfer();" +
                "     dt.setData('text/plain', targetValue);" +
                "     const pe = new ClipboardEvent('paste', { clipboardData: dt, bubbles: true, cancelable: true });" +
                "     el.dispatchEvent(pe);" +
                "     if (getLen() >= Math.max(4, Math.floor(value.length / 2))) mode = 'paste';" +
                "   } catch {}" +
                " }" +
                " if (mode === 'none') {" +
                "   try {" +
                "     const ok = document.execCommand('insertText', false, targetValue);" +
                "     if (ok && getLen() >= Math.max(4, Math.floor(value.length / 2))) mode = 'execCommand';" +
                "   } catch {}" +
                " }" +
                " if (mode === 'none') {" +
                "   try {" +
                "     el.innerHTML = '';" +
                "     const p = document.createElement('p');" +
                "     p.appendChild(document.createTextNode(targetValue));" +
                    "     el.appendChild(p);" +
                "     p.classList.remove('is-empty', 'is-editor-empty');" +
                "     const r = document.createRange();" +
                "     r.selectNodeContents(p);" +
                "     r.collapse(false);" +
                "     const sel = window.getSelection();" +
                "     if (sel) { sel.removeAllRanges(); sel.addRange(r); }" +
                "     mode = 'dom-paragraph';" +
                "   } catch {}" +
                " }" +
                " if (mode === 'none') {" +
                "   try { el.textContent = targetValue; mode = 'textContent'; } catch {}" +
                " }" +
                " dispatchInput(targetValue);" +
                " el.dispatchEvent(new Event('input', { bubbles: true }));" +
                " const len = (el.innerText || el.textContent || '').length;" +
                " return 'claude-input-typed:' + len + ':selector=' + target.s + ':mode=' + mode + ':preview=' + (el.innerText || el.textContent || '').slice(0, 24);" +
                "})();");

                if (!string.IsNullOrWhiteSpace(result) &&
                    !result.Contains("claude-input-target-not-found", StringComparison.OrdinalIgnoreCase) &&
                    !result.Contains("not-found", StringComparison.OrdinalIgnoreCase) &&
                    !result.Contains("error", StringComparison.OrdinalIgnoreCase))
                {
                    AddLog($"Claude prompt input guard result: {result} (attempt {attempt}/10)");
                    return result;
                }

                if (attempt < 10)
                {
                    await Task.Delay(300);
                }
            }

            AddLog($"Claude prompt input guard result: {result} (attempt 10/10)");
            return result;
        }
        catch (Exception ex)
        {
            AddLog($"Claude prompt input guard failed: {ex.Message}");
            await _diagnosticSink.WriteAsync("claude-input-guard-error", ex.ToString());
            return "claude-input-guard-error";
        }
    }

    private async Task<string> EnsureClaudeSubmitAsync()
    {
        if (_tabHost is null)
        {
            return "claude-submit-no-tabhost";
        }

        try
        {
            var result = await _tabHost.ExecuteScriptAsync(
                "(() => {" +
                " const isVisible = (el) => {" +
                "   if (!el) return false;" +
                "   if (el.hidden || el.disabled) return false;" +
                "   const style = window.getComputedStyle(el);" +
                "   if (style.display === 'none' || style.visibility === 'hidden' || style.opacity === '0') return false;" +
                "   const r = el.getBoundingClientRect();" +
                "   return r.width > 0 && r.height > 0;" +
                " };" +
                " const sendBtn = [...document.querySelectorAll(\"button[type='submit'], button[aria-label*='Send'], button[data-testid*='send']\")].find(isVisible);" +
                " if (sendBtn) { sendBtn.click(); return 'claude-submit-clicked'; }" +
                " const el = document.querySelector(\"div[data-testid='chat-input'][contenteditable='true'], fieldset:not([inert]) [contenteditable='true'][role='textbox']\");" +
                " if (!el) return 'claude-submit-target-not-found';" +
                " el.focus();" +
                " el.dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter', code: 'Enter', bubbles: true }));" +
                " el.dispatchEvent(new KeyboardEvent('keyup', { key: 'Enter', code: 'Enter', bubbles: true }));" +
                " const form = el.closest('form');" +
                " if (form) {" +
                "   if (typeof form.requestSubmit === 'function') { form.requestSubmit(); return 'claude-submit-form-requestSubmit'; }" +
                "   form.submit(); return 'claude-submit-form-submit';" +
                " }" +
                " return 'claude-submit-enter-dispatched';" +
                "})();");
            AddLog($"Claude submit guard result: {result}");
            return result;
        }
        catch (Exception ex)
        {
            AddLog($"Claude submit guard failed: {ex.Message}");
            await _diagnosticSink.WriteAsync("claude-submit-guard-error", ex.ToString());
            return "claude-submit-guard-error";
        }
    }

    private async Task<string> EnsureGrokPromptInputAsync(string prompt)
    {
        if (_tabHost is null)
        {
            return "grok-input-no-tabhost";
        }

        try
        {
            var escaped = EscapeForScript(prompt);
            string result = "grok-input-not-attempted";
            for (var attempt = 1; attempt <= 10; attempt++)
            {
                result = await _tabHost.ExecuteScriptAsync(
                "(() => {" +
                $" const value = '{escaped}';" +
                " const selectors = [" +
                "  \"form .query-bar div[contenteditable='true'].tiptap.ProseMirror\"," +
                "  \"form .query-bar div[contenteditable='true'].ProseMirror\"," +
                "  \"form .query-bar div[contenteditable='true']\"," +
                "  \"div.query-bar div[contenteditable='true'].ProseMirror\"," +
                "  \"div.query-bar [contenteditable='true']\"," +
                "  \"textarea[aria-label='Ask Grok anything']\"," +
                "  \"textarea[placeholder*='mind']\"," +
                "  \"textarea[placeholder*='help']\"," +
                "  \"textarea[placeholder*='What']\"," +
                "  \"div.query-bar textarea\"," +
                "  \"textarea\"" +
                " ];" +
                " const isVisible = (el) => {" +
                "   if (!el) return false;" +
                "   if (el.hidden || el.disabled) return false;" +
                "   if (el.closest('.hidden,[hidden],[aria-hidden=\"true\"]')) return false;" +
                "   const style = window.getComputedStyle(el);" +
                "   if (style.display === 'none' || style.visibility === 'hidden' || style.opacity === '0') return false;" +
                "   const r = el.getBoundingClientRect();" +
                "   return r.width > 40 && r.height > 20;" +
                " };" +
                " const bar = document.querySelector('div.query-bar');" +
                " if (bar) { try { bar.click(); } catch {} }" +
                " const found = [];" +
                " for (const s of selectors) {" +
                "   for (const node of document.querySelectorAll(s)) {" +
                "     found.push({ s, node });" +
                "   }" +
                " }" +
                " let target = found.find(x => isVisible(x.node)) || null;" +
                " if (!target && document.activeElement && (document.activeElement.tagName === 'TEXTAREA' || document.activeElement.isContentEditable) && isVisible(document.activeElement)) {" +
                "   target = { s: 'activeElement', node: document.activeElement };" +
                " }" +
                " if (!target) return 'grok-input-target-not-found';" +
                " const el = target.node;" +
                " el.focus();" +
                " const isEditable = !!el.isContentEditable;" +
                " const setTextValue = (node, text) => {" +
                "   const proto = Object.getPrototypeOf(node);" +
                "   const desc = Object.getOwnPropertyDescriptor(proto, 'value') || Object.getOwnPropertyDescriptor(HTMLTextAreaElement.prototype, 'value');" +
                "   if (desc && typeof desc.set === 'function') desc.set.call(node, text);" +
                "   else node.value = text;" +
                " };" +
                " if (isEditable) {" +
                "   const finalValue = value + ' ';" +
                "   el.innerHTML = '';" +
                "   const p = document.createElement('p');" +
                "   p.textContent = finalValue;" +
                "   el.appendChild(p);" +
                "   try {" +
                "     const r = document.createRange();" +
                "     const sel = window.getSelection();" +
                "     r.selectNodeContents(p);" +
                "     r.collapse(false);" +
                "     if (sel) { sel.removeAllRanges(); sel.addRange(r); }" +
                "   } catch {}" +
                " } else {" +
                "   setTextValue(el, value);" +
                "   try { if (typeof el.setSelectionRange === 'function') el.setSelectionRange(el.value.length, el.value.length); } catch {}" +
                "   try { el.dispatchEvent(new KeyboardEvent('keydown', { key: ' ', code: 'Space', bubbles: true })); } catch { }" +
                "   setTextValue(el, value + ' ');" +
                "   try { el.dispatchEvent(new KeyboardEvent('keyup', { key: ' ', code: 'Space', bubbles: true })); } catch { }" +
                " }" +
                " try { el.dispatchEvent(new InputEvent('beforeinput', { bubbles: true, cancelable: true, inputType: 'insertText', data: value })); } catch { }" +
                " el.dispatchEvent(new Event('input', { bubbles: true }));" +
                " el.dispatchEvent(new Event('change', { bubbles: true }));" +
                " const current = isEditable ? (el.innerText || el.textContent || '') : (el.value || '');" +
                " const len = current.length;" +
                " return 'grok-input-typed:' + len + ':selector=' + target.s + ':preview=' + current.slice(0, 24);" +
                "})();");

                if (!string.IsNullOrWhiteSpace(result) &&
                    !result.Contains("grok-input-target-not-found", StringComparison.OrdinalIgnoreCase) &&
                    !result.Contains("not-found", StringComparison.OrdinalIgnoreCase) &&
                    !result.Contains("error", StringComparison.OrdinalIgnoreCase))
                {
                    AddLog($"Grok prompt input guard result: {result} (attempt {attempt}/10)");
                    return result;
                }

                if (attempt < 10)
                {
                    await Task.Delay(300);
                }
            }

            AddLog($"Grok prompt input guard result: {result} (attempt 10/10)");
            return result;
        }
        catch (Exception ex)
        {
            AddLog($"Grok prompt input guard failed: {ex.Message}");
            await _diagnosticSink.WriteAsync("grok-input-guard-error", ex.ToString());
            return "grok-input-guard-error";
        }
    }

    private static bool IsYahooSerpUrl(string? rawUrl)
    {
        if (string.IsNullOrWhiteSpace(rawUrl) || !Uri.TryCreate(rawUrl, UriKind.Absolute, out var uri))
        {
            return false;
        }

        if (!uri.Host.Contains("yahoo.", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (!uri.AbsolutePath.Contains("/search", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return !string.IsNullOrWhiteSpace(GetQueryParam(uri, "p"));
    }

    private static int GetAutoTopUpPageCap(string? systemId)
    {
        if (string.IsNullOrWhiteSpace(systemId))
        {
            return 2;
        }

        return systemId.Trim().ToLowerInvariant() switch
        {
            "yahoo" => 6,
            _ => 2
        };
    }

    private async Task<bool> MoveToNextSerpPageAsync(SystemAdapterAsset asset)
    {
        if (string.IsNullOrWhiteSpace(asset.Extraction.NextPageSelector))
        {
            return false;
        }

        var selector = EscapeForScript(asset.Extraction.NextPageSelector!);
        var result = await _tabHost!.ExecuteScriptAsync(
            "(() => {" +
            $" const candidates = '{selector}'.split(',').map(s => s.trim()).filter(Boolean);" +
            " const all = [];" +
            " for (const sel of candidates) {" +
            "   try { all.push(...document.querySelectorAll(sel)); } catch {}" +
            " }" +
            " const seen = new Set();" +
            " const isDisabled = (el) => {" +
            "   if (!el) return true;" +
            "   const cls = (el.className || '').toString().toLowerCase();" +
            "   const ariaDisabled = (el.getAttribute('aria-disabled') || '').toLowerCase();" +
            "   if (el.disabled || ariaDisabled === 'true') return true;" +
            "   if (cls.includes('inact') || cls.includes('disabled') || cls.includes('sb_inactp')) return true;" +
            "   if (el.closest('[aria-disabled=\"true\"], .disabled, .inact, .sb_inactP')) return true;" +
            "   return false;" +
            " };" +
            " const isVisible = (el) => {" +
            "   if (!el) return false;" +
            "   const r = el.getBoundingClientRect();" +
            "   return r.width > 0 && r.height > 0;" +
            " };" +
            " for (const el of all) {" +
            "   if (!el || seen.has(el)) continue;" +
            "   seen.add(el);" +
            "   if (isDisabled(el) || !isVisible(el)) continue;" +
            "   const href = (el.getAttribute('href') || '').trim();" +
            "   if (href && /^javascript:/i.test(href)) continue;" +
            "   el.click();" +
            "   return 'next-clicked';" +
            " }" +
            " return 'next-selector-not-found-or-inactive';" +
            "})();");

        return result.Contains("next-clicked", StringComparison.OrdinalIgnoreCase);
    }

    private void OnModeChanged()
    {
        var selected = _modePicker.SelectedItem?.ToString();
        _viewMode = string.Equals(selected, nameof(RunnerViewMode.History), StringComparison.OrdinalIgnoreCase)
            ? RunnerViewMode.History
            : RunnerViewMode.Live;

        if (_viewMode == RunnerViewMode.History)
        {
            SetStatus("History mode: export reports or backfill missing data for the selected run.");
            _ = RefreshHistoricalRunJobsAsync();
        }
        else
        {
            SetStatus("Live mode active.");
        }

        UpdateHistoricalRunInspector();
        UpdateActionStates();
    }

    private void OnHistoricalRunSelected()
    {
        if (_historicalRunPicker.SelectedIndex < 0 || _historicalRunPicker.SelectedIndex >= _historicalRuns.Count)
        {
            _selectedHistoricalRunId = null;
            _historicalJobOptions.Clear();
            _selectedHistoricalJobIds.Clear();
            RefreshHistoricalJobList();
            UpdateHistoricalRunInspector();
            UpdateActionStates();
            return;
        }

        var selected = _historicalRuns[_historicalRunPicker.SelectedIndex];
        _selectedHistoricalRunId = selected.Summary.RunId;
        AddLog($"Historical run selected: {selected.Label}");
        _ = RefreshHistoricalRunJobsAsync();
        UpdateHistoricalRunInspector();
        UpdateActionStates();
    }

    private async Task RefreshHistoricalRunsAsync()
    {
        var project = _projectContext.CurrentProject;
        if (project is null)
        {
            _historicalRuns.Clear();
            _historicalRunPicker.ItemsSource = null;
            _selectedHistoricalRunId = null;
            UpdateActionStates();
            return;
        }

        var summaries = await _runRepository.ListRunSummariesByProjectAsync(project.Id);
        _historicalRuns.Clear();
        _historicalRuns.AddRange(summaries.Select(summary => new HistoricalRunOption(summary, FormatHistoricalRunLabel(summary))));
        _historicalRunPicker.ItemsSource = _historicalRuns.Select(item => item.Label).ToList();

        if (_historicalRuns.Count == 0)
        {
            _historicalRunPicker.SelectedIndex = -1;
            _selectedHistoricalRunId = null;
            _historicalJobOptions.Clear();
            _selectedHistoricalJobIds.Clear();
            RefreshHistoricalJobList();
        }
        else if (_selectedHistoricalRunId is Guid selectedRunId)
        {
            var index = _historicalRuns.FindIndex(item => item.Summary.RunId == selectedRunId);
            _historicalRunPicker.SelectedIndex = index >= 0 ? index : 0;
            _selectedHistoricalRunId = _historicalRuns[_historicalRunPicker.SelectedIndex].Summary.RunId;
        }
        else
        {
            _historicalRunPicker.SelectedIndex = 0;
            _selectedHistoricalRunId = _historicalRuns[0].Summary.RunId;
        }

        UpdateHistoricalRunInspector();
        UpdateActionStates();
    }

    private async Task RefreshHistoricalRunJobsAsync()
    {
        _historicalJobOptions.Clear();
        _selectedHistoricalJobIds.Clear();

        if (_selectedHistoricalRunId is null)
        {
            RefreshHistoricalJobList();
            UpdateActionStates();
            return;
        }

        var project = _projectContext.CurrentProject;
        var systems = project?.Systems.ToDictionary(s => s.Id, StringComparer.OrdinalIgnoreCase) ?? new Dictionary<string, StudySystem>(StringComparer.OrdinalIgnoreCase);
        var jobs = await _runRepository.ListHistoricalRunJobStatesAsync(_selectedHistoricalRunId.Value);
        foreach (var job in jobs)
        {
            var systemName = systems.TryGetValue(job.SystemId, out var system) ? system.DisplayName : job.SystemId;
            _historicalJobOptions.Add(new HistoricalJobOption(
                job,
                systemName,
                $"{CompactStatus(job.Status)} {systemName} | {job.QueryId} | {job.Lang} | Step {job.CurrentStepIndex} | {job.Status}",
                job.LastFailureMessage));
        }

        RefreshHistoricalJobList();
        UpdateHistoricalRunInspector();
        UpdateActionStates();
    }

    private void RefreshHistoricalJobList()
    {
        _historicalJobsList.Children.Clear();
        var filter = _historicalJobFilterPicker.SelectedItem?.ToString() ?? "All";
        var visible = _historicalJobOptions.Where(option => HistoricalJobMatchesFilter(option, filter)).ToList();
        var failed = _historicalJobOptions.Count(option => option.Job.Status == RunJobStatus.Failed);
        _historicalJobsSummary.Text = $"Visible: {visible.Count} | Selected: {_selectedHistoricalJobIds.Count} | Failed: {failed}";

        foreach (var option in visible)
        {
            var check = new CheckBox
            {
                IsChecked = _selectedHistoricalJobIds.Contains(option.Job.JobId),
                VerticalOptions = LayoutOptions.Start
            };
            check.CheckedChanged += (_, args) =>
            {
                if (args.Value)
                {
                    _selectedHistoricalJobIds.Add(option.Job.JobId);
                }
                else
                {
                    _selectedHistoricalJobIds.Remove(option.Job.JobId);
                }

                _historicalJobsSummary.Text = $"Visible: {visible.Count} | Selected: {_selectedHistoricalJobIds.Count} | Failed: {failed}";
                UpdateActionStates();
                UpdateHistoricalRunInspector();
            };

            var title = new Label
            {
                Text = option.Label,
                FontSize = CompactFontSize,
                TextColor = StatusColor(option.Job.Status)
            };
            var detail = new Label
            {
                Text = string.IsNullOrWhiteSpace(option.LastFailureSummary) ? "No failure detail." : option.LastFailureSummary,
                FontSize = CompactFontSize - 1,
                TextColor = Color.FromArgb("#6B7280"),
                LineBreakMode = LineBreakMode.TailTruncation,
                MaxLines = 2
            };

            _historicalJobsList.Children.Add(new Border
            {
                Stroke = Color.FromArgb("#E5E7EB"),
                StrokeThickness = 1,
                StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(8) },
                Padding = new Thickness(8, 6),
                BackgroundColor = Colors.White,
                Content = new HorizontalStackLayout
                {
                    Spacing = 8,
                    Children =
                    {
                        check,
                        new VerticalStackLayout
                        {
                            Spacing = 2,
                            HorizontalOptions = LayoutOptions.Fill,
                            Children = { title, detail }
                        }
                    }
                }
            });
        }
    }

    private void SelectHistoricalJobs(Func<HistoricalJobOption, bool> predicate)
    {
        _selectedHistoricalJobIds.Clear();
        foreach (var option in _historicalJobOptions.Where(predicate))
        {
            _selectedHistoricalJobIds.Add(option.Job.JobId);
        }

        RefreshHistoricalJobList();
        UpdateActionStates();
        UpdateHistoricalRunInspector();
    }

    private Guid? GetSelectedExportRunId()
    {
        return _viewMode == RunnerViewMode.History ? _selectedHistoricalRunId : _runId;
    }

    private async Task ExportCurrentRunCsvAsync()
    {
        var selectedRunId = GetSelectedExportRunId();
        if (selectedRunId is null)
        {
            SetStatus("No run to export.");
            return;
        }

        var folder = Path.Combine(FileSystem.AppDataDirectory, "exports", $"run-{selectedRunId.Value:N}");
        var exported = await _runCsvExportService.ExportAsync(selectedRunId.Value, folder);
        SetStatus($"CSV export completed: {exported}");
        AddLog($"CSV export completed: {exported}");
    }

    private async Task ExportCurrentRunExcelAsync()
    {
        var selectedRunId = GetSelectedExportRunId();
        if (selectedRunId is null)
        {
            SetStatus("No run to export.");
            return;
        }

        var folder = Path.Combine(FileSystem.AppDataDirectory, "exports", $"run-{selectedRunId.Value:N}");
        var exportedFile = await _runExcelExportService.ExportAsync(selectedRunId.Value, folder);

        SetStatus($"Excel export completed: {exportedFile}");
        AddLog($"Excel export completed: {exportedFile}");
    }

    private async Task BackfillSavedLinksAsync()
    {
        if (_selectedHistoricalRunId is null)
        {
            SetStatus("Select a historical run first.");
            return;
        }

        var selectedJobIds = _selectedHistoricalJobIds.Count == 0 ? null : _selectedHistoricalJobIds.ToArray();
        var result = await _runBackfillService.BackfillFromSavedLinksAsync(_selectedHistoricalRunId.Value, selectedJobIds);
        var message = $"Saved-links backfill completed: jobs={result.TotalJobs}, ok={result.SuccessfulJobs}, failed={result.FailedJobs}.";
        SetStatus(message);
        AddLog(message);
        _downloadsView.Text = string.Join(Environment.NewLine, result.Jobs.Select(job =>
            $"{job.JobId:N} | success={job.Success} | urls={job.UrlCount} | seo={job.SeoPages} | {job.Message}"));
        await RefreshHistoricalRunsAsync();
        await RefreshHistoricalRunJobsAsync();
    }

    private async Task BackfillFeaturesFromMirrorAsync()
    {
        if (_selectedHistoricalRunId is null)
        {
            SetStatus("Select a historical run first.");
            return;
        }

        var selectedJobIds = _selectedHistoricalJobIds.Count == 0 ? null : _selectedHistoricalJobIds.ToArray();
        var result = await _runBackfillService.BackfillFeaturesFromMirrorAsync(_selectedHistoricalRunId.Value, selectedJobIds);
        var message = $"Mirror feature backfill completed: jobs={result.TotalJobs}, ok={result.SuccessfulJobs}, failed={result.FailedJobs}.";
        SetStatus(message);
        AddLog(message);
        _seoView.Text = string.Join(Environment.NewLine, result.Jobs.Select(job =>
            $"{job.JobId:N} | success={job.Success} | seo={job.SeoPages} | {job.Message}"));
        await RefreshHistoricalRunsAsync();
        await RefreshHistoricalRunJobsAsync();
    }

    private async Task ReplaySelectedHistoricalJobsAsync()
    {
        if (_selectedHistoricalRunId is null)
        {
            SetStatus("Select a historical run first.");
            return;
        }

        if (_selectedHistoricalJobIds.Count == 0)
        {
            SetStatus("Select at least one historical job to replay.");
            return;
        }

        var project = _projectContext.CurrentProject;
        if (project is null)
        {
            SetStatus("No current project is loaded.");
            return;
        }

        var availableSystems = ProjectDefaults.FilterAvailableSystems(project.Systems);
        var runtimeProject = project with { Systems = availableSystems };
        var scheduledJobs = _runScheduler.BuildJobs(runtimeProject);
        var historicalJobs = await _runRepository.ListHistoricalRunJobStatesAsync(_selectedHistoricalRunId.Value);
        var selected = historicalJobs.Where(job => _selectedHistoricalJobIds.Contains(job.JobId)).ToList();

        var replayJobs = new List<RunJob>();
        foreach (var state in selected)
        {
            var system = runtimeProject.Systems.FirstOrDefault(s => s.Id == state.SystemId);
            var query = runtimeProject.Queries.FirstOrDefault(q => q.Id == state.QueryId && q.Lang == state.Lang);
            var template = scheduledJobs.FirstOrDefault(job => job.SystemId == state.SystemId && job.QueryId == state.QueryId && job.Lang == state.Lang);
            if (system is null || query is null || template is null)
            {
                continue;
            }

            var replayJob = new RunJob
            {
                Id = state.JobId,
                SystemId = template.SystemId,
                QueryId = template.QueryId,
                Lang = template.Lang,
                Steps = template.Steps
            };

            // Historical replay uses a fresh browser session, so resume-at-failed-step is unsafe.
            // Restart from the first step to rebuild the page state deterministically.
            replayJob.RestoreState(
                0,
                RunJobStatus.Pending);
            replayJobs.Add(replayJob);
        }

        if (replayJobs.Count == 0)
        {
            SetStatus("No compatible historical jobs could be prepared for replay.");
            return;
        }

        var historicalRun = _historicalRuns.FirstOrDefault(item => item.Summary.RunId == _selectedHistoricalRunId);
        _jobs = replayJobs;
        _historicalReplayLoaded = true;
        _runId = _selectedHistoricalRunId;
        _runStartedAtUtc = historicalRun?.Summary.StartedAtUtc ?? DateTimeOffset.UtcNow;
        _runPath = null;
        var runRecord = await _runRepository.GetRunAsync(_selectedHistoricalRunId.Value);
        if (runRecord is not null)
        {
            _runPath = Path.GetDirectoryName(Path.GetDirectoryName(runRecord.ConfigSnapshotPath));
        }

        BuildSystemTabs(runtimeProject);
        _viewMode = RunnerViewMode.Live;
        _modePicker.SelectedItem = nameof(RunnerViewMode.Live);
        _activeSystem = runtimeProject.Systems.FirstOrDefault(s => s.Id == replayJobs[0].SystemId);
        if (_activeSystem is not null)
        {
            await ActivateSystemTabAsync(_activeSystem);
        }
        else
        {
            _activeJob = replayJobs[0];
        }

        SetStatus($"Historical replay loaded for {replayJobs.Count} selected job(s). Click Run to replay them from the first step.");
        AddLog($"Historical replay loaded for jobs: {string.Join(", ", replayJobs.Select(job => job.Id.ToString("N")))}");
        _nextAction.Text = "Next action: Click Run to replay the selected historical jobs from the first step.";
        RefreshQueueInspector();
        RefreshStepInspector();
        RefreshSystemTabVisuals();
        UpdateActionStates();
    }

    private void UpdateHistoricalRunInspector()
    {
        if (_viewMode != RunnerViewMode.History)
        {
            return;
        }

        var selected = _historicalRuns.FirstOrDefault(item => item.Summary.RunId == _selectedHistoricalRunId);
        if (selected is null)
        {
            _projectView.Text =
                $"Project: {_projectContext.CurrentProject?.Name ?? "N/A"}{Environment.NewLine}" +
                "History mode: no run selected.";
            return;
        }

        var summary = selected.Summary;
        _projectView.Text =
            $"Project: {_projectContext.CurrentProject?.Name ?? "N/A"}{Environment.NewLine}" +
            $"History run: {summary.RunId:N}{Environment.NewLine}" +
            $"Started: {summary.StartedAtUtc:yyyy-MM-dd HH:mm:ss} UTC{Environment.NewLine}" +
            $"Status: {summary.Status}{Environment.NewLine}" +
            $"Jobs: {summary.CompletedJobs}/{summary.TotalJobs} completed, {summary.FailedJobs} failed{Environment.NewLine}" +
            $"Selected historical jobs: {_selectedHistoricalJobIds.Count}";
        _historyView.Text = selected.Label;
    }

    private static string FormatHistoricalRunLabel(RunSummaryRecord summary)
    {
        return $"{summary.StartedAtUtc:yyyy-MM-dd HH:mm} | {summary.Status} | C:{summary.CompletedJobs} F:{summary.FailedJobs} T:{summary.TotalJobs} | {summary.RunId.ToString("N")[..8]}";
    }

    private static IReadOnlyList<string> ParseExtractedLinks(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return [];
        }

        var candidate = raw.Trim();
        if (candidate.StartsWith("(", StringComparison.Ordinal) && candidate.EndsWith(")", StringComparison.Ordinal))
        {
            candidate = candidate[1..^1].Trim();
        }

        // WebView JS may return nested quoted JSON payloads. Unwrap up to two levels.
        for (var i = 0; i < 2; i++)
        {
            if (candidate.StartsWith("{", StringComparison.Ordinal))
            {
                break;
            }

            try
            {
                var unwrapped = System.Text.Json.JsonSerializer.Deserialize<string>(candidate);
                if (string.IsNullOrWhiteSpace(unwrapped))
                {
                    break;
                }

                candidate = unwrapped.Trim();
            }
            catch
            {
                break;
            }
        }

        try
        {
            using var doc = System.Text.Json.JsonDocument.Parse(candidate);
            var root = doc.RootElement;
            if (root.ValueKind == System.Text.Json.JsonValueKind.String)
            {
                var nested = root.GetString();
                if (!string.IsNullOrWhiteSpace(nested))
                {
                    return ParseExtractedLinks(nested);
                }
            }

            if (!root.TryGetProperty("links", out var linksElement) || linksElement.ValueKind != System.Text.Json.JsonValueKind.Array)
            {
                return ExtractHttpLinksByRegex(candidate);
            }

            var parsed = linksElement
                .EnumerateArray()
                .Where(e => e.ValueKind == System.Text.Json.JsonValueKind.String)
                .Select(e => e.GetString() ?? string.Empty)
                .Where(s => !string.IsNullOrWhiteSpace(s))
                .ToList();
            return parsed.Count == 0 ? ExtractHttpLinksByRegex(candidate) : parsed;
        }
        catch
        {
            return ExtractHttpLinksByRegex(candidate);
        }
    }

    private static IReadOnlyList<string> ExtractHttpLinksByRegex(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return [];
        }

        var matches = Regex.Matches(text, @"https?://[^\s\""'<>()]+", RegexOptions.IgnoreCase);
        return matches
            .Select(m => m.Value.Replace("\\/", "/", StringComparison.Ordinal))
            .Where(v => !string.IsNullOrWhiteSpace(v))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static IReadOnlyList<string> ExtractLinksFromHtml(string htmlRaw)
    {
        if (string.IsNullOrWhiteSpace(htmlRaw))
        {
            return [];
        }

        var html = htmlRaw.Trim();
        // EvaluateJavaScriptAsync can return quoted escaped strings.
        for (var i = 0; i < 2; i++)
        {
            if (html.StartsWith("<", StringComparison.Ordinal) || html.StartsWith("\\u003C", StringComparison.Ordinal))
            {
                break;
            }

            try
            {
                var decoded = System.Text.Json.JsonSerializer.Deserialize<string>(html);
                if (string.IsNullOrWhiteSpace(decoded))
                {
                    break;
                }

                html = decoded;
            }
            catch
            {
                break;
            }
        }

        html = html
            .Replace("\\u003C", "<", StringComparison.OrdinalIgnoreCase)
            .Replace("\\u003E", ">", StringComparison.OrdinalIgnoreCase)
            .Replace("\\u0026", "&", StringComparison.OrdinalIgnoreCase)
            .Replace("\\/", "/", StringComparison.Ordinal);

        var hrefMatches = Regex.Matches(html, "href=[\\\"'](?<u>https?://[^\\\"'#<>\\s]+)", RegexOptions.IgnoreCase);
        var hrefUrls = hrefMatches
            .Select(m => m.Groups["u"].Value.Replace("&amp;", "&", StringComparison.OrdinalIgnoreCase))
            .Where(u => Uri.TryCreate(u, UriKind.Absolute, out _))
            .ToList();

        // LLM pages often render source URLs as plain text instead of anchors.
        var textMatches = Regex.Matches(html, @"https?://[^\s\""'<>()]+", RegexOptions.IgnoreCase);
        var textUrls = textMatches
            .Select(m => m.Value.Replace("\\/", "/", StringComparison.Ordinal).Replace("&amp;", "&", StringComparison.OrdinalIgnoreCase))
            .Where(u => Uri.TryCreate(u, UriKind.Absolute, out _))
            .ToList();

        return hrefUrls
            .Concat(textUrls)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static string? TryUnwrapJsString(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        var value = raw.Trim();
        for (var i = 0; i < 2; i++)
        {
            try
            {
                var decoded = System.Text.Json.JsonSerializer.Deserialize<string>(value);
                if (string.IsNullOrWhiteSpace(decoded))
                {
                    break;
                }

                value = decoded.Trim();
            }
            catch
            {
                break;
            }
        }

        return string.IsNullOrWhiteSpace(value) ? null : value;
    }

    private static IReadOnlyList<string> FilterResultLinksForSystem(IEnumerable<string> links, string systemId)
    {
        var normalized = new List<string>();
        foreach (var link in links)
        {
            if (!TryNormalizeResultLink(link, systemId, out var result))
            {
                continue;
            }

            normalized.Add(result!);
        }

        return normalized
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static IReadOnlyList<string> ApplySerpLinkHeuristics(IEnumerable<string> links, string systemId)
    {
        var sid = systemId.Trim().ToLowerInvariant();
        if (sid is not ("google" or "bing" or "yahoo" or "duckduckgo"))
        {
            return links.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }

        static string NormalizeHost(string host)
        {
            var value = host.Trim().ToLowerInvariant();
            if (value.StartsWith("www.", StringComparison.Ordinal))
            {
                value = value[4..];
            }

            return value;
        }

        var parsed = links
            .Select(l => Uri.TryCreate(l, UriKind.Absolute, out var u) ? u : null)
            .Where(u => u is not null)
            .Select(u => new { Uri = u!, Host = NormalizeHost(u!.Host) })
            .ToList();

        if (parsed.Count == 0)
        {
            return [];
        }

        var blockedHosts = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "youtube.com",
            "youtu.be",
            "geni.us",
            "s.yimg.com",
            "i.insider.com"
        };

        var maxLinksPerDomain = sid switch
        {
            "yahoo" => 6,
            _ => 2
        };

        var domainCounts = parsed
            .GroupBy(p => p.Host, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.Count(), StringComparer.OrdinalIgnoreCase);

        return parsed
            .Where(p => !blockedHosts.Contains(p.Host))
            // If a domain dominates heavily in a SERP extraction, trim it.
            // Yahoo commonly has fewer organic slots per page, so allow a higher cap there.
            .Where(p => domainCounts.TryGetValue(p.Host, out var count) && count <= maxLinksPerDomain)
            .Select(p => p.Uri.ToString())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static IReadOnlyList<UrlObservation> BuildObservedUrlRecords(
        IEnumerable<(string Url, int PageNumber, int PagePosition)> extracted,
        IReadOnlyList<AcceptedStudyUrl> acceptedUrls,
        Guid runId,
        Guid jobId,
        StudySystem system,
        RunJob job,
        DateTimeOffset observedAtUtc)
    {
        var firstSeen = new Dictionary<string, (string RawUrl, int PageNumber, int PagePosition)>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in extracted)
        {
            var normalized = ExtractionResultLinkParser.NormalizeForStudy(item.Url, system.Id);
            if (normalized is null || firstSeen.ContainsKey(normalized.CanonicalUrl))
            {
                continue;
            }

            firstSeen[normalized.CanonicalUrl] = (item.Url, item.PageNumber, item.PagePosition);
        }

        var observations = new List<UrlObservation>();
        for (var index = 0; index < acceptedUrls.Count; index++)
        {
            var accepted = acceptedUrls[index];
            firstSeen.TryGetValue(accepted.CanonicalUrl, out var source);
            observations.Add(new UrlObservation(
                Guid.NewGuid(),
                runId,
                jobId,
                system.Id,
                system.Type.ToString().ToUpperInvariant(),
                job.QueryId,
                job.Lang,
                string.IsNullOrWhiteSpace(source.RawUrl) ? accepted.RawUrl : source.RawUrl,
                accepted.CanonicalUrl,
                accepted.Domain,
                index + 1,
                system.Type == SystemType.Serp ? source.PageNumber : null,
                system.Type == SystemType.Serp ? source.PagePosition : null,
                index < 20,
                "runtime-extraction",
                observedAtUtc));
        }

        return observations;
    }

    private static bool TryNormalizeResultLink(string? raw, string systemId, out string? normalized)
    {
        normalized = null;
        var cleanedInput = SanitizeUrlText(raw);
        if (string.IsNullOrWhiteSpace(cleanedInput) || !Uri.TryCreate(cleanedInput, UriKind.Absolute, out var uri))
        {
            return false;
        }

        var host = uri.Host.ToLowerInvariant();
        var sid = systemId.Trim().ToLowerInvariant();
        var cleaned = uri.ToString();

        if (host.Contains("google."))
        {
            if (uri.AbsolutePath.Equals("/s2/favicons", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            // Common Google wrappers found in extracted links.
            var wrapped = GetQueryParam(uri, "q")
                          ?? GetQueryParam(uri, "url")
                          ?? GetQueryParam(uri, "target");
            if (!string.IsNullOrWhiteSpace(wrapped) && Uri.TryCreate(wrapped, UriKind.Absolute, out var wrappedUri))
            {
                cleaned = wrappedUri.ToString();
                host = wrappedUri.Host.ToLowerInvariant();
            }
            else if (uri.AbsolutePath.Equals("/url", StringComparison.OrdinalIgnoreCase))
            {
                var q = GetQueryParam(uri, "q");
                if (Uri.TryCreate(q, UriKind.Absolute, out var qUri))
                {
                    cleaned = qUri.ToString();
                    host = qUri.Host.ToLowerInvariant();
                }
            }
        }
        else if (host.Contains("bing.com"))
        {
            var u = GetQueryParam(uri, "u");
            if (!string.IsNullOrWhiteSpace(u))
            {
                var decoded = TryDecodeBingRedirect(u);
                if (Uri.TryCreate(decoded, UriKind.Absolute, out var decodedUri))
                {
                    cleaned = decodedUri.ToString();
                    host = decodedUri.Host.ToLowerInvariant();
                }
            }
        }
        else if (host.Contains("duckduckgo.com"))
        {
            var uddg = GetQueryParam(uri, "uddg");
            if (!string.IsNullOrWhiteSpace(uddg) && Uri.TryCreate(uddg, UriKind.Absolute, out var ddgUri))
            {
                cleaned = ddgUri.ToString();
                host = ddgUri.Host.ToLowerInvariant();
            }
        }
        else if (host.Contains("yahoo."))
        {
            var ru = GetQueryParam(uri, "RU") ?? GetQueryParam(uri, "ru");
            if (!string.IsNullOrWhiteSpace(ru) && Uri.TryCreate(ru, UriKind.Absolute, out var yahooUri))
            {
                cleaned = yahooUri.ToString();
                host = yahooUri.Host.ToLowerInvariant();
            }
            else
            {
                var abs = uri.AbsoluteUri;
                var marker = abs.IndexOf("/RU=", StringComparison.OrdinalIgnoreCase);
                if (marker >= 0)
                {
                    var ruStart = marker + 4;
                    var rkMarker = abs.IndexOf("/RK=", ruStart, StringComparison.OrdinalIgnoreCase);
                    var ruPath = rkMarker > ruStart ? abs.Substring(ruStart, rkMarker - ruStart) : abs.Substring(ruStart);
                    var ruDecoded = Uri.UnescapeDataString(ruPath);
                    if (Uri.TryCreate(ruDecoded, UriKind.Absolute, out var yahooPathUri))
                    {
                        cleaned = yahooPathUri.ToString();
                        host = yahooPathUri.Host.ToLowerInvariant();
                    }
                }
            }
        }

        cleaned = SanitizeUrlText(cleaned);
        if (!Uri.TryCreate(cleaned, UriKind.Absolute, out var finalUri))
        {
            return false;
        }

        if (cleaned.Contains('\\', StringComparison.Ordinal) || Regex.IsMatch(cleaned, @"\s"))
        {
            return false;
        }

        if (finalUri.Scheme != Uri.UriSchemeHttp && finalUri.Scheme != Uri.UriSchemeHttps)
        {
            return false;
        }

        var absolute = finalUri.AbsoluteUri;
        if (absolute.Contains("/https://", StringComparison.OrdinalIgnoreCase) ||
            absolute.Contains("/http://", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var finalHost = finalUri.Host.ToLowerInvariant();
        var finalPath = finalUri.AbsolutePath.ToLowerInvariant();

        // Drop obvious assets/tracking endpoints that are not actual result pages.
        if (IsBlockedResultHost(finalHost))
        {
            return false;
        }

        if (finalPath.EndsWith(".png", StringComparison.Ordinal) ||
            finalPath.EndsWith(".jpg", StringComparison.Ordinal) ||
            finalPath.EndsWith(".jpeg", StringComparison.Ordinal) ||
            finalPath.EndsWith(".gif", StringComparison.Ordinal) ||
            finalPath.EndsWith(".svg", StringComparison.Ordinal) ||
            finalPath.EndsWith(".webp", StringComparison.Ordinal) ||
            finalPath.EndsWith(".ico", StringComparison.Ordinal) ||
            finalPath.EndsWith(".mp4", StringComparison.Ordinal) ||
            finalPath.EndsWith(".mov", StringComparison.Ordinal) ||
            finalPath.EndsWith(".webm", StringComparison.Ordinal) ||
            finalPath.EndsWith(".css", StringComparison.Ordinal) ||
            finalPath.EndsWith(".js", StringComparison.Ordinal))
        {
            return false;
        }

        if (finalPath.StartsWith("/gtag/js", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        // Keep only external result links, not internal platform/navigation links.
        if (sid is "google" && finalHost.Contains("google."))
        {
            return false;
        }

        if (sid is "bing" && finalHost.Contains("bing.com"))
        {
            return false;
        }

        if (sid is "yahoo" && finalHost.Contains("yahoo."))
        {
            return false;
        }

        if (sid is "duckduckgo" && finalHost.Contains("duckduckgo.com"))
        {
            return false;
        }

        if (sid is "chatgpt" && (finalHost.Contains("chatgpt.com") || finalHost.Contains("openai.com")))
        {
            return false;
        }
        if (sid is "chatgpt" && (
            finalHost.Contains("oaistatic.com") ||
            finalHost.Equals("x.com", StringComparison.OrdinalIgnoreCase) ||
            finalHost.EndsWith(".x.com", StringComparison.OrdinalIgnoreCase) ||
            finalHost.Contains("linkedin.com", StringComparison.OrdinalIgnoreCase) ||
            finalHost.Contains("github.com", StringComparison.OrdinalIgnoreCase) ||
            finalHost.Contains("youtube.com", StringComparison.OrdinalIgnoreCase) ||
            finalHost.Contains("salesforce.com", StringComparison.OrdinalIgnoreCase)))
        {
            return false;
        }

        if (sid is "gemini" && finalHost.Contains("google.com"))
        {
            return false;
        }

        if (sid is "claude" && finalHost.Contains("claude.ai"))
        {
            return false;
        }

        if (sid is "grok" && (finalHost.Contains("grok.com") || finalHost.Contains("x.com") || finalHost.Contains("twitter.com")))
        {
            return false;
        }

        if (sid is "meta-ai" && (finalHost.Contains("meta.ai") || finalHost.Contains("facebook.com")))
        {
            return false;
        }

        // Prefer real result documents over generic homepages.
        if ((sid is "google" or "bing" or "yahoo" or "duckduckgo") &&
            (finalUri.AbsolutePath == "/" || string.IsNullOrWhiteSpace(finalUri.AbsolutePath.Trim('/'))) &&
            string.IsNullOrWhiteSpace(finalUri.Query))
        {
            return false;
        }

        normalized = finalUri.ToString();
        return true;
    }

    private static string? GetQueryParam(Uri uri, string key)
    {
        if (string.IsNullOrWhiteSpace(uri.Query))
        {
            return null;
        }

        var query = uri.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries);
        foreach (var pair in query)
        {
            var split = pair.Split('=', 2);
            if (split.Length == 0)
            {
                continue;
            }

            if (!string.Equals(split[0], key, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var value = split.Length > 1 ? split[1] : string.Empty;
            return Uri.UnescapeDataString(value);
        }

        return null;
    }

    private static string? TryDecodeBingRedirect(string encoded)
    {
        if (string.IsNullOrWhiteSpace(encoded))
        {
            return null;
        }

        var value = Uri.UnescapeDataString(encoded);
        if (value.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
            value.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            return value;
        }

        if (value.StartsWith("a1", StringComparison.OrdinalIgnoreCase))
        {
            value = value[2..];
        }

        value = value.Replace('-', '+').Replace('_', '/');
        while (value.Length % 4 != 0)
        {
            value += "=";
        }

        try
        {
            var bytes = Convert.FromBase64String(value);
            var decoded = System.Text.Encoding.UTF8.GetString(bytes);
            if (decoded.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                decoded.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                return decoded;
            }
        }
        catch
        {
            // Ignore decode failures and keep original fallback behavior.
        }

        return null;
    }

    private static string SanitizeUrlText(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        var cleaned = value.Trim();
        cleaned = cleaned.TrimEnd('\\');
        cleaned = cleaned.Replace("\\u003d", "=", StringComparison.OrdinalIgnoreCase)
                         .Replace("\\u0026", "&", StringComparison.OrdinalIgnoreCase)
                         .Replace("\\x3d", "=", StringComparison.OrdinalIgnoreCase)
                         .Replace("\\x26", "&", StringComparison.OrdinalIgnoreCase)
                         .Replace("\\/", "/", StringComparison.Ordinal);
        cleaned = Regex.Replace(cleaned, @"\\x([0-9a-fA-F]{2})", m =>
        {
            try
            {
                var hex = m.Groups[1].Value;
                var b = Convert.ToByte(hex, 16);
                return ((char)b).ToString();
            }
            catch
            {
                return m.Value;
            }
        });
        cleaned = cleaned.Trim('"', '\'');
        cleaned = cleaned.TrimEnd(',', ';', '.');

        if (Regex.IsMatch(cleaned, @"\s"))
        {
            cleaned = Regex.Replace(cleaned, @"\s+", "%20");
        }

        return cleaned;
    }

    private static bool IsBlockedResultHost(string host)
    {
        if (string.IsNullOrWhiteSpace(host))
        {
            return true;
        }

        return host.Equals("schema.org", StringComparison.OrdinalIgnoreCase) ||
               host.Equals("www.schema.org", StringComparison.OrdinalIgnoreCase) ||
               host.Equals("w3.org", StringComparison.OrdinalIgnoreCase) ||
               host.Equals("www.w3.org", StringComparison.OrdinalIgnoreCase) ||
               host.Contains("oaistatic.com", StringComparison.OrdinalIgnoreCase) ||
               host.Contains("googletagmanager.com", StringComparison.OrdinalIgnoreCase) ||
               host.Contains("googleadservices.com", StringComparison.OrdinalIgnoreCase) ||
               host.Contains("gstatic.com", StringComparison.OrdinalIgnoreCase) ||
               host.Contains("ssl.gstatic.com", StringComparison.OrdinalIgnoreCase);
    }

    private async Task<(IReadOnlyList<SeoAuditResult> SeoResults, IReadOnlyList<UrlFeatureRecord> FeatureRecords)> AnalyzeObservedUrlsAsync(
        string mirrorFolder,
        IReadOnlyList<string> urls,
        SeoWeights weights,
        Guid runId,
        Guid jobId,
        string? queryText)
    {
        var seoResults = new List<SeoAuditResult>();
        var featureRecords = new List<UrlFeatureRecord>();

        foreach (var url in urls)
        {
            try
            {
                var htmlPath = TryResolveMirroredHtmlPath(mirrorFolder, url);
                if (string.IsNullOrWhiteSpace(htmlPath) || !File.Exists(htmlPath))
                {
                    continue;
                }

                var html = await File.ReadAllTextAsync(htmlPath);
                var features = _offlineSeoAnalyzer.AnalyzeFeatures(url, html, weights, queryText);
                seoResults.Add(new SeoAuditResult(features.FinalUrl, features.CompositeScore, features.Signals));
                featureRecords.Add(new UrlFeatureRecord(
                    Guid.NewGuid(),
                    runId,
                    jobId,
                    features.CanonicalUrl,
                    features.Domain,
                    features.FinalUrl,
                    features.HttpStatusCode,
                    features.Https,
                    features.HasTitle,
                    features.TitleLength,
                    features.HasMetaDescription,
                    features.MetaDescriptionLength,
                    features.HasH1,
                    features.H1Count,
                    features.H2Count,
                    features.HasCanonical,
                    features.IsNoIndex,
                    features.HasHtmlLang,
                    features.HtmlLang,
                    features.HasStructuredData,
                    string.Join(", ", features.StructuredDataTypes),
                    features.HasAuthorSignal,
                    features.HasAuthorPageSignal,
                    features.HasAboutSignal,
                    features.HasContactSignal,
                    features.HasReferenceSignal,
                    features.HasFreshnessSignal,
                    features.ParsedUpdatedAtUtc,
                    features.ReadabilityScore,
                    features.TopicalCoverageScore,
                    features.CompositeScore,
                    System.Text.Json.JsonSerializer.Serialize(features),
                    features.HasSchemaProduct,
                    features.HasSchemaArticle,
                    features.HasSchemaReview,
                    features.HasSchemaFAQPage,
                    features.HasSchemaBreadcrumbList,
                    features.HasSchemaOrganization,
                    features.HasSchemaLocalBusiness,
                    features.HasSchemaOffer,
                    features.HasPublishedDate,
                    features.ParsedPublishedAtUtc,
                    features.HasModifiedDate,
                    features.ParsedModifiedAtUtc,
                    features.AgeInDaysAtAnalysis,
                    features.FreshnessBucket,
                    features.HasByline,
                    features.HasAuthorName,
                    features.HasEditorialPolicySignal,
                    features.HasReviewPolicySignal,
                    features.H3Count,
                    features.HeadingStructureScore,
                    features.WordCount,
                    features.InternalLinkCount,
                    features.OutboundLinkCount,
                    features.LanguageMatchesQuery,
                    features.QueryInTitle,
                    features.QueryInH1,
                    features.QueryTermCoverageBody,
                    features.QueryTermCoverageOverall,
                    features.HasPrice,
                    features.DetectedCurrency,
                    features.HasOfferCue,
                    features.HasAvailabilityCue,
                    features.HasRatingCue,
                    features.HasReviewStarsCue,
                    features.HasComparisonCue,
                    features.HasBestTopCue,
                    features.HasVsCompareCue,
                    features.PageType,
                    features.PageTypeConfidence,
                    features.PageTypeSource));
            }
            catch
            {
                // Keep pipeline resilient to file-specific parse/read failures.
            }
        }

        return (seoResults, featureRecords);
    }

    private static string? TryResolveMirroredHtmlPath(string mirrorFolder, string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri))
        {
            return null;
        }

        var candidates = new List<string>();
        var hostRoot = Path.Combine(mirrorFolder, uri.Host);
        var segments = uri.AbsolutePath.Trim('/').Split('/', StringSplitOptions.RemoveEmptyEntries);
        var combined = segments.Length == 0 ? hostRoot : Path.Combine(new[] { hostRoot }.Concat(segments).ToArray());

        if (uri.AbsolutePath.EndsWith("/", StringComparison.Ordinal) || segments.Length == 0)
        {
            candidates.Add(Path.Combine(combined, "index.html"));
        }
        else
        {
            candidates.Add(combined);
            candidates.Add($"{combined}.html");
            candidates.Add(Path.Combine(combined, "index.html"));
        }

        foreach (var candidate in candidates.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        var filename = Path.GetFileName(uri.AbsolutePath);
        if (string.IsNullOrWhiteSpace(filename) || !Directory.Exists(hostRoot))
        {
            return null;
        }

        return Directory
            .EnumerateFiles(hostRoot, $"{filename}*", SearchOption.AllDirectories)
            .FirstOrDefault();
    }

    private void QueueDownloadWork(DownloadWorkItem work)
    {
        Interlocked.Increment(ref _queuedDownloadJobs);
        UpdateDownloadQueueSummary();

        _ = Task.Run(async () =>
        {
            await _downloadWorkers.WaitAsync();
            Interlocked.Decrement(ref _queuedDownloadJobs);
            Interlocked.Increment(ref _activeDownloadJobs);
            UpdateDownloadQueueSummary();

            try
            {
                await ProcessDownloadWorkAsync(work);
            }
            catch (Exception ex)
            {
                Interlocked.Increment(ref _failedDownloadJobs);
                AddLog($"Background download crashed for job {work.JobId:N}: {ex.Message}");
            }
            finally
            {
                Interlocked.Decrement(ref _activeDownloadJobs);
                _downloadWorkers.Release();
                UpdateDownloadQueueSummary();

                if (Volatile.Read(ref _queuedDownloadJobs) == 0 && Volatile.Read(ref _activeDownloadJobs) == 0)
                {
                    RunOnUiThread(() => _status.Text = "Status: All background downloads finished.");
                    AddLog("All background downloads finished.");
                }
            }
        });
    }

    private async Task ProcessDownloadWorkAsync(DownloadWorkItem work)
    {
        var downloadsRoot = Path.Combine(GetRuntimeWritableRoot(), "artifacts", work.RunPath, "downloads", work.JobId.ToString("N"));
        var request = new DownloadRequest(work.RunId, work.Urls, work.DownloadProfile, downloadsRoot);
        var result = await _wgetDownloadService.RunAsync(request);

        await _artifactCaptureService.CaptureJobJsonAsync(work.RunPath, work.JobId, "download-result", work.StepSequence, System.Text.Json.JsonSerializer.Serialize(result));
        await _runRepository.AddStepEventAsync(new RunStepEventRecord(
            Guid.NewGuid(),
            work.JobId,
            work.StepName,
            work.StepSequence,
            result.Success ? "DownloadCompleted" : "DownloadFailed",
            DateTimeOffset.UtcNow,
            result.Error ?? "ok"));

        IReadOnlyList<SeoAuditResult> seoResults = [];
        IReadOnlyList<UrlFeatureRecord> featureRecords = [];
        if (result.Success && Directory.Exists(result.MirrorFolder))
        {
            var analysis = await AnalyzeObservedUrlsAsync(result.MirrorFolder, work.Urls, work.SeoWeights, work.RunId, work.JobId, work.QueryText);
            seoResults = analysis.SeoResults;
            featureRecords = analysis.FeatureRecords;
            if (seoResults.Count > 0)
            {
                foreach (var seoResult in seoResults)
                {
                    await _runRepository.SaveSeoAuditAsync(work.RunId, work.JobId, seoResult);
                }

                foreach (var featureRecord in featureRecords)
                {
                    await _runRepository.SaveUrlFeatureAsync(featureRecord);
                }

                await _artifactCaptureService.CaptureJobJsonAsync(work.RunPath, work.JobId, "seo-results", work.StepSequence, System.Text.Json.JsonSerializer.Serialize(seoResults));
                await _artifactCaptureService.CaptureJobJsonAsync(work.RunPath, work.JobId, "url-features", work.StepSequence, System.Text.Json.JsonSerializer.Serialize(featureRecords));
                await _runRepository.AddStepEventAsync(new RunStepEventRecord(
                    Guid.NewGuid(),
                    work.JobId,
                    work.StepName,
                    work.StepSequence,
                    "SeoCompleted",
                    DateTimeOffset.UtcNow,
                    $"SEO analyzed pages: {seoResults.Count}"));
            }
        }

        if (result.Success)
        {
            Interlocked.Increment(ref _completedDownloadJobs);
        }
        else
        {
            Interlocked.Increment(ref _failedDownloadJobs);
        }

        var avg = seoResults.Count == 0 ? 0 : Math.Round(seoResults.Average(s => s.CompositeScore), 2);
        RunOnUiThread(() =>
        {
            _downloadsView.Text =
                $"Job: {work.JobId:N}{Environment.NewLine}" +
                $"Success: {result.Success}{Environment.NewLine}" +
                $"Manifest: {result.ManifestPath}{Environment.NewLine}" +
                $"Log: {result.LogPath}{Environment.NewLine}" +
                $"Mirror: {result.MirrorFolder}{Environment.NewLine}" +
                $"Error: {result.Error ?? "none"}";

            if (seoResults.Count > 0)
            {
                _seoView.Text =
                    $"Job: {work.JobId:N}{Environment.NewLine}" +
                    $"Pages analyzed: {seoResults.Count}{Environment.NewLine}" +
                    $"Average score: {avg}{Environment.NewLine}" +
                    string.Join(Environment.NewLine, seoResults.Take(10).Select(s => $"{Path.GetFileName(s.Url)} => {s.CompositeScore}"));
            }
        });

        AddLog(
            $"Background download finished for job {work.JobId:N}. " +
            $"success={result.Success}; urls={work.Urls.Count}; seoPages={seoResults.Count}; featureRows={featureRecords.Count}; avg={avg}.");
        UpdateDownloadQueueSummary();
    }

    private void UpdateDownloadQueueSummary()
    {
        var queued = Volatile.Read(ref _queuedDownloadJobs);
        var active = Volatile.Read(ref _activeDownloadJobs);
        var completed = Volatile.Read(ref _completedDownloadJobs);
        var failed = Volatile.Read(ref _failedDownloadJobs);

        RunOnUiThread(() =>
        {
            _jobSummary.Text =
                $"Queue: {_jobs.Count} jobs | DL queued: {queued} | DL active: {active} | DL done: {completed} | DL failed: {failed}";
            UpdateActionStates();
        });
    }

    private void RunOnUiThread(Action action)
    {
        try
        {
            if (Dispatcher.IsDispatchRequired)
            {
                Dispatcher.Dispatch(() =>
                {
                    try
                    {
                        action();
                    }
                    catch
                    {
                        // Ignore view-state related dispatch callback failures.
                    }
                });
            }
            else
            {
                action();
            }
        }
        catch (Exception ex)
        {
            _ = _diagnosticSink.WriteAsync("runner-ui-dispatch-error", ex.ToString());
        }
    }

    private sealed record DownloadWorkItem(
        Guid RunId,
        string RunPath,
        Guid JobId,
        string StepName,
        int StepSequence,
        IReadOnlyList<string> Urls,
        string? QueryText,
        DownloadProfile DownloadProfile,
        SeoWeights SeoWeights);

    private void UpdateStepLabel()
    {
        _step.Text = _activeJob?.CurrentStep is null
            ? "Current step: N/A"
            : $"Current step: {_activeJob.CurrentStep.Name}";
        RefreshStepInspector();
    }

    private void SetStatus(string value)
    {
        _status.Text = $"Status: {value}";
        AddLog(value);
    }

    private void RefreshQueueInspector()
    {
        _queueView.ItemsSource = _jobs
            .Select(j => $"{j.SystemId} | {j.QueryId} | {j.Lang} | {j.Status} | step={j.CurrentStepIndex}")
            .ToList();
    }

    private void RefreshSystemTabVisuals()
    {
        foreach (var (systemId, button) in _systemTabButtons)
        {
            var systemJobs = _jobs.Where(j => string.Equals(j.SystemId, systemId, StringComparison.OrdinalIgnoreCase)).ToList();
            var isActive = _activeSystem is not null && string.Equals(_activeSystem.Id, systemId, StringComparison.OrdinalIgnoreCase);
            if (isActive)
            {
                button.BackgroundColor = Color.FromArgb("#2563EB");
                button.TextColor = Colors.White;
                continue;
            }

            if (systemJobs.Count == 0)
            {
                button.BackgroundColor = Color.FromArgb("#4F46E5");
                button.TextColor = Colors.White;
                continue;
            }

            if (systemJobs.Any(j => j.Status == RunJobStatus.Failed))
            {
                button.BackgroundColor = Color.FromArgb("#DC2626");
                button.TextColor = Colors.White;
                continue;
            }

            if (systemJobs.All(j => j.Status == RunJobStatus.Completed))
            {
                button.BackgroundColor = Color.FromArgb("#16A34A");
                button.TextColor = Colors.White;
                continue;
            }

            if (systemJobs.Any(j => j.Status == RunJobStatus.Running || j.Status == RunJobStatus.WaitingForHuman))
            {
                button.BackgroundColor = Color.FromArgb("#0EA5E9");
                button.TextColor = Colors.White;
                continue;
            }

            button.BackgroundColor = Color.FromArgb("#4F46E5");
            button.TextColor = Colors.White;
        }
    }

    private void RefreshStepInspector()
    {
        if (_activeJob is null)
        {
            _stepView.ItemsSource = new[] { "No active job" };
            _promptView.Text = "No active job.";
            return;
        }

        _stepView.ItemsSource = _activeJob.Steps
            .Select(s =>
            {
                var marker = _activeJob.CurrentStep?.Sequence == s.Sequence ? ">>" : "  ";
                return $"{marker} [{s.Sequence}] {s.Name} | login={s.RequiresLogin} | extraction={s.IsExtractionStep}";
            })
            .ToList();

        var query = _projectContext.CurrentProject?.Queries.FirstOrDefault(q => q.Id == _activeJob.QueryId && q.Lang == _activeJob.Lang)
                    ?? _projectContext.CurrentProject?.Queries.FirstOrDefault(q => q.Id == _activeJob.QueryId);
        var prompt = query is not null && _activeSystem is not null
            ? _promptBuilder.BuildPrompt(query, _activeSystem)
            : "(Prompt unavailable for current job)";
        _promptView.Text =
            $"System: {_activeSystem?.DisplayName ?? _activeJob.SystemId}{Environment.NewLine}" +
            $"Query: {query?.BaseQuery ?? _activeJob.QueryId}{Environment.NewLine}" +
            $"Language: {_activeJob.Lang}{Environment.NewLine}" +
            $"Current step: {_activeJob.CurrentStep?.Name ?? "N/A"}{Environment.NewLine}{Environment.NewLine}" +
            prompt;
    }

    private void AddLog(string message)
    {
        RunOnUiThread(() =>
        {
            _runtimeLogs.Add($"{DateTime.UtcNow:HH:mm:ss} {message}");
            _logsView.Text = string.Join(Environment.NewLine, _runtimeLogs.TakeLast(80));
        });
        _ = _diagnosticSink.WriteAsync("runner-log", message);
    }

    private async Task RefreshHistoryAsync()
    {
        if (_activeJob is null)
        {
            _historyView.Text = "No active job.";
            return;
        }

        var events = await _runRepository.ListStepEventsAsync(_activeJob.Id);
        _historyView.Text = events.Count == 0
            ? "No history yet."
            : string.Join(Environment.NewLine, events.TakeLast(25).Select(e =>
                $"{e.AtUtc:HH:mm:ss} [{e.EventType}] {e.StepName} ({e.Sequence})"));
    }

    private static CollectionView BuildListView()
    {
        return new CollectionView
        {
            HeightRequest = 100,
            BackgroundColor = Colors.White,
            ItemTemplate = new DataTemplate(() =>
            {
                var label = new Label { FontSize = CompactFontSize - 1, LineBreakMode = LineBreakMode.WordWrap };
                label.SetBinding(Label.TextProperty, ".");
                return new VerticalStackLayout
                {
                    Padding = new Thickness(4, 2),
                    Children = { label }
                };
            })
        };
    }

    private static Editor BuildReadOnlyEditor(double height)
    {
        return new Editor
        {
            IsReadOnly = true,
            HeightRequest = height,
            FontSize = CompactFontSize - 1,
            AutoSize = EditorAutoSizeOption.Disabled,
            BackgroundColor = Colors.White
        };
    }

    private static View InspectorPanel(string name, View content, bool initiallyExpanded)
    {
        var body = new Grid
        {
            IsVisible = initiallyExpanded,
            Children = { content }
        };

        var toggle = new Button
        {
            Text = initiallyExpanded ? $"[-] {name}" : $"[+] {name}",
            FontAttributes = FontAttributes.Bold,
            FontSize = CompactFontSize,
            HorizontalOptions = LayoutOptions.Fill,
            Padding = new Thickness(6, 2),
            HeightRequest = 30,
            BackgroundColor = Color.FromArgb("#5B21B6"),
            TextColor = Colors.White,
            CornerRadius = 8
        };

        toggle.Clicked += (_, _) =>
        {
            body.IsVisible = !body.IsVisible;
            toggle.Text = body.IsVisible ? $"[-] {name}" : $"[+] {name}";
        };

        return new Border
        {
            Stroke = Color.FromArgb("#E5E7EB"),
            StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(12) },
            BackgroundColor = Colors.White,
            Padding = 6,
            Content = new VerticalStackLayout
            {
                Spacing = 4,
                Children =
                {
                    toggle,
                    body
                }
            }
        };
    }

    private static Button BuildActionButton(string text, ButtonTone tone)
    {
        var button = new Button
        {
            Text = text,
            FontSize = CompactFontSize,
            HeightRequest = 34,
            Padding = new Thickness(8, 2),
            CornerRadius = 9
        };

        ApplyButtonTheme(button, tone, enabled: true, recommended: false);
        return button;
    }

    private static string CompactSystemLabel(StudySystem system)
    {
        var prefix = system.Type == SystemType.Serp ? "S" : "L";
        return $"[{prefix}] {system.DisplayName}";
    }

    private async Task ToggleRunPauseAsync()
    {
        if (_isAutoRunning)
        {
            _isAutoRunning = false;
            SetStatus("Paused.");
            await SaveRunLifecycleAsync("Paused");
            UpdateRunToggleVisual();
            UpdateActionStates();
            return;
        }

        if (_historicalReplayLoaded)
        {
            AddLog("Historical replay queue started.");
            _historicalReplayLoaded = false;
        }

        _isAutoRunning = true;
        SetStatus("Running...");
        await SaveRunLifecycleAsync("Running");
        UpdateRunToggleVisual();
        UpdateActionStates();

        while (_isAutoRunning)
        {
            if (_activeJob is null || _activeJob.IsTerminal)
            {
                var activated = await ActivateNextPendingJobAsync();
                if (!activated)
                {
                    _isAutoRunning = false;
                    var hasFailures = _jobs.Any(j => j.Status == RunJobStatus.Failed);
                    SetStatus(hasFailures ? "Run finished with failures." : "Run completed for all queued jobs.");
                    await SaveRunLifecycleAsync(hasFailures ? "Failed" : "Completed", endedAtUtc: DateTimeOffset.UtcNow);
                    break;
                }
            }

            if (_activeJob is null)
            {
                _isAutoRunning = false;
                break;
            }

            if (_activeJob.Status == RunJobStatus.WaitingForHuman)
            {
                _isAutoRunning = false;
                SetStatus("Checkpoint reached. Use Resume Checkpoint.");
                await SaveRunLifecycleAsync("Paused");
                break;
            }

            await ContinueJobAsync();
            if (_activeJob.Status == RunJobStatus.WaitingForHuman)
            {
                _isAutoRunning = false;
                break;
            }

            if (_activeJob.Status == RunJobStatus.Failed)
            {
                _isAutoRunning = false;
                SetStatus("Run paused due to failure. Fix the page, then use Retry Failed Step or Redo.");
                await SaveRunLifecycleAsync("Failed");
                break;
            }

            if (_activeJob.IsTerminal)
            {
                _activeJob = null;
                _activeSystem = null;
            }

            await Task.Delay(250);
        }

        UpdateRunToggleVisual();
        UpdateActionStates();
    }

    private async Task<bool> ActivateNextPendingJobAsync()
    {
        var next = _jobs.FirstOrDefault(j => !j.IsTerminal);
        if (next is null)
        {
            return false;
        }

        return await ActivateJobAsync(next);
    }

    private async Task<bool> ActivateJobAsync(RunJob job)
    {
        var project = _projectContext.CurrentProject;
        if (project is null)
        {
            return false;
        }

        var system = project.Systems.FirstOrDefault(s => s.Id == job.SystemId);
        if (system is null)
        {
            return false;
        }

        _activeJob = job;
        _activeSystem = system;
        _tabHost = new MauiWebTabHost(system.Id, _webView);
        await _tabHost.NavigateAsync(system.DefaultUrl);
        SetStatus($"Ready: {system.DisplayName}");
        AddLog($"Activated queued job: {system.DisplayName} | {job.QueryId} | {job.Lang}");
        UpdateStepLabel();
        RefreshStepInspector();
        RefreshQueueInspector();
        RefreshSystemTabVisuals();
        UpdateActionStates();
        return true;
    }

    private async Task SaveRunLifecycleAsync(string status, DateTimeOffset? endedAtUtc = null)
    {
        if (_runId is null || _projectContext.CurrentProject is null || string.IsNullOrWhiteSpace(_runPath))
        {
            return;
        }

        await _runRepository.SaveRunAsync(new RunRecord(
            _runId.Value,
            _projectContext.CurrentProject.Id,
            _runStartedAtUtc == default ? DateTimeOffset.UtcNow : _runStartedAtUtc,
            endedAtUtc,
            status,
            ArtifactPathConventions.RunConfig(_runPath)));
    }

    private async Task UpdateRunLifecycleFromJobsAsync()
    {
        if (_runId is null || _jobs.Count == 0)
        {
            return;
        }

        if (_jobs.Any(j => j.Status == RunJobStatus.Failed))
        {
            await SaveRunLifecycleAsync("Failed");
            return;
        }

        if (_jobs.All(j => j.IsTerminal))
        {
            if (_jobs.Any(j => j.Status == RunJobStatus.Aborted))
            {
                await SaveRunLifecycleAsync("Aborted", endedAtUtc: DateTimeOffset.UtcNow);
                return;
            }

            await SaveRunLifecycleAsync("Completed", endedAtUtc: DateTimeOffset.UtcNow);
            return;
        }

        if (_jobs.Any(j => j.Status == RunJobStatus.WaitingForHuman))
        {
            await SaveRunLifecycleAsync("Paused");
            return;
        }

        await SaveRunLifecycleAsync("Running");
    }

    private void UpdateRunToggleVisual()
    {
        _runToggleButton.Text = _isAutoRunning ? "Pause" : "Run";
        ApplyButtonTheme(_runToggleButton, ButtonTone.Run, enabled: true, recommended: !_isAutoRunning);
    }

    private void UpdateActionStates()
    {
        RefreshSystemTabVisuals();

        var historyMode = _viewMode == RunnerViewMode.History;
        var hasContext = _activeJob is not null && _activeSystem is not null && _tabHost is not null;
        var waiting = _activeJob?.Status == RunJobStatus.WaitingForHuman;
        var isTerminal = _activeJob?.IsTerminal ?? false;
        var hasCaptureStep = _activeJob?.CurrentStep?.IsExtractionStep ?? false;
        var hasHistoricalRun = _selectedHistoricalRunId is not null;
        var replayPendingStart = !historyMode && _historicalReplayLoaded && !_isAutoRunning;

        _historicalRunPicker.IsVisible = historyMode;
        _refreshHistoryButton.IsVisible = historyMode;
        _backfillSavedLinksButton.IsVisible = historyMode;
        _backfillFeaturesButton.IsVisible = historyMode;
        _backfillReplayButton.IsVisible = historyMode;
        _historicalJobFilterPicker.IsVisible = historyMode;
        _selectFailedJobsButton.IsVisible = historyMode;
        _selectAllHistoricalJobsButton.IsVisible = historyMode;
        _clearHistoricalJobSelectionButton.IsVisible = historyMode;
        _historicalJobsSummary.IsVisible = historyMode;

        SetActionState(_resumeCheckpointButton, ButtonTone.Step, !historyMode && hasContext && waiting && !isTerminal, waiting);
        SetActionState(_continueButton, ButtonTone.Step, !historyMode && hasContext && !waiting && !isTerminal && !replayPendingStart, !historyMode && hasContext && !waiting && !isTerminal && !replayPendingStart);
        SetActionState(_captureButton, ButtonTone.Step, !historyMode && hasContext && !isTerminal, !historyMode && hasContext && hasCaptureStep && !isTerminal);
        SetActionState(_runDownloadButton, ButtonTone.Step, !historyMode && hasContext && !isTerminal, !historyMode && hasContext && hasCaptureStep && !isTerminal);
        SetActionState(_readyCheckButton, ButtonTone.Utility, !historyMode && _activeSystem is not null && _tabHost is not null, false);
        SetActionState(_exportCsvButton, ButtonTone.Utility, historyMode ? hasHistoricalRun : _runId is not null, false);
        SetActionState(_exportExcelButton, ButtonTone.Utility, historyMode ? hasHistoricalRun : _runId is not null, false);
        SetActionState(_backfillSavedLinksButton, ButtonTone.Utility, historyMode && hasHistoricalRun && _selectedHistoricalJobIds.Count > 0, false);
        SetActionState(_backfillFeaturesButton, ButtonTone.Utility, historyMode && hasHistoricalRun && _selectedHistoricalJobIds.Count > 0, false);
        SetActionState(_backfillReplayButton, ButtonTone.Utility, historyMode && hasHistoricalRun && _selectedHistoricalJobIds.Count > 0, false);
        SetActionState(_retryFailedStepButton, ButtonTone.Utility, !historyMode && hasContext && _activeJob?.Status == RunJobStatus.Failed, !historyMode && hasContext && _activeJob?.Status == RunJobStatus.Failed);
        SetActionState(_redoButton, ButtonTone.Utility, !historyMode && hasContext && !waiting && !(_activeJob?.Status == RunJobStatus.Completed) && !(_activeJob?.Status == RunJobStatus.Aborted), false);
        SetActionState(_abortButton, ButtonTone.Danger, !historyMode && hasContext, false);

        if (historyMode)
        {
            _nextAction.Text = hasHistoricalRun
                ? (_selectedHistoricalJobIds.Count > 0
                    ? "Next action: export, backfill, or replay the selected historical jobs."
                    : "Next action: select one or more historical jobs.")
                : "Next action: Select a historical run.";
            return;
        }

        if (!hasContext)
        {
            _nextAction.Text = "Next action: Select a system tab.";
            return;
        }

        if (replayPendingStart)
        {
            _nextAction.Text = "Next action: Click Run to replay the loaded historical jobs automatically from the first step.";
            return;
        }

        if (_activeJob?.Status == RunJobStatus.Failed)
        {
            _nextAction.Text = "Next action: fix the page, then click Retry Failed Step or Redo.";
            return;
        }

        if (isTerminal)
        {
            _nextAction.Text = "Next action: Run completed/aborted. Use Abort + Reset to restart.";
            return;
        }

        if (waiting)
        {
            _nextAction.Text = "Next action: Click 1) Resume Checkpoint.";
            return;
        }

        if (hasCaptureStep)
        {
            _nextAction.Text = "Next action: Click 2) Continue Step, then 3) Capture Snapshot or 4) Run Download.";
            return;
        }

        _nextAction.Text = "Next action: Click 2) Continue Step.";
    }

    private static void SetActionState(Button button, ButtonTone tone, bool enabled, bool recommended)
    {
        button.IsEnabled = enabled;
        ApplyButtonTheme(button, tone, enabled, recommended);
    }

    private static void ApplyButtonTheme(Button button, ButtonTone tone, bool enabled, bool recommended)
    {
        if (!enabled)
        {
            button.BackgroundColor = Color.FromArgb("#E5E7EB");
            button.TextColor = Color.FromArgb("#6B7280");
            return;
        }

        if (recommended)
        {
            button.BackgroundColor = Color.FromArgb("#16A34A");
            button.TextColor = Colors.White;
            return;
        }

        switch (tone)
        {
            case ButtonTone.Run:
                button.BackgroundColor = Color.FromArgb("#2563EB");
                button.TextColor = Colors.White;
                break;
            case ButtonTone.Step:
                button.BackgroundColor = Color.FromArgb("#4F46E5");
                button.TextColor = Colors.White;
                break;
            case ButtonTone.Utility:
                button.BackgroundColor = Color.FromArgb("#0EA5E9");
                button.TextColor = Colors.White;
                break;
            case ButtonTone.Danger:
                button.BackgroundColor = Color.FromArgb("#DC2626");
                button.TextColor = Colors.White;
                break;
            default:
                button.BackgroundColor = Color.FromArgb("#4F46E5");
                button.TextColor = Colors.White;
                break;
        }
    }

    private enum ButtonTone
    {
        Run,
        Step,
        Utility,
        Danger
    }

    private async Task ExecuteRunStepAsync(string stepName, bool pauseAtExtractionReview)
    {
        if (_activeJob is null || _activeSystem is null || _tabHost is null || _projectContext.CurrentProject is null)
        {
            return;
        }

        await LogActionReactionAsync("ExecuteRunStep", "requested", $"stepName={stepName}");

        if (string.Equals(stepName, "Navigate", StringComparison.OrdinalIgnoreCase))
        {
            await _tabHost.NavigateAsync(_activeSystem.DefaultUrl);
            AddLog($"Executed step action: Navigate -> {_activeSystem.DefaultUrl}");
            await LogActionReactionAsync("ExecuteRunStep", "completed", $"stepName={stepName};action=navigate");
            return;
        }

        var adaptersRoot = _adapterAssetPathService.ResolveAdaptersRoot();
        if (string.IsNullOrWhiteSpace(adaptersRoot))
        {
            AddLog("Execute step skipped: adapters root not found.");
            MarkJobFailed("Execute step failed: adapters root not found.");
            await LogActionReactionAsync("ExecuteRunStep", "failed", $"stepName={stepName};reason=adapters-root-missing");
            return;
        }

        var asset = await _projectAdapterResolver.ResolveForSystemAsync(adaptersRoot, _activeSystem);
        if (asset is null)
        {
            AddLog($"Execute step skipped: adapter not found for {_activeSystem.DisplayName}.");
            MarkJobFailed($"Execute step failed: adapter not found for {_activeSystem.DisplayName}.");
            await LogActionReactionAsync("ExecuteRunStep", "failed", $"stepName={stepName};reason=adapter-missing");
            return;
        }

        if (string.Equals(stepName, "SubmitQuery", StringComparison.OrdinalIgnoreCase))
        {
            var query = _projectContext.CurrentProject.Queries.FirstOrDefault(q => q.Id == _activeJob.QueryId);
            if (query is null)
            {
                AddLog("Execute step skipped: query not found.");
                MarkJobFailed("Execute step failed: query not found.");
                await LogActionReactionAsync("ExecuteRunStep", "failed", $"stepName={stepName};reason=query-missing");
                return;
            }

            var prompt = _promptBuilder.BuildPrompt(query, _activeSystem);
            var inputStep = asset.Steps.FirstOrDefault(s => string.Equals(s.Action, "type", StringComparison.OrdinalIgnoreCase));
            if (string.Equals(_activeSystem.Id, "grok", StringComparison.OrdinalIgnoreCase))
            {
                var grokInput = await EnsureGrokPromptInputAsync(prompt);
                if (IsAutomationFailure(grokInput) ||
                    grokInput.Contains("not-found", StringComparison.OrdinalIgnoreCase) ||
                    grokInput.Contains("error", StringComparison.OrdinalIgnoreCase))
                {
                    MarkJobFailed($"SubmitQuery Grok input failed: {grokInput}");
                    await LogActionReactionAsync("ExecuteRunStep", "failed", $"stepName={stepName};reason=grok-input-failed;result={grokInput}");
                    return;
                }

                var expectedLength = prompt.Length;
                var verifyRaw = await _tabHost.ExecuteScriptAsync(
                    "(() => {" +
                    " const el = document.querySelector(\"div.query-bar div[contenteditable='true'].ProseMirror, div.query-bar [contenteditable='true'], textarea[aria-label='Ask Grok anything'], textarea[placeholder*='mind'], textarea[placeholder*='help'], div.query-bar textarea, textarea\");" +
                    " if (!el) return '-1';" +
                    " if (el.isContentEditable) return String((el.innerText || el.textContent || '').length);" +
                    " return String((el.value || '').length);" +
                    "})();");

                if (!int.TryParse(verifyRaw, out var actualLength) || actualLength < Math.Max(4, expectedLength / 2))
                {
                    AddLog($"Grok prompt verify mismatch (expected~{expectedLength}, actual={verifyRaw}); retrying input guard.");
                    var retry = await EnsureGrokPromptInputAsync(prompt);
                    AddLog($"Grok prompt retry result: {retry}");

                    var verifyRetryRaw = await _tabHost.ExecuteScriptAsync(
                        "(() => {" +
                        " const el = document.querySelector(\"div.query-bar div[contenteditable='true'].ProseMirror, div.query-bar [contenteditable='true'], div.query-bar textarea[aria-label='Ask Grok anything'], div.query-bar textarea, textarea[aria-label='Ask Grok anything'], textarea\");" +
                        " if (!el) return '-1';" +
                        " if (el.isContentEditable) return String((el.innerText || el.textContent || '').length);" +
                        " return String((el.value || '').length);" +
                        "})();");
                    if (!int.TryParse(verifyRetryRaw, out var retryLength) || retryLength < Math.Max(4, expectedLength / 2))
                    {
                        MarkJobFailed($"SubmitQuery Grok input verification failed (expected~{expectedLength}, actual={verifyRetryRaw}).");
                        await LogActionReactionAsync("ExecuteRunStep", "failed", $"stepName={stepName};reason=grok-input-verify-failed;actual={verifyRetryRaw}");
                        return;
                    }
                }
            }
            else if (string.Equals(_activeSystem.Id, "claude", StringComparison.OrdinalIgnoreCase))
            {
                var claudeInput = await EnsureClaudePromptInputAsync(prompt);
                if (IsAutomationFailure(claudeInput) ||
                    claudeInput.Contains("not-found", StringComparison.OrdinalIgnoreCase) ||
                    claudeInput.Contains("error", StringComparison.OrdinalIgnoreCase))
                {
                    MarkJobFailed($"SubmitQuery Claude input failed: {claudeInput}");
                    await LogActionReactionAsync("ExecuteRunStep", "failed", $"stepName={stepName};reason=claude-input-failed;result={claudeInput}");
                    return;
                }

                var expectedLength = prompt.Length;
                var verifyRaw = await _tabHost.ExecuteScriptAsync(
                    "(() => {" +
                    " const el = document.querySelector(\"div[data-testid='chat-input'][contenteditable='true'].ProseMirror, div[data-testid='chat-input'][contenteditable='true'], fieldset:not([inert]) [contenteditable='true'][role='textbox']\");" +
                    " if (!el) return '-1';" +
                    " return String((el.innerText || el.textContent || '').length);" +
                    "})();");

                if (!int.TryParse(verifyRaw, out var actualLength) || actualLength < Math.Max(4, expectedLength / 2))
                {
                    AddLog($"Claude prompt verify mismatch (expected~{expectedLength}, actual={verifyRaw}); retrying input guard.");
                    var retry = await EnsureClaudePromptInputAsync(prompt);
                    AddLog($"Claude prompt retry result: {retry}");

                    var verifyRetryRaw = await _tabHost.ExecuteScriptAsync(
                        "(() => {" +
                        " const el = document.querySelector(\"div[data-testid='chat-input'][contenteditable='true'].ProseMirror, div[data-testid='chat-input'][contenteditable='true'], fieldset:not([inert]) [contenteditable='true'][role='textbox']\");" +
                        " if (!el) return '-1';" +
                        " return String((el.innerText || el.textContent || '').length);" +
                        "})();");
                    if (!int.TryParse(verifyRetryRaw, out var retryLength) || retryLength < Math.Max(4, expectedLength / 2))
                    {
                        MarkJobFailed($"SubmitQuery Claude input verification failed (expected~{expectedLength}, actual={verifyRetryRaw}).");
                        await LogActionReactionAsync("ExecuteRunStep", "failed", $"stepName={stepName};reason=claude-input-verify-failed;actual={verifyRetryRaw}");
                        return;
                    }
                }
            }
            else if (inputStep is not null)
            {
                var inputResult = await _adapterStepRunner.ExecuteAsync(_tabHost, inputStep, prompt);
                AddLog($"SubmitQuery type result: {inputResult}");
                if (IsAutomationFailure(inputResult))
                {
                    var typeFallback = await _tabHost.ExecuteScriptAsync(
                        "(() => {" +
                        $" const value = '{EscapeForScript(prompt)}';" +
                        " const selectors = [" +
                        "  \"textarea#APjFqb\", \"textarea[name='q']\", \"input[name='q']\", \"textarea\", \"input[type='text']\", \"input[type='search']\"," +
                        "  \"[contenteditable='true']\", \"[role='textbox']\", \"textarea[placeholder*='Ask']\", \"textarea[placeholder*='mind']\", \"input[placeholder*='Ask']\"" +
                        " ];" +
                        " for (const sel of selectors) {" +
                        "   const el = document.querySelector(sel);" +
                        "   if (!el) continue;" +
                        "   el.focus();" +
                        "   if ('value' in el) {" +
                        "     el.value = value;" +
                        "     el.dispatchEvent(new Event('input', { bubbles: true }));" +
                        "     el.dispatchEvent(new Event('change', { bubbles: true }));" +
                        "     return 'typed-fallback:' + sel;" +
                        "   }" +
                        "   if (el.isContentEditable) {" +
                        "     el.textContent = value;" +
                        "     el.dispatchEvent(new Event('input', { bubbles: true }));" +
                        "     return 'typed-fallback:' + sel;" +
                        "   }" +
                        " }" +
                        " return 'type-fallback-not-found';" +
                        "})();");
                    AddLog($"SubmitQuery type fallback result: {typeFallback}");
                    if (IsAutomationFailure(typeFallback) || typeFallback.Contains("not-found", StringComparison.OrdinalIgnoreCase))
                    {
                        MarkJobFailed($"SubmitQuery type failed: {inputResult}");
                        await LogActionReactionAsync("ExecuteRunStep", "failed", $"stepName={stepName};reason=type-failed;result={inputResult}");
                        return;
                    }
                }
            }

            if (string.Equals(_activeSystem.Id, "chatgpt", StringComparison.OrdinalIgnoreCase))
            {
                await EnsureChatGptSearchEnabledAsync();
            }

            var submitStep = asset.Steps.FirstOrDefault(s =>
                string.Equals(s.Action, "click", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(s.Action, "submit", StringComparison.OrdinalIgnoreCase));
            if (submitStep is not null)
            {
                var clickResult = await _adapterStepRunner.ExecuteAsync(_tabHost, submitStep, prompt);
                AddLog($"SubmitQuery submit result: {clickResult}");
                if (IsAutomationFailure(clickResult))
                {
                    var submitFallback = await _tabHost.ExecuteScriptAsync(
                        "(() => {" +
                        " const el = document.querySelector(\"textarea#APjFqb, textarea[name='q'], input[name='q'], textarea, input, [contenteditable='true'], [role='textbox']\");" +
                        " if (!el) return 'submit-fallback-target-not-found';" +
                        " el.focus();" +
                        " el.dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter', code: 'Enter', bubbles: true }));" +
                        " el.dispatchEvent(new KeyboardEvent('keyup', { key: 'Enter', code: 'Enter', bubbles: true }));" +
                        " const form = el.closest('form'); if (form) { form.submit(); return 'submit-fallback-form-submit'; }" +
                        " return 'submit-fallback-enter-dispatched';" +
                        "})();");
                    AddLog($"SubmitQuery submit fallback result: {submitFallback}");
                    if (IsAutomationFailure(submitFallback) || submitFallback.Contains("not-found", StringComparison.OrdinalIgnoreCase))
                    {
                        if (string.Equals(_activeSystem.Id, "grok", StringComparison.OrdinalIgnoreCase))
                        {
                            var grokSubmit = await EnsureGrokSubmitAsync();
                            if (!IsAutomationFailure(grokSubmit) &&
                                !grokSubmit.Contains("not-found", StringComparison.OrdinalIgnoreCase) &&
                                !grokSubmit.Contains("error", StringComparison.OrdinalIgnoreCase))
                            {
                                goto SubmitSucceeded;
                            }
                        }
                        else if (string.Equals(_activeSystem.Id, "claude", StringComparison.OrdinalIgnoreCase))
                        {
                            var claudeSubmit = await EnsureClaudeSubmitAsync();
                            if (!IsAutomationFailure(claudeSubmit) &&
                                !claudeSubmit.Contains("not-found", StringComparison.OrdinalIgnoreCase) &&
                                !claudeSubmit.Contains("error", StringComparison.OrdinalIgnoreCase))
                            {
                                goto SubmitSucceeded;
                            }
                        }

                        MarkJobFailed($"SubmitQuery submit failed: {clickResult}");
                        await LogActionReactionAsync("ExecuteRunStep", "failed", $"stepName={stepName};reason=submit-failed;result={clickResult}");
                        return;
                    }
                }
            }
            else
            {
                var fallback = await _tabHost.ExecuteScriptAsync(
                    "(() => {" +
                    " const el = document.querySelector(\"textarea#APjFqb, textarea[name='q'], input[name='q'], textarea, input\");" +
                    " if (!el) return 'submit-target-not-found';" +
                    " el.dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter', code: 'Enter', bubbles: true }));" +
                    " el.dispatchEvent(new KeyboardEvent('keyup', { key: 'Enter', code: 'Enter', bubbles: true }));" +
                    " const form = el.closest('form'); if (form) { form.submit(); return 'form-submit'; }" +
                    " return 'enter-dispatched';" +
                    "})();");
                AddLog($"SubmitQuery fallback submit result: {fallback}");
                if (IsAutomationFailure(fallback) || fallback.Contains("submit-target-not-found", StringComparison.OrdinalIgnoreCase))
                {
                    if (string.Equals(_activeSystem.Id, "grok", StringComparison.OrdinalIgnoreCase))
                    {
                        var grokSubmit = await EnsureGrokSubmitAsync();
                        if (!IsAutomationFailure(grokSubmit) &&
                            !grokSubmit.Contains("not-found", StringComparison.OrdinalIgnoreCase) &&
                            !grokSubmit.Contains("error", StringComparison.OrdinalIgnoreCase))
                        {
                            goto SubmitSucceeded;
                        }
                    }
                    else if (string.Equals(_activeSystem.Id, "claude", StringComparison.OrdinalIgnoreCase))
                    {
                        var claudeSubmit = await EnsureClaudeSubmitAsync();
                        if (!IsAutomationFailure(claudeSubmit) &&
                            !claudeSubmit.Contains("not-found", StringComparison.OrdinalIgnoreCase) &&
                            !claudeSubmit.Contains("error", StringComparison.OrdinalIgnoreCase))
                        {
                            goto SubmitSucceeded;
                        }
                    }

                    MarkJobFailed($"SubmitQuery fallback failed: {fallback}");
                    await LogActionReactionAsync("ExecuteRunStep", "failed", $"stepName={stepName};reason=fallback-submit-failed;result={fallback}");
                    return;
                }
            }

        SubmitSucceeded:
            if (string.Equals(_activeSystem.Id, "bing", StringComparison.OrdinalIgnoreCase))
            {
                await EnsureBingSearchResultsContextAsync(prompt);
            }
            else if (string.Equals(_activeSystem.Id, "yahoo", StringComparison.OrdinalIgnoreCase))
            {
                await EnsureYahooSearchResultsContextAsync(prompt);
            }

            await LogActionReactionAsync("ExecuteRunStep", "completed", $"stepName={stepName};action=type+submit");
            return;
        }

        if (stepName.StartsWith("CapturePage", StringComparison.OrdinalIgnoreCase))
        {
            var pageNumber = ExtractPageNumber(stepName);
            if (pageNumber > 1 && !string.IsNullOrWhiteSpace(asset.Extraction.NextPageSelector))
            {
                var nextResult = await _tabHost.ExecuteScriptAsync(
                    "(() => {" +
                    $" const selectors = '{EscapeForScript(asset.Extraction.NextPageSelector!)}'.split(',').map(s => s.trim()).filter(Boolean);" +
                    " for (const sel of selectors) {" +
                    "   const el = document.querySelector(sel);" +
                    "   if (el) { el.click(); return 'next-clicked:' + sel; }" +
                    " }" +
                    " return 'next-selector-not-found';" +
                    "})();");
                AddLog($"Capture step next-page result: {nextResult}");
                if (!nextResult.Contains("next-clicked", StringComparison.OrdinalIgnoreCase))
                {
                    AddLog($"Capture step could not move to next page; continuing with current page context. Result={nextResult}");
                }
            }

            if (!pauseAtExtractionReview || pageNumber > 1)
            {
                await CaptureSnapshotAsync();
            }

            var executedStep = _activeJob.Steps.FirstOrDefault(s => string.Equals(s.Name, stepName, StringComparison.OrdinalIgnoreCase));
            var hasLaterExtraction = executedStep is not null &&
                _activeJob.Steps.Any(s => s.IsExtractionStep && s.Sequence > executedStep.Sequence);
            if (!hasLaterExtraction)
            {
                await RunDownloadAsync();
            }

            await LogActionReactionAsync("ExecuteRunStep", "completed", $"stepName={stepName};action=capture-page-{pageNumber}");
            return;
        }

        if (string.Equals(stepName, "CaptureResponse", StringComparison.OrdinalIgnoreCase))
        {
            if (!pauseAtExtractionReview)
            {
                await CaptureSnapshotAsync();
            }

            await RunDownloadAsync();

            await LogActionReactionAsync("ExecuteRunStep", "completed", $"stepName={stepName};action=capture-response");
            return;
        }

        await LogActionReactionAsync("ExecuteRunStep", "completed", $"stepName={stepName};action=noop");
    }

    private static int ExtractPageNumber(string stepName)
    {
        var digits = new string(stepName.Where(char.IsDigit).ToArray());
        return int.TryParse(digits, out var page) ? page : 1;
    }

    private static string EscapeForScript(string value)
    {
        return value.Replace("\\", "\\\\").Replace("'", "\\'");
    }

    private async Task ExecuteActionAsync(string actionName, Func<Task> action)
    {
        await LogActionReactionAsync(actionName, "requested");
        try
        {
            await action();
            await LogActionReactionAsync(actionName, "completed", $"status={_activeJob?.Status};step={_activeJob?.CurrentStep?.Name ?? "N/A"}");
        }
        catch (Exception ex)
        {
            AddLog($"{actionName} failed: {ex.Message}");
            _status.Text = $"Status: {actionName} failed";
            await _diagnosticSink.WriteAsync("runner-error", $"{actionName} failed: {ex}");
            await LogActionReactionAsync(actionName, "failed", ex.Message);
            UpdateActionStates();
        }
    }

    private Task LogActionReactionAsync(string action, string reaction, string? details = null)
    {
        var system = _activeSystem?.Id ?? "none";
        var job = _activeJob?.Id.ToString("N") ?? "none";
        var status = _activeJob?.Status.ToString() ?? "none";
        var step = _activeJob?.CurrentStep?.Name ?? "N/A";
        var message =
            $"action={action};reaction={reaction};system={system};job={job};jobStatus={status};step={step}" +
            (string.IsNullOrWhiteSpace(details) ? string.Empty : $";details={details}");
        return _diagnosticSink.WriteAsync("runner-action", message);
    }

    private void MarkJobFailed(string reason, string? payload = null)
    {
        _lastFailureReason = reason;
        if (_activeJob is not null)
        {
            _activeJob.Fail(reason);
        }

        AddLog($"Job failure: {reason}");
        _ = _diagnosticSink.WriteAsync("runner-error", reason);
        _ = CaptureFailureDiagnosticsAsync(reason, payload);
    }

    private async Task CaptureFailureDiagnosticsAsync(string reason, string? payload)
    {
        if (_activeJob is null || string.IsNullOrWhiteSpace(_runPath))
        {
            return;
        }

        var stepSequence = _activeJob.CurrentStep?.Sequence ?? _activeJob.CurrentStepIndex;
        try
        {
            if (_tabHost is not null)
            {
                var html = await _tabHost.CaptureHtmlAsync();
                if (!string.IsNullOrWhiteSpace(html))
                {
                    await _artifactCaptureService.CaptureJobHtmlAsync(_runPath, _activeJob.Id, stepSequence, html);
                }
            }

            await _artifactCaptureService.CaptureJobJsonAsync(
                _runPath,
                _activeJob.Id,
                $"failure-{DateTime.UtcNow:HHmmssfff}",
                stepSequence,
                System.Text.Json.JsonSerializer.Serialize(new
                {
                    reason,
                    payload = payload ?? _lastExtractionRaw,
                    system = _activeSystem?.Id,
                    job_id = _activeJob.Id,
                    query_id = _activeJob.QueryId,
                    lang = _activeJob.Lang,
                    step = _activeJob.CurrentStep?.Name,
                    status = _activeJob.Status.ToString(),
                    at_utc = DateTimeOffset.UtcNow
                }));
        }
        catch (Exception ex)
        {
            await _diagnosticSink.WriteAsync("runner-error", $"Failure diagnostics capture failed: {ex.Message}");
        }
    }

    private static bool IsAutomationFailure(string result)
    {
        if (string.IsNullOrWhiteSpace(result))
        {
            return true;
        }

        var value = result.Trim().ToLowerInvariant();
        return value.Contains("selector-not-found", StringComparison.Ordinal) ||
               value.Contains("element-not-typeable", StringComparison.Ordinal) ||
               value.Contains("unsupported-action", StringComparison.Ordinal) ||
               value.Contains("error", StringComparison.Ordinal) ||
               value.Contains("failed", StringComparison.Ordinal);
    }

    private static bool IsNullJsResult(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return true;
        }

        var trimmed = value.Trim();
        return string.Equals(trimmed, "null", StringComparison.OrdinalIgnoreCase) ||
               string.Equals(trimmed, "undefined", StringComparison.OrdinalIgnoreCase);
    }

    private static string GetRuntimeWritableRoot()
    {
        var baseDir = AppContext.BaseDirectory;
        if (!string.IsNullOrWhiteSpace(baseDir))
        {
            try
            {
                Directory.CreateDirectory(baseDir);
                return baseDir;
            }
            catch
            {
                // Fallback below.
            }
        }

        return FileSystem.AppDataDirectory;
    }

    private enum RunnerViewMode
    {
        Live,
        History
    }

    private sealed record HistoricalRunOption(RunSummaryRecord Summary, string Label);
    private sealed record HistoricalJobOption(HistoricalRunJobStateRecord Job, string SystemDisplayName, string Label, string? LastFailureSummary);

    private static bool HistoricalJobMatchesFilter(HistoricalJobOption option, string filter)
    {
        return filter switch
        {
            "Failed" => option.Job.Status == RunJobStatus.Failed,
            "Completed" => option.Job.Status == RunJobStatus.Completed,
            "Waiting" => option.Job.Status == RunJobStatus.WaitingForHuman,
            "Pending/Running" => option.Job.Status is RunJobStatus.Pending or RunJobStatus.Running,
            _ => true
        };
    }

    private static string CompactStatus(RunJobStatus status)
    {
        return status switch
        {
            RunJobStatus.Completed => "OK",
            RunJobStatus.Failed => "FAIL",
            RunJobStatus.WaitingForHuman => "WAIT",
            RunJobStatus.Running => "RUN",
            RunJobStatus.Pending => "PEND",
            RunJobStatus.Aborted => "ABORT",
            _ => status.ToString().ToUpperInvariant()
        };
    }

    private static Color StatusColor(RunJobStatus status)
    {
        return status switch
        {
            RunJobStatus.Completed => Color.FromArgb("#15803D"),
            RunJobStatus.Failed => Color.FromArgb("#B91C1C"),
            RunJobStatus.WaitingForHuman => Color.FromArgb("#B45309"),
            RunJobStatus.Running => Color.FromArgb("#1D4ED8"),
            _ => Color.FromArgb("#374151")
        };
    }
}
