using App.Core.Contracts;
using App.Core.Interfaces;
using App.Core.Services;
using App.Adapters.Services;
using App.UI.Services;
using RoundRectangle = Microsoft.Maui.Controls.Shapes.RoundRectangle;

namespace App.UI.Pages;

public sealed class ProjectHubPage : ContentPage
{
    private readonly IProjectRepository _projectRepository;
    private readonly IProjectContext _projectContext;
    private readonly CollectionView _projectsView;
    private readonly Label _status;
    private readonly Label _selectedProjectLabel;
    private readonly Button _pinButton;
    private readonly ProjectPackageService _projectPackageService;
    private readonly AdapterAssetPathService _adapterAssetPathService;

    public ProjectHubPage(
        IProjectRepository projectRepository,
        IProjectContext projectContext,
        ProjectPackageService projectPackageService,
        AdapterAssetPathService adapterAssetPathService)
    {
        _projectRepository = projectRepository;
        _projectContext = projectContext;
        _projectPackageService = projectPackageService;
        _adapterAssetPathService = adapterAssetPathService;

        Title = "Project Hub";
        BackgroundColor = Color.FromArgb("#F5F6FB");

        _status = new Label
        {
            Text = "Ready",
            FontSize = 12,
            TextColor = Color.FromArgb("#6B7280")
        };

        _selectedProjectLabel = new Label
        {
            Text = "Selected: None",
            FontSize = 16,
            FontAttributes = FontAttributes.Bold,
            TextColor = Color.FromArgb("#5B21B6")
        };

        _projectsView = new CollectionView
        {
            SelectionMode = SelectionMode.Single,
            ItemTemplate = new DataTemplate(() =>
            {
                var name = new Label
                {
                    FontAttributes = FontAttributes.Bold,
                    FontSize = 16,
                    TextColor = Color.FromArgb("#111827")
                };
                name.SetBinding(Label.TextProperty, nameof(ProjectDefinition.Name));

                var description = new Label
                {
                    FontSize = 12,
                    TextColor = Color.FromArgb("#6B7280")
                };
                description.SetBinding(Label.TextProperty, nameof(ProjectDefinition.Description));

                var slug = new Label
                {
                    FontSize = 11,
                    TextColor = Color.FromArgb("#9CA3AF")
                };
                slug.SetBinding(Label.TextProperty, nameof(ProjectDefinition.Slug));

                return new Border
                {
                    Stroke = Color.FromArgb("#E5E7EB"),
                    StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(12) },
                    StrokeThickness = 1,
                    BackgroundColor = Colors.White,
                    Padding = new Thickness(14, 10),
                    Margin = new Thickness(0, 0, 0, 8),
                    Content = new VerticalStackLayout
                    {
                        Spacing = 2,
                        Children = { name, description, slug }
                    }
                };
            })
        };

        _projectsView.SelectionChanged += OnSelectionChanged;

        var createButton = PrimaryButton("Create New Project");
        createButton.Clicked += OnCreateClicked;

        var cloneButton = SecondaryButton("Clone Selected");
        cloneButton.Clicked += OnCloneClicked;

        var openStudioButton = SecondaryButton("Open In Project Studio");
        openStudioButton.Clicked += async (_, _) =>
        {
            if (_projectContext.CurrentProject is not null)
            {
                _projectContext.MarkOpened(_projectContext.CurrentProject.Id);
                await ReloadAsync();
            }

            await Shell.Current.GoToAsync("//project-studio");
        };

        var openRunnerButton = SecondaryButton("Open In Runner Workspace");
        openRunnerButton.Clicked += async (_, _) =>
        {
            if (_projectContext.CurrentProject is not null)
            {
                _projectContext.MarkOpened(_projectContext.CurrentProject.Id);
                await ReloadAsync();
            }

            await Shell.Current.GoToAsync("//runner");
        };

        _pinButton = SecondaryButton("Pin/Unpin Selected");
        _pinButton.Clicked += async (_, _) =>
        {
            if (_projectContext.CurrentProject is not null)
            {
                _projectContext.TogglePinned(_projectContext.CurrentProject.Id);
                await ReloadAsync();
            }
            else
            {
                _status.Text = "Select a project first.";
            }
        };

