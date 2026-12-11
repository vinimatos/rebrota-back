using Dapper;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;
using static Rebrota.Core.Servicos.Frases;

namespace Rebrota.Core.Tests;

/// <summary>
/// A média do boi gordo por estado (AgroDoc AI): a leitura da resposta (estado sem preço não é falha, formato mudado
/// vira "fora do ar"), o dia no fuso do sistema, a ordem das praças (a média do estado vem antes de praça longe de outro
/// estado, e a de outro estado fica no fim) e a atribuição que a licença pede.
/// </summary>
public sealed class AgroDocTestes
{
    private static readonly TimeZoneInfo Bahia = TimeZoneInfo.FindSystemTimeZoneById("America/Bahia");
    private static readonly DateOnly Hoje = new(2026, 12, 11);
    private static readonly FrasesPracas T = Padrao.Pracas;

    /// <summary>A resposta no formato real (campos resumidos).</summary>
    public static string Resposta(string uf, object? preco, string atualizado = "2026-12-10T21:43:55-04:00", int restante = 99) => $$"""
        {"boi_gordo_cepea_sp":395.0,"boi_gordo_praca":"MS (Scot Consultoria)","vaca_gorda":335.75,"atualizado":"{{atualizado}}",
         "api_version":"v1","license":"CC-BY-4.0 · atribuicao AgroDoc AI","rate_limit":{"diario":100,"restante":{{restante}}},
         "boi_gordo_uf":{{(preco is null ? "null" : $$"""{"uf":"{{uf}}","preco":{{Convert.ToString(preco, System.Globalization.CultureInfo.InvariantCulture)}},"praca":"{{uf}}"}""")}}}
        """;

    [Fact]
    public void Ler_AMediaDoEstado_NoDiaDaAtualizacao()
    {
        var lido = LeitorAgroDoc.Ler(Resposta("MG", 400.0), "mg", Bahia);
        Assert.Equal(SituacaoFonte.Ok, lido.Situacao);
        Assert.Equal(new CotacaoLida(new(2026, 12, 10), "Média de Minas Gerais", "MG", CategoriaCotacao.BoiGordo, UnidadeCotacao.Arroba, 400m),
            lido.Valor!.Cotacao);
        Assert.Equal(99, lido.Valor.Restantes);
    }

    [Fact]
    public void Ler_ODiaEODoFusoDoSistema()
    {
        // 23h30 em Cuiabá (-04:00) já é 0h30 do dia seguinte na Bahia
        var lido = LeitorAgroDoc.Ler(Resposta("MT", 388, "2026-12-10T23:30:00-04:00"), "MT", Bahia);
        Assert.Equal(new DateOnly(2026, 12, 11), lido.Valor!.Cotacao!.Data);
        Assert.Equal("Média de Mato Grosso", lido.Valor.Cotacao.Praca);
    }

    [Fact]
    public void Ler_EstadoSemPreco_NaoEFalha()
    {
        var lido = LeitorAgroDoc.Ler(Resposta("BA", null), "BA", Bahia);
        Assert.Equal(SituacaoFonte.Ok, lido.Situacao);
        Assert.Null(lido.Valor!.Cotacao);
        Assert.Equal(99, lido.Valor.Restantes);
    }

    [Theory]
    [InlineData("<html>fora</html>")]
    [InlineData("[]")]
    [InlineData("""{"boi_gordo_uf":{"uf":"MG","preco":400}}""")]                                          // sem o dia
    [InlineData("""{"atualizado":"ontem","boi_gordo_uf":{"uf":"MG","preco":400}}""")]                     // dia ilegível
    [InlineData("""{"atualizado":"2026-12-10T21:43:55-04:00","boi_gordo_uf":{"uf":"GO","preco":400}}""")] // outro estado
    [InlineData("""{"atualizado":"2026-12-10T21:43:55-04:00","boi_gordo_uf":{"uf":"MG","preco":"400"}}""")]
    [InlineData("""{"atualizado":"2026-12-10T21:43:55-04:00","boi_gordo_uf":{"uf":"MG","preco":4.0}}""")] // fora da faixa
    [InlineData("""{"atualizado":"2026-12-10T21:43:55-04:00","boi_gordo_uf":"MG 400"}""")]
    public void Ler_FormatoMudado_ForaDoArComOMotivo(string json)
    {
        var lido = LeitorAgroDoc.Ler(json, "MG", Bahia);
        Assert.Equal((SituacaoFonte.ForaDoAr, LeitorAgroDoc.FormatoMudou), (lido.Situacao, lido.Motivo));
    }

