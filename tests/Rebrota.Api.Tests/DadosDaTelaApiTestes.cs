using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Rebrota.Core.Dominio;

namespace Rebrota.Api.Tests;

/// <summary>
/// O que cada tela precisa vem na resposta dela, sem o front buscar outra rota nem ler o texto para decidir: só leitura,
/// em nome de quem e o nome da fazenda; a categoria, a quantidade e o saldo das escolhas; a cor de cada aviso.
/// </summary>
[Collection(ColecaoApi.Nome)]
public sealed class DadosDaTelaApiTestes(ApiDeTeste api)
{
    private static async Task<JsonElement> CorpoAsync(HttpResponseMessage resposta) =>
        await resposta.Content.ReadFromJsonAsync<JsonElement>(ApiDeTeste.Json);

    private static async Task<JsonElement> DadosAsync(HttpClient cliente, string rota)
    {
        var resposta = await cliente.GetAsync(rota);
        Assert.True(resposta.StatusCode == HttpStatusCode.OK, $"{rota}: {(int)resposta.StatusCode}");
        return (await CorpoAsync(resposta)).GetProperty("data");
    }

    [FatoComApi]
    public async Task TelasDoLoteEDoGado_TrazemSoLeituraEmNomeDeEAFazenda()
    {
        var c = await Cenario.MontarAsync(api);
        var (_, suporte) = await api.PessoaAsync(Perfil.Admin, suporte: true);
        var a = $"/api/v1/fazendas/{c.Fazenda}";
        string[] doLote =
        [
            $"{a}/lotes/{c.Lote}/detalhe", $"{a}/lotes/{c.Lote}/famacha", $"{a}/lotes/{c.Lote}/agua", $"{a}/lotes/{c.Lote}/animais",
            $"{a}/lotes/{c.Lote}/comparar", $"{a}/lotes/{c.Lote}/guia", $"{a}/lotes/{c.LoteLeite}/leite",
        ];
        string[] daFazenda =
        [
            $"{a}/gado/vendas", $"{a}/gado/compra", $"{a}/gado/suplemento", $"{a}/gado/reproducao", $"{a}/gado/reproducao/estacao",
            $"{a}/gado/reproducao/diagnostico", $"{a}/leite", $"{a}/leite/vendas/nova", $"{a}/leite/vendas/{c.VendaLeite}",
        ];
        var nome = (await DadosAsync(await api.EntrarAsync(c.LoginDono), a)).GetProperty("nome").GetString();

        foreach (var (cliente, emNomeDe) in new[] { (await api.EntrarAsync(c.LoginDono), (string?)null), (await api.EntrarAsync(suporte), "Pessoa de teste") })
        {
            foreach (var rota in doLote.Concat(daFazenda))
            {
                var tela = await DadosAsync(cliente, rota);
                Assert.False(tela.GetProperty("soLeitura").GetBoolean(), rota);
                Assert.Equal(emNomeDe, tela.GetProperty("emNomeDe").GetString());
            }
            foreach (var rota in daFazenda)
                Assert.Equal(nome, (await DadosAsync(cliente, rota)).GetProperty("fazenda").GetString());
            Assert.False((await DadosAsync(cliente, $"{a}/agua/represas/nova")).GetProperty("soLeitura").GetBoolean());
        }

        // O leite do lote traz a categoria (o subtítulo "Leiteiras · 12 vacas"), como a ficha
        var ficha = await DadosAsync(await api.EntrarAsync(c.LoginDono), $"{a}/lotes/{c.LoteLeite}");
        var leite = await DadosAsync(await api.EntrarAsync(c.LoginDono), $"{a}/lotes/{c.LoteLeite}/leite");
        Assert.Equal(ficha.GetProperty("lote").GetProperty("categoria").GetString(), leite.GetProperty("categoria").GetString());
    }

    [FatoComApi]
    public async Task Escolhas_TrazemCategoriaQuantidadeESaldo()
    {
        var c = await Cenario.MontarAsync(api);
        var cliente = await api.EntrarAsync(c.LoginDono);
        var a = $"/api/v1/fazendas/{c.Fazenda}";

        Assert.Equal("Garrote", (await DadosAsync(cliente, $"{a}/lotes/{c.Lote}/pesagem")).GetProperty("categoria").GetString());

        var saude = await DadosAsync(cliente, $"{a}/saude/registro");
        Assert.Equal(30, saude.GetProperty("lotes").EnumerateArray().Single(l => l.GetProperty("id").GetGuid() == c.Lote).GetProperty("quantidade").GetInt32());

        // Saída e contagem novas: o saldo pela conta ao lado de cada produto; a correção e a compra não trazem
        var saida = await DadosAsync(cliente, $"{a}/estoque/movimentos/saida");
        var boiForte = saida.GetProperty("produtos").EnumerateArray().Single(p => p.GetProperty("nome").GetString()!.Contains("Boi Forte", StringComparison.Ordinal));
        Assert.True(boiForte.GetProperty("saldoKg").GetDecimal() > 0, boiForte.ToString());
        Assert.Equal(0, (await DadosAsync(cliente, $"{a}/estoque/movimentos/compra")).GetProperty("produtos").GetArrayLength());
    }

