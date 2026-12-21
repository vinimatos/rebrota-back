using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Dapper;
using Rebrota.Core.Dominio;

namespace Rebrota.Api.Tests;

/// <summary>
/// "Ler de prints" do "Lançar o dia": só a área técnica; só PNG ou JPG, até 5 por vez, sem imagem gigante; devolve o
/// formulário preenchido (com o que conferir desmarcado) e não grava nada.
/// </summary>
[Collection(ColecaoApi.Nome)]
public sealed class PrintsDeCotacaoApiTestes(ApiDeTeste api)
{
    private const string Rota = "/api/v1/admin/cotacoes/dia/prints";

    private static async Task<JsonElement> CorpoAsync(HttpResponseMessage resposta) =>
        await resposta.Content.ReadFromJsonAsync<JsonElement>(ApiDeTeste.Json);

    private static async Task<HttpResponseMessage> MandarAsync(HttpClient cliente, params byte[][] prints)
    {
        // Um campo de texto sempre: o formulário vazio nem chega a ser lido
        using var formulario = new MultipartFormDataContent { { new StringContent("1"), "marcador" } };
        var n = 0;
        foreach (var print in prints)
        {
            var arquivo = new ByteArrayContent(print);
            arquivo.Headers.ContentType = new MediaTypeHeaderValue("image/png");
            formulario.Add(arquivo, "arquivos", $"print{++n}.png");
        }
        return await cliente.PostAsync(Rota, formulario);
    }

    private async Task<HttpClient> AdminAsync() => await api.EntrarAsync((await api.PessoaAsync(Perfil.Admin)).Login);

    [FatoComApi]
    public async Task LePrints_DevolveODiaPreenchido_ENaoGrava()
    {
        var admin = await AdminAsync();
        // Só letras: nome de praça não tem algarismo
        var sufixo = string.Concat(Random.Shared.GetItems("bcdfghjklmnpqrstvxz".ToCharArray(), 8));
        var conhecida = $"Conhecida {sufixo}";
        var ontem = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(-3)).AddDays(-1);
        var hoje = ontem.AddDays(1);
        var lancar = new
        {
            categoria = "BoiGordo", data = ontem, fonte = "Agrolink", envio = Guid.NewGuid(),
            linhas = new[] { new { praca = conhecida, uf = "RR", preco = "300", lancar = true } },
        };
        var lancada = await admin.PostAsJsonAsync("/api/v1/admin/cotacoes/dia", lancar);
        Assert.True(lancada.IsSuccessStatusCode, await lancada.Content.ReadAsStringAsync());
        await using var conexao = await api.Fabrica.AbrirAsync();
        var antes = await conexao.ExecuteScalarAsync<long>("SELECT count(*) FROM cotacao_arroba");

        var dia = $"{hoje:dd/MM/yy}";
        var resposta = await MandarAsync(admin,
            LeitorDeTeste.Print($"""
                {hoje:dd/MM/yyyy}
                ☆ {conhecida} (RR) 302,00 v24% {dia} Diário | Histórico
                Nova {sufixo} (RR) 290,00 a0,5% {dia} Diário | Histórico
                Quebrada {sufixo} (8R) 290,00 v0,5% {dia}
                """),
            LeitorDeTeste.Print($"Nova {sufixo} (RR) 290,00 a0,5% {dia} Diário"));
        Assert.True(resposta.IsSuccessStatusCode, await resposta.Content.ReadAsStringAsync());
        var d = (await CorpoAsync(resposta)).GetProperty("data");

