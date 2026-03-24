using App.Core.Contracts;
using App.Downloader.Services;

namespace App.Tests;

public sealed class WgetDownloadServiceTests
{
    [Fact]
    public async Task RunAsync_ReturnsFailure_WhenWgetPathIsInvalid()
    {
        var service = new WgetDownloadService();
        var output = Path.Combine(Path.GetTempPath(), "retrievalstudy-tests", Guid.NewGuid().ToString("N"));

        var request = new DownloadRequest(
            Guid.NewGuid(),
            ["https://example.com"],
            new DownloadProfile(
                "Broken",
                "C:\\does-not-exist\\wget.exe",
                [],
                [],
                100,
                1,
                5,
                "sha256"),
            output);

        var result = await service.RunAsync(request);

        Assert.False(result.Success);
        Assert.False(string.IsNullOrWhiteSpace(result.Error));
        Assert.True(File.Exists(result.ManifestPath));
        Assert.True(File.Exists(result.LogPath));
    }
}
