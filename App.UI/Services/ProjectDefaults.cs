using App.Core.Contracts;

namespace App.UI.Services;

public static class ProjectDefaults
{
    private static readonly HashSet<string> DisabledSystemIds = new(StringComparer.OrdinalIgnoreCase)
    {
        "meta-ai"
    };

    public static bool IsSystemAvailable(string? systemId)
    {
        if (string.IsNullOrWhiteSpace(systemId))
        {
            return false;
        }

        return !DisabledSystemIds.Contains(systemId.Trim());
    }

    public static IReadOnlyList<StudySystem> FilterAvailableSystems(IEnumerable<StudySystem> systems) =>
        systems.Where(s => IsSystemAvailable(s.Id)).ToList();

    public static ProjectDefinition CreateTemplate()
    {
        var now = DateTimeOffset.UtcNow;
        return new ProjectDefinition(
            Guid.NewGuid(),
            "AI vs SERP Baseline",
            "ai-vs-serp-baseline",
            "Baseline bilingual study template for English + pt-PT.",
            Path.Combine(FileSystem.AppDataDirectory, "projects", "ai-vs-serp-baseline"),
            "en-US",
            "Europe/Lisbon",
            1,
            "system-first",
            true,
            true,
            SupportedSystems(),
            DefaultQueries(),
            new DownloadProfile(
                "MirrorMinimal",
                "wget",
                ["google.com", "bing.com", "yahoo.com", "duckduckgo.com"],
                ["accounts.google.com"],
                512,
                2,
                30,
                "sha256",
                null,
                true),
            new SeoWeights(20, 20, 20, 15, 15, 10),
            now,
            now);
    }

    private static IReadOnlyList<StudySystem> SupportedSystems() =>
    [
        new("google", "Google Search", SystemType.Serp, "https://www.google.com", "google-serp", AdapterVersion: "1.0.0"),
        new("bing", "Bing", SystemType.Serp, "https://www.bing.com", "bing-serp", AdapterVersion: "1.0.0"),
        new("yahoo", "Yahoo Search", SystemType.Serp, "https://search.yahoo.com", "yahoo-serp", AdapterVersion: "1.0.0"),
        new("duckduckgo", "DuckDuckGo", SystemType.Serp, "https://duckduckgo.com", "duckduckgo-serp", AdapterVersion: "1.0.0"),
        new("chatgpt", "ChatGPT", SystemType.Llm, "https://chatgpt.com", "chatgpt-web", AdapterVersion: "1.0.0"),
        new("gemini", "Google Gemini", SystemType.Llm, "https://gemini.google.com", "gemini-web", AdapterVersion: "1.0.0"),
        new("claude", "Anthropic Claude", SystemType.Llm, "https://claude.ai", "claude-web", AdapterVersion: "1.0.0"),
        new("grok", "xAI Grok", SystemType.Llm, "https://grok.com", "grok-web", AdapterVersion: "1.0.0")
    ];