        var exportPackageButton = GhostButton("Export Selected Package");
        exportPackageButton.Clicked += async (_, _) =>
        {
            if (_projectContext.CurrentProject is null)
            {
                _status.Text = "Select a project first.";
                return;
            }

            var adaptersRoot = _adapterAssetPathService.ResolveAdaptersRoot();
            if (string.IsNullOrWhiteSpace(adaptersRoot))
            {
                _status.Text = "Unable to locate adapters folder.";
                return;
            }

            var exports = Path.Combine(FileSystem.AppDataDirectory, "exports");
            Directory.CreateDirectory(exports);
            var zipPath = Path.Combine(exports, $"{_projectContext.CurrentProject.Slug}-package-{DateTime.UtcNow:yyyyMMddHHmmss}.zip");
            await _projectPackageService.ExportAsync(_projectContext.CurrentProject, adaptersRoot, zipPath);
            _status.Text = $"Exported package: {Path.GetFileName(zipPath)}";
        };

        var importLatestButton = GhostButton("Import Latest Package (Merge)");
        importLatestButton.Clicked += async (_, _) =>
        {
            var exports = Path.Combine(FileSystem.AppDataDirectory, "exports");
            if (!Directory.Exists(exports))
            {
                _status.Text = "No exports folder found.";
                return;
            }

            var latestZip = Directory.GetFiles(exports, "*.zip")
                .OrderByDescending(File.GetLastWriteTimeUtc)
                .FirstOrDefault();

            if (latestZip is null)
            {
                _status.Text = "No package zip found.";
                return;
            }

            var imported = await _projectPackageService.ImportAsync(latestZip);
            if (imported is null)
            {
                _status.Text = $"Failed to import: {Path.GetFileName(latestZip)}";
                return;
            }

            var finalProject = _projectContext.CurrentProject is not null
                ? _projectPackageService.Merge(_projectContext.CurrentProject, imported)
                : imported;

            await _projectRepository.SaveProjectAsync(finalProject);
            _projectContext.CurrentProject = finalProject;
            _projectContext.MarkOpened(finalProject.Id);
            await ReloadAsync();
            _status.Text = $"Imported package: {Path.GetFileName(latestZip)}";
        };

        var leftActions = new HorizontalStackLayout
        {
            Spacing = 10,
            Children =
            {
                cloneButton,
                _pinButton,
                new BoxView
                {
                    WidthRequest = 1,
                    HeightRequest = 30,
                    Color = Color.FromArgb("#E5E7EB"),
                    VerticalOptions = LayoutOptions.Center
                },
                openStudioButton,
                openRunnerButton
            }
        };

        var rightActions = new HorizontalStackLayout
        {
            Spacing = 10,
            HorizontalOptions = LayoutOptions.End,
            Children =
            {
                exportPackageButton,
                importLatestButton
            }
        };

        var actionsGrid = new Grid
        {
            ColumnDefinitions =
            {
                new ColumnDefinition(GridLength.Star),
                new ColumnDefinition(GridLength.Auto)
            },
            ColumnSpacing = 12
        };
        actionsGrid.Add(leftActions, 0, 0);
        actionsGrid.Add(rightActions, 1, 0);