    [Fact]
    public void Ler_EstadoDesconhecido_ForaDoAr()
    {
        Assert.Equal(SituacaoFonte.ForaDoAr, LeitorAgroDoc.Ler(Resposta("XX", 400), "XX", Bahia).Situacao);
        Assert.Null(LeitorAgroDoc.Praca("XX"));
        Assert.Equal("Média do Tocantins", LeitorAgroDoc.Praca(" to "));
    }

    [Fact]
    public void Endereco_EEstadosDaConfiguracao()
    {
        Assert.Equal("https://agrodocai.com.br/api/v1/cotacao?uf=GO", LeitorAgroDoc.Endereco("https://agrodocai.com.br/api/v1/cotacao/", "go"));
        Assert.Equal(["MG", "GO"], new ConfiguracaoCotacoes { UfsAgroDoc = " mg, GO,,mg " }.EstadosAgroDoc);
        Assert.Equal(9, new ConfiguracaoCotacoes().EstadosAgroDoc.Count);
    }

    private static PrecoNaPraca Praca(string nome, string uf, int? km, decimal preco = 300m, string? fonte = "SEAGRI-BA") =>
        new(nome, ServicoCotacao.ChavePraca(nome), uf, Hoje.AddDays(-1), preco, km, fonte);

    private static PrecoNaPraca Media(string uf, decimal preco = 400m) =>
        new(LeitorAgroDoc.Praca(uf)!, ServicoCotacao.ChavePraca(LeitorAgroDoc.Praca(uf)!), uf, Hoje.AddDays(-1), preco, null, LeitorAgroDoc.Fonte);

    [Fact]
    public void FazendaDaBahia_AsMediasDosEstadosFicamEmVerMais_ComAAtribuicao()
    {
        var precos = ServicoCotacao.PracasPerto(CategoriaCotacao.BoiGordo,
            [Media("MG"), Media("GO", 392m), Praca("Feira de Santana", "BA", 35), Praca("Jequié", "BA", 180), Praca("Barreiras", "BA", 780)],
            "Feira de Santana", "BA", Hoje, 15);
        Assert.Equal(["Feira de Santana", "Jequié", "Barreiras", "Média de Goiás", "Média de Minas Gerais"], precos.Pracas.Select(p => p.Cotacao.Praca));
        Assert.Equal(2, precos.AVista);
        Assert.Null(ServicoCotacao.Atribuicao(precos.Principais, "BA", T));
        Assert.Equal("Preços dos outros estados: AgroDoc AI", ServicoCotacao.Atribuicao(precos.MaisPracas, "BA", T));
        // Na região da fazenda (o preço principal do mercado), só as da Bahia
        Assert.DoesNotContain(precos.Pracas.Where(p => ServicoMercado.NaRegiao(p, "BA")), p => p.Cotacao.MediaDoEstado);
    }

    [Fact]
    public void FazendaDaBahiaSemDesenho_APracaDoEstadoVemAntesDaMedia()
    {
        var precos = ServicoCotacao.PracasPerto(CategoriaCotacao.BoiGordo, [Media("MG"), Praca("Jequié", "BA", null)], "Ipiaú", "BA", Hoje, 15);
        Assert.Equal(["Jequié", "Média de Minas Gerais"], precos.Pracas.Select(p => p.Cotacao.Praca));
        Assert.Equal(1, precos.AVista);
    }

