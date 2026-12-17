using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Contabilidade.Application.Ai;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Contabilidade.Infrastructure.Ai;

public sealed class AiOptions
{
    public const string Section = "Ai";
    /// <summary>API compatível com OpenAI: Groq (padrão) ou um Ollama local (http://ollama:11434/v1).</summary>
    public string BaseUrl { get; set; } = "https://api.groq.com/openai/v1";
    /// <summary>true quando o modelo roda no próprio servidor: só então o agente pode ver os dados do usuário.</summary>
    public bool Local { get; set; }
    public string ApiKey { get; set; } = "";
    public string TextModel { get; set; } = "openai/gpt-oss-20b";
    public string VisionModel { get; set; } = "";
}

/// <summary>Modelo de linguagem por API compatível com OpenAI (Groq, como no sistema original, ou Ollama local).</summary>
public sealed class OpenAiChat(HttpClient http, IOptions<AiOptions> options, ILogger<OpenAiChat> log) : IAiChat
{
    public bool KeepsDataLocal => options.Value.Local;

    public async Task<string> CompleteJsonAsync(IReadOnlyList<ChatMessage> messages, bool vision, CancellationToken ct)
    {
        var o = options.Value;
        if (!o.Local && string.IsNullOrWhiteSpace(o.ApiKey))
        {
            log.LogError("Ai:ApiKey não configurada.");
            throw new AiException("O assistente de IA não está disponível no momento.", 503, "IA_INDISPONIVEL");
        }
        if (string.IsNullOrWhiteSpace(o.TextModel))
            throw new AiException("O assistente de IA não está disponível no momento.", 503, "IA_INDISPONIVEL");
        if (vision && string.IsNullOrWhiteSpace(o.VisionModel))
        {
            log.LogError("Foto enviada, mas Ai:VisionModel não está configurado.");
            throw new AiException("A leitura de fotos de recibo não está disponível no momento. Descreva o gasto por texto.", 503, "IA_INDISPONIVEL");
        }

        var body = new JsonObject
        {
            ["model"] = vision ? o.VisionModel : o.TextModel,
            ["temperature"] = 0.1,
            ["response_format"] = new JsonObject { ["type"] = "json_object" },
            ["messages"] = new JsonArray(messages.Select(m => (JsonNode)new JsonObject
            {
                ["role"] = m.Role,
                ["content"] = m.ImageDataUrl is null
                    ? m.Text
                    : new JsonArray(
                        new JsonObject { ["type"] = "text", ["text"] = m.Text },
                        new JsonObject { ["type"] = "image_url", ["image_url"] = new JsonObject { ["url"] = m.ImageDataUrl } }),
            }).ToArray()),
        };

        using var req = new HttpRequestMessage(HttpMethod.Post, o.BaseUrl.TrimEnd('/') + "/chat/completions")
        {
            Content = JsonContent.Create(body),
        };
        if (!string.IsNullOrWhiteSpace(o.ApiKey)) req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", o.ApiKey);

        HttpResponseMessage res;
        try { res = await http.SendAsync(req, ct); }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            log.LogWarning(ex, "Falha de conexão com o provedor de IA.");
            throw new AiException("O serviço de IA demorou para responder. Tente novamente.", 503, "IA_INDISPONIVEL");
        }

        using (res)
        {
            if (res.StatusCode == HttpStatusCode.TooManyRequests)
                throw new AiException("Muitas solicitações à IA agora. Tente novamente em alguns instantes.", 429, "IA_LIMITE");
            if (!res.IsSuccessStatusCode)
            {
                log.LogError("Provedor de IA respondeu {Status}.", (int)res.StatusCode);
                throw new AiException("O serviço de IA está indisponível no momento. Tente novamente mais tarde.", 502, "IA_INDISPONIVEL");
            }
            var json = await res.Content.ReadFromJsonAsync<JsonElement>(ct);
            return json.TryGetProperty("choices", out var ch) && ch.GetArrayLength() > 0
                   && ch[0].TryGetProperty("message", out var msg) && msg.TryGetProperty("content", out var c)
                ? c.GetString()?.Trim() ?? "{}"
                : "{}";
        }
    }
}
