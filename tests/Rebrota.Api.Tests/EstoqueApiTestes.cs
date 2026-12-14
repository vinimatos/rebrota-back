using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Dapper;
using Microsoft.Extensions.DependencyInjection;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;

namespace Rebrota.Api.Tests;

/// <summary>O estoque: situação e filtro, lançamentos (reenvio, correção com a versão, exclusão lógica), mínimo, campo e calculadoras.</summary>
[Collection(ColecaoApi.Nome)]
public sealed class EstoqueApiTestes(ApiDeTeste api)
{
    private static async Task<JsonElement> CorpoAsync(HttpResponseMessage resposta) =>
        await resposta.Content.ReadFromJsonAsync<JsonElement>(ApiDeTeste.Json);

    private const string BoiForte = "racao|Boi Forte";

    [FatoComApi]
    public async Task Lancamentos_ReenvioCorrecaoComVersaoExclusaoEFiltro()
    {
        var c = await Cenario.MontarAsync(api);
        var cliente = await api.EntrarAsync(c.LoginDono);
        var rota = $"/api/v1/fazendas/{c.Fazenda}/estoque";

        var tela = (await CorpoAsync(await cliente.GetAsync(rota))).GetProperty("data");
        Assert.Equal(BoiForte, tela.GetProperty("situacao")[0].GetProperty("valor").GetString());
        Assert.Equal(1, tela.GetProperty("lancamentos").GetArrayLength());
        Assert.Equal($"/fazenda/{c.Fazenda}/estoque/compra/{c.Compra}", tela.GetProperty("lancamentos")[0].GetProperty("link").GetString());

        var novaSaida = (await CorpoAsync(await cliente.GetAsync($"{rota}/movimentos/saida?produto=racao%7Cboi%20forte"))).GetProperty("data");
        Assert.Equal(BoiForte, novaSaida.GetProperty("produto").GetString());
        Assert.Equal(3, novaSaida.GetProperty("motivos").GetArrayLength());

        var semProduto = await CorpoAsync(await cliente.PostAsJsonAsync($"{rota}/movimentos/saida", new { kg = "50", motivo = "Perda", data = c.Hoje }));
        Assert.True(semProduto.GetProperty("campos").TryGetProperty("produto", out _), semProduto.ToString());
        var envio = Guid.NewGuid();
        var saida = new { produto = BoiForte, kg = "50", motivo = "Perda", data = c.Hoje, envio };
        var gravou = await CorpoAsync(await cliente.PostAsJsonAsync($"{rota}/movimentos/saida", saida));
        Assert.True(gravou.GetProperty("success").GetBoolean(), gravou.ToString());
        Assert.True((await CorpoAsync(await cliente.PostAsJsonAsync($"{rota}/movimentos/saida", saida))).GetProperty("data").GetProperty("jaRegistrado").GetBoolean());

        var compra = $"{rota}/movimentos/compra/{c.Compra}";
        var aberta = (await CorpoAsync(await cliente.GetAsync(compra))).GetProperty("data");
        Assert.Equal("1.000", aberta.GetProperty("kg").GetString());
        var versao = aberta.GetProperty("versao").GetString();
        var correcao = new { tipoProduto = "Racao", nome = "Boi Forte", kg = "1.200", valor = "2.400", data = c.Hoje.AddDays(-7), versao };
        var corrigiu = await CorpoAsync(await cliente.PutAsJsonAsync(compra, correcao));
        Assert.True(corrigiu.GetProperty("success").GetBoolean(), corrigiu.ToString());
        Assert.Equal(HttpStatusCode.Conflict, (await cliente.PutAsJsonAsync(compra, correcao)).StatusCode);
        Assert.Equal(1, (await CorpoAsync(await cliente.GetAsync(compra))).GetProperty("data").GetProperty("historico").GetArrayLength());

        var filtrado = (await CorpoAsync(await cliente.GetAsync($"{rota}?tipo=saida"))).GetProperty("data");
        Assert.Equal(1, filtrado.GetProperty("lancamentos").GetArrayLength());
        Assert.Equal(50m, filtrado.GetProperty("kgSaidas").GetDecimal());
        Assert.True(filtrado.GetProperty("filtro").GetProperty("comFiltro").GetBoolean());

        Assert.Equal(HttpStatusCode.OK, (await cliente.DeleteAsync(compra)).StatusCode);
        Assert.True((await CorpoAsync(await cliente.GetAsync(compra))).GetProperty("data").GetProperty("soConsulta").GetBoolean());
        Assert.Equal(HttpStatusCode.NotFound, (await cliente.PutAsJsonAsync(compra, correcao)).StatusCode);
        Assert.Equal(1, (await CorpoAsync(await cliente.GetAsync($"{rota}?excluidos=true"))).GetProperty("data").GetProperty("lancamentos").GetArrayLength());
    }

