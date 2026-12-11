using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;
using static Rebrota.Core.Servicos.Frases;

namespace Rebrota.Core.Tests;

/// <summary>
/// O boi gordo na bolsa (fase 0b): a leitura do Boletim Diário da B3 (o código de cada mês, o ajuste pelo nome da
/// coluna, formato mudado vira "fora do ar") e a regra da tela (a diferença da região, os próximos meses, o mês da venda).
/// </summary>
public sealed class BoiNaBolsaTestes
{
    private static readonly DateOnly Hoje = new(2026, 12, 8);
    private static readonly DateOnly Pregao = new(2026, 12, 7);
    private static readonly FrasesMercado T = Padrao.Mercado;

    /// <summary>A resposta da tabela de derivativos no formato real (colunas resumidas; a ordem pode mudar).</summary>
    public static string Tabela(DateOnly dia, params (string Codigo, object? Ajuste)[] linhas) => $$"""
        {"name":"ConsolidatedTradesDerivatives","friendlyName":"Negócios","table":{"columns":[
          {"name":"RptDt","friendlyName":"Data"},{"name":"TckrSymb","friendlyName":"Instrumento"},
          {"name":"OpnIntrst","friendlyName":"Contratos em aberto"},{"name":"AdjstdQt","friendlyName":"Ajuste"}],
         "values":[{{string.Join(",", linhas.Select(l => $$"""["{{dia:yyyy-MM-dd}}T00:00:00","{{l.Codigo}}",123,{{(l.Ajuste is null ? "null" : Convert.ToString(l.Ajuste, System.Globalization.CultureInfo.InvariantCulture))}}]"""))}}]},
         "pageCount":1}
        """;

    [Theory]
    [InlineData(2027, 1, "BGIF27")]
    [InlineData(2026, 12, "BGIZ26")]
    [InlineData(2027, 5, "BGIK27")]
    [InlineData(2030, 10, "BGIV30")]
    public void Contrato_IdaEVolta(int ano, int mes, string codigo)
    {
        Assert.Equal(codigo, LeitorB3.Contrato(new DateOnly(ano, mes, 15)));
        Assert.Equal(new DateOnly(ano, mes, 1), LeitorB3.Vencimento(codigo));
    }

    [Theory]
    [InlineData("BGIA27")]
    [InlineData("CCMF27")]
    [InlineData("BGIF2X")]
    [InlineData("BGIF270")]
    [InlineData("")]
    public void Vencimento_CodigoQueNaoEDoBoi_Nulo(string codigo) => Assert.Null(LeitorB3.Vencimento(codigo));

    [Fact]
    public void EnderecoContrato_FiltroPeloCodigoExatoEmBase64()
    {
        Assert.Equal("https://arquivos.b3.com.br/bdi/table/ConsolidatedTradesDerivatives/2026-12-07/2026-12-07/1/20?filter=QkdJRjI3",
            LeitorB3.EnderecoContrato("https://arquivos.b3.com.br/bdi/", Pregao, "BGIF27"));
        Assert.Equal("https://arquivos.b3.com.br/bdi/table/workdays?date=2026-12-08", LeitorB3.EnderecoPregoes("https://arquivos.b3.com.br/bdi", Hoje));
    }

    [Fact]
    public void LerAjustes_PeloNomeDaColuna_PulaVencidoOutroDiaESemAjuste()
    {
        var lido = LeitorB3.LerAjustes(Tabela(Pregao, ("BGIF27", 404.8), ("BGIX26", 300), ("BGIG27", null), ("CCMF27", 70), ("BGIZ26", 398.456)), Pregao);
        Assert.Equal(SituacaoFonte.Ok, lido.Situacao);
        Assert.Equal([new PrecoFuturo(new(2027, 1, 1), Pregao, 404.8m), new PrecoFuturo(new(2026, 12, 1), Pregao, 398.46m)], lido.Valor);

        // A linha de outro dia (a página não respeitou o filtro) não entra
        Assert.Empty(LeitorB3.LerAjustes(Tabela(Pregao.AddDays(-1), ("BGIF27", 404.8)), Pregao).Valor!);
        // Contrato sem negócio no dia: lista vazia, não "fora do ar"
        var vazio = LeitorB3.LerAjustes("""{"table":{"columns":[{"name":"TckrSymb"},{"name":"AdjstdQt"}],"values":[]}}""", Pregao);
        Assert.Equal((SituacaoFonte.Ok, 0), (vazio.Situacao, vazio.Valor!.Count));
    }

