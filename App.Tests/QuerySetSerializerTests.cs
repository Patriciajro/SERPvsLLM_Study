using App.Core.Services;

namespace App.Tests;

public sealed class QuerySetSerializerTests
{
    [Fact]
    public void ParseYaml_ParsesTwoEntries()
    {
        var yaml = """
- id: q1
  base_query: "best headphones"
  lang: "en"
  rationale: |
    line one
    line two
  citations:
    - "source"
  serp_pages: 2
  target_results: 20
  llm_suffix: " include links"

- id: q2
  base_query: "melhores auscultadores"
  lang: "pt-PT"
  citations:
    - "source"
  serp_pages: 2
  target_results: 20
  llm_suffix: " inclui links"
""";

        var serializer = new QuerySetSerializer();
        var result = serializer.Parse(yaml);

        Assert.Equal(2, result.Count);
        Assert.Equal("q1", result[0].Id);
        Assert.Equal("line one\nline two", result[0].Rationale);
        Assert.Equal(20, result[1].TargetResults);
    }

    [Fact]
    public void ParseJson_ParsesEntryAndValidatesThresholds()
    {
        var json = """
[
  {
    "id": "q-json",
    "base_query": "best laptops",
    "lang": "en",
    "rationale": "test",
    "citations": ["source"],
    "serp_pages": 3,
    "target_results": 20,
    "llm_suffix": " include links"
  }
]
""";

        var serializer = new QuerySetSerializer();
        var result = serializer.Parse(json);

        Assert.Single(result);
        Assert.Equal(3, result[0].SerpPages);
    }

    [Fact]
    public void ParseYaml_ThrowsForMissingRequiredField()
    {
        var yaml = """
- id: q1
  base_query: "best headphones"
  lang: "en"
  serp_pages: 2
  target_results: 20
""";

        var serializer = new QuerySetSerializer();
        var ex = Assert.Throws<FormatException>(() => serializer.Parse(yaml));

        Assert.Contains("llm_suffix", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ParseYaml_ThrowsForInvalidDepthDirectives()
    {
        var yaml = """
- id: q1
  base_query: "best headphones"
  lang: "en"
  serp_pages: 1
  target_results: 10
  llm_suffix: " include links"
""";

        var serializer = new QuerySetSerializer();
        var ex = Assert.Throws<FormatException>(() => serializer.Parse(yaml));

        Assert.Contains("serp_pages", ex.Message, StringComparison.OrdinalIgnoreCase);
    }
}
