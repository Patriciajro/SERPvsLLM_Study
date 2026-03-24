namespace App.Core.Services;

public sealed class QuerySetSerializer
{
    public IReadOnlyList<Contracts.QuerySpec> Parse(string content)
    {
        if (string.IsNullOrWhiteSpace(content))
        {
            throw new FormatException("Query set content is empty.");
        }

        var trimmed = content.TrimStart();
        return trimmed.StartsWith("[", StringComparison.Ordinal)
            ? ParseJson(content)
            : ParseSimpleYaml(content);
    }

    private static IReadOnlyList<Contracts.QuerySpec> ParseJson(string json)
    {
        using var doc = System.Text.Json.JsonDocument.Parse(json);
        if (doc.RootElement.ValueKind != System.Text.Json.JsonValueKind.Array || doc.RootElement.GetArrayLength() == 0)
        {
            throw new FormatException("Query set JSON does not contain any entries.");
        }

        var items = new List<Contracts.QuerySpec>();
        var index = 0;
        foreach (var element in doc.RootElement.EnumerateArray())
        {
            index++;
            if (element.ValueKind != System.Text.Json.JsonValueKind.Object)
            {
                throw new FormatException($"Query entry #{index} must be a JSON object.");
            }

            var spec = new Contracts.QuerySpec(
                ReadString(element, "id"),
                ReadString(element, "base_query"),
                ReadString(element, "lang"),
                ReadOptionalString(element, "rationale"),
                ReadStringArray(element, "citations"),
                ReadInt(element, "serp_pages"),
                ReadInt(element, "target_results"),
                ReadString(element, "llm_suffix"),
                ReadOptionalString(element, "intent_class") ?? "commercial-consideration",
                ReadOptionalString(element, "ad_use_case") ?? "product-service",
                ReadOptionalString(element, "vertical") ?? "unspecified",
                ReadOptionalBool(element, "locality_flag"),
                ReadOptionalBool(element, "seasonal_flag"),
                ReadOptionalBool(element, "brand_flag"),
                ReadOptionalString(element, "notes"));

            ValidateSpec(spec, index);
            items.Add(spec);
        }

        return items;
    }

