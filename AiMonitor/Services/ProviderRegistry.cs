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

            new("mistral", "Mistral AI",
                "https://status.mistral.ai/",
                "https://status.mistral.ai/api/v2/summary.json",
                ParserKind.Statuspage),

            new("groq", "Groq",
                "https://groqstatus.com/",
                "https://groqstatus.com/api/v2/summary.json",
                ParserKind.Statuspage),

            new("perplexity", "Perplexity",
                "https://status.perplexity.com/",
                "https://status.perplexity.com/api/v2/summary.json",
                ParserKind.Statuspage),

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

            new("huggingface", "Hugging Face",
                "https://status.huggingface.co/",
                "https://status.huggingface.co/api/v2/summary.json",
                ParserKind.Statuspage),

            new("replicate", "Replicate",
                "https://www.replicatestatus.com/",
                "https://www.replicatestatus.com/api/v2/summary.json",
                ParserKind.Statuspage),
        };

        _byId = All.ToDictionary(p => p.Id, p => p);
    }

    public Provider? Get(string id) => _byId.GetValueOrDefault(id);

    public bool Exists(string id) => _byId.ContainsKey(id);
}
