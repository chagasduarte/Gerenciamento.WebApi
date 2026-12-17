using System.Text.Json;
using Contabilidade.Application.Abstractions;
using Contabilidade.Application.Common;
using Contabilidade.Domain.Users;

namespace Contabilidade.Application.Ai;

/// <summary>Falha do assistente já com status HTTP e mensagem amigável (exibível ao usuário).</summary>
public sealed class AiException(string message, int status, string code) : Exception(message)
{
    public int Status { get; } = status;
    public string Code { get; } = code;
}

public sealed record ChatMessage(string Role, string Text, string? ImageDataUrl = null);

/// <summary>Modelo de linguagem por trás do assistente. Devolve o JSON bruto da resposta.</summary>
public interface IAiChat
{
    /// <summary>true quando o modelo roda no próprio servidor (os dados do usuário não saem dele).</summary>
    bool KeepsDataLocal { get; }

    /// <param name="vision">true quando alguma mensagem leva imagem (usa o modelo de visão).</param>
    Task<string> CompleteJsonAsync(IReadOnlyList<ChatMessage> messages, bool vision, CancellationToken ct);
}

/// <param name="Type">"Income" ou "Expense".</param>
/// <param name="Category">Nome sugerido pela IA; o front casa com as categorias do usuário.</param>
public sealed record SuggestedTransaction(string Type, string Description, decimal Amount, string Category, DateOnly Date, bool IsCard);

public sealed class SuggestTransaction(IUserRepository users, IAiChat chat, IClock clock)
{
    public const int MaxMessage = 2000;
    public const int MaxImageMb = 4;
    private const string DefaultReceiptPrompt = "Extraia a transação deste recibo/comprovante.";

    public async Task<SuggestedTransaction> ExecuteAsync(Guid userId, string? message, string? image, CancellationToken ct)
    {
        await UserGuard.EnsureRegisteredAsync(users, userId, ct);

        var hasImage = !string.IsNullOrWhiteSpace(image);
        var text = message?.Trim() ?? "";
        if (text.Length == 0 && !hasImage)
            throw new AiException("Escreva uma mensagem ou envie a foto de um recibo.", 400, "MENSAGEM_INVALIDA");
        if (text.Length > MaxMessage)
            throw new AiException($"A mensagem pode ter no máximo {MaxMessage} caracteres.", 400, "MENSAGEM_INVALIDA");

        var dataUrl = hasImage ? ReceiptImage.Prepare(image!) : null;
        var today = DateOnly.FromDateTime(clock.UtcNow);
        var system = $"""
            Você é um assistente financeiro inteligente. Extraia informações da mensagem do usuário e converta em uma transação financeira estruturada.
            Responda ESTRITAMENTE em JSON (apenas JSON, sem markdown), com exatamente estas chaves:
            - "tipo": "entrada" ou "saida"
            - "descricao": string
            - "valor": number (positivo)
            - "categoria": string
            - "data": "YYYY-MM-DD" (se não houver data explícita, assuma hoje: {today:yyyy-MM-dd})
            - "ispaycart": boolean (opcional; true apenas se for pagamento/compra no cartão)
            """;
        var messages = new List<ChatMessage>
        {
            new("system", system),
            new("user", text.Length > 0 ? text : DefaultReceiptPrompt, dataUrl),
        };

        var first = await chat.CompleteJsonAsync(messages, dataUrl is not null, ct);
        if (SuggestionParser.TryParse(first, out var suggestion)) return suggestion!;

        // Segunda tentativa, pedindo a correção do esquema.
        messages.Add(new("assistant", first));
        messages.Add(new("user", "Seu JSON está inválido para o esquema exigido. Retorne NOVAMENTE apenas JSON com as chaves: tipo, descricao, valor, categoria, data e (opcional) ispaycart. Sem texto extra."));
        var second = await chat.CompleteJsonAsync(messages, dataUrl is not null, ct);
        if (SuggestionParser.TryParse(second, out suggestion)) return suggestion!;

        throw new AiException(dataUrl is not null
            ? "Não consegui ler uma transação nesta foto. Tente uma foto mais nítida e bem enquadrada, ou descreva o gasto por texto."
            : "Não consegui identificar uma transação na mensagem. Informe, por exemplo, o valor, o que foi e a data.",
            422, "IA_SEM_RESULTADO");
    }
}