    [Fact]
    public void FazendaDeMinas_SemPracaNoRaio_AMediaDoEstadoVemPrimeiro()
    {
        var precos = ServicoCotacao.PracasPerto(CategoriaCotacao.BoiGordo,
            [Praca("Vitória da Conquista", "BA", 620), Media("GO", 392m), Media("MG")], "Montes Claros", "MG", Hoje, 15);
        Assert.Equal(["Média de Minas Gerais", "Vitória da Conquista", "Média de Goiás"], precos.Pracas.Select(p => p.Cotacao.Praca));
        Assert.Equal(1, precos.AVista);
        Assert.Equal(400m, precos.Sugerida?.Preco);
        Assert.Equal("Média do estado: AgroDoc AI", ServicoCotacao.Atribuicao(precos.Principais, "MG", T));
        Assert.Equal("Preços dos outros estados: AgroDoc AI", ServicoCotacao.Atribuicao(precos.MaisPracas, "MG", T));
        // É a praça da região (o mesmo estado, sem distância)
        Assert.Equal("Média de Minas Gerais", ServicoMercado.PracasDaRegiao(precos, "MG").Principal?.Cotacao.Praca);
    }

    [Fact]
    public void PracaDoRaioDeOutroEstado_AindaVemAntesDaMediaDoEstado()
    {
        var precos = ServicoCotacao.PracasPerto(CategoriaCotacao.BoiGordo,
            [Media("MG"), Praca("Vitória da Conquista", "BA", 150)], "Divisa Alegre", "MG", Hoje, 15);
        Assert.Equal(["Vitória da Conquista", "Média de Minas Gerais"], precos.Pracas.Select(p => p.Cotacao.Praca));
        Assert.Equal(1, precos.AVista);
        Assert.Equal("Média do estado: AgroDoc AI", ServicoCotacao.Atribuicao(precos.MaisPracas, "MG", T));
    }
}

/// <summary>
/// A busca da AgroDoc no banco: grava a média de cada estado uma vez por dia, estado sem preço não é falha, estado fora
/// do ar não para os outros e fecha a rodada "fora do ar" com o motivo, e as consultas do dia acabadas param a rodada. A
/// média de outro estado não entra nas contas da fazenda nem no mapa das praças da área técnica.
/// </summary>
public sealed class AgroDocNoBancoTestes(BancoDeTeste banco) : IClassFixture<BancoDeTeste>
{
    private static readonly TimeZoneInfo Bahia = TimeZoneInfo.FindSystemTimeZoneById("America/Bahia");
    private static readonly DateOnly Hoje = new(2026, 12, 11);

