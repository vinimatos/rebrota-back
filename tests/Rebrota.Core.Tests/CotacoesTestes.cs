using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Tests;

/// <summary>A leitura da página da SEAGRI-BA, a conferência do lançamento à mão e o preço que vale numa conta.</summary>
public sealed class CotacoesTestes
{
    [Fact]
    public void PrecoNaPraca_AVariacaoEDesdeACotacaoAnterior()
    {
        var p = new PrecoNaPraca("Feira de Santana", "feira de santana", "BA", new(2026, 12, 21), 388m, 12, DataAnterior: new(2026, 12, 18), PrecoAnterior: 391m);

        Assert.Equal(-3m, p.Variacao);
        Assert.Equal(5m, (p with { PrecoAnterior = 383m }).Variacao);
        // A primeira cotação da praça: sem variação
        Assert.Null((p with { DataAnterior = null, PrecoAnterior = null }).Variacao);
    }

    private static readonly DateOnly Hoje = new(2026, 12, 3);

    internal static string PaginaSeagri() => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Dados", "seagri_boi_gordo.html"));

    [Fact]
    public void Seagri_LeAsLinhasComPreco_PulaSemCotacao_ENomeiaAsPracas()
    {
        var html = PaginaSeagri();
        var lido = LeitorSeagri.Ler(html);
        Assert.Equal(SituacaoFonte.Ok, lido.Situacao);
        var cotacoes = lido.Valor!;
        // 3 dias × 7 praças, menos Barreiras ("Sem cotação") nos três
        Assert.Equal(18, cotacoes.Count);
        Assert.DoesNotContain(cotacoes, c => c.Praca == "Barreiras");
        Assert.All(cotacoes, c => Assert.Equal(("BA", CategoriaCotacao.BoiGordo, UnidadeCotacao.Arroba), (c.Uf, c.Categoria, c.Unidade)));
        Assert.Equal([new DateOnly(2026, 10, 23), new DateOnly(2026, 10, 26), new DateOnly(2026, 10, 27)],
            cotacoes.Select(c => c.Data).Distinct().Order());
        Assert.Contains(new CotacaoLida(new DateOnly(2026, 10, 27), "Feira de Santana", "BA", CategoriaCotacao.BoiGordo, UnidadeCotacao.Arroba, 385m), cotacoes);
        Assert.Contains(new CotacaoLida(new DateOnly(2026, 10, 27), "Jequié", "BA", CategoriaCotacao.BoiGordo, UnidadeCotacao.Arroba, 335m), cotacoes);
        Assert.Contains(new CotacaoLida(new DateOnly(2026, 10, 23), "Luís Eduardo Magalhães", "BA", CategoriaCotacao.BoiGordo, UnidadeCotacao.Arroba, 340m), cotacoes);
        Assert.Contains(cotacoes, c => c.Praca == "Santo Antônio de Jesus" && c.Preco == 360m);
        Assert.Equal(27, LeitorSeagri.UltimaPagina(html));
    }

    [Fact]
    public void Seagri_PeriodoSemCotacao_ListaVazia_FormatoMudou_ForaDoAr()
    {
        // Sem cotação no período, a página traz o bloco da consulta sem a tabela
        var vazio = LeitorSeagri.Ler("""<div class="view view-cotacoes view-id-cotacoes view-display-id-page_2"><div class="view-filters"></div></div>""");
        Assert.Equal(SituacaoFonte.Ok, vazio.Situacao);
        Assert.Empty(vazio.Valor!);
        Assert.Equal(0, LeitorSeagri.UltimaPagina("<html></html>"));

        var outra = LeitorSeagri.Ler("<html><body>Manutenção</body></html>");
        Assert.Equal((SituacaoFonte.ForaDoAr, LeitorSeagri.FormatoMudou), (outra.Situacao, outra.Motivo));

        // Data num formato que não é o esperado: fora do ar, nunca uma data inventada
        var dataEstranha = PaginaSeagri().Replace("datetime=\"2026-10-27T", "datetime=\"27/10/2026T", StringComparison.Ordinal);
        Assert.Equal(SituacaoFonte.ForaDoAr, LeitorSeagri.Ler(dataEstranha).Situacao);
    }