/// <summary>Valida o JSON devolvido pelo modelo (mesmo esquema estrito do sistema original).</summary>
public static class SuggestionParser
{
    private static readonly HashSet<string> Allowed = ["tipo", "descricao", "valor", "categoria", "data", "ispaycart"];

    public static bool TryParse(string json, out SuggestedTransaction? result)
    {
        result = null;
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return false;
            if (root.EnumerateObject().Any(p => !Allowed.Contains(p.Name))) return false;

            string? Str(string name) => root.TryGetProperty(name, out var e) && e.ValueKind == JsonValueKind.String ? e.GetString() : null;

            var tipo = Str("tipo");
            if (tipo is not ("entrada" or "saida")) return false;
            var desc = Str("descricao")?.Trim();
            var cat = Str("categoria")?.Trim();
            if (string.IsNullOrEmpty(desc) || string.IsNullOrEmpty(cat)) return false;
            if (!root.TryGetProperty("valor", out var v) || v.ValueKind != JsonValueKind.Number || !v.TryGetDecimal(out var amount) || amount <= 0) return false;
            if (!DateOnly.TryParseExact(Str("data"), "yyyy-MM-dd", out var date)) return false;
            var isCard = false;
            if (root.TryGetProperty("ispaycart", out var c))
            {
                if (c.ValueKind is not (JsonValueKind.True or JsonValueKind.False)) return false;
                isCard = c.GetBoolean();
            }

            result = new(tipo == "entrada" ? "Income" : "Expense", desc.Length > 200 ? desc[..200] : desc, decimal.Round(amount, 2), cat, date, isCard);
            return true;
        }
        catch (JsonException) { return false; }
    }
}

/// <summary>Valida a foto do recibo: base64 cru ou data URL; confere o tamanho e detecta o formato pelos bytes.</summary>
public static class ReceiptImage
{
    public static string Prepare(string raw)
    {
        var data = System.Text.RegularExpressions.Regex.Replace(raw.Trim(), @"^data:[^;,]*;base64,", "", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        data = System.Text.RegularExpressions.Regex.Replace(data, @"\s+", "");
        if (data.Length == 0 || !System.Text.RegularExpressions.Regex.IsMatch(data, @"^[A-Za-z0-9+/_-]+={0,2}$"))
            throw new AiException("A imagem do recibo não está em base64 válido.", 400, "IMAGEM_INVALIDA");

        if (data.Length * 3L / 4 > SuggestTransaction.MaxImageMb * 1024L * 1024)
            throw new AiException($"A foto é muito grande (máximo {SuggestTransaction.MaxImageMb} MB). Tire a foto com resolução menor ou recorte o recibo.", 413, "IMAGEM_GRANDE");

        data = data.Replace('-', '+').Replace('_', '/');
        byte[] head;
        try
        {
            var prefix = data[..Math.Min(32, data.Length)];
            prefix = prefix[..(prefix.Length / 4 * 4)];
            head = Convert.FromBase64String(prefix);
        }
        catch (FormatException) { throw new AiException("A imagem do recibo não está em base64 válido.", 400, "IMAGEM_INVALIDA"); }

        string? mime = null;
        if (head.Length >= 3 && head[0] == 0xFF && head[1] == 0xD8 && head[2] == 0xFF) mime = "image/jpeg";
        else if (head.Length >= 4 && head[0] == 0x89 && head[1] == 0x50 && head[2] == 0x4E && head[3] == 0x47) mime = "image/png";
        else if (head.Length >= 12 && System.Text.Encoding.ASCII.GetString(head, 0, 4) == "RIFF" && System.Text.Encoding.ASCII.GetString(head, 8, 4) == "WEBP") mime = "image/webp";
        if (mime is null)
            throw new AiException("Formato de imagem não suportado. Envie a foto em JPEG, PNG ou WEBP.", 415, "IMAGEM_FORMATO");
        return $"data:{mime};base64,{data}";
    }
}