    [FatoComApi]
    public async Task Avisos_TrazemACor()
    {
        var c = await Cenario.MontarAsync(api);
        var cliente = await api.EntrarAsync(c.LoginDono);
        var lote = $"/api/v1/fazendas/{c.Fazenda}/lotes/{c.Lote}";
        static string? Tipo(JsonElement corpo) => corpo.GetProperty("data").GetProperty("tipo").GetString();

        // Editar o lote sem mudar nada: azul
        var edicao = new { nome = "Garrotes", categoria = "garrote", quantidade = "30" };
        Assert.Equal("info", Tipo(await CorpoAsync(await cliente.PutAsJsonAsync(lote, edicao))));
        Assert.Equal("sucesso", Tipo(await CorpoAsync(await cliente.PutAsJsonAsync(lote, edicao with { nome = "Garrotes do alto" }))));

        // A água do lote: mudou em verde; do mesmo jeito, azul
        var agua = new { fontes = new[] { $"r:{c.Represa}" }, reserva = "nenhuma" };
        Assert.Equal("sucesso", Tipo(await CorpoAsync(await cliente.PutAsJsonAsync($"{lote}/agua", agua))));
        Assert.Equal("info", Tipo(await CorpoAsync(await cliente.PutAsJsonAsync($"{lote}/agua", agua))));

        // O reenvio do celular sem sinal: azul, com jaRegistrado
        var nota = new { nota = "3.5", data = c.Hoje, animais = "10", envio = Guid.NewGuid() };
        Assert.Equal("sucesso", Tipo(await CorpoAsync(await cliente.PostAsJsonAsync($"{lote}/escore", nota))));
        var reenvio = await CorpoAsync(await cliente.PostAsJsonAsync($"{lote}/escore", nota));
        Assert.True(reenvio.GetProperty("data").GetProperty("jaRegistrado").GetBoolean());
        Assert.Equal("info", Tipo(reenvio));
    }

    [FatoComApi]
    public async Task Saude_MorreramTodos_OLinkLevaASaudeDaFazenda()
    {
        var c = await Cenario.MontarAsync(api);
        var cliente = await api.EntrarAsync(c.LoginDono);
        var rota = $"/api/v1/fazendas/{c.Fazenda}/saude/registros";

        var duas = await CorpoAsync(await cliente.PostAsJsonAsync(rota, new { lote = c.Lote, tipo = "Morte", animais = "2", data = c.Hoje }));
        Assert.Equal(JsonValueKind.Null, duas.GetProperty("data").GetProperty("link").ValueKind);
        var todas = await CorpoAsync(await cliente.PostAsJsonAsync(rota, new { lote = c.Lote, tipo = "Morte", animais = "28", data = c.Hoje }));
        Assert.True(todas.GetProperty("success").GetBoolean(), todas.ToString());
        Assert.Equal($"/fazenda/{c.Fazenda}/saude", todas.GetProperty("data").GetProperty("link").GetProperty("endereco").GetString());
    }

    [FatoComApi]
    public async Task OpenApi_ObrigatorioEOQueSempreVem()
    {
        var resposta = await api.ClienteDeFora().GetAsync("/swagger/v1/swagger.json");
        Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);
        var esquemas = (await CorpoAsync(resposta)).GetProperty("components").GetProperty("schemas");
        string[] Obrigatorios(string nome) =>
            esquemas.GetProperty(nome).TryGetProperty("required", out var r) ? [.. r.EnumerateArray().Select(x => x.GetString()!)] : [];

