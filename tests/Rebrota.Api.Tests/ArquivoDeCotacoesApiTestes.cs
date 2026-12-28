using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Dapper;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;

namespace Rebrota.Api.Tests;

/// <summary>
/// "Mandar o arquivo" do "Lançar o dia": só a área técnica; grava na hora o que tem praça, UF, dia e preço, sem
/// conferência; devolve só as praças repetidas com preços diferentes, para escolher; o mesmo arquivo de novo não duplica.
/// </summary>
[Collection(ColecaoApi.Nome)]
public sealed class ArquivoDeCotacoesApiTestes(ApiDeTeste api)
{
    private const string Rota = "/api/v1/admin/cotacoes/dia/arquivo";

    private static async Task<JsonElement> CorpoAsync(HttpResponseMessage resposta) =>
        await resposta.Content.ReadFromJsonAsync<JsonElement>(ApiDeTeste.Json);

    private static async Task<HttpResponseMessage> MandarAsync(HttpClient cliente, string? json, string fonte = "Agrolink", string? categoria = null)
    {
        using var formulario = new MultipartFormDataContent { { new StringContent(fonte), "fonte" } };
        if (json is not null)
        {
            var arquivo = new ByteArrayContent(Encoding.UTF8.GetBytes(json));
            arquivo.Headers.ContentType = new MediaTypeHeaderValue("application/json");
            formulario.Add(arquivo, "arquivo", "cotacoes_diarias_boi_gordo_ba.json");
        }
        return await cliente.PostAsync(categoria is null ? Rota : $"{Rota}?categoria={categoria}", formulario);
    }

