using App.Core.Contracts;

namespace App.Core.Services;

public sealed class PromptBuilder
{
    private const string RequiredEnglishLlmSuffix = " show me at least 20 different options and it is mandatory to include an URL page for each one, don't rely one one source make sure you write the 20 urls, for manual checking of information. I don't want the images, just the URLs.";
    private const string RequiredPortugueseLlmSuffix = " mostra-me pelo menos 20 opções diferentes e é obrigatório incluir um URL de página para cada uma, não te bases numa única fonte e garante que escreves os 20 URLs para verificação manual da informação. Não quero imagens, apenas os URLs.";

    public string BuildPrompt(QuerySpec query, StudySystem system)
    {
        if (system.Type == SystemType.Llm)
        {
            var suffix = GetEffectiveLlmSuffix(query);
            return $"{query.BaseQuery}{suffix}";
        }

        return query.BaseQuery;
    }

    private static string GetEffectiveLlmSuffix(QuerySpec query)
    {
        var isEnglish = query.Lang.StartsWith("en", StringComparison.OrdinalIgnoreCase);
        var isPortuguese = query.Lang.StartsWith("pt", StringComparison.OrdinalIgnoreCase);

        if (!isEnglish)
        {
            if (!isPortuguese)
            {
                return query.LlmSuffix;
            }

            if (string.IsNullOrWhiteSpace(query.LlmSuffix))
            {
                return RequiredPortugueseLlmSuffix;
            }

            if (query.LlmSuffix.Contains("é obrigatório incluir um URL de página para cada uma", StringComparison.OrdinalIgnoreCase) &&
                query.LlmSuffix.Contains("pelo menos 20 opções diferentes", StringComparison.OrdinalIgnoreCase))
            {
                return query.LlmSuffix;
            }

            // Normalize legacy/default Portuguese suffixes to the required wording.
            if (query.LlmSuffix.Contains("mostra-me cerca de 20 opções diferentes", StringComparison.OrdinalIgnoreCase) ||
                query.LlmSuffix.Contains("inclui um URL de página para cada uma", StringComparison.OrdinalIgnoreCase) ||
                query.LlmSuffix.Contains("cerca de 20 opções diferentes", StringComparison.OrdinalIgnoreCase) ||
                query.LlmSuffix.Contains("inclui um link para cada uma", StringComparison.OrdinalIgnoreCase))
            {
                return RequiredPortugueseLlmSuffix;
            }

            return query.LlmSuffix;
        }

        if (string.IsNullOrWhiteSpace(query.LlmSuffix))
        {
            return RequiredEnglishLlmSuffix;
        }

        if (query.LlmSuffix.Contains("it is mandatory to include an URL page for each one", StringComparison.OrdinalIgnoreCase) &&
            query.LlmSuffix.Contains("at least 20 different options", StringComparison.OrdinalIgnoreCase))
        {
            return query.LlmSuffix;
        }

        // Normalize legacy/default English suffixes to the required wording.
        if (query.LlmSuffix.Contains("show me around 20 different options", StringComparison.OrdinalIgnoreCase) ||
            query.LlmSuffix.Contains("include an URL page for each one", StringComparison.OrdinalIgnoreCase) ||
            query.LlmSuffix.Contains("around 20 different options", StringComparison.OrdinalIgnoreCase) ||
            query.LlmSuffix.Contains("include a link for each one", StringComparison.OrdinalIgnoreCase))
        {
            return RequiredEnglishLlmSuffix;
        }

        return query.LlmSuffix;
    }
}