    [Theory]
    [InlineData("""{"table":{"columns":[{"name":"TckrSymb"},{"name":"Preco"}],"values":[["BGIF27",404.8]]}}""")]
    [InlineData("""{"tabela":[]}""")]
    [InlineData("<html>manutenção</html>")]
    public void LerAjustes_FormatoMudou_ForaDoArComOMotivo(string json)
    {
        var lido = LeitorB3.LerAjustes(json, Pregao);
        Assert.Equal((SituacaoFonte.ForaDoAr, LeitorB3.FormatoMudou), (lido.Situacao, lido.Motivo));
    }

    [Fact]
    public void LerPregao_ELerPregoes()
    {
        Assert.Equal(Pregao, LeitorB3.LerPregao("\"2026-12-07T00:00:00\"").Valor);
        Assert.Equal(SituacaoFonte.ForaDoAr, LeitorB3.LerPregao("{\"erro\":1}").Situacao);
        Assert.Equal([Pregao, new DateOnly(2026, 12, 4), new DateOnly(2026, 12, 3)],
            LeitorB3.LerPregoes("""["2026-12-03T00:00:00","2026-12-07T00:00:00","2026-12-04T00:00:00", 5]""").Valor);
        Assert.Equal(SituacaoFonte.ForaDoAr, LeitorB3.LerPregoes("{}").Situacao);
    }

    private static PrecoFuturo F(int ano, int mes, decimal ajuste) => new(new DateOnly(ano, mes, 1), Pregao, ajuste);

    private static readonly PrecoFuturo[] CurvaDeHoje =
        [F(2026, 12, 398), F(2027, 1, 404.8m), F(2027, 2, 405), F(2027, 3, 406), F(2027, 4, 407), F(2027, 5, 408), F(2027, 6, 409), F(2027, 7, 410)];

    [Fact]
    public void Diferenca_PracaDoDiaOuAteTresDiasAntes_NaJanela()
    {
        var bolsa = new[]
        {
            new PrecoDoDia(new(2026, 12, 7), 400), // a praça de 5/12 (2 dias antes) vale
            new PrecoDoDia(new(2026, 12, 4), 398), // a praça do próprio dia
            new PrecoDoDia(new(2026, 11, 20), 390), // a praça mais perto é de 6 dias antes: não compara
            new PrecoDoDia(new(2026, 6, 1), 300), // fora da janela de 120 dias
        };
        var praca = new[]
        {
            new PrecoDoDia(new(2026, 12, 5), 310), new PrecoDoDia(new(2026, 12, 4), 306), new PrecoDoDia(new(2026, 12, 2), 999),
            new PrecoDoDia(new(2026, 11, 14), 280), new PrecoDoDia(new(2026, 6, 1), 200),
        };
        // (310 − 400) e (306 − 398): média −91
        Assert.Equal(new DiferencaDaRegiao(-91, 2), ServicoBoiNaBolsa.Diferenca(praca, bolsa, Hoje));
        Assert.Null(ServicoBoiNaBolsa.Diferenca([], bolsa, Hoje));
    }