    [FatoComApi]
    public async Task ComidaForaDoEstoque_AvisaNoLoteENoEstoque_LigarPelaCorrecaoTiraOAviso()
    {
        var c = await Cenario.MontarAsync(api);
        var cliente = await api.EntrarAsync(c.LoginDono);
        var lote = $"/api/v1/fazendas/{c.Fazenda}/lotes/{c.Lote}";
        var estoque = $"/api/v1/fazendas/{c.Fazenda}/estoque";

        // O estoque tem a ração "Boi Forte"; o lote passou a comer ração sem nome: o app não desconta
        var gravou = await CorpoAsync(await cliente.PostAsJsonAsync($"{lote}/racao",
            new { itens = new[] { new { tipo = "Racao", marcado = true, kg = "2" } }, desde = c.Hoje.AddDays(-3), envio = Guid.NewGuid() }));
        Assert.True(gravou.GetProperty("success").GetBoolean(), gravou.ToString());

        var comida = (await CorpoAsync(await cliente.GetAsync(lote))).GetProperty("data").GetProperty("emUso").EnumerateArray()
            .Single(x => x.GetProperty("comida").GetProperty("tipo").GetString() == "Racao");
        var aviso = comida.GetProperty("semEstoque");
        Assert.Equal("Ligar a Boi Forte", aviso.GetProperty("acao").GetString());
        var id = comida.GetProperty("comida").GetProperty("id").GetInt64();
        Assert.Equal($"/lote/{c.Lote}/racao?corrigir={id}&produto=Boi%20Forte", aviso.GetProperty("link").GetString());

        var naTela = Assert.Single((await CorpoAsync(await cliente.GetAsync(estoque))).GetProperty("data").GetProperty("semEstoque").EnumerateArray());
        Assert.Equal($"/lote/{c.Lote}#come", naTela.GetProperty("linkDoLote").GetString());

        // A tela do "O que ele come" mostra o produto do estoque, com o que deve ter
        var doEstoque = (await CorpoAsync(await cliente.GetAsync($"{lote}/racao?corrigir={id}"))).GetProperty("data").GetProperty("tipos")[0]
            .GetProperty("doEstoque")[0];
        Assert.Equal(("Boi Forte", 2.00m), (doEstoque.GetProperty("nome").GetString(), doEstoque.GetProperty("preco").GetDecimal()));

        // Ligar: a correção com o nome do produto do estoque; o aviso some dos dois lugares
        var ligou = await CorpoAsync(await cliente.PostAsJsonAsync($"{lote}/racao",
            new { itens = new[] { new { tipo = "Racao", marcado = true, kg = "2", nome = "Boi Forte" } }, corrigir = id }));
        Assert.True(ligou.GetProperty("success").GetBoolean(), ligou.ToString());
        var depois = (await CorpoAsync(await cliente.GetAsync(lote))).GetProperty("data").GetProperty("emUso").EnumerateArray()
            .Single(x => x.GetProperty("comida").GetProperty("tipo").GetString() == "Racao");
        Assert.Equal(JsonValueKind.Null, depois.GetProperty("semEstoque").ValueKind);
        Assert.Equal(0, (await CorpoAsync(await cliente.GetAsync(estoque))).GetProperty("data").GetProperty("semEstoque").GetArrayLength());
    }

