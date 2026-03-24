using App.Adapters.Services;
using App.Core.Interfaces;
using App.Core.Services;
using App.Diagnostics.Services;
using App.Downloader.Services;
using App.Persistence.Services;
using App.SeoAudit.Services;
using App.UI.Pages;
using App.UI.Services;
using Microsoft.Extensions.Logging;

namespace App.UI;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        var builder = MauiApp.CreateBuilder();
        builder
            .UseMauiApp<App>()
            .ConfigureFonts(fonts =>
            {
                fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular");
                fonts.AddFont("OpenSans-Semibold.ttf", "OpenSansSemibold");
            });

        builder.Services.AddSingleton<IProjectContext, ProjectContext>();
        builder.Services.AddSingleton<IProjectRepository>(_ =>
            new SqliteProjectRepository(Path.Combine(FileSystem.AppDataDirectory, "metadata", "study.db")));
        builder.Services.AddSingleton<IRunRepository>(_ =>
            new SqliteRunRepository(Path.Combine(FileSystem.AppDataDirectory, "metadata", "study.db")));
        builder.Services.AddSingleton<IArtifactStore>(_ =>
            new FileArtifactStore(Path.Combine(FileSystem.AppDataDirectory, "artifacts")));
        builder.Services.AddSingleton<IDiagnosticSink>(_ =>
            new FileDiagnosticSink(Path.Combine(FileSystem.AppDataDirectory, "diagnostics")));

        builder.Services.AddSingleton<QuerySetSerializer>();
        builder.Services.AddSingleton<RunScheduler>();
        builder.Services.AddSingleton<IRunOrchestrator, RunOrchestrator>();
        builder.Services.AddSingleton<PromptBuilder>();
        builder.Services.AddSingleton<StudyUrlFilterService>();
        builder.Services.AddSingleton<LinkExtractionService>();
        builder.Services.AddSingleton<ExtractionValidationService>();
        builder.Services.AddSingleton<EnvironmentPreflightService>();
        builder.Services.AddSingleton<ProjectPackageService>();
        builder.Services.AddSingleton<RunCsvExportService>();
        builder.Services.AddSingleton<RunExcelExportService>();
        builder.Services.AddSingleton<RunBackfillService>();

        builder.Services.AddSingleton<AdapterLoader>();
        builder.Services.AddSingleton<AdapterAssetPathService>();
        builder.Services.AddSingleton<AdapterRegistry>();
        builder.Services.AddSingleton<ProjectAdapterResolver>();
        builder.Services.AddSingleton<AdapterSchemaValidator>();
        builder.Services.AddSingleton<AdapterExecutionEngine>();
        builder.Services.AddSingleton<AdapterPreflightService>();
        builder.Services.AddSingleton<AdapterStepRunner>();

        builder.Services.AddSingleton<WgetDownloadService>();
        builder.Services.AddSingleton<OfflineSeoAnalyzer>();
        builder.Services.AddSingleton<ArtifactCaptureService>();

        builder.Services.AddTransient<ProjectHubPage>();
        builder.Services.AddTransient<ProjectStudioPage>();
        builder.Services.AddTransient<RunnerWorkspacePage>();
        builder.Services.AddSingleton<AppShell>();

#if DEBUG
        builder.Logging.AddDebug();
#endif

        return builder.Build();
    }
}