        var actionCard = new Border
        {
            Stroke = Color.FromArgb("#E5E7EB"),
            StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(20) },
            StrokeThickness = 1,
            BackgroundColor = Colors.White,
            Padding = new Thickness(18, 16),
            Content = new VerticalStackLayout
            {
                Spacing = 14,
                Children =
                {
                    actionsGrid,
                    new BoxView { HeightRequest = 1, Color = Color.FromArgb("#E5E7EB") },
                    new HorizontalStackLayout
                    {
                        Spacing = 6,
                        Children =
                        {
                            _selectedProjectLabel,
                            new Grid { HorizontalOptions = LayoutOptions.Fill },
                            _status
                        }
                    }
                }
            }
        };

        var heroGrid = new Grid
        {
            ColumnDefinitions =
            {
                new ColumnDefinition(GridLength.Star),
                new ColumnDefinition(GridLength.Auto)
            },
            ColumnSpacing = 16
        };

        var heroText = new VerticalStackLayout
        {
            Spacing = 4,
            Children =
            {
                new Label
                {
                    Text = "Projects Dashboard",
                    FontSize = 52,
                    FontAttributes = FontAttributes.Bold,
                    TextColor = Color.FromArgb("#111827")
                },
                new Label
                {
                    Text = "Manage your AI and SERP retrieval studies.",
                    FontSize = 18,
                    TextColor = Color.FromArgb("#6B7280")
                }
            }
        };

        createButton.Margin = new Thickness(0, 16, 0, 0);
        createButton.HorizontalOptions = LayoutOptions.End;
        createButton.VerticalOptions = LayoutOptions.Start;

        heroGrid.Add(heroText, 0, 0);
        heroGrid.Add(createButton, 1, 0);

        Content = new ScrollView
        {
            Content = new VerticalStackLayout
            {
                Padding = new Thickness(40, 30, 40, 24),
                Spacing = 18,
                Children =
                {
                    heroGrid,
                    actionCard,
                    new Label
                    {
                        Text = "Recent + pinned projects",
                        FontSize = 34,
                        FontAttributes = FontAttributes.Bold,
                        TextColor = Color.FromArgb("#111827"),
                        Margin = new Thickness(2, 14, 0, 0)
                    },
                    new Border
                    {
                        Stroke = Color.FromArgb("#E5E7EB"),
                        StrokeThickness = 1,
                        StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(16) },
                        BackgroundColor = Colors.White,
                        Padding = new Thickness(14, 12),
                        Content = _projectsView,
                        HeightRequest = 430
                    }
                }
            }
        };
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await ReloadAsync();
    }

    private async Task ReloadAsync()
    {
        var projects = await _projectRepository.ListProjectsAsync();
        var ordered = projects
            .OrderByDescending(p => _projectContext.IsPinned(p.Id))
            .ThenByDescending(p => _projectContext.LastOpenedAtUtc.TryGetValue(p.Id, out var last) ? last : DateTimeOffset.MinValue)
            .ThenByDescending(p => p.UpdatedAtUtc)
            .ToList();

        _projectsView.ItemsSource = ordered;
        _status.Text = projects.Count == 0
            ? "No projects yet. Create one."
            : $"Loaded {projects.Count} project(s).";
    }

    private async void OnCreateClicked(object? sender, EventArgs e)
    {
        var project = ProjectDefaults.CreateTemplate();
        await _projectRepository.SaveProjectAsync(project);
        _projectContext.CurrentProject = project;
        _projectContext.MarkOpened(project.Id);
        await ReloadAsync();
    }

    private async void OnCloneClicked(object? sender, EventArgs e)
    {
        if (_projectContext.CurrentProject is not { } selected)
        {
            _status.Text = "Select a project first.";
            return;
        }

        var clone = selected with
        {
            Id = Guid.NewGuid(),
            Name = $"{selected.Name} (Clone)",
            Slug = $"{selected.Slug}-clone",
            CreatedAtUtc = DateTimeOffset.UtcNow,
            UpdatedAtUtc = DateTimeOffset.UtcNow
        };

        await _projectRepository.SaveProjectAsync(clone);
        _projectContext.CurrentProject = clone;
        _projectContext.MarkOpened(clone.Id);
        await ReloadAsync();
    }

    private void OnSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        var selected = e.CurrentSelection.OfType<ProjectDefinition>().FirstOrDefault();
        _projectContext.CurrentProject = selected;
        if (selected is not null)
        {
            _selectedProjectLabel.Text = _projectContext.IsPinned(selected.Id)
                ? $"Selected:  {selected.Name} (Pinned)"
                : $"Selected:  {selected.Name}";
            _status.Text = "Ready";
        }
        else
        {
            _selectedProjectLabel.Text = "Selected: None";
            _status.Text = "Ready";
        }
    }

    private static Button PrimaryButton(string text) => new()
    {
        Text = text,
        BackgroundColor = Color.FromArgb("#6D28D9"),
        TextColor = Colors.White,
        CornerRadius = 12,
        FontAttributes = FontAttributes.Bold,
        HeightRequest = 56,
        Padding = new Thickness(14, 0),
        MinimumWidthRequest = 210
    };

    private static Button SecondaryButton(string text) => new()
    {
        Text = text,
        BackgroundColor = Colors.White,
        TextColor = Color.FromArgb("#111827"),
        BorderColor = Color.FromArgb("#D1D5DB"),
        BorderWidth = 1,
        CornerRadius = 10,
        HeightRequest = 46,
        Padding = new Thickness(10, 0)
    };

    private static Button GhostButton(string text) => new()
    {
        Text = text,
        BackgroundColor = Color.FromArgb("#F5F3FF"),
        TextColor = Color.FromArgb("#5B21B6"),
        CornerRadius = 10,
        HeightRequest = 46,
        Padding = new Thickness(10, 0)
    };
}