    [Fact]
    public void Seagri_Endereco_LevaOPeriodoEAPagina()
    {
        Assert.Equal(
            "https://www.ba.gov.br/seagri/cotacao?produto=41&praca=All&tipo=All&data%5Bmin%5D%5Bdate%5D=2026-01-01&data%5Bmax%5D%5Bdate%5D=2026-12-03&order=data&sort=desc&page=2",
            LeitorSeagri.Endereco("https://www.ba.gov.br/seagri/cotacao", new DateOnly(2026, 1, 1), Hoje, 2));
        Assert.Equal("Vitória da Conquista", LeitorSeagri.NomeDaPraca("VITORIA  DA CONQUISTA"));
        Assert.Equal("Senhor do Bonfim", LeitorSeagri.NomeDaPraca("SENHOR DO BONFIM"));
    }

    [Theory]
    [InlineData("Jequié", "jequie")]
    [InlineData("JEQUIE", "jequie")]
    [InlineData("  Santo Antônio  de Jesus ", "santo antonio de jesus")]
    [InlineData("Dias D'Ávila", "dias d avila")]
    [InlineData("Xique-Xique", "xique xique")]
    public void ChavePraca_SemAcentoEmMinusculas(string praca, string chave) => Assert.Equal(chave, ServicoCotacao.ChavePraca(praca));

    [Fact]
    public void ValidarManual_PedeOQueFalta_PorCampo()
    {
        Assert.Empty(ServicoCotacao.ValidarManual(CategoriaCotacao.BoiGordo, UnidadeCotacao.Arroba, null, "Feira de Santana", "BA", Hoje, 410m,
            "Cooperfeira", null, Hoje, naFazenda: false));
        // Por cabeça sem o peso; praça vazia; dia que não chegou; arroba de R$ 4.100; sem fonte; endereço sem https
        var erros = ServicoCotacao.ValidarManual(CategoriaCotacao.BoiMagro, UnidadeCotacao.Cabeca, null, " ", "B", Hoje.AddDays(1), 0m, "", "ftp://x",
            Hoje, naFazenda: false);
        Assert.Equal(["Data", "Fonte", "PesoReferenciaKg", "Praca", "Preco", "Uf", "Url"], erros.Keys.Order(StringComparer.Ordinal));
        Assert.Contains("Preco", ServicoCotacao.ValidarManual(CategoriaCotacao.BoiGordo, UnidadeCotacao.Arroba, null, "Feira", "BA", Hoje, 4100m, "X", null,
            Hoje, naFazenda: false).Keys);
        // Na fazenda (preço que ofereceram ao produtor) a fonte é opcional
        Assert.Empty(ServicoCotacao.ValidarManual(CategoriaCotacao.BoiGordo, UnidadeCotacao.Arroba, null, "Feira de Santana", "BA", Hoje, 400m, null, null,
            Hoje, naFazenda: true));
    }

    private static Cotacao C(long id, DateOnly data, decimal preco, OrigemCotacao origem, Guid? fazenda = null, string praca = "Feira de Santana",
        CategoriaCotacao categoria = CategoriaCotacao.BoiGordo, DateTimeOffset? excluida = null) =>
        new(id, fazenda, categoria, UnidadeCotacao.Arroba, null, praca, ServicoCotacao.ChavePraca(praca), "BA", data, preco, origem, "Fonte", null,
            null, DateTimeOffset.UnixEpoch.AddDays(id), excluida);