    [FatoComApi]
    public async Task EmSacos_CompraEOQueOLoteCome_SaldoEmSacos_CorrecaoAbreComoFoiInformado()
    {
        var c = await Cenario.MontarAsync(api);
        var cliente = await api.EntrarAsync(c.LoginDono);
        var lote = $"/api/v1/fazendas/{c.Fazenda}/lotes/{c.Lote}";
        var estoque = $"/api/v1/fazendas/{c.Fazenda}/estoque";

        // 52 sacos de 30 kg de proteico: os kg são conta; sem o peso do saco, erro no campo dele
        var semPeso = await CorpoAsync(await cliente.PostAsJsonAsync($"{estoque}/movimentos/compra",
            new { tipoProduto = "ProteicoEnergetico", sacos = "52", valor = "4368", data = c.Hoje.AddDays(-10) }));
        Assert.True(semPeso.GetProperty("campos").TryGetProperty("kgSaco", out _), semPeso.ToString());
        var comprou = await CorpoAsync(await cliente.PostAsJsonAsync($"{estoque}/movimentos/compra",
            new { tipoProduto = "ProteicoEnergetico", sacos = "52", kgSaco = "30", valor = "4368", data = c.Hoje.AddDays(-10), envio = Guid.NewGuid() }));
        Assert.True(comprou.GetProperty("success").GetBoolean(), comprou.ToString());
        Assert.StartsWith("52 sacos de 30 kg (1.560 kg) por R$ 4.368,00", comprou.GetProperty("data").GetProperty("detalhe").GetString());

        // O lote come 1 saco de 30 kg por dia, desde a compra
        var gravou = await CorpoAsync(await cliente.PostAsJsonAsync($"{lote}/racao", new
        {
            itens = new[] { new { tipo = "ProteicoEnergetico", marcado = true, peloLote = true, quantidade = "1", kgSaco = "30" } },
            desde = c.Hoje.AddDays(-10), envio = Guid.NewGuid(),
        }));
        Assert.True(gravou.GetProperty("success").GetBoolean(), gravou.ToString());
        var comida = (await CorpoAsync(await cliente.GetAsync(lote))).GetProperty("data").GetProperty("emUso").EnumerateArray()
            .Single(x => x.GetProperty("comida").GetProperty("tipo").GetString() == "ProteicoEnergetico");
        Assert.StartsWith("1 saco de 30 kg por dia para o lote todo (", comida.GetProperty("quantidade").GetString());
        Assert.Equal(JsonValueKind.Null, comida.GetProperty("semEstoque").ValueKind);

        // 10 dias × 30 kg = 300 kg: sobram 1.260 kg, 42 sacos; dá 42 dias
        var tela = (await CorpoAsync(await cliente.GetAsync(estoque))).GetProperty("data");
        var proteico = tela.GetProperty("situacao").EnumerateArray().Single(s => s.GetProperty("valor").GetString() == "proteico_energetico|")
            .GetProperty("situacao");
        Assert.Equal((1260m, 30m), (proteico.GetProperty("saldoKg").GetDecimal(), proteico.GetProperty("consumoKgDia").GetDecimal()));
        Assert.StartsWith("Deve ter cerca de 1.260 kg (42 sacos de 30 kg) de Proteico-energético.", proteico.GetProperty("frase").GetString());
        var linha = tela.GetProperty("lancamentos").EnumerateArray().First(l => l.GetProperty("produto").GetString() == "Proteico-energético");
        Assert.Equal("+ 1.560 kg · 52 sacos de 30 kg", linha.GetProperty("quantidade").GetString());

        // A correção abre do jeito que foi informado: pelo lote, em sacos; a da compra, em sacos
        var id = comida.GetProperty("comida").GetProperty("id").GetInt64();
        var racao = (await CorpoAsync(await cliente.GetAsync($"{lote}/racao?corrigir={id}"))).GetProperty("data");
        var preenchido = racao.GetProperty("preenchido");
        Assert.True(preenchido.GetProperty("peloLote").GetBoolean());
        Assert.Equal(("1", "30"), (preenchido.GetProperty("quantidade").GetString(), preenchido.GetProperty("kgSaco").GetString()));
        Assert.True(racao.GetProperty("animais").GetInt32() > 0);
        Assert.Equal(30m, racao.GetProperty("tipos")[0].GetProperty("doEstoque")[0].GetProperty("kgSaco").GetDecimal());
        var aberta = (await CorpoAsync(await cliente.GetAsync(linha.GetProperty("link").GetString()!.Replace("/fazenda/", "/api/v1/fazendas/")
            .Replace("/estoque/compra/", "/estoque/movimentos/compra/")))).GetProperty("data");
        Assert.Equal(("52", "30"), (aberta.GetProperty("sacos").GetString(), aberta.GetProperty("kgSaco").GetString()));
    }