    private static IReadOnlyList<QuerySpec> DefaultQueries() =>
    [
        new(
            "noise_cancelling_headphones_en",
            "best noise cancelling headphones 2025",
            "en",
            "Commercial investigation query with strong SEO competition.",
            ["requirements.md"],
            2,
            20,
            " show me at least 20 different options and it is mandatory to include an URL page for each one, don't rely one one source make sure you write the 20 urls, for manual checking of information. I don't want the images, just the URLs."),
        new(
            "sustainable_running_shoes_women_en",
            "top sustainable running shoes for women",
            "en",
            "Commercial investigation query for eco-focused footwear options.",
            ["requirements.md"],
            2,
            20,
            " show me at least 20 different options and it is mandatory to include an URL page for each one, don't rely one one source make sure you write the 20 urls, for manual checking of information. I don't want the images, just the URLs."),
        new(
            "smart_home_security_monitoring_en",
            "best smart home security system with monitoring",
            "en",
            "Commercial investigation query for monitored smart security services.",
            ["requirements.md"],
            2,
            20,
            " show me at least 20 different options and it is mandatory to include an URL page for each one, don't rely one one source make sure you write the 20 urls, for manual checking of information. I don't want the images, just the URLs."),
        new(
            "travel_credit_card_lounge_en",
            "best travel credit card with airport lounge access",
            "en",
            "Commercial investigation query for financial service comparison.",
            ["requirements.md"],
            2,
            20,
            " show me at least 20 different options and it is mandatory to include an URL page for each one, don't rely one one source make sure you write the 20 urls, for manual checking of information. I don't want the images, just the URLs."),
        new(
            "gaming_laptops_under_1500_en",
            "gaming laptops under 1500 dollars",
            "en",
            "Commercial investigation query for mid-range gaming hardware.",
            ["requirements.md"],
            2,
            20,
            " show me at least 20 different options and it is mandatory to include an URL page for each one, don't rely one one source make sure you write the 20 urls, for manual checking of information. I don't want the images, just the URLs."),
        new(
            "vegan_protein_muscle_gain_en",
            "best vegan protein powder for muscle gain",
            "en",
            "Commercial investigation query for nutrition products.",
            ["requirements.md"],
            2,
            20,
            " show me at least 20 different options and it is mandatory to include an URL page for each one, don't rely one one source make sure you write the 20 urls, for manual checking of information. I don't want the images, just the URLs."),
        new(
            "cordless_vacuum_small_apartments_en",
            "lightweight cordless vacuum for small apartments",
            "en",
            "Commercial investigation query for home appliances.",
            ["requirements.md"],
            2,
            20,
            " show me at least 20 different options and it is mandatory to include an URL page for each one, don't rely one one source make sure you write the 20 urls, for manual checking of information. I don't want the images, just the URLs."),
        new(
            "full_frame_mirrorless_travel_en",
            "best full-frame mirrorless camera for travel",
            "en",
            "Commercial investigation query for prosumer cameras.",
            ["requirements.md"],
            2,
            20,
            " show me at least 20 different options and it is mandatory to include an URL page for each one, don't rely one one source make sure you write the 20 urls, for manual checking of information. I don't want the images, just the URLs."),
        new(
            "dishwasher_rebates_2025_en",
            "energy efficient dishwasher rebates 2025",
            "en",
            "Commercial and policy-adjacent query for rebate programs and products.",
            ["requirements.md"],
            2,
            20,
            " show me at least 20 different options and it is mandatory to include an URL page for each one, don't rely one one source make sure you write the 20 urls, for manual checking of information. I don't want the images, just the URLs."),
        new(
            "ergonomic_office_chair_under_400_en",
            "ergonomic office chair for remote work under 400",
            "en",
            "Commercial investigation query for home-office products.",
            ["requirements.md"],
            2,
            20,
            " show me at least 20 different options and it is mandatory to include an URL page for each one, don't rely one one source make sure you write the 20 urls, for manual checking of information. I don't want the images, just the URLs."),
        new(
            "noise_cancelling_headphones_pt",
            "melhores auscultadores com cancelamento de ruído em 2025",
            "pt-PT",
            "Versão pt-PT equivalente por intenção.",
            ["requirements.md"],
            2,
            20,
            " mostra-me pelo menos 20 opções diferentes e é obrigatório incluir um URL de página para cada uma, não te bases numa única fonte e garante que escreves os 20 URLs para verificação manual da informação. Não quero imagens, apenas os URLs."),
        new(
            "sustainable_running_shoes_women_pt",
            "melhores ténis de corrida sustentáveis para mulher",
            "pt-PT",
            "Versão pt-PT equivalente por intenção.",
            ["requirements.md"],
            2,
            20,
            " mostra-me pelo menos 20 opções diferentes e é obrigatório incluir um URL de página para cada uma, não te bases numa única fonte e garante que escreves os 20 URLs para verificação manual da informação. Não quero imagens, apenas os URLs."),
        new(
            "smart_home_security_monitoring_pt",
            "melhor sistema de segurança doméstica inteligente com monitorização",
            "pt-PT",
            "Versão pt-PT equivalente por intenção.",
            ["requirements.md"],
            2,
            20,
            " mostra-me pelo menos 20 opções diferentes e é obrigatório incluir um URL de página para cada uma, não te bases numa única fonte e garante que escreves os 20 URLs para verificação manual da informação. Não quero imagens, apenas os URLs."),
        new(
            "travel_credit_card_lounge_pt",
            "melhor cartão de crédito para viagens com acesso a lounges",
            "pt-PT",
            "Versão pt-PT equivalente por intenção.",
            ["requirements.md"],
            2,
            20,
            " mostra-me pelo menos 20 opções diferentes e é obrigatório incluir um URL de página para cada uma, não te bases numa única fonte e garante que escreves os 20 URLs para verificação manual da informação. Não quero imagens, apenas os URLs."),
        new(
            "gaming_laptops_under_1500_pt",
            "portáteis gaming até 1500 dólares",
            "pt-PT",
            "Versão pt-PT equivalente por intenção.",
            ["requirements.md"],
            2,
            20,
            " mostra-me pelo menos 20 opções diferentes e é obrigatório incluir um URL de página para cada uma, não te bases numa única fonte e garante que escreves os 20 URLs para verificação manual da informação. Não quero imagens, apenas os URLs."),
        new(
            "vegan_protein_muscle_gain_pt",
            "melhor proteína vegan para ganho de massa muscular",
            "pt-PT",
            "Versão pt-PT equivalente por intenção.",
            ["requirements.md"],
            2,
            20,
            " mostra-me pelo menos 20 opções diferentes e é obrigatório incluir um URL de página para cada uma, não te bases numa única fonte e garante que escreves os 20 URLs para verificação manual da informação. Não quero imagens, apenas os URLs."),
        new(
            "cordless_vacuum_small_apartments_pt",
            "aspirador sem fios leve para apartamentos pequenos",
            "pt-PT",
            "Versão pt-PT equivalente por intenção.",
            ["requirements.md"],
            2,
            20,
            " mostra-me pelo menos 20 opções diferentes e é obrigatório incluir um URL de página para cada uma, não te bases numa única fonte e garante que escreves os 20 URLs para verificação manual da informação. Não quero imagens, apenas os URLs."),
        new(
            "full_frame_mirrorless_travel_pt",
            "melhor câmara mirrorless full-frame para viagem",
            "pt-PT",
            "Versão pt-PT equivalente por intenção.",
            ["requirements.md"],
            2,
            20,
            " mostra-me pelo menos 20 opções diferentes e é obrigatório incluir um URL de página para cada uma, não te bases numa única fonte e garante que escreves os 20 URLs para verificação manual da informação. Não quero imagens, apenas os URLs."),
        new(
            "dishwasher_rebates_2025_pt",
            "descontos de máquinas de lavar loiça energeticamente eficientes 2025",
            "pt-PT",
            "Versão pt-PT equivalente por intenção.",
            ["requirements.md"],
            2,
            20,
            " mostra-me pelo menos 20 opções diferentes e é obrigatório incluir um URL de página para cada uma, não te bases numa única fonte e garante que escreves os 20 URLs para verificação manual da informação. Não quero imagens, apenas os URLs."),
        new(
            "ergonomic_office_chair_under_400_pt",
            "cadeira de escritório ergonómica para teletrabalho até 400",
            "pt-PT",
            "Versão pt-PT equivalente por intenção.",
            ["requirements.md"],
            2,
            20,
            " mostra-me pelo menos 20 opções diferentes e é obrigatório incluir um URL de página para cada uma, não te bases numa única fonte e garante que escreves os 20 URLs para verificação manual da informação. Não quero imagens, apenas os URLs.")
    ];
}