    [Fact]
    public void Referencia_DiaMaisNovo_NoMesmoDiaAOfertaDaFazendaVemAntes()
    {
        var fazenda = Guid.NewGuid();
        var cotacoes = new[]
        {
            C(1, new(2026, 11, 24), 410, OrigemCotacao.Documento),
            C(2, new(2026, 11, 28), 395, OrigemCotacao.Automatica, praca: "Jequié"),
            C(3, new(2026, 11, 28), 400, OrigemCotacao.Manual),
            C(4, new(2026, 11, 28), 405, OrigemCotacao.Manual, fazenda),
            C(5, new(2026, 11, 30), 999, OrigemCotacao.Manual, excluida: DateTimeOffset.UnixEpoch), // excluída: fora
            C(6, new(2026, 12, 4), 420, OrigemCotacao.Manual),                                      // depois de hoje: fora
            C(7, new(2026, 11, 30), 5600, OrigemCotacao.Manual, categoria: CategoriaCotacao.BoiMagro),
        };
        var r = ServicoCotacao.Referencia(cotacoes, CategoriaCotacao.BoiGordo, UnidadeCotacao.Arroba, Hoje, 15)!;
        Assert.Equal((4L, 405m, 5, false), (r.Cotacao.Id, r.Preco, r.DiasAtras, r.Velha));

        // Sem a oferta da fazenda, no mesmo dia vem a busca automática antes do lançamento à mão
        var semFazenda = cotacoes.Where(c => c.FazendaId is null).ToList();
        Assert.Equal(2L, ServicoCotacao.Referencia(semFazenda, CategoriaCotacao.BoiGordo, UnidadeCotacao.Arroba, Hoje, 15)!.Cotacao.Id);
        // Pedida a praça: só as dela
        Assert.Equal(3L, ServicoCotacao.Referencia(semFazenda, CategoriaCotacao.BoiGordo, UnidadeCotacao.Arroba, Hoje, 15, "FEIRA DE SANTANA")!.Cotacao.Id);
        // Passou da validade: velha
        Assert.True(ServicoCotacao.Referencia([cotacoes[0]], CategoriaCotacao.BoiGordo, UnidadeCotacao.Arroba, Hoje, 5)!.Velha);
        Assert.Null(ServicoCotacao.Referencia(cotacoes, CategoriaCotacao.VacaGorda, UnidadeCotacao.Arroba, Hoje, 15));
    }

    [Fact]
    public void DesdeDaBusca_UmaSemanaAntesDaUltima_OuOInicio()
    {
        var inicio = new DateOnly(2026, 1, 1);
        Assert.Equal(inicio, ServicoCotacao.DesdeDaBusca(null, Hoje, inicio));
        Assert.Equal(new DateOnly(2026, 10, 20), ServicoCotacao.DesdeDaBusca(new DateOnly(2026, 10, 27), Hoje, inicio));
        Assert.Equal(inicio, ServicoCotacao.DesdeDaBusca(new DateOnly(2026, 1, 3), Hoje, inicio));
        Assert.Equal(Hoje, ServicoCotacao.DesdeDaBusca(null, Hoje, new DateOnly(2027, 1, 1)));
    }

    [Fact]
    public void DeveBuscar_UmaVezPorDia_DepoisDaHora_FalhaEsperaAlgumasHoras()
    {
        var fuso = TimeZoneInfo.FindSystemTimeZoneById("America/Bahia");
        var config = new ConfiguracaoCotacoes { HoraDaBusca = 7, HorasAposFalha = 3 };
        // 3 de dezembro, 10h na Bahia (13h UTC)
        var agora = new DateTimeOffset(2026, 12, 3, 13, 0, 0, TimeSpan.Zero);
        BuscaCotacao B(DateTimeOffset inicio, StatusBuscaCotacao status) =>
            new(1, LeitorSeagri.CodigoBusca, inicio, status == StatusBuscaCotacao.Executando ? null : inicio.AddMinutes(1), Hoje, Hoje, status, 0, 0, null, null, null);

        Assert.True(BuscaDeCotacoes.DeveBuscar(null, agora, fuso, config));
        Assert.False(BuscaDeCotacoes.DeveBuscar(null, new DateTimeOffset(2026, 12, 3, 9, 0, 0, TimeSpan.Zero), fuso, config)); // 6h na Bahia
        Assert.True(BuscaDeCotacoes.DeveBuscar(B(agora.AddDays(-1), StatusBuscaCotacao.Concluida), agora, fuso, config));
        Assert.False(BuscaDeCotacoes.DeveBuscar(B(agora.AddHours(-2), StatusBuscaCotacao.Concluida), agora, fuso, config));
        Assert.False(BuscaDeCotacoes.DeveBuscar(B(agora.AddHours(-2), StatusBuscaCotacao.ForaDoAr), agora, fuso, config));
        Assert.True(BuscaDeCotacoes.DeveBuscar(B(agora.AddHours(-3), StatusBuscaCotacao.ForaDoAr), agora, fuso, config));
        Assert.False(BuscaDeCotacoes.DeveBuscar(B(agora.AddDays(-1), StatusBuscaCotacao.Executando), agora, fuso, config));
    }

