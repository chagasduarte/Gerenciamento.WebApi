using Contabilidade.Application.Ai;

namespace Contabilidade.Tests;

public class AiTests
{
    private sealed class FakeChat(params string[] replies) : IAiChat
    {
        public bool KeepsDataLocal { get; init; }
        private int _i;
        public List<IReadOnlyList<ChatMessage>> Calls { get; } = [];
        public bool? LastVision { get; private set; }
        public Task<string> CompleteJsonAsync(IReadOnlyList<ChatMessage> messages, bool vision, CancellationToken ct)
        {
            Calls.Add(messages.ToList());
            LastVision = vision;
            return Task.FromResult(replies[Math.Min(_i++, replies.Length - 1)]);
        }
    }

    private const string Good = """{"tipo":"saida","descricao":"Mercado","valor":230.5,"categoria":"Alimentação","data":"2026-12-14","ispaycart":true}""";
    // PNG mínimo (cabeçalho) em base64.
    private const string Png = "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNkYPhfDwAChwGA60e6kgAAAABJRU5ErkJggg==";

    private static SuggestTransaction UseCase(TestDb t, FakeChat chat) => new(t.Users, chat, t.Clock);

    [Fact]
    public async Task Texto_vira_sugestao_sem_gravar_nada()
    {
        using var t = new TestDb();
        var u = (await t.AddRegisteredUserAsync()).Id;
        var chat = new FakeChat(Good);

        var s = await UseCase(t, chat).ExecuteAsync(u, "mercado 230,50 ontem no cartão", null, default);

        Assert.Equal("Expense", s.Type);
        Assert.Equal(230.5m, s.Amount);
        Assert.Equal(new DateOnly(2026, 12, 14), s.Date);
        Assert.True(s.IsCard);
        Assert.False(chat.LastVision);
        Assert.Contains("2026-12-15", chat.Calls[0][0].Text); // "hoje" vem do relógio
        Assert.Empty((await t.Transactions.ListMonthAsync(u, 2026, 12, default)));
    }

    [Fact]
    public async Task Resposta_invalida_tem_uma_segunda_chance_e_depois_falha_com_422()
    {
        using var t = new TestDb();
        var u = (await t.AddRegisteredUserAsync()).Id;

        var ok = new FakeChat("não é json", Good);
        Assert.Equal("Mercado", (await UseCase(t, ok).ExecuteAsync(u, "mercado", null, default)).Description);
        Assert.Equal(2, ok.Calls.Count);

        var bad = new FakeChat("""{"tipo":"saida","descricao":"x","valor":-1,"categoria":"c","data":"2026-12-14"}""");
        var ex = await Assert.ThrowsAsync<AiException>(() => UseCase(t, bad).ExecuteAsync(u, "algo", null, default));
        Assert.Equal((422, "IA_SEM_RESULTADO"), (ex.Status, ex.Code));
    }

    [Theory]
    [InlineData("""{"tipo":"entrada","descricao":"Salário","valor":5000,"categoria":"Salário","data":"2026-12-05"}""", true)]
    [InlineData("""{"tipo":"outro","descricao":"x","valor":1,"categoria":"c","data":"2026-12-05"}""", false)]
    [InlineData("""{"tipo":"saida","descricao":"x","valor":1,"categoria":"c","data":"05/12/2026"}""", false)]
    [InlineData("""{"tipo":"saida","descricao":"x","valor":1,"categoria":"c","data":"2026-12-05","extra":1}""", false)]
    [InlineData("""{"tipo":"saida","descricao":"x","valor":"1","categoria":"c","data":"2026-12-05"}""", false)]
    public void Parser_aplica_o_esquema_estrito(string json, bool valid) =>
        Assert.Equal(valid, SuggestionParser.TryParse(json, out _));

    [Fact]
    public async Task Valida_mensagem_e_foto()
    {
        using var t = new TestDb();
        var u = (await t.AddRegisteredUserAsync()).Id;
        var uc = UseCase(t, new FakeChat(Good));

        Assert.Equal("MENSAGEM_INVALIDA", (await Assert.ThrowsAsync<AiException>(() => uc.ExecuteAsync(u, "  ", null, default))).Code);
        Assert.Equal("MENSAGEM_INVALIDA", (await Assert.ThrowsAsync<AiException>(() => uc.ExecuteAsync(u, new string('a', 2001), null, default))).Code);
        Assert.Equal("IMAGEM_INVALIDA", (await Assert.ThrowsAsync<AiException>(() => uc.ExecuteAsync(u, null, "***", default))).Code);
        Assert.Equal("IMAGEM_FORMATO", (await Assert.ThrowsAsync<AiException>(() => uc.ExecuteAsync(u, null, Convert.ToBase64String(new byte[64]), default))).Code);
        Assert.Equal("IMAGEM_GRANDE", (await Assert.ThrowsAsync<AiException>(() => uc.ExecuteAsync(u, null, new string('A', 6_000_000), default))).Code);
    }

    [Fact]
    public async Task Foto_usa_o_modelo_de_visao_com_prompt_padrao_e_mime_detectado()
    {
        using var t = new TestDb();
        var u = (await t.AddRegisteredUserAsync()).Id;
        var chat = new FakeChat(Good);

        await UseCase(t, chat).ExecuteAsync(u, null, "data:image/jpeg;base64," + Png, default); // prefixo mente: vale o conteúdo

        Assert.True(chat.LastVision);
        var user = chat.Calls[0][1];
        Assert.StartsWith("data:image/png;base64,", user.ImageDataUrl);
        Assert.Contains("recibo", user.Text);
    }
}