    private static string Arquivo(string produto, params (string Praca, decimal Preco, DateOnly Dia)[] registros) =>
        JsonSerializer.Serialize(new
        {
            produto,
            estado = "RR",
            fonte = "https://www.agrolink.com.br/cotacoes/boi-gordo-15kg/rr",
            registros = registros.Select(r => new
            {
                data_cotacao = r.Dia.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), praca = r.Praca, uf = "RR", preco_arroba = r.Preco,
            }),
        });

    private async Task<HttpClient> AdminAsync() => await api.EntrarAsync((await api.PessoaAsync(Perfil.Admin)).Login);

    private static string Sufixo() => string.Concat(Random.Shared.GetItems("bcdfghjklmnpqrstvxz".ToCharArray(), 8));

    private static DateOnly Hoje => DateOnly.FromDateTime(DateTime.UtcNow.AddHours(-3));

    private static async Task LancarAsync(HttpClient admin, string praca, string preco, DateOnly dia, Guid? envio = null)
    {
        var resposta = await admin.PostAsJsonAsync("/api/v1/admin/cotacoes/dia", new
        {
            categoria = "BoiGordo", data = dia, fonte = "Agrolink", envio = envio ?? Guid.NewGuid(),
            linhas = new[] { new { praca, uf = "RR", preco, lancar = true } },
        });
        Assert.True(resposta.IsSuccessStatusCode, await resposta.Content.ReadAsStringAsync());
    }

    [FatoComApi]
    public async Task LancaNaHora_SoARepetidaVoltaParaEscolher_EOMesmoArquivoNaoDuplica()
    {
        var admin = await AdminAsync();
        var s = Sufixo();
        var hoje = Hoje;
        await LancarAsync(admin, $"Conhecida {s}", "300", hoje.AddDays(-1));
        await LancarAsync(admin, $"Igual {s}", "290", hoje);
        var json = Arquivo("Boi gordo (15 kg)",
            ($"Conhecida {s}", 302m, hoje), ($"Nova {s}", 290m, hoje), ($"Repetida {s}", 284m, hoje), ($"Repetida {s}", 288m, hoje),
            ($"Igual {s}", 290m, hoje), ($"Quebrada {s}", 9999m, hoje));
        await using var conexao = await api.Fabrica.AbrirAsync();
        async Task<List<(string Praca, decimal Preco)>> GravadasAsync() =>
            [.. (await conexao.QueryAsync<(string, decimal)>(
                "SELECT praca, preco FROM cotacao_arroba WHERE praca LIKE @fim AND data = @hoje AND cancelado_em IS NULL ORDER BY praca, preco",
                new { fim = $"% {s}", hoje }))];

        var resposta = await MandarAsync(admin, json);
        Assert.True(resposta.IsSuccessStatusCode, await resposta.Content.ReadAsStringAsync());
        var d = (await CorpoAsync(resposta)).GetProperty("data");

        var arquivo = d.GetProperty("arquivo");
        Assert.Equal("2 cotações lançadas do arquivo.", arquivo.GetProperty("resumo").GetString());
        Assert.Equal($"Boi gordo, {hoje.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)}. "
            + "1 praça veio com preços diferentes no mesmo dia: marque o preço certo abaixo e lance. 1 já estava lançada com o mesmo preço. "
            + "1 praça nova: o ponto no mapa fica em Cotações, para o produtor ver a distância. "
            + $"Ficou de fora, com problema no arquivo: Quebrada {s} (preço).", arquivo.GetProperty("detalhe").GetString());
        Assert.Equal((2, 1), (arquivo.GetProperty("lancadas").GetInt32(), arquivo.GetProperty("repetidas").GetInt32()));
        Assert.Equal([($"Conhecida {s}", 302m), ($"Igual {s}", 290m), ($"Nova {s}", 290m)], await GravadasAsync());
        var (origem, fonte, url) = await conexao.QuerySingleAsync<(string, string, string)>(
            "SELECT origem, fonte, url FROM cotacao_arroba WHERE praca = @praca", new { praca = $"Nova {s}" });
        Assert.Equal(("manual", "Agrolink", "https://www.agrolink.com.br/cotacoes/boi-gordo-15kg/rr"), (origem, fonte, url));

        // O formulário volta só com a repetida (uma linha por preço, desmarcadas) e a "Outra praça"
        Assert.Equal(hoje.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), d.GetProperty("data").GetString());
        var linhas = d.GetProperty("linhas").EnumerateArray().ToList();
        Assert.Equal(3, linhas.Count);
        Assert.All(linhas[..2], l =>
        {
            Assert.Equal($"Repetida {s}", l.GetProperty("praca").GetString());
            Assert.False(l.GetProperty("lancar").GetBoolean());
            Assert.Equal("Veio com 2 preços no arquivo (R$ 284,00 e R$ 288,00): marque o certo.", l.GetProperty("confira").GetString());
        });
        Assert.Equal(["284", "288"], linhas[..2].Select(l => l.GetProperty("preco").GetString()));
        Assert.Equal(JsonValueKind.Null, linhas[2].GetProperty("praca").ValueKind);

        // O mesmo arquivo de novo: nada a mais; a repetida continua para escolher
        var outra = (await CorpoAsync(await MandarAsync(admin, json))).GetProperty("data").GetProperty("arquivo");
        Assert.Equal("Nenhuma cotação nova no arquivo.", outra.GetProperty("resumo").GetString());
        Assert.Equal(3, (await GravadasAsync()).Count);

        // Escolhida e lançada pelo formulário, o arquivo de novo não pede mais nada
        await LancarAsync(admin, $"Repetida {s}", "288", hoje, d.GetProperty("envio").GetGuid());
        var depois = (await CorpoAsync(await MandarAsync(admin, json))).GetProperty("data");
        Assert.Equal("As cotações do arquivo já estavam lançadas.", depois.GetProperty("arquivo").GetProperty("resumo").GetString());
        Assert.Equal(0, depois.GetProperty("arquivo").GetProperty("repetidas").GetInt32());
        Assert.Single(depois.GetProperty("linhas").EnumerateArray());
        Assert.Equal(4, (await GravadasAsync()).Count);
    }

    [FatoComApi]
    public async Task ACotacaoDeAmanha_FicaGuardada_ESoValeNoDia()
    {
        var admin = await AdminAsync();
        var s = Sufixo();
        var amanha = Hoje.AddDays(1);
        var resposta = await MandarAsync(admin, Arquivo("Boi gordo (15 kg)",
            ($"Noite {s}", 381.5m, amanha), ($"Repetida {s}", 376.5m, amanha), ($"Repetida {s}", 386m, amanha)));
        Assert.True(resposta.IsSuccessStatusCode, await resposta.Content.ReadAsStringAsync());
        var d = (await CorpoAsync(resposta)).GetProperty("data");
        Assert.Equal("1 cotação lançada do arquivo.", d.GetProperty("arquivo").GetProperty("resumo").GetString());
        Assert.Contains($"O preço de {amanha.ToString("dd/MM", CultureInfo.InvariantCulture)} passa a valer à meia-noite.",
            d.GetProperty("arquivo").GetProperty("detalhe").GetString());

        // A repetida volta com o dia de amanhã, e o formulário aceita a escolhida
        Assert.Equal(amanha.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), d.GetProperty("data").GetString());
        await LancarAsync(admin, $"Repetida {s}", "386", amanha, d.GetProperty("envio").GetGuid());

        // O produtor não vê hoje; vê amanhã
        var repositorio = new RepositorioCotacoes(api.Fabrica);
        async Task<List<decimal>> VistasAsync(DateOnly dia) =>
            [.. (await repositorio.PrecosNasPracasAsync(Guid.Empty, CategoriaCotacao.BoiGordo, dia)).Where(p => p.Praca.EndsWith(s, StringComparison.Ordinal))
                .Select(p => p.Preco).Order()];
        Assert.Empty(await VistasAsync(Hoje));
        Assert.Equal([381.5m, 386m], await VistasAsync(amanha));
    }

    [FatoComApi]
    public async Task ArquivoErrado_DizOMotivo_ENaoGrava()
    {
        var admin = await AdminAsync();
        var s = Sufixo();
        async Task<(string Campo, string? Mensagem)> Erro(string? json, string fonte = "Agrolink")
        {
            var resposta = await MandarAsync(admin, json, fonte);
            Assert.Equal(HttpStatusCode.BadRequest, resposta.StatusCode);
            var campo = (await CorpoAsync(resposta)).GetProperty("campos").EnumerateObject().Single();
            return (campo.Name, campo.Value.GetString());
        }

        Assert.Equal(("arquivo", "Escolha o arquivo JSON das cotações."), await Erro(null));
        Assert.Equal(("arquivo", "Não deu para ler o arquivo: mande o JSON das cotações, como o job gera."), await Erro("praça;preço"));
        Assert.Equal(("arquivo", "O arquivo é de vaca gorda: mande na aba Vaca gorda."), await Erro(Arquivo("Vaca gorda", ($"Vaca {s}", 300m, Hoje))));
        Assert.Equal(("arquivo", $"Nenhuma cotação do arquivo deu para lançar. Ficou de fora, com problema no arquivo: Depois {s} (dia)."),
            await Erro(Arquivo("Boi gordo", ($"Depois {s}", 300m, Hoje.AddDays(3)))));
        Assert.Equal(("fonte", "Use até 200 letras."), await Erro(Arquivo("Boi gordo", ($"Longa {s}", 300m, Hoje)), new string('a', 201)));

        await using var conexao = await api.Fabrica.AbrirAsync();
        Assert.Equal(0, await conexao.ExecuteScalarAsync<long>("SELECT count(*) FROM cotacao_arroba WHERE praca LIKE @fim", new { fim = $"% {s}" }));
    }

    [FatoComApi]
    public async Task SoAreaTecnica()
    {
        var json = Arquivo("Boi gordo", ($"Fora {Sufixo()}", 300m, Hoje));
        var produtor = await api.EntrarAsync((await api.PessoaAsync()).Login);
        Assert.Equal(HttpStatusCode.Forbidden, (await MandarAsync(produtor, json)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await MandarAsync(api.CreateClient(), json)).StatusCode);
    }
}