    [Fact]
    public void Curva_SeisMesesDoMesDeHoje_RegiaoSoComDezDias()
    {
        var curva = ServicoBoiNaBolsa.Curva(CurvaDeHoje.Prepend(F(2026, 11, 390)), new DiferencaDaRegiao(-95, 9), Hoje);
        Assert.Equal(6, curva.Count);
        Assert.Equal((new DateOnly(2026, 12, 1), 398m, (decimal?)null), (curva[0].Mes, curva[0].Bolsa, curva[0].NaRegiao));
        Assert.All(curva, m => Assert.Null(m.NaRegiao));

        var comRegiao = ServicoBoiNaBolsa.Curva(CurvaDeHoje, new DiferencaDaRegiao(-95, 10), Hoje);
        Assert.Equal(309.8m, comRegiao[1].NaRegiao);
    }

    [Fact]
    public void QueVale_CurvaDeMaisDeTrintaDias_SaiDaTela()
    {
        Assert.Same(CurvaDeHoje, ServicoBoiNaBolsa.QueVale(CurvaDeHoje, Pregao.AddDays(30)));
        Assert.Empty(ServicoBoiNaBolsa.QueVale(CurvaDeHoje, Pregao.AddDays(31)));
        Assert.Empty(ServicoBoiNaBolsa.QueVale([], Hoje));
    }

    [Fact]
    public void DaVenda_OMesDaVenda_NuloSemContrato()
    {
        Assert.Equal(new MesNaBolsa(new(2027, 3, 1), 406, 311), ServicoBoiNaBolsa.DaVenda(CurvaDeHoje, new(-95, 30), new DateOnly(2027, 3, 20)));
        Assert.Equal(new MesNaBolsa(new(2027, 3, 1), 406, null), ServicoBoiNaBolsa.DaVenda(CurvaDeHoje, null, new DateOnly(2027, 3, 20)));
        Assert.Null(ServicoBoiNaBolsa.DaVenda(CurvaDeHoje, null, new DateOnly(2028, 3, 20)));
    }

    private static PracaComPreco PracaDe(decimal preco, bool velha = false) =>
        new(new PrecoNaPraca("Feira de Santana", "feira de santana", "BA", Hoje, preco, 103), velha ? 20 : 0, velha, false);

    [Fact]
    public void Cenario_AgoraEDepois_ComARegiaoAcimaAbaixoOuParecida()
    {
        var meses = ServicoBoiNaBolsa.Curva(CurvaDeHoje, null, Hoje);
        Assert.Equal("Na bolsa (B3), em 7 de dezembro: R$ 398 para dezembro e R$ 408 para maio de 2027. Sua região está R$ 22 acima da bolsa.",
            ServicoBoiNaBolsa.Cenario(meses, Pregao, PracaDe(420), Hoje, T));
        Assert.EndsWith("Sua região está R$ 96 abaixo da bolsa.", ServicoBoiNaBolsa.Cenario(meses, Pregao, PracaDe(302), Hoje, T));
        Assert.EndsWith("Sua região está parecida com a bolsa.", ServicoBoiNaBolsa.Cenario(meses, Pregao, PracaDe(401), Hoje, T));
        // Sem praça, ou com o preço dela velho: só a bolsa
        Assert.EndsWith("para maio de 2027.", ServicoBoiNaBolsa.Cenario(meses, Pregao, PracaDe(420, velha: true), Hoje, T));
        Assert.Equal("Na bolsa (B3), em 7 de dezembro: R$ 398 para dezembro.", ServicoBoiNaBolsa.Cenario([meses[0]], Pregao, null, Hoje, T));
        // Fechamento velho ou sem bolsa: nada (no Início só entra número atual)
        Assert.Null(ServicoBoiNaBolsa.Cenario(meses, Pregao, PracaDe(420), Pregao.AddDays(6), T));
        Assert.Null(ServicoBoiNaBolsa.Cenario([], Pregao, PracaDe(420), Hoje, T));
    }