        // A resposta: o não anulável é obrigatório; o anulável (decimal?, string?) não
        var fazenda = Obrigatorios("FazendaResumoDto");
        Assert.Contains("nome", fazenda);
        Assert.Contains("aConferir", fazenda);
        Assert.DoesNotContain("tarefas", fazenda);
        Assert.DoesNotContain("donoNome", Obrigatorios("AcessoDto"));
        Assert.Contains("hoje", Obrigatorios("DespesasDto"));
        // O pedido: o parâmetro com valor padrão pode ficar de fora
        var item = Obrigatorios("ItemRacaoRequest");
        Assert.Contains("marcado", item);
        Assert.DoesNotContain("peloLote", item);
    }

    [FatoComApi]
    public async Task Telas_TrazemODonoEOHojeDaFazenda()
    {
        var c = await Cenario.MontarAsync(api);
        var (_, login) = await api.PessoaAsync(Perfil.Admin, suporte: true);
        var suporte = await api.EntrarAsync(login);
        var dono = await api.EntrarAsync(c.LoginDono);
        var a = $"/api/v1/fazendas/{c.Fazenda}";

        // Quem vê pela fazenda de outro sabe de quem ela é: a faixa "Vendo como" e a equipe
        Assert.Equal("Pessoa de teste", (await DadosAsync(suporte, a)).GetProperty("acesso").GetProperty("donoNome").GetString());
        Assert.Equal("Pessoa de teste", (await DadosAsync(suporte, $"{a}/equipe")).GetProperty("donoNome").GetString());

        // Minhas fazendas: as tarefas e se tem conferência, sem buscar cada fazenda
        var minha = (await DadosAsync(dono, "/api/v1/fazendas")).EnumerateArray().Single(f => f.GetProperty("id").GetGuid() == c.Fazenda);
        Assert.Equal(JsonValueKind.False, minha.GetProperty("aConferir").ValueKind);
        Assert.True(minha.TryGetProperty("tarefas", out _));

        // O "hoje" vem da API: "hoje"/"ontem" nas datas sem depender do relógio do aparelho
        foreach (var rota in new[] { $"{a}/custos/despesas", $"{a}/historico/atividades", $"{a}/dividir" })
            Assert.Equal(c.Hoje, (await DadosAsync(dono, rota)).GetProperty("hoje").Deserialize<DateOnly>());
        Assert.Equal(c.Hoje, (await DadosAsync(suporte, "/api/v1/suporte")).GetProperty("hoje").Deserialize<DateOnly>());

        // O que mudou: a explicação do verde vem pronta
        Assert.False(string.IsNullOrWhiteSpace((await DadosAsync(dono, $"{a}/pastos/mudou")).GetProperty("explicaVerde").GetString()));
    }

    [FatoComApi]
    public async Task OndeFica_DizAFazendaParaQuemAbririaATela()
    {
        var c = await Cenario.MontarAsync(api);
        var (_, estranho) = await api.PessoaAsync();
        var (_, admin) = await api.PessoaAsync(Perfil.Admin);
        var dono = await api.EntrarAsync(c.LoginDono);
        var deFora = await api.EntrarAsync(estranho);
        var administrador = await api.EntrarAsync(admin);
        string[] doDono = [$"/api/v1/areas/{c.Pasto}/fazenda", $"/api/v1/areas/{c.Represa}/fazenda", $"/api/v1/lotes/{c.Lote}/fazenda", $"/api/v1/animais/{c.Animal}/fazenda"];

        foreach (var rota in doDono)
        {
            Assert.Equal(c.Fazenda, (await DadosAsync(dono, rota)).GetProperty("fazendaId").GetGuid());
            // Quem não é da fazenda não sabe nem que o item existe
            Assert.Equal(HttpStatusCode.NotFound, (await deFora.GetAsync(rota)).StatusCode);
        }
        Assert.False((await DadosAsync(dono, doDono[0])).GetProperty("represa").GetBoolean());
        Assert.True((await DadosAsync(dono, doDono[1])).GetProperty("represa").GetBoolean());
        Assert.Equal(HttpStatusCode.NotFound, (await dono.GetAsync($"/api/v1/areas/{Guid.NewGuid()}/fazenda")).StatusCode);

        // O administrador comum: a represa (tela Água) sim; o pasto (só quem é da fazenda), o lote e o animal (dados do produtor), não
        Assert.True((await DadosAsync(administrador, doDono[1])).GetProperty("represa").GetBoolean());
        foreach (var rota in new[] { doDono[0], doDono[2], doDono[3] })
            Assert.Equal(HttpStatusCode.NotFound, (await administrador.GetAsync(rota)).StatusCode);
    }

    [FatoComApi]
    public async Task Aberturas_TrazemONomeDoAgenteSozinho()
    {
        var c = await Cenario.MontarAsync(api);
        var cliente = await api.EntrarAsync(c.LoginDono);

        var tela = await DadosAsync(cliente, $"/api/v1/fazendas/{c.Fazenda}/credito/dados/{c.AutorizacaoDados.ToString(System.Globalization.CultureInfo.InvariantCulture)}");
        var nome = tela.GetProperty("nome").GetString();
        Assert.Equal("Pessoa de teste", nome);
        Assert.StartsWith(nome!, tela.GetProperty("quem").GetString(), StringComparison.Ordinal);
    }
}