    private static PrecoNaPraca P(string praca, DateOnly data, decimal preco, int? km, string uf = "BA") =>
        new(praca, ServicoCotacao.ChavePraca(praca), uf, data, preco, km);

    [Fact]
    public void PracasPerto_CidadeDaFazendaPrimeiro_DepoisPelaDistancia_SemDistanciaNoFim()
    {
        var precos = new[]
        {
            P("Barreiras", new(2026, 12, 1), 320, 700),
            P("Alagoinhas", new(2026, 11, 30), 405, 110),
            P("Feira de Santana", new(2026, 11, 24), 400, 60),
            P("Feira de Santana", new(2026, 12, 2), 410, 60), // a mais nova da praça vale
            P("Feira de Santana", new(2026, 12, 10), 999, 60), // depois de hoje: fora
            P("São Paulo", new(2026, 12, 1), 330, null, "SP"),
            P("Juazeiro", new(2026, 12, 1), 300, null),
            P("Capela do Alto Alegre", new(2026, 12, 2), 395, null), // a cidade da fazenda, mesmo sem ponto
        };
        var r = ServicoCotacao.PracasPerto(CategoriaCotacao.BoiGordo, precos, "Capela do  Alto Alegre", "ba", Hoje, 15);

        Assert.Equal(["Capela do Alto Alegre", "Feira de Santana", "Alagoinhas", "Barreiras", "Juazeiro", "São Paulo"], r.Pracas.Select(p => p.Cotacao.Praca));
        Assert.True(r.Pracas[0].MesmaCidade);
        Assert.Equal(410m, r.Pracas[1].Preco);
        Assert.Equal(1, r.Pracas[1].DiasAtras);
        Assert.Same(r.Pracas[0], r.Sugerida);
        // À vista: a cidade da fazenda e as até 200 km; Barreiras (700 km) e as sem distância em "ver mais"
        Assert.Equal(["Capela do Alto Alegre", "Feira de Santana", "Alagoinhas"], r.Principais.Select(p => p.Cotacao.Praca));
        Assert.Equal(["Barreiras", "Juazeiro", "São Paulo"], r.MaisPracas.Select(p => p.Cotacao.Praca));
        Assert.Null(r.SemPrecoDe);
    }

    [Fact]
    public void PracasPerto_ORaioSeparaAsDeVistaDasDeVerMais_NoLimiteEntra()
    {
        // Fazenda em Itapetinga: a praça da cidade primeiro, depois as até 200 km (o limite entra), o resto em "ver mais"
        var precos = new[]
        {
            P("Feira de Santana", new(2026, 12, 2), 420, 395),
            P("Itapetinga", new(2026, 12, 2), 380, 3),
            P("Vitória da Conquista", new(2026, 12, 2), 390, 105),
            P("Jequié", new(2026, 12, 2), 390, 200),
            P("Itabuna", new(2026, 12, 2), 385, 201),
            P("Cocos", new(2026, 12, 2), 390, null),
        };
        var r = ServicoCotacao.PracasPerto(CategoriaCotacao.BoiGordo, precos, "Itapetinga", "BA", Hoje, 15);

        Assert.Equal(3, r.AVista);
        Assert.Equal(["Itapetinga", "Vitória da Conquista", "Jequié"], r.Principais.Select(p => p.Cotacao.Praca));
        Assert.Equal(["Itabuna", "Feira de Santana", "Cocos"], r.MaisPracas.Select(p => p.Cotacao.Praca));

        // Outro raio, a mesma regra
        Assert.Equal(2, ServicoCotacao.PracasPerto(CategoriaCotacao.BoiGordo, precos, "Itapetinga", "BA", Hoje, 15, raioKm: 150).AVista);
    }