    [Fact]
    public void Frases_SemSiglaComMesERegiao()
    {
        Assert.Equal("Para março de 2027, a bolsa paga R$ 406 a arroba (perto de R$ 311 na sua região)",
            ServicoBoiNaBolsa.DoLote(new MesNaBolsa(new(2027, 3, 1), 406, 311), Hoje, T));
        Assert.Equal("Para dezembro, a bolsa paga R$ 398 a arroba", ServicoBoiNaBolsa.DoLote(new MesNaBolsa(new(2026, 12, 1), 398, null), Hoje, T));
        Assert.Contains("R$ 91 abaixo", ServicoBoiNaBolsa.Regiao(new(-91, 12), T));
        Assert.Contains("R$ 4 acima", ServicoBoiNaBolsa.Regiao(new(4, 12), T));
        Assert.Contains("(3 de 10)", ServicoBoiNaBolsa.Regiao(new(-91, 3), T));
        Assert.Contains("(0 de 10)", ServicoBoiNaBolsa.Regiao(null, T));
        Assert.Contains("7 de dezembro", ServicoBoiNaBolsa.Fonte(Pregao, Hoje, T));
        Assert.Equal("Na bolsa (B3): R$ 398 para dezembro · fechamento de 7 de dezembro",
            ServicoBoiNaBolsa.Agora(new MesNaBolsa(new(2026, 12, 1), 398.15m, null), Pregao, Hoje, T));
        Assert.Null(ServicoBoiNaBolsa.Velho(Pregao, Hoje, T));
        Assert.Contains("9", ServicoBoiNaBolsa.Velho(new DateOnly(2026, 11, 29), Hoje, T));
    }
}

/// <summary>
/// A busca da bolsa no banco: grava a curva e o mês de cada pregão uma vez só, não pede de novo o que já tem, e fecha
/// "fora do ar" com o motivo. O banco recusa contrato que não é do boi e mês de entrega já vencido no pregão.
/// </summary>
public sealed class BoiNaBolsaNoBancoTestes(BancoDeTeste banco) : IClassFixture<BancoDeTeste>
{
    private static readonly DateOnly Hoje = new(2026, 12, 8);
    private static readonly DateOnly Pregao = new(2026, 12, 7);

