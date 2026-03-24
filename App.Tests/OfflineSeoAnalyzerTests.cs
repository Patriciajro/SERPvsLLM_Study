using App.Core.Contracts;
using App.SeoAudit.Services;

namespace App.Tests;

public sealed class OfflineSeoAnalyzerTests
{
    [Fact]
    public void Analyze_ComputesPositiveScore_WhenCoreSignalsPresent()
    {
        var html = """
<html lang='en'>
  <head>
    <title>Test Page</title>
    <meta name='description' content='A short description.' />
    <link rel='canonical' href='https://example.com/test-page' />
  </head>
  <body>
    <h1>Heading</h1>
  </body>
</html>
""";

        var analyzer = new OfflineSeoAnalyzer();
        var result = analyzer.Analyze("https://example.com/test-page", html, new SeoWeights(20, 20, 20, 15, 15, 10));

        Assert.True(result.CompositeScore >= 80);
        Assert.Contains(result.Signals, s => s.Name == "Title" && s.Passed);
        Assert.Contains(result.Signals, s => s.Name == "H1" && s.Passed);
    }
}