    [FatoComApi]
    public async Task Validade_DaCompra_AvisaOQueVaiVencer_CorrecaoMudaEFicaNoHistorico()
    {
        var c = await Cenario.MontarAsync(api);
        var cliente = await api.EntrarAsync(c.LoginDono);
        var estoque = $"/api/v1/fazendas/{c.Fazenda}/estoque";

        var antes = await CorpoAsync(await cliente.PostAsJsonAsync($"{estoque}/movimentos/compra",
            new { tipoProduto = "Racao", nome = "Milho moído", kg = "600", valor = "900", data = c.Hoje.AddDays(-5), venceEm = c.Hoje.AddDays(-6) }));
        Assert.Equal("A validade não pode ser antes do dia da compra.", antes.GetProperty("campos").GetProperty("venceEm").GetString());

        // Ninguém come o milho: os 600 kg vencem com tudo
        var comprou = await CorpoAsync(await cliente.PostAsJsonAsync($"{estoque}/movimentos/compra", new
        {
            tipoProduto = "Racao", nome = "Milho moído", kg = "600", valor = "900", data = c.Hoje.AddDays(-5), venceEm = c.Hoje.AddDays(20),
            envio = Guid.NewGuid(),
        }));
        Assert.True(comprou.GetProperty("success").GetBoolean(), comprou.ToString());
        var tela = (await CorpoAsync(await cliente.GetAsync(estoque))).GetProperty("data");
        var milho = tela.GetProperty("situacao").EnumerateArray().Single(s => s.GetProperty("valor").GetString() == "racao|Milho moído")
            .GetProperty("situacao");
        var validade = Assert.Single(milho.GetProperty("validades").EnumerateArray());
        Assert.Equal(("SemConsumo", 600m, true), (validade.GetProperty("nivel").GetString(), validade.GetProperty("kgQueVence").GetDecimal(),
            validade.GetProperty("alerta").GetBoolean()));
        Assert.Contains("nenhum lote está comendo agora", validade.GetProperty("frase").GetString());

        // A correção abre com a validade; mudar fica no histórico
        var linha = tela.GetProperty("lancamentos").EnumerateArray().First(l => l.GetProperty("produto").GetString() == "Milho moído");
        var rota = linha.GetProperty("link").GetString()!.Replace("/fazenda/", "/api/v1/fazendas/").Replace("/estoque/compra/", "/estoque/movimentos/compra/");
        var aberta = (await CorpoAsync(await cliente.GetAsync(rota))).GetProperty("data");
        Assert.Equal(c.Hoje.AddDays(20), DateOnly.FromDateTime(aberta.GetProperty("venceEm").GetDateTime()));
        var corrigiu = await CorpoAsync(await cliente.PutAsJsonAsync(rota, new
        {
            tipoProduto = "Racao", nome = "Milho moído", kg = "600", valor = "900", data = c.Hoje.AddDays(-5), venceEm = c.Hoje.AddDays(30),
            versao = aberta.GetProperty("versao").GetDateTimeOffset(),
        }));
        Assert.True(corrigiu.GetProperty("success").GetBoolean(), corrigiu.ToString());
        aberta = (await CorpoAsync(await cliente.GetAsync(rota))).GetProperty("data");
        Assert.Equal(c.Hoje.AddDays(30), DateOnly.FromDateTime(aberta.GetProperty("venceEm").GetDateTime()));
        Assert.Contains(aberta.GetProperty("historico").EnumerateArray(), h => h.ToString().Contains("Validade", StringComparison.Ordinal));
    }