    [Fact]
    public void PracasPerto_NenhumaNoRaio_MostraAMaisPerto_SemDistanciaNuncaEntra()
    {
        var longe = new[] { P("Barreiras", new(2026, 12, 2), 390, 700), P("Feira de Santana", new(2026, 12, 2), 420, 450), P("Cocos", new(2026, 12, 2), 390, null) };
        var r = ServicoCotacao.PracasPerto(CategoriaCotacao.BoiGordo, longe, "Juazeiro", "BA", Hoje, 15);
        Assert.Equal(["Feira de Santana"], r.Principais.Select(p => p.Cotacao.Praca));
        Assert.Equal(["Barreiras", "Cocos"], r.MaisPracas.Select(p => p.Cotacao.Praca));

        // Fazenda sem desenho (nenhuma distância): a primeira da lista à vista, as outras em "ver mais"
        var semDistancia = new[] { P("Cocos", new(2026, 12, 2), 390, null), P("Angical", new(2026, 12, 2), 390, null) };
        var s = ServicoCotacao.PracasPerto(CategoriaCotacao.BoiGordo, semDistancia, "Juazeiro", "BA", Hoje, 15);
        Assert.Equal(1, s.AVista);
        Assert.Single(s.MaisPracas);

        Assert.Equal(0, ServicoCotacao.PracasPerto(CategoriaCotacao.BoiGordo, [], "Juazeiro", "BA", Hoje, 15).AVista);
    }

    [Fact]
    public void PracasPerto_AMaisPertoVelha_NaoSugereOutraRegiao()
    {
        var precos = new[] { P("Feira de Santana", new(2026, 10, 29), 355, 60), P("Barreiras", new(2026, 12, 2), 320, 700) };
        var r = ServicoCotacao.PracasPerto(CategoriaCotacao.BoiGordo, precos, "Capela do Alto Alegre", "BA", Hoje, 15);
        Assert.True(r.Pracas[0].Velha);
        Assert.Equal(35, r.Pracas[0].DiasAtras);
        Assert.False(r.Pracas[1].Velha);
        Assert.Null(r.Sugerida);

        var vazia = ServicoCotacao.PracasPerto(CategoriaCotacao.BoiGordo, [], "Capela do Alto Alegre", "BA", Hoje, 15);
        Assert.True(vazia.Vazia);
        Assert.Null(vazia.Sugerida);
    }

    [Theory]
    [InlineData(CategoriaLote.Boi, CategoriaCotacao.BoiGordo)]
    [InlineData(CategoriaLote.Garrote, CategoriaCotacao.BoiGordo)]
    [InlineData(CategoriaLote.Misto, CategoriaCotacao.BoiGordo)]
    [InlineData(CategoriaLote.Vaca, CategoriaCotacao.VacaGorda)]
    [InlineData(CategoriaLote.Novilha, CategoriaCotacao.NovilhaGorda)]
    [InlineData(CategoriaLote.Bezerro, null)]
    [InlineData(CategoriaLote.Cabra, null)]
    [InlineData(CategoriaLote.Ovelha, null)]
    public void CategoriaParaVenda_PeloLote(CategoriaLote lote, CategoriaCotacao? esperada) =>
        Assert.Equal(esperada, ServicoCotacao.CategoriaParaVenda(lote));

    [Theory]
    [InlineData("-12.2664, -38.9663", -12.2664, -38.9663)]
    [InlineData("-12,2664; -38,9663", -12.2664, -38.9663)]
    [InlineData("-12,2664, -38,9663", -12.2664, -38.9663)]
    [InlineData(" -12.2664 -38.9663 ", -12.2664, -38.9663)]
    [InlineData("-23.5505,-46.6333", -23.5505, -46.6333)]
    public void LerPonto_ComoVemDoMapa(string texto, double latitude, double longitude)
    {
        Assert.Equal((latitude, longitude), ServicoCotacao.LerPonto(texto, out var erro));
        Assert.Null(erro);
    }

    [Theory]
    [InlineData("", "Cole a latitude")]
    [InlineData("Feira de Santana", "Cole a latitude")]
    [InlineData("-38.9663, -12.2664", "invertido")]
    [InlineData("40.7128, -74.0060", "fora do Brasil")]
    public void LerPonto_RecusaComOMotivo(string texto, string motivo)
    {
        Assert.Null(ServicoCotacao.LerPonto(texto, out var erro));
        Assert.Contains(motivo, erro);
    }
}