    [FatoComBanco]
    public async Task Busca_CurvaEHistorico_UmaVezSo_ForaDoArComOMotivo()
    {
        await using (var c = await banco.Fabrica.AbrirAsync())
            await Dapper.SqlMapper.ExecuteAsync(c, "DELETE FROM preco_futuro");
        var repositorio = new RepositorioPrecoFuturo(banco.Fabrica);
        var cotacoes = new RepositorioCotacoes(banco.Fabrica);
        var configuracao = new ConfiguracaoCotacoes { PausaEntrePaginasMs = 0, MesesDaBolsa = 3, DiasDeHistoricoDaBolsa = 2 };
        var cliente = new BolsaDeTeste();
        var busca = new BuscaDoBoiNaBolsa(repositorio, cotacoes, cliente, configuracao);

        var primeira = await busca.BuscarAsync(Hoje, null);
        // 3 meses do último pregão + o mês de 2 pregões anteriores
        Assert.Equal((true, 5, 5, (DateOnly?)Pregao, (string?)null), (primeira.Rodou, primeira.Lidas, primeira.Novas, primeira.UltimaData, primeira.Motivo));
        Assert.Equal(["BGIZ26", "BGIF27", "BGIG27"], cliente.Pedidos.Where(p => p.Pregao == Pregao).Select(p => p.Contrato));
        Assert.Equal([(new DateOnly(2026, 12, 4), "BGIZ26"), (new DateOnly(2026, 11, 30), "BGIX26")],
            cliente.Pedidos.Where(p => p.Pregao != Pregao).Select(p => (p.Pregao, p.Contrato)));

        var curva = await repositorio.UltimaCurvaAsync(Hoje);
        Assert.Equal([400m, 401m, 402m], curva.Select(c => c.Ajuste));
        Assert.All(curva, c => Assert.Equal(Pregao, c.Pregao));
        // O mês de cada pregão, para comparar com a praça
        Assert.Equal([(new DateOnly(2026, 11, 30), 390m), (new DateOnly(2026, 12, 4), 398m), (Pregao, 400m)],
            (await repositorio.MesDoPregaoAsync(Hoje.AddDays(-120), Hoje)).Select(p => (p.Data, p.Preco)));
        // Antes do pregão, a curva é a do pregão anterior
        Assert.Equal(new DateOnly(2026, 12, 4), Assert.Single(await repositorio.UltimaCurvaAsync(new DateOnly(2026, 12, 5))).Pregao);

        // De novo: nada a pedir, nada gravado duas vezes
        cliente.Pedidos.Clear();
        var segunda = await busca.BuscarAsync(Hoje, null);
        Assert.Equal((0, 0, (string?)null), (segunda.Novas, cliente.Pedidos.Count, segunda.Motivo));

        // Fora do ar: a rodada fecha com o motivo, sem erro
        var falha = await new BuscaDoBoiNaBolsa(repositorio, cotacoes, new BolsaDeTeste { ForaDoAr = true }, configuracao).BuscarAsync(Hoje, null);
        Assert.Equal((true, "não respondeu em 20 segundos"), (falha.Rodou, falha.Motivo));
        var rodadas = await cotacoes.BuscasAsync(LeitorB3.CodigoBusca);
        Assert.Equal([StatusBuscaCotacao.ForaDoAr, StatusBuscaCotacao.Concluida, StatusBuscaCotacao.Concluida], rodadas.Take(3).Select(r => r.Status));

        // O banco recusa mês de entrega vencido e código que não é de contrato
        await using var conexao = await banco.Fabrica.AbrirAsync();
        foreach (var (contrato, vencimento) in new[] { ("BGIX26", new DateOnly(2026, 11, 1)), ("BOI123", new DateOnly(2027, 1, 1)) })
            await Assert.ThrowsAsync<Npgsql.PostgresException>(() => Dapper.SqlMapper.ExecuteAsync(conexao, """
                INSERT INTO preco_futuro (produto, contrato, vencimento, pregao, ajuste, fonte)
                VALUES ('boi_gordo', @contrato, @vencimento, @Pregao, 400, 'B3')
                """, new { contrato, vencimento, Pregao }));
    }

    /// <summary>A bolsa de mentira: pregões 7/12, 4/12 e 30/11; o ajuste sobe R$ 1 por mês de entrega a partir de 400.</summary>
    private sealed class BolsaDeTeste : IClienteB3
    {
        public bool ForaDoAr { get; init; }
        public List<(DateOnly Pregao, string Contrato)> Pedidos { get; } = [];

        private Task<ResultadoFonte<string>> Responder(string texto) =>
            Task.FromResult(ForaDoAr ? Fonte.ForaDoAr<string>("não respondeu em 20 segundos") : Fonte.Certo(texto));

        public Task<ResultadoFonte<string>> UltimoPregaoAsync(CancellationToken cancelamento = default) => Responder("\"2026-12-07T00:00:00\"");

        public Task<ResultadoFonte<string>> PregoesAsync(DateOnly hoje, CancellationToken cancelamento = default) =>
            Responder("""["2026-12-07T00:00:00","2026-12-04T00:00:00","2026-11-30T00:00:00"]""");

        public Task<ResultadoFonte<string>> ContratoAsync(DateOnly pregao, string contrato, CancellationToken cancelamento = default)
        {
            Pedidos.Add((pregao, contrato));
            var mes = LeitorB3.Vencimento(contrato)!.Value;
            var ajuste = pregao == Pregao ? 400 + (mes.Year * 12 + mes.Month - (2026 * 12 + 12)) : pregao.Day == 4 ? 398 : 390;
            return Responder(BoiNaBolsaTestes.Tabela(pregao, (contrato, ajuste)));
        }
    }
}