    [FatoComApi]
    public async Task Avisos_AcabaEmDias_NoSinoEPorEmailParaQuemPediu_SemRepetir()
    {
        var c = await Cenario.MontarAsync(api);
        var cliente = await api.EntrarAsync(c.LoginDono);
        var estoque = $"/api/v1/fazendas/{c.Fazenda}/estoque";
        var email = $"estoque-{Guid.NewGuid():N}@teste.rebrota.app";

        // Sem e-mail na conta: não há para onde mandar
        var semEmail = await CorpoAsync(await cliente.PostAsync($"{estoque}/avisos/email", null));
        Assert.False(semEmail.GetProperty("success").GetBoolean());
        Assert.Equal(JsonValueKind.Null, (await CorpoAsync(await cliente.GetAsync(estoque))).GetProperty("data").GetProperty("avisosPorEmail")
            .GetProperty("email").ValueKind);

        await using (var conexao = await api.Fabrica.AbrirAsync())
            await conexao.ExecuteAsync("UPDATE usuario SET email = @email WHERE id = @dono", new { email, dono = c.Dono });
        Assert.True((await CorpoAsync(await cliente.PostAsync($"{estoque}/avisos/email", null))).GetProperty("success").GetBoolean());
        Assert.True((await CorpoAsync(await cliente.PostAsync($"{estoque}/avisos/email", null))).GetProperty("data").GetProperty("jaRegistrado").GetBoolean());
        var porEmail = (await CorpoAsync(await cliente.GetAsync(estoque))).GetProperty("data").GetProperty("avisosPorEmail");
        Assert.Equal((true, email), (porEmail.GetProperty("recebe").GetBoolean(), porEmail.GetProperty("email").GetString()));

        // 10 sacos de 30 kg; o lote come 1 saco por dia desde ontem: sobram 270 kg, 9 dias
        Assert.True((await CorpoAsync(await cliente.PostAsJsonAsync($"{estoque}/movimentos/compra", new
        {
            tipoProduto = "ProteicoEnergetico", nome = "Milho moído", sacos = "10", kgSaco = "30", valor = "900", data = c.Hoje.AddDays(-1),
            envio = Guid.NewGuid(),
        }))).GetProperty("success").GetBoolean());
        Assert.True((await CorpoAsync(await cliente.PostAsJsonAsync($"/api/v1/fazendas/{c.Fazenda}/lotes/{c.Lote}/racao", new
        {
            itens = new[] { new { tipo = "ProteicoEnergetico", marcado = true, nome = "Milho moído", peloLote = true, quantidade = "1", kgSaco = "30" } },
            desde = c.Hoje.AddDays(-1), envio = Guid.NewGuid(),
        }))).GetProperty("success").GetBoolean());

        const string Titulo = "Milho moído: o estoque acaba em cerca de 9 dias";
        for (var rodada = 0; rodada < 2; rodada++)
        {
            await using var escopo = api.Services.CreateAsyncScope();
            var fazenda = (await escopo.ServiceProvider.GetRequiredService<RepositorioFazendas>().ObterAsync(c.Fazenda))!;
            var novas = await escopo.ServiceProvider.GetRequiredService<Rebrota.Api.Application.Servicos.AvisosDoEstoque>()
                .NotificarAsync(fazenda, CancellationToken.None);
            Assert.Equal(rodada == 0 ? [Titulo] : [], novas.Select(n => n.Titulo));
        }

        var mensagem = Assert.Single(api.Email.Para(email));
        Assert.Contains(Titulo, mensagem.Assunto, StringComparison.Ordinal);
        Assert.Contains("Deve ter cerca de 270 kg (9 sacos de 30 kg) de Milho moído.", mensagem.Texto, StringComparison.Ordinal);
        var sino = (await CorpoAsync(await cliente.GetAsync("/api/v1/notificacoes"))).GetProperty("data").GetProperty("novas").EnumerateArray()
            .Single(n => n.GetProperty("titulo").GetString() == Titulo);
        Assert.Equal(("Estoque", "saco"), (sino.GetProperty("tipo").GetString(), sino.GetProperty("icone").GetString()));

        Assert.True((await CorpoAsync(await cliente.DeleteAsync($"{estoque}/avisos/email"))).GetProperty("success").GetBoolean());
        Assert.False((await CorpoAsync(await cliente.GetAsync(estoque))).GetProperty("data").GetProperty("avisosPorEmail").GetProperty("recebe").GetBoolean());
    }