        Assert.Equal(hoje.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), d.GetProperty("data").GetString());
        Assert.Equal("Agrolink", d.GetProperty("fonte").GetString());
        var linhas = d.GetProperty("linhas").EnumerateArray().ToList();
        var c = Assert.Single(linhas, l => l.GetProperty("praca").GetString() == conhecida);
        Assert.Equal(("302", true, "▼ 2,4%", "R$ 300,00", true), (c.GetProperty("preco").GetString(), c.GetProperty("lancar").GetBoolean(),
            c.GetProperty("variacao").GetString(), c.GetProperty("ultimoPreco").GetString(), c.GetProperty("doPrint").GetBoolean()));
        Assert.Equal(JsonValueKind.Null, c.GetProperty("confira").ValueKind);
        // A mesma praça nos dois prints, com o mesmo preço: uma linha só; praça nova vem desmarcada, com o motivo
        var nova = Assert.Single(linhas, l => l.GetProperty("praca").GetString() == $"Nova {sufixo}");
        Assert.False(nova.GetProperty("lancar").GetBoolean());
        Assert.Equal("▲ 0,5%", nova.GetProperty("variacao").GetString());
        Assert.True(nova.GetProperty("nova").GetBoolean());
        Assert.Equal(JsonValueKind.Null, nova.GetProperty("confira").ValueKind);
        // A "Outra praça" continua no fim, vazia
        Assert.Equal(JsonValueKind.Null, linhas[^1].GetProperty("praca").ValueKind);

        var leitura = d.GetProperty("leitura");
        Assert.Equal("Li 2 praças em 2 prints: 1 marcada para lançar e 1 praça nova.", leitura.GetProperty("resumo").GetString());
        Assert.Equal("1 linha parecia de praça mas não deu para ler: confira no print e lance em \"Outra praça\".", leitura.GetProperty("aviso").GetString());
        Assert.Equal(antes, await conexao.ExecuteScalarAsync<long>("SELECT count(*) FROM cotacao_arroba"));
    }

    [FatoComApi]
    public async Task SoImagemDeVerdade_AteCinco_ESemImagemGigante()
    {
        var admin = await AdminAsync();
        async Task<string?> Erro(params byte[][] prints)
        {
            var corpo = await CorpoAsync(await MandarAsync(admin, prints));
            Assert.True(corpo.TryGetProperty("campos", out var campos) && campos.TryGetProperty("arquivos", out _), corpo.ToString());
            return campos.GetProperty("arquivos").GetString();
        }

        Assert.Equal("Escolha o print da tabela de cotação.", await Erro());
        Assert.Equal("Mande o print como imagem PNG ou JPG.", await Erro("<svg onload=alert(1)>"u8.ToArray()));
        Assert.Equal("Mande o print como imagem PNG ou JPG.", await Erro("%PDF-1.7 Alagoinhas (BA) 410,00"u8.ToArray()));
        Assert.Equal("O print é grande demais: corte só a parte da tabela.", await Erro(LeitorDeTeste.Print("x", 50_000, 50_000)));
        Assert.Equal("O print é grande demais: corte só a parte da tabela.", await Erro(LeitorDeTeste.Print("x", 0, 846)));
        Assert.Equal("Mande até 5 prints de uma vez.", await Erro([.. Enumerable.Range(0, 6).Select(_ => LeitorDeTeste.Print("x"))]));
        Assert.Equal("Cada print pode ter até 5 MB.", await Erro([.. LeitorDeTeste.Print(""), .. new byte[5 * 1024 * 1024]]));
        Assert.Equal("Não achei nenhuma praça com preço. Mande o print da tabela, com o nome da praça e o preço.", await Erro(LeitorDeTeste.Print("Notícias do dia")));
        Assert.Equal("Não deu para ler o print. Tente de novo com um print mais nítido, só da tabela.", await Erro(LeitorDeTeste.Print(LeitorDeTeste.Ilegivel)));

        var semLeitor = await MandarAsync(admin, LeitorDeTeste.Print(LeitorDeTeste.SemLeitor));
        Assert.Equal(HttpStatusCode.Conflict, semLeitor.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsync($"{Rota}?categoria=1", new MultipartFormDataContent())).StatusCode);
    }

    [FatoComApi]
    public async Task SoAreaTecnica()
    {
        var produtor = await api.EntrarAsync((await api.PessoaAsync()).Login);
        Assert.Equal(HttpStatusCode.Forbidden, (await MandarAsync(produtor, LeitorDeTeste.Print("Alagoinhas (BA) 410,00"))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await MandarAsync(api.CreateClient(), LeitorDeTeste.Print("Alagoinhas (BA) 410,00"))).StatusCode);
    }
}

/// <summary>A conferência do tipo e do tamanho pelo conteúdo, e o leitor de verdade sem o programa instalado.</summary>
public sealed class ImagemDoPrintTestes
{
    [Fact]
    public void Tamanho_PngEJpegPeloCabecalho_EOResto_Nulo()
    {
        Assert.Equal((874, 846), Rebrota.Api.Infrastructure.Prints.ImagemDoPrint.Tamanho(LeitorDeTeste.Print("")));
        // JPEG: SOI, um APP0 de 16 bytes e o SOF0 com altura 846 e largura 874
        byte[] jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10, .. new byte[14], 0xFF, 0xC0, 0x00, 0x11, 0x08, 0x03, 0x4E, 0x03, 0x6A, 0x03, .. new byte[9]];
        Assert.Equal((874, 846), Rebrota.Api.Infrastructure.Prints.ImagemDoPrint.Tamanho(jpeg));
        Assert.Null(Rebrota.Api.Infrastructure.Prints.ImagemDoPrint.Tamanho("GIF89a"u8));
        Assert.Null(Rebrota.Api.Infrastructure.Prints.ImagemDoPrint.Tamanho([0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x00, 0, 0, 0, 0, 0, 0]));
    }

    [Fact]
    public async Task Leitor_SemOProgramaInstalado_AvisaEmVezDeQuebrar()
    {
        var leitor = new Rebrota.Api.Infrastructure.Prints.LeitorTesseract(
            new Rebrota.Core.Servicos.ConfiguracaoCotacoes { Tesseract = "/nao/existe/tesseract" },
            Microsoft.Extensions.Logging.Abstractions.NullLogger<Rebrota.Api.Infrastructure.Prints.LeitorTesseract>.Instance);
        Assert.True((await leitor.LerAsync(LeitorDeTeste.Print(""), CancellationToken.None)).SemLeitor);
    }
}
