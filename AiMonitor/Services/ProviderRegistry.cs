using AiMonitor.Models;

namespace AiMonitor.Services;

/// <summary>
/// Static catalogue of every supported AI provider. The order of entries
/// determines the order they appear in the settings list.
/// </summary>
public sealed class ProviderRegistry
{
    private readonly Dictionary<string, Provider> _byId;

    public IReadOnlyList<Provider> All { get; }

    public ProviderRegistry()
    {
        All = new List<Provider>
        {
            // --- Default providers ----------------------------------------
            new("openai", "OpenAI",
                "https://status.openai.com/",
                "https://status.openai.com/api/v2/summary.json",
                ParserKind.Statuspage, IsDefault: true),

            new("anthropic", "Anthropic Claude",
                "https://status.claude.com/",
                "https://status.claude.com/api/v2/summary.json",
                ParserKind.Statuspage, IsDefault: true),

            // Google Cloud Status doesn't list AI Studio as a discrete
            // product, but every Gemini API outage is published there under
            // names like "Gemini" / "Generative Language API". Match those.
            new("google_aistudio", "Google Gemini / AI Studio",
                "https://aistudio.google.com/status",
                "https://status.cloud.google.com/incidents.json",
                ParserKind.GoogleCloud, IsDefault: true, ServiceTag: "Gemini"),

            // --- Optional providers ---------------------------------------
            new("google_vertex", "Google Vertex AI",
                "https://status.cloud.google.com/",
                "https://status.cloud.google.com/incidents.json",
                ParserKind.GoogleCloud, ServiceTag: "Vertex AI"),

            new("azure_openai", "Azure OpenAI",
                "https://azure.status.microsoft/",
                "https://azurestatuscdn.azureedge.net/en-us/status/feed/",
                ParserKind.Azure, ServiceTag: "Azure OpenAI"),

            new("azure_ai_foundry", "Azure AI Foundry",
                "https://azure.status.microsoft/",
                "https://azurestatuscdn.azureedge.net/en-us/status/feed/",
                ParserKind.Azure, ServiceTag: "Azure AI"),

            // Mistral runs a Checkly-hosted status page (a Nuxt SPA at
            // status.mistral.ai). Its only data path is a multi-step internal
            // POST API (a /api/status-page-resolver route plus a follow-up
            // data fetch) — no stable public GET feed exists. Marked
            // Unsupported and reported honestly as "Unknown" rather than
            // fabricating data; the old /api/v2/summary.json now returns HTML.
            new("mistral", "Mistral AI",
                "https://status.mistral.ai/",
                "https://status.mistral.ai/",
                ParserKind.Unsupported),

            new("groq", "Groq",
                "https://groqstatus.com/",
                "https://groqstatus.com/api/v2/summary.json",
                ParserKind.Statuspage),

            // Perplexity moved off Atlassian Statuspage to Instatus.
            // summary.json carries the live page state plus any active
            // incidents; Instatus exposes no public incident-history endpoint
            // so SLA is built from live observation only.
            new("perplexity", "Perplexity",
                "https://status.perplexity.com/",
                "https://status.perplexity.com/summary.json",
                ParserKind.Instatus),

            new("cohere", "Cohere",
                "https://status.cohere.com/",
                "https://status.cohere.com/api/v2/summary.json",
                ParserKind.Statuspage),

            // The custom-domain `status.deepseek.com` is hosted in cn-beijing
            // behind Alibaba's CDN and Windows SChannel/TLS clients get their
            // handshake reset by it (likely TLS-fingerprint anti-bot).
            // The underlying Atlassian Statuspage endpoint serves identical
            // data and is reachable from anywhere, so we point at it instead.
            new("deepseek", "DeepSeek",
                "https://status.deepseek.com/",
                "https://deepseek.statuspage.io/api/v2/summary.json",
                ParserKind.Statuspage),

            new("xai", "xAI",
                "https://status.x.ai/",
                "https://status.x.ai/feed.xml",
                ParserKind.XaiRss),

            // Hugging Face moved off Atlassian Statuspage to Better Stack. A
            // single index.json carries both the live state and ~90 days of
            // per-resource daily uptime history, so it feeds both the live
            // parser and the history importer.
            new("huggingface", "Hugging Face",
                "https://status.huggingface.co/",
                "https://status.huggingface.co/index.json",
                ParserKind.BetterStack),

            new("replicate", "Replicate",
                "https://www.replicatestatus.com/",
                "https://www.replicatestatus.com/api/v2/summary.json",
                ParserKind.Statuspage),

            // --- Chinese providers ---------------------------------------
            new("moonshot", "Moonshot AI (Kimi)",
                "https://status.moonshot.cn/",
                "https://status.moonshot.cn/api/v2/summary.json",
                ParserKind.Statuspage),

            new("minimax", "MiniMax",
                "https://status.minimax.io/",
                "https://status.minimax.io/api/v2/summary.json",
                ParserKind.Statuspage),

            new("siliconflow", "SiliconFlow",
                "https://status.siliconflow.cn/",
                "https://siliconflow.statuspage.io/api/v2/summary.json",
                ParserKind.Statuspage),

            // Zhipu AI / GLM publishes a custom Vue SPA at status.bigmodel.cn
            // whose JS bundles aren't served to non-browser clients and which
            // exposes no JSON/RSS endpoint. Marked Unsupported and reported
            // honestly as "Unknown"; if Zhipu later publishes a real feed,
            // point FetchUrl at it and switch the parser.
            new("zhipu", "Zhipu AI (GLM)",
                "https://status.bigmodel.cn/",
                "https://status.bigmodel.cn/",
                ParserKind.Unsupported),
        };

        _byId = All.ToDictionary(p => p.Id, p => p);
    }

    public Provider? Get(string id) => _byId.GetValueOrDefault(id);

    public bool Exists(string id) => _byId.ContainsKey(id);
}