    [FatoComApi]
    public async Task Minimo_DefineTiraEProdutoDeForaE404()
    {
        var c = await Cenario.MontarAsync(api);
        var cliente = await api.EntrarAsync(c.LoginDono);
        var rota = $"/api/v1/fazendas/{c.Fazenda}/estoque/minimo";

        Assert.Equal(HttpStatusCode.NotFound, (await cliente.PutAsJsonAsync(rota, new { produto = "racao|Outra", kg = "100" })).StatusCode);
        var errado = await CorpoAsync(await cliente.PutAsJsonAsync(rota, new { produto = BoiForte }));
        Assert.True(errado.GetProperty("campos").TryGetProperty("kg", out _), errado.ToString());
        Assert.True((await CorpoAsync(await cliente.PutAsJsonAsync(rota, new { produto = BoiForte, kg = "300" }))).GetProperty("success").GetBoolean());
        var tela = (await CorpoAsync(await cliente.GetAsync($"{rota}?produto={Uri.EscapeDataString(BoiForte)}"))).GetProperty("data");
        Assert.Equal("300", tela.GetProperty("produtos")[0].GetProperty("kg").GetString());
        Assert.Equal(HttpStatusCode.OK, (await cliente.PostAsJsonAsync($"{rota}/tirar", new { produto = BoiForte })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await cliente.PostAsJsonAsync($"{rota}/tirar", new { produto = BoiForte })).StatusCode);
    }

    [FatoComApi]
    public async Task Campo_ReservaCorteEstimativa_CalculadorasSoComDinheiro_Trilha()
    {
        var c = await Cenario.MontarAsync(api);
        var (_, suporte) = await api.PessoaAsync(Perfil.Admin, suporte: true);
        var cliente = await api.EntrarAsync(suporte);
        var rota = $"/api/v1/fazendas/{c.Fazenda}/estoque/campo";

        var nova = await CorpoAsync(await cliente.PostAsJsonAsync(rota, new { tipo = "Capineira", nome = "Capineira do rio", area = c.Pasto, toneladas = "20" }));
        Assert.True(nova.GetProperty("success").GetBoolean(), nova.ToString());
        var envio = Guid.NewGuid();
        var corte = new { kg = "800", data = c.Hoje, envio };
        Assert.True((await CorpoAsync(await cliente.PostAsJsonAsync($"{rota}/{c.Reserva}/corte", corte))).GetProperty("success").GetBoolean());
        Assert.True((await CorpoAsync(await cliente.PostAsJsonAsync($"{rota}/{c.Reserva}/corte", corte))).GetProperty("data").GetProperty("jaRegistrado").GetBoolean());
        var tela = (await CorpoAsync(await cliente.GetAsync(rota))).GetProperty("data");
        Assert.Equal(2, tela.GetProperty("reservas").GetArrayLength());
        Assert.Contains(tela.GetProperty("reservas").EnumerateArray(), r => r.GetProperty("restaKg").GetDecimal() == 39200);
        Assert.Equal(HttpStatusCode.BadRequest, (await cliente.PutAsJsonAsync($"{rota}/{c.Reserva}/estimativa", new { toneladas = "0" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await cliente.PutAsJsonAsync($"{rota}/{c.Reserva}/estimativa", new { toneladas = "35" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await cliente.PostAsync($"{rota}/{c.Reserva}/tirar", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await cliente.PostAsync($"{rota}/{c.Reserva}/tirar", null)).StatusCode);

        var calc = (await CorpoAsync(await cliente.GetAsync(
            $"/api/v1/fazendas/{c.Fazenda}/estoque/calculadoras?silagemTarefas=10&silagemPorTarefa=8&palmaKgAnimal=20&produzirCusto=5000&produzirToneladas=20&comprarPrecoKg=0,40")))
            .GetProperty("data");
        Assert.Equal("42", calc.GetProperty("numeros").GetProperty("palmaAnimais").GetString());
        Assert.NotEqual(JsonValueKind.Null, calc.GetProperty("silagem").ValueKind);
        Assert.NotEqual(JsonValueKind.Null, calc.GetProperty("palma").ValueKind);
        Assert.Equal(0.15m, calc.GetProperty("comprarProduzir").GetProperty("diferencaKg").GetDecimal());

        await using var conexao = await api.Fabrica.AbrirAsync();
        var trilha = (await conexao.QueryAsync<string>("SELECT descricao FROM evento_suporte WHERE usuario_id = @dono", new { dono = c.Dono })).ToList();
        Assert.Contains(trilha, t => t.Contains("registrou um corte de palma ou capineira", StringComparison.Ordinal));
    }
}