    private static IReadOnlyList<Contracts.QuerySpec> ParseSimpleYaml(string yaml)
    {
        // Lightweight parser for the constrained QuerySpec YAML shape from requirements.
        var rows = yaml.Replace("\r", string.Empty).Split('\n');
        var result = new List<Contracts.QuerySpec>();
        Dictionary<string, object?>? current = null;
        List<string>? citations = null;
        var rationaleLines = new List<string>();
        var inRationaleBlock = false;

        foreach (var raw in rows)
        {
            var line = raw.TrimEnd();
            if (string.IsNullOrWhiteSpace(line) || line.StartsWith('#'))
            {
                continue;
            }

            if (line.StartsWith("- id:"))
            {
                if (current is not null)
                {
                    if (inRationaleBlock)
                    {
                        current["rationale"] = string.Join('\n', rationaleLines).TrimEnd();
                        rationaleLines.Clear();
                        inRationaleBlock = false;
                    }

                    result.Add(ToSpec(current, citations ?? []));
                }

                current = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
                {
                    ["id"] = Unquote(line.Split(':', 2)[1].Trim())
                };
                citations = [];
                continue;
            }

            if (current is null)
            {
                continue;
            }

            if (inRationaleBlock)
            {
                if (line.StartsWith("    ", StringComparison.Ordinal))
                {
                    rationaleLines.Add(line[4..]);
                    continue;
                }

                current["rationale"] = string.Join('\n', rationaleLines).TrimEnd();
                rationaleLines.Clear();
                inRationaleBlock = false;
            }

            var trimmed = line.TrimStart();
            if (trimmed.StartsWith("- ") && citations is not null)
            {
                citations.Add(Unquote(trimmed[2..].Trim()));
                continue;
            }

            var idx = trimmed.IndexOf(':');
            if (idx <= 0)
            {
                continue;
            }

            var key = trimmed[..idx].Trim();
            var value = trimmed[(idx + 1)..].Trim();
            if (string.Equals(key, "rationale", StringComparison.OrdinalIgnoreCase) && value == "|")
            {
                inRationaleBlock = true;
                continue;
            }

            if (string.Equals(key, "citations", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (string.Equals(key, "serp_pages", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(key, "target_results", StringComparison.OrdinalIgnoreCase))
            {
                if (!int.TryParse(value, out var num))
                {
                    throw new FormatException($"Query set YAML has invalid integer for '{key}': '{value}'.");
                }

                current[key] = num;
            }
            else if (string.Equals(key, "locality_flag", StringComparison.OrdinalIgnoreCase) ||
                     string.Equals(key, "seasonal_flag", StringComparison.OrdinalIgnoreCase) ||
                     string.Equals(key, "brand_flag", StringComparison.OrdinalIgnoreCase))
            {
                current[key] = bool.TryParse(Unquote(value), out var flag) && flag;
            }
            else
            {
                current[key] = Unquote(value);
            }
        }

        if (current is not null)
        {
            if (inRationaleBlock)
            {
                current["rationale"] = string.Join('\n', rationaleLines).TrimEnd();
            }

            result.Add(ToSpec(current, citations ?? []));
        }

        if (result.Count == 0)
        {
            throw new FormatException("Query set YAML does not contain any entries.");
        }

        return result;
    }

    private static Contracts.QuerySpec ToSpec(IReadOnlyDictionary<string, object?> map, IReadOnlyList<string> citations)
    {
        var spec = new Contracts.QuerySpec(
            Convert.ToString(map.GetValueOrDefault("id")) ?? string.Empty,
            Convert.ToString(map.GetValueOrDefault("base_query")) ?? string.Empty,
            Convert.ToString(map.GetValueOrDefault("lang")) ?? "en",
            Convert.ToString(map.GetValueOrDefault("rationale")),
            citations,
            Convert.ToInt32(map.GetValueOrDefault("serp_pages") ?? 2),
            Convert.ToInt32(map.GetValueOrDefault("target_results") ?? 20),
            Convert.ToString(map.GetValueOrDefault("llm_suffix")) ?? string.Empty,
            Convert.ToString(map.GetValueOrDefault("intent_class")) ?? "commercial-consideration",
            Convert.ToString(map.GetValueOrDefault("ad_use_case")) ?? "product-service",
            Convert.ToString(map.GetValueOrDefault("vertical")) ?? "unspecified",
            Convert.ToBoolean(map.GetValueOrDefault("locality_flag") ?? false),
            Convert.ToBoolean(map.GetValueOrDefault("seasonal_flag") ?? false),
            Convert.ToBoolean(map.GetValueOrDefault("brand_flag") ?? false),
            Convert.ToString(map.GetValueOrDefault("notes")));

        ValidateSpec(spec, 0);
        return spec;
    }

    private static void ValidateSpec(Contracts.QuerySpec spec, int index)
    {
        var prefix = index > 0 ? $"Query entry #{index}" : "Query entry";

        if (string.IsNullOrWhiteSpace(spec.Id))
        {
            throw new FormatException($"{prefix} is missing required field 'id'.");
        }

        if (string.IsNullOrWhiteSpace(spec.BaseQuery))
        {
            throw new FormatException($"{prefix} is missing required field 'base_query'.");
        }

        if (string.IsNullOrWhiteSpace(spec.Lang))
        {
            throw new FormatException($"{prefix} is missing required field 'lang'.");
        }

        if (string.IsNullOrWhiteSpace(spec.LlmSuffix))
        {
            throw new FormatException($"{prefix} is missing required field 'llm_suffix'.");
        }

        if (spec.SerpPages < 2)
        {
            throw new FormatException($"{prefix} must have 'serp_pages' >= 2.");
        }

        if (spec.TargetResults < 20)
        {
            throw new FormatException($"{prefix} must have 'target_results' >= 20.");
        }
    }

    private static string ReadString(System.Text.Json.JsonElement element, string propertyName)
    {
        if (!element.TryGetProperty(propertyName, out var value) || value.ValueKind != System.Text.Json.JsonValueKind.String)
        {
            return string.Empty;
        }

        return value.GetString() ?? string.Empty;
    }

    private static string? ReadOptionalString(System.Text.Json.JsonElement element, string propertyName)
    {
        if (!element.TryGetProperty(propertyName, out var value) || value.ValueKind == System.Text.Json.JsonValueKind.Null)
        {
            return null;
        }

        return value.ValueKind == System.Text.Json.JsonValueKind.String
            ? value.GetString()
            : null;
    }

    private static IReadOnlyList<string> ReadStringArray(System.Text.Json.JsonElement element, string propertyName)
    {
        if (!element.TryGetProperty(propertyName, out var value) || value.ValueKind != System.Text.Json.JsonValueKind.Array)
        {
            return [];
        }

        var items = new List<string>();
        foreach (var entry in value.EnumerateArray())
        {
            if (entry.ValueKind == System.Text.Json.JsonValueKind.String && !string.IsNullOrWhiteSpace(entry.GetString()))
            {
                items.Add(entry.GetString()!);
            }
        }

        return items;
    }

    private static int ReadInt(System.Text.Json.JsonElement element, string propertyName)
    {
        if (!element.TryGetProperty(propertyName, out var value) || value.ValueKind != System.Text.Json.JsonValueKind.Number)
        {
            return 0;
        }

        return value.TryGetInt32(out var number) ? number : 0;
    }

    private static bool ReadOptionalBool(System.Text.Json.JsonElement element, string propertyName)
    {
        if (!element.TryGetProperty(propertyName, out var value))
        {
            return false;
        }

        return value.ValueKind switch
        {
            System.Text.Json.JsonValueKind.True => true,
            System.Text.Json.JsonValueKind.False => false,
            _ => false
        };
    }

    private static string Unquote(string value)
    {
        if (value.Length >= 2 &&
            ((value.StartsWith('"') && value.EndsWith('"')) || (value.StartsWith('\'') && value.EndsWith('\''))))
        {
            return value[1..^1];
        }

        return value;
    }
}