    [FatoComBanco]
    public async Task Busca_UmaVezPorDia_ForaDoArComOMotivo_ForaDasContasDeOutroEstado()
    {
        await using var c = await banco.Fabrica.AbrirAsync();
        await c.ExecuteAsync("DELETE FROM cotacao_arroba WHERE fonte = @fonte", new { fonte = LeitorAgroDoc.Fonte });
        var cotacoes = new RepositorioCotacoes(banco.Fabrica);
        var configuracao = new ConfiguracaoCotacoes { PausaEntrePaginasMs = 0, UfsAgroDoc = "MG,BA,TO,GO" };
        var cliente = new AgroDocDeTeste();
        var busca = new BuscaDaAgroDoc(cotacoes, cliente, configuracao);

        var primeira = await busca.BuscarAsync(Hoje, Bahia, null);
        Assert.Equal((true, 2, 2, (DateOnly?)new DateOnly(2026, 12, 10)), (primeira.Rodou, primeira.Lidas, primeira.Novas, primeira.UltimaData));
        Assert.Equal("TO: não respondeu em 20 segundos", primeira.Motivo);
        Assert.Equal(["MG", "BA", "TO", "GO"], cliente.Pedidos);
        var gravadas = (await c.QueryAsync<(string Praca, string Uf, decimal Preco, string Origem, string Url)>(
            "SELECT praca, uf, preco, origem, url FROM cotacao_arroba WHERE fonte = @fonte ORDER BY uf", new { fonte = LeitorAgroDoc.Fonte })).ToList();
        Assert.Equal([("Média de Goiás", "GO", 392m, "automatica", configuracao.UrlAgroDoc), ("Média de Minas Gerais", "MG", 400m, "automatica", configuracao.UrlAgroDoc)],
            gravadas);
        Assert.Equal(StatusBuscaCotacao.ForaDoAr, (await cotacoes.BuscasAsync(LeitorAgroDoc.CodigoBusca, 1))[0].Status);

        // De novo no mesmo dia, com o Tocantins de volta: Minas e Goiás não se gravam duas vezes
        var segunda = await new BuscaDaAgroDoc(cotacoes, new AgroDocDeTeste { TocantinsNoAr = true }, configuracao).BuscarAsync(Hoje, Bahia, null);
        Assert.Equal((3, 1, (string?)null), (segunda.Lidas, segunda.Novas, segunda.Motivo)); // só o Tocantins é novo
        Assert.Equal(StatusBuscaCotacao.Concluida, (await cotacoes.BuscasAsync(LeitorAgroDoc.CodigoBusca, 1))[0].Status);

        // Acabaram as consultas do dia: para no estado em que acabou
        var semConsultas = new AgroDocDeTeste { Restantes = 0 };
        var terceira = await new BuscaDaAgroDoc(cotacoes, semConsultas, configuracao).BuscarAsync(Hoje, Bahia, null);
        Assert.Equal(["MG"], semConsultas.Pedidos);
        Assert.Equal(LeitorAgroDoc.SemConsultas, terceira.Motivo);

        // A média de Minas: na lista da fazenda da Bahia (sem distância, com a fonte), fora das contas dela e do mapa da área técnica
        var usuario = await c.ExecuteScalarAsync<Guid>(
            "INSERT INTO usuario (nome, login, senha_hash, perfil) VALUES ('Produtora', @login, 'x', 'produtor') RETURNING id",
            new { login = Guid.NewGuid().ToString("N") });
        async Task<Guid> Fazenda(string municipio, string uf) => await c.ExecuteScalarAsync<Guid>("""
            INSERT INTO fazenda (nome, municipio, uf, usuario_id, geom)
            VALUES ('Fazenda', @municipio, @uf, @usuario, ST_Multi(ST_Buffer(ST_SetSRID(ST_MakePoint(-39.0, -12.2), 4674), 0.01)))
            RETURNING id
            """, new { municipio, uf, usuario });
        var daBahia = await Fazenda("Feira de Santana", "BA");
        var deMinas = await Fazenda("Montes Claros", "MG");

        var minas = Assert.Single(await cotacoes.PrecosNasPracasAsync(daBahia, CategoriaCotacao.BoiGordo, Hoje), p => p.Uf == "MG");
        Assert.Equal(("Média de Minas Gerais", (int?)null, true), (minas.Praca, minas.DistanciaKm, minas.MediaDoEstado));
        Assert.DoesNotContain(await cotacoes.ParaContasAsync(daBahia, CategoriaCotacao.BoiGordo, UnidadeCotacao.Arroba), x => x.Fonte == LeitorAgroDoc.Fonte);
        Assert.DoesNotContain(await cotacoes.ParaContasAsync(null, CategoriaCotacao.BoiGordo, UnidadeCotacao.Arroba), x => x.Fonte == LeitorAgroDoc.Fonte);
        Assert.Equal("MG", Assert.Single(await cotacoes.ParaContasAsync(deMinas, CategoriaCotacao.BoiGordo, UnidadeCotacao.Arroba), x => x.Fonte == LeitorAgroDoc.Fonte).Uf);
        Assert.DoesNotContain(await cotacoes.PracasAsync(), p => p.Praca.StartsWith("Média ", StringComparison.Ordinal));
    }

    /// <summary>A AgroDoc de mentira: Minas a R$ 400, Goiás a R$ 392, a Bahia sem preço e o Tocantins fora do ar.</summary>
    private sealed class AgroDocDeTeste : IClienteAgroDoc
    {
        public bool TocantinsNoAr { get; init; }
        public int Restantes { get; init; } = 90;
        public List<string> Pedidos { get; } = [];

        public Task<ResultadoFonte<string>> EstadoAsync(string uf, CancellationToken cancelamento = default)
        {
            Pedidos.Add(uf);
            if (uf == "TO" && !TocantinsNoAr) return Task.FromResult(Fonte.ForaDoAr<string>("não respondeu em 20 segundos"));
            object? preco = uf switch { "MG" => 400.0, "GO" => 392, "TO" => 395, _ => null };
            return Task.FromResult(Fonte.Certo(AgroDocTestes.Resposta(uf, preco, restante: Restantes)));
        }
    }
}
