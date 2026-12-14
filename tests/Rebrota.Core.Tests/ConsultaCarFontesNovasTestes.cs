using System.Net;
using System.Text.Json.Nodes;
using Dapper;
using Npgsql;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Tests;

/// <summary>
/// Fontes novas do relatório do CAR: MapBiomas Alerta, processos minerários (ANM), o que o CAR declara, a certificação do
/// INCRA, o uso do solo, a pastagem e o relevo. Amostras em Dados/:
/// <list type="bullet">
/// <item>car_temas_camamu.json e car_temas_detalhe_camamu.json: respostas reais da consulta pública do CAR (reserva legal
/// proposta e vegetação nativa do imóvel de Camamu-BA), com o código trocado pelo fictício;</item>
/// <item>car_recortes_relevo_camamu.json: resposta real do serviço de recortes (Copernicus DEM GLO-30) para o mesmo imóvel;</item>
/// <item>car_alerta_camamu.json: resposta MONTADA no formato da API do MapBiomas Alerta (sem acesso à plataforma aqui), com o
/// código e a data do alerta 332276 de Camamu e um quadrado de 2,29 ha dentro do imóvel, um alerta de antes do marco dentro
/// e um fora do imóvel.</item>
/// </list>
/// </summary>
public sealed class ConsultaCarFontesNovasTestes(BancoDeTeste banco) : IClassFixture<BancoDeTeste>
{
    private const string Codigo = "BA-2905800-0F3C9A71D2E84B6A9C05E1D7B4A28F63";
    private static readonly ServicoConsultaCar Regras = new(Frases.Padrao);
    private static FrasesConsultaCar T => Frases.Padrao.ConsultaCar;

    private static string Amostra(string nome) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Dados", nome));

    // ------------------------------------------------------------------ leitores

    [Theory]
    [InlineData(3, true)]
    [InlineData(7, true)]   // savana alagada (coleção 11)
    [InlineData(77, true)]  // formação herbácea e arbustiva (coleção 11)
    [InlineData(84, true)]  // marisma (coleção 11)
    [InlineData(13, true)]  // outras formações não florestais (até a coleção 10)
    [InlineData(15, false)]
    [InlineData(29, false)] // afloramento rochoso: natural, mas não é vegetação
    [InlineData(91, false)] // parque eólico
    public void Legenda_VegetacaoNativa_DaColecao11(int codigo, bool nativa) =>
        Assert.Equal(nativa, LegendaMapBiomas.Nativa(codigo));

    [Fact]
    public void Legenda_TodaClasseDaColecao11_TemNomeECor()
    {
        int[] colecao11 = [3, 6, 4, 7, 5, 49, 12, 77, 11, 84, 50, 32, 29, 15, 39, 20, 40, 62, 41, 46, 47, 35, 48, 9, 21, 23, 24, 30, 75, 91, 25, 33, 31];
        var textos = Frases.Padrao.ConsultaCar;
        foreach (var codigo in colecao11)
        {
            Assert.True(textos.CoberturaClasses.ContainsKey(codigo.ToString(System.Globalization.CultureInfo.InvariantCulture)), $"sem nome: {codigo}");
            Assert.NotEqual("#a8a29e", LegendaMapBiomas.Cor(codigo));
        }
        Assert.Equal("#ad5100", LegendaMapBiomas.Cor(29));
        Assert.Equal("#ffaa5f", LegendaMapBiomas.Cor(50));
    }

    [Fact]
    public void Alerta_LeCodigoDatasClasseBiomaEDesenho()
    {
        var leitura = LeitorAlerta.Ler(Amostra("car_alerta_camamu.json"));
        Assert.Null(leitura.Falha);
        Assert.Equal(1, leitura.Paginas);
        Assert.Equal(["332276", "190001", "190002"], leitura.Alertas.Select(a => a.Numero));
        var a = leitura.Alertas[0];
        Assert.Equal((FonteOcorrencia.AlertaMapbiomas, "alerta-332276", Bioma.MataAtlantica, "Mata Atlântica", "Agricultura"),
            (a.Fonte, a.IdExterno, a.Bioma, a.Nome, a.Descricao));
        Assert.Equal((new DateOnly(2021, 4, 27), new DateOnly(2021, 6, 15)), (a.DataEvento, a.DataPublicacao));
        Assert.True(a.GeometriaWkt);
        Assert.Equal(4326, a.Srid);
        Assert.StartsWith("POLYGON((", a.GeometriaGeoJson, StringComparison.Ordinal);

        Assert.Equal("abc", LeitorAlerta.LerToken("""{"data":{"signIn":{"token":"abc"}}}"""));
        Assert.Null(LeitorAlerta.LerToken("""{"data":{"signIn":null},"errors":[{"message":"Invalid credentials"}]}"""));
        Assert.Equal(new DateOnly(2021, 3, 5), LeitorAlerta.Dia("05/03/2021"));
        Assert.Equal(Bioma.MataAtlantica, LeitorAlerta.BiomaPeloNome(" MATA ATLÂNTICA "));
        Assert.Null(LeitorAlerta.BiomaPeloNome("Marinho"));

        var recusado = LeitorAlerta.Ler("""{"errors":[{"message":"Invalid token","extensions":{"code":"UNAUTHENTICATED"}}],"data":null}""");
        Assert.True(recusado.TokenRecusado);
        var erro = LeitorAlerta.Ler("""{"errors":[{"message":"Field 'x' doesn't exist"}]}""");
        Assert.False(erro.TokenRecusado);
        Assert.Contains("Field 'x'", erro.Falha, StringComparison.Ordinal);
        Assert.Equal(LeitorSicar.FormatoMudou, LeitorAlerta.Ler("<html>").Falha);
        Assert.Equal(LeitorSicar.FormatoMudou, LeitorAlerta.Ler("""{"data":{"alertas":[]}}""").Falha);
    }

    [Fact]
    public void CarTemas_CamadasPorClasse_ERetificacao()
    {
        var r = LeitorCarTemas.Ler(Amostra("car_temas_camamu.json"), Amostra("car_temas_detalhe_camamu.json"));
        Assert.Equal(SituacaoFonte.Ok, r.Situacao);
        Assert.Equal(["rl_proposta", "vegetacao_nativa"], r.Valor!.Camadas.Select(c => c.Classe).Order(StringComparer.Ordinal));
        Assert.All(r.Valor.Camadas, c => Assert.Equal(CamadaMapa.CarTema, c.Camada));
        // Nunca retificado: zero retificações e sem data (a tela diz "Sem retificação; inscrito em ...")
        Assert.Equal((0, (DateOnly?)null), (r.Valor.Retificacoes, r.Valor.UltimaRetificacao));

        var retificado = LeitorCarTemas.Ler(Amostra("car_temas_camamu.json").Replace("\"nu_retificacao\":0", "\"nu_retificacao\":2", StringComparison.Ordinal),
            """{"lastRectification":"05/03/2021"}""");
        Assert.Equal((2, new DateOnly(2021, 3, 5)), (retificado.Valor!.Retificacoes, retificado.Valor.UltimaRetificacao));
        // A API dos dados fora: a data sai da camada
        var semApi = LeitorCarTemas.Ler(Amostra("car_temas_camamu.json").Replace("\"nu_retificacao\":0", "\"nu_retificacao\":1", StringComparison.Ordinal), null);
        Assert.Equal(SituacaoFonte.Ok, semApi.Situacao);
        Assert.Equal(1, semApi.Valor!.Retificacoes);

        Assert.Equal("app", LeitorCarTemas.Classe("app_rio_ate_10"));
        Assert.Equal("rl_aprovada", LeitorCarTemas.Classe("arl_aprovada_nao_averbada"));
        Assert.Equal("uso_restrito", LeitorCarTemas.Classe("area_uso_restrito_declividade_25_a_45"));
        Assert.Equal("servidao", LeitorCarTemas.Classe("area_servidao_administrativa_total"));
        Assert.Null(LeitorCarTemas.Classe("area_imovel"));
        Assert.Equal(SituacaoFonte.ForaDoAr, LeitorCarTemas.Ler("<ows:ExceptionReport/>", null).Situacao);
        Assert.Empty(LeitorCarTemas.Ler("""{"type":"FeatureCollection","features":[]}""", null).Valor!.Camadas);
    }

    [Fact]
    public void Incra_GuardaSoCodigoEData()
    {
        var json = """
            {"type":"FeatureCollection","features":[{"type":"Feature","geometry":{"type":"Polygon","coordinates":[[[-39.35,-14.02],[-39.34,-14.02],[-39.34,-14.01],[-39.35,-14.02]]]},
             "properties":{"PARCELA_CO":"abc-123","NOME_AREA":"Fazenda Teste","DETENTOR":"Fulano de Tal","DATA_APROV":"2019-05-02"}},
             {"type":"Feature","geometry":{"type":"Point","coordinates":[-39.35,-14.02]},"properties":{}}]}
            """;
        var r = LeitorIncra.Ler(json, FonteOcorrencia.Sigef, "certificada_sigef_particular_ba");
        var parcela = Assert.Single(r.Valor!);
        Assert.Equal(("certificada_sigef_particular_ba-abc-123", "abc-123", new DateOnly(2019, 5, 2), (string?)null, 4674),
            (parcela.IdExterno, parcela.Numero, parcela.DataEvento, parcela.Nome, parcela.Srid));
        Assert.DoesNotContain("Fulano", parcela.GeometriaGeoJson, StringComparison.Ordinal);
        Assert.Equal(SituacaoFonte.ForaDoAr, LeitorIncra.Ler("<html/>", FonteOcorrencia.Snci, "x").Situacao);

        // GeoPortal do INCRA (GeoServer), como respondeu em 4/12/2026 com os campos pedidos (propertyName)
        var geoPortal = """
            {"type":"FeatureCollection","features":[{"type":"Feature","id":"sigef_geo.1","geometry":{"type":"MultiPolygon","coordinates":[[[[-39.35,-14.02],[-39.34,-14.02],[-39.34,-14.01],[-39.35,-14.02]]]]},
             "geometry_name":"geometry","properties":{"status":"REGISTRADA","data_aprovacao":"2014-06-18T23:53:05.265Z","parcela_codigo":"d8b90311-b62b-4f4b-96e3-e1bcde8ab401"}}],
             "crs":{"type":"name","properties":{"name":"urn:ogc:def:crs:EPSG::4674"}}}
            """;
        var sigef = Assert.Single(LeitorIncra.Ler(geoPortal, FonteOcorrencia.Sigef, "geonode:sigef_geo").Valor!);
        Assert.Equal(("geonode:sigef_geo-d8b90311-b62b-4f4b-96e3-e1bcde8ab401", "d8b90311-b62b-4f4b-96e3-e1bcde8ab401", new DateOnly(2014, 6, 18)),
            (sigef.IdExterno, sigef.Numero, sigef.DataEvento));
    }

    [Fact]
    public void Fontes_SoAsQueResponderam()
    {
        // Fora do ar ou sem consulta (nula) não entram na lista de fontes; sem dado para o lugar é resposta
        Assert.True(ServicoConsultaCar.Respondeu(SituacaoFonte.Ok));
        Assert.True(ServicoConsultaCar.Respondeu(SituacaoFonte.SemDado));
        Assert.False(ServicoConsultaCar.Respondeu(SituacaoFonte.ForaDoAr));
        Assert.False(ServicoConsultaCar.Respondeu(null));
    }

    [Fact]
    public void Certificacao_SoSigef_NaoDizNaoPossui_SemAvisarQueOSnciNaoFoiConsultado()
    {
        // Só o SIGEF (o acervo com o SNCI saiu do ar): "não possui no SIGEF" e o que não foi olhado
        var soSigef = Regras.Montar(Consulta(snci: false), []).Sumario.Single(l => l.Fonte == T.SumarioCertificacao);
        Assert.Equal((T.NaoPossuiSigef, T.SnciNaoConsultado, NivelSumario.Atencao), (soSigef.Resultado, soSigef.Detalhe, soSigef.Nivel));
        Assert.False(Consulta(snci: false).SnciConsultado);

        // Consulta de antes (nulo) ou com o SNCI: como sempre foi
        foreach (var snci in new bool?[] { null, true })
        {
            var linha = Regras.Montar(Consulta(snci: snci), []).Sumario.Single(l => l.Fonte == T.SumarioCertificacao);
            Assert.Equal((T.NaoPossui, ""), (linha.Resultado, linha.Detalhe));
            Assert.True(Consulta(snci: snci).SnciConsultado);
        }

        // Fora do ar continua "não foi possível", nunca "não possui"
        var fora = Regras.Montar(Consulta(novas: SituacaoFonte.ForaDoAr, snci: false), []).Sumario.Single(l => l.Fonte == T.SumarioCertificacao);
        Assert.Equal((Regras.NaoFoiPossivel(T.NomeIncra), NivelSumario.Faltou), (fora.Resultado, fora.Nivel));

        Assert.DoesNotContain("SNCI", T.FonteIncraSigef.Replace("SIGEF", "", StringComparison.Ordinal), StringComparison.Ordinal);
        Assert.Contains("SNCI", T.AvisoSemSnci, StringComparison.Ordinal);
    }

    [Fact]
    public void Recortes_RelevoReal_CoberturaEPastagem()
    {
        var relevo = LeitorRecortes.LerRelevo(Amostra("car_recortes_relevo_camamu.json"));
        Assert.Equal(SituacaoFonte.Ok, relevo.Situacao);
        var r = relevo.Valor!;
        Assert.Equal((121.8m, 338.5m, 221.7m, 28.1m), (r.AltitudeMinimaM, r.AltitudeMaximaM, r.AltitudeMediaM, r.DeclividadeMediaPct));
        Assert.StartsWith("Copernicus DEM GLO-30", r.Referencia, StringComparison.Ordinal);
        Assert.Equal(["plano", "suave_ondulado", "ondulado", "forte_ondulado", "montanhoso"], r.Classes.Select(c => c.Classe));
        Assert.All(r.Classes, c => Assert.Equal(CamadaMapa.Declividade, c.Camada));
        Assert.Equal(SituacaoFonte.ForaDoAr, LeitorRecortes.LerRelevo("""{"altitude_minima_m":300,"altitude_maxima_m":100,"altitude_media_m":1,"declividade_media_pct":1,"classes":[]}""").Situacao);
        Assert.Equal(SituacaoFonte.ForaDoAr, LeitorRecortes.LerRelevo("nada").Situacao);

        const string quadrado = """{"type":"Polygon","coordinates":[[[-39.35,-14.02],[-39.34,-14.02],[-39.34,-14.01],[-39.35,-14.02]]]}""";
        var cobertura = LeitorRecortes.LerCobertura($$$"""
            {"referencia":"MapBiomas Coleção 10","ano":2024,"classes":[{"classe":"3","geometria":{{{quadrado}}}},{"classe":15,"geometria":{{{quadrado}}}},
             {"classe":"3","geometria":{{{quadrado}}}},{"classe":"abc","geometria":{{{quadrado}}}},{"classe":"21","geometria":{"type":"Point","coordinates":[0,0]}}]}
            """);
        Assert.Equal(("MapBiomas Coleção 10", 2024), (cobertura.Valor!.Referencia, cobertura.Valor.Ano));
        Assert.Equal([("15", 1), ("3", 2)], cobertura.Valor.Camadas.Select(c => (c.Classe, c.Geometrias.Count)).OrderBy(c => c.Classe, StringComparer.Ordinal));

        var pastagem = LeitorRecortes.LerPastagem($$$"""
            {"ano":2023,"idade":[{"classe":"33","geometria":{{{quadrado}}}}],"vigor":[{"classe":"3","geometria":{{{quadrado}}}},{"classe":"9","geometria":{{{quadrado}}}}]}
            """);
        Assert.Equal((CamadaMapa.PastagemIdade, "33"), (pastagem.Valor!.Camadas[0].Camada, pastagem.Valor.Camadas[0].Classe));
        Assert.Equal("3", Assert.Single(pastagem.Valor.Camadas, c => c.Camada == CamadaMapa.PastagemVigor).Classe);
        Assert.Equal("MapBiomas Pastagem", pastagem.Valor.Referencia);
        Assert.Equal(SituacaoFonte.ForaDoAr, LeitorRecortes.LerPastagem("""{"idade":[]}""").Situacao);
    }

    [Theory]
    [InlineData("VALE S.A.", true)]
    [InlineData("Mineração Rio Verde Ltda", true)]
    [InlineData("BRAZIL IRON MINERAÇÃO LTDA", true)]
    [InlineData("Pedreira Sá & Filhos", true)]
    [InlineData("PREFEITURA MUNICIPAL DE CAMAMU", true)]
    [InlineData("José Carlos de Sá", false)]
    [InlineData("MARIA DO BRASIL SANTOS", false)]
    [InlineData("João Gold Pereira", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void TitularMineracao_NomeSoDeEmpresaOuOrgao(string? titular, bool juridica) =>
        Assert.Equal(juridica, TitularMineracao.PessoaJuridica(titular));

    [Theory]
    [InlineData("BA", Bioma.MataAtlantica, 20)]
    [InlineData("BA", Bioma.Cerrado, 20)]
    [InlineData("PA", Bioma.Amazonia, 80)]
    [InlineData("MT", Bioma.Cerrado, 35)]
    [InlineData("MT", Bioma.Pantanal, 20)]
    [InlineData("TO", null, 20)]
    public void ReservaLegal_PercentualPelaRegraGeral(string uf, Bioma? bioma, decimal percentual) =>
        Assert.Equal(percentual, ServicoConsultaCar.PercentualReservaLegal(uf, bioma));

    // ------------------------------------------------------------------ relatório

    private static ConsultaCar Consulta(SituacaoFonte prodes = SituacaoFonte.Ok, SituacaoFonte? alertas = SituacaoFonte.Ok,
        SituacaoFonte? novas = SituacaoFonte.Ok, decimal areaMarco = 0, decimal areaMineracao = 0, SituacaoFonte? relevo = null,
        bool? snci = null) => new()
    {
        CertificacaoSnci = snci,
        Codigo = Codigo, Uf = "BA", StatusImovel = "AT", Condicao = "Aguardando análise", TipoImovel = "IRU", AreaHa = 128.85m,
        AreaDeclaradaHa = 128.7496m, Bioma = Bioma.MataAtlantica, SituacaoProdes = prodes, SituacaoAreasProtegidas = SituacaoFonte.Ok,
        SituacaoEmbargos = SituacaoFonte.Ok, SituacaoAutos = SituacaoFonte.Ok, SituacaoQueimadas = SituacaoFonte.Ok, QueimadasDesde = 2019,
        SituacaoAlertas = alertas, SituacaoMineracao = novas, SituacaoCarTemas = novas, SituacaoCertificacao = novas,
        SituacaoCobertura = novas, SituacaoPastagem = novas, SituacaoRelevo = relevo ?? novas,
        AltitudeMinimaM = 121.8m, AltitudeMaximaM = 338.5m, AltitudeMediaM = 221.7m, DeclividadeMediaPct = 28.1m,
        CarRetificacoes = 0, CriadoNoCar = new DateTimeOffset(2017, 10, 20, 12, 0, 0, TimeSpan.Zero),
        AreaDepoisDoMarcoHa = areaMarco, AreaMineracaoHa = areaMineracao,
        ConsultadoEm = new DateTimeOffset(2026, 12, 2, 15, 0, 0, TimeSpan.Zero),
    };

    private static OcorrenciaCar Desmate(int ano, DateOnly data, decimal area) =>
        new(FonteOcorrencia.Prodes, Bioma.MataAtlantica, Guid.NewGuid().ToString(), null, ano, data, "Landsat8", "OLI", area, area);

    private static OcorrenciaCar Alerta(string codigo, DateOnly detectado, decimal dentro, decimal inteiro) =>
        new(FonteOcorrencia.AlertaMapbiomas, Bioma.MataAtlantica, $"alerta-{codigo}", "Mata Atlântica", null, null, null, null, inteiro, dentro,
            Numero: codigo, DataEvento: detectado, Descricao: "Agricultura", DataPublicacao: detectado.AddDays(49));

    private static OcorrenciaCar Processo(string numero, decimal dentro, string? titular) =>
        new(FonteOcorrencia.Mineracao, null, $"BA-{numero}", null, null, null, null, null, 1000m, dentro, Numero: numero,
            Fase: "AUTORIZAÇÃO DE PESQUISA", Substancia: "MINÉRIO DE FERRO", Titular: titular, Uso: "Industrial");

    [Fact]
    public void Marco_ProdesSemNada_EAlerta332276Depois_ViraAlerta()
    {
        var r = Regras.Montar(Consulta(areaMarco: 2.29m), [
            Desmate(2004, new(2004, 9, 3), 2.58m), Desmate(2016, new(2016, 6, 16), 0.10m),
            Alerta("332276", new(2021, 4, 27), 2.29m, 2.29m), Alerta("190001", new(2019, 3, 10), 0.43m, 0.43m)]);
        var marco = r.Sumario.Single(l => l.Fonte == T.SumarioMarco);
        Assert.Equal(NivelSumario.Alerta, marco.Nivel);
        Assert.Equal("1 ocorrência", marco.Resultado);
        Assert.Equal("2,29 ha (5,3 tarefas) · PRODES: 0,00 ha (0 tarefas) · MapBiomas Alerta: 2,29 ha (5,3 tarefas)", marco.Detalhe);
        Assert.Equal(0, r.PoligonosDepois);
        Assert.Equal((1, 2.29m, 2.29m, 1), (r.AlertasDepois, r.AreaAlertasDepoisHa, r.AreaDepoisDoMarcoHa, r.TrechosDepoisDoMarco));
        // A linha do marco vem logo depois do PRODES e a dos alertas logo depois do marco
        var fontes = r.Sumario.Select(l => l.Fonte).ToList();
        Assert.Equal(fontes.IndexOf(T.SumarioProdes) + 1, fontes.IndexOf(T.SumarioMarco));
        Assert.Equal(fontes.IndexOf(T.SumarioMarco) + 1, fontes.IndexOf(T.SumarioAlertas));
        var alertas = r.Sumario.Single(l => l.Fonte == T.SumarioAlertas);
        Assert.Equal(("2 alertas", NivelSumario.Alerta), (alertas.Resultado, alertas.Nivel));
        Assert.Equal(["332276", "190001"], r.Alertas.Select(a => a.Numero));
        Assert.Contains(T.AvisoAlerta, r.Avisos);
        Assert.Contains(T.AvisoMarco, r.Avisos);
        Assert.Empty(r.Faltou);

        // Nada nas duas fontes respondendo: aí sim "nada depois do marco"
        var limpo = Regras.Montar(Consulta(), [Desmate(2004, new(2004, 9, 3), 2.58m)]).Sumario.Single(l => l.Fonte == T.SumarioMarco);
        Assert.Equal((T.NadaDepoisDoMarco, T.MarcoAmbas, NivelSumario.Ok), (limpo.Resultado, limpo.Detalhe, limpo.Nivel));
    }

    [Fact]
    public void Marco_AlertaForaDoAr_NuncaViraNada()
    {
        var naoFoi = Regras.NaoFoiPossivel(T.NomeAlerta);
        Assert.Equal("Não foi possível consultar o MapBiomas Alerta agora", naoFoi);
        var r = Regras.Montar(Consulta(alertas: SituacaoFonte.ForaDoAr), [Desmate(2004, new(2004, 9, 3), 2.58m)]);
        var marco = r.Sumario.Single(l => l.Fonte == T.SumarioMarco);
        Assert.Equal((naoFoi, "PRODES: nada depois do marco", NivelSumario.Faltou), (marco.Resultado, marco.Detalhe, marco.Nivel));
        var alertas = r.Sumario.Single(l => l.Fonte == T.SumarioAlertas);
        Assert.Equal((naoFoi, NivelSumario.Faltou), (alertas.Resultado, alertas.Nivel));
        Assert.Equal([Frases.Preencher(T.FaltouFonte, ("fonte", T.NomeAlerta))], r.Faltou);

        // O PRODES achou depois do marco: o que achou vale, e a linha diz qual fonte não respondeu
        var achou = Regras.Montar(Consulta(alertas: SituacaoFonte.ForaDoAr), [Desmate(2021, new(2021, 7, 1), 1.5m)]).Sumario.Single(l => l.Fonte == T.SumarioMarco);
        Assert.Equal(NivelSumario.Alerta, achou.Nivel);
        Assert.EndsWith(naoFoi, achou.Detalhe, StringComparison.Ordinal);

        // As duas fora
        var nenhuma = Regras.Montar(Consulta(SituacaoFonte.ForaDoAr, SituacaoFonte.ForaDoAr), []).Sumario.Single(l => l.Fonte == T.SumarioMarco);
        Assert.Equal((T.FonteForaDoAr, NivelSumario.Faltou), (nenhuma.Resultado, nenhuma.Nivel));
        Assert.Contains(Regras.NaoFoiPossivel(T.NomeProdes), nenhuma.Detalhe, StringComparison.Ordinal);
        Assert.Contains(naoFoi, nenhuma.Detalhe, StringComparison.Ordinal);
    }

    [Fact]
    public void FontesNovas_CadaUmaForaDoAr_DizQueNaoFoiPossivel_ENuncaNenhum()
    {
        var r = Regras.Montar(Consulta(alertas: SituacaoFonte.ForaDoAr, novas: SituacaoFonte.ForaDoAr), []);
        Assert.Equal(new[] { T.NomeAlerta, T.NomeMineracao, T.NomeIncra, T.NomeCarTemas, T.NomeCobertura, T.NomePastagem, T.NomeRelevo }
            .Select(n => Frases.Preencher(T.FaltouFonte, ("fonte", n))), r.Faltou);
        Assert.Null(r.Declarado);
        Assert.Null(r.Cobertura);
        Assert.Null(r.Pastagem);
        Assert.Null(r.Relevo);
        var mineracao = r.Sumario.Single(l => l.Fonte == T.SumarioMineracao);
        Assert.Equal((Regras.NaoFoiPossivel(T.NomeMineracao), NivelSumario.Faltou), (mineracao.Resultado, mineracao.Nivel));
        var certificacao = r.Sumario.Single(l => l.Fonte == T.SumarioCertificacao);
        Assert.Equal((Regras.NaoFoiPossivel(T.NomeIncra), NivelSumario.Faltou), (certificacao.Resultado, certificacao.Nivel));
        foreach (var linha in r.Sumario.Where(l => l.Nivel == NivelSumario.Faltou))
            Assert.DoesNotContain(linha.Resultado, new[] { T.NenhumProcesso, T.NaoPossui, T.NenhumAlerta, T.SemOcorrencia, T.NadaDepoisDoMarco });
        Assert.False(r.AntesDasFontesNovas);

        // Sem dado (mapa que não cobre o local) também não é "nada": é falta
        var semDado = Regras.Montar(Consulta(relevo: SituacaoFonte.SemDado), []);
        Assert.Null(semDado.Relevo);
        Assert.Equal([Frases.Preencher(T.FaltouFonte, ("fonte", T.NomeRelevo))], semDado.Faltou);

        // Consulta de antes das fontes novas: nada delas no sumário, sem falta, e a tela avisa
        var antiga = Regras.Montar(Consulta(alertas: null, novas: null), []);
        Assert.True(antiga.AntesDasFontesNovas);
        Assert.Empty(antiga.Faltou);
        Assert.DoesNotContain(antiga.Sumario, l => l.Fonte == T.SumarioAlertas || l.Fonte == T.SumarioMineracao);
    }

    [Fact]
    public void Mineracao_AreaJuntaSemSomarPercentuais_ETitularSoEmpresa()
    {
        // Os dois processos de Camamu: 71,59 e 57,25 ha (somam mais que o imóvel); juntos cobrem 128,85 ha
        var r = Regras.Montar(Consulta(areaMineracao: 128.85m), [Processo("871402/2025", 57.25m, null), Processo("871398/2025", 71.59m, "BRAZIL IRON MINERAÇÃO LTDA")]);
        Assert.Equal(["871398/2025", "871402/2025"], r.Mineracao.Select(m => m.Numero));
        var linha = r.Sumario.Single(l => l.Fonte == T.SumarioMineracao);
        Assert.Equal(("2 processos, 100,0% do imóvel", "871398/2025 · 871402/2025", NivelSumario.Atencao), (linha.Resultado, linha.Detalhe, linha.Nivel));
        Assert.Equal(55.6m, ServicoConsultaCar.Parte(71.59m, 128.85m));
        Assert.Equal(44.4m, ServicoConsultaCar.Parte(57.25m, 128.85m));
        Assert.Contains(T.AvisoMineracao, r.Avisos);

        var nenhum = Regras.Montar(Consulta(), []).Sumario.Single(l => l.Fonte == T.SumarioMineracao);
        Assert.Equal((T.NenhumProcesso, NivelSumario.Ok), (nenhum.Resultado, nenhum.Nivel));
    }

    [Fact]
    public void Declarado_CoberturaPastagemERelevo_PelasCamadas()
    {
        var r = Regras.Montar(Consulta(), [], [], [
            new(CamadaMapa.CarTema, "rl_proposta", 26.30m), new(CamadaMapa.CarTema, "vegetacao_nativa", 45.16m),
            new(CamadaMapa.CarTema, "sem_declaracao", 83.69m),
            new(CamadaMapa.Cobertura, "3", 89m), new(CamadaMapa.Cobertura, "15", 32.2m), new(CamadaMapa.Cobertura, "21", 7m), new(CamadaMapa.Cobertura, "33", 0.6m),
            new(CamadaMapa.PastagemIdade, "38", 10m), new(CamadaMapa.PastagemIdade, "30", 12m), new(CamadaMapa.PastagemVigor, "3", 22m),
            new(CamadaMapa.Declividade, "forte_ondulado", 85m), new(CamadaMapa.Declividade, "ondulado", 30m), new(CamadaMapa.Declividade, "montanhoso", 13.85m)]);

        var d = r.Declarado!;
        Assert.Equal((128.7496m, 128.7496m, 0m), (d.AreaImovelHa, d.AreaLiquidaHa, d.UsoConsolidadoHa));
        Assert.Equal((26.30m, 20m, 25.75m, 0.55m), (d.ReservaLegalHa, d.PercentualExigido, d.ReservaLegalMinimaHa, d.SaldoReservaLegalHa));
        Assert.Equal(T.RlProposta, d.SituacaoReservaLegal);
        // Regeneração como no demonstrativo do SICAR: imóvel − vegetação nativa − uso consolidado
        Assert.Equal((45.16m, 83.59m), (d.VegetacaoNativaHa, Math.Round(d.RegeneracaoHa, 2)));
        // A legenda do mapa mostra o mesmo número da tabela, não a medida do desenho (83,69)
        var legenda = d.Camadas.Single(x => x.Classe == "sem_declaracao");
        Assert.Equal((d.RegeneracaoHa, ServicoConsultaCar.Parte(d.RegeneracaoHa, 128.85m)), (legenda.AreaHa, legenda.Percentual));
        Assert.Equal(45.16m, d.Camadas.Single(x => x.Classe == "vegetacao_nativa").AreaHa);
        Assert.Equal("Sem retificação; inscrito em 20/10/2017", d.Retificacao);

        var c = r.Cobertura!;
        Assert.Equal(["3", "15", "21", "33"], c.Classes.Select(x => x.Classe));
        Assert.Equal((69.1m, 25.0m), (c.Classes[0].Percentual, c.Classes[1].Percentual));
        Assert.StartsWith("Predomina formação florestal: 69,1% do imóvel", c.Predominante, StringComparison.Ordinal);
        Assert.Equal((89m, 25.75m, 26.30m), (c.VegetacaoNativaHa, c.ReservaLegalMinimaHa, c.ReservaLegalDeclaradaHa));

        var p = r.Pastagem!;
        Assert.Equal((22m, 33.6m, 30), (p.AreaHa, p.IdadeMedia, p.IdadeMetade));
        Assert.Equal("31 anos ou mais", p.Idades[^1].Nome);
        Assert.Equal(100m, p.Vigor.Single(v => v.Classe == "3").Percentual);

        Assert.True(p.VigorDisponivel);

        var rel = r.Relevo!;
        Assert.Equal(6, rel.Classes.Count);
        Assert.Equal(0m, rel.Classes.Single(x => x.Classe == "plano").AreaHa);
        Assert.Equal(66.0m, rel.Classes.Single(x => x.Classe == "forte_ondulado").Percentual);
        Assert.Equal("Predomina o relevo forte ondulado (20 a 45%): 66,0% do imóvel.", rel.Predominante);
    }

    [Fact]
    public void Pastagem_ComIdadeESemVigor_MostraAIdadeEAvisaQueOVigorFaltou()
    {
        // O mapa do vigor só sai pelo Earth Engine: o serviço de recortes sem ele devolve "vigor": []
        const string quadrado = """{"type":"Polygon","coordinates":[[[-39.35,-14.02],[-39.34,-14.02],[-39.34,-14.01],[-39.35,-14.02]]]}""";
        var lida = LeitorRecortes.LerPastagem($$$"""
            {"referencia":"MapBiomas Coleção 11","ano":2025,"idade":[{"classe":"41","geometria":{{{quadrado}}}},{"classe":"4","geometria":{{{quadrado}}}}],"vigor":[]}
            """);
        Assert.Equal(SituacaoFonte.Ok, lida.Situacao);
        Assert.All(lida.Valor!.Camadas, c => Assert.Equal(CamadaMapa.PastagemIdade, c.Camada));
        Assert.Equal(["4", "41"], lida.Valor.Camadas.Select(c => c.Classe).Order(StringComparer.Ordinal));

        var r = Regras.Montar(Consulta(), [], [],
            [new(CamadaMapa.PastagemIdade, "41", 30m), new(CamadaMapa.PastagemIdade, "4", 10m)]);
        var p = r.Pastagem!;
        Assert.Equal((40m, 31.8m, 41), (p.AreaHa, p.IdadeMedia, p.IdadeMetade));
        Assert.Equal([10m, 0m, 0m, 0m, 30m], p.Idades.Select(i => i.AreaHa));
        Assert.Equal("31 anos ou mais", p.Idades[^1].Nome);
        Assert.Empty(p.Vigor);
        Assert.False(p.VigorDisponivel);
        // A pastagem veio: não entra como fonte que faltou
        Assert.DoesNotContain(r.Faltou, f => f.Contains(T.NomePastagem, StringComparison.Ordinal));
        Assert.Equal("O vigor da pastagem não está disponível nesta consulta: o relatório não diz se o pasto está forte ou fraco. Confira na visita ao campo.",
            T.VigorIndisponivel);
        Assert.DoesNotContain("vigor", T.FontePastagemSemVigor, StringComparison.OrdinalIgnoreCase);
    }

    // ------------------------------------------------------------------ clientes HTTP

    private sealed class Resposta(Func<HttpRequestMessage, string, Task<HttpResponseMessage>> responder) : HttpMessageHandler
    {
        public List<(Uri Url, string Corpo, string? Autorizacao, string? Chave)> Pedidos { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var corpo = request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken);
            Pedidos.Add((request.RequestUri!, corpo, request.Headers.Authorization?.ToString(),
                request.Headers.TryGetValues("X-Chave", out var v) ? v.Single() : null));
            return await responder(request, corpo);
        }
    }

    private static HttpResponseMessage Json(string corpo, HttpStatusCode status = HttpStatusCode.OK) => new(status) { Content = new StringContent(corpo) };

    [Fact]
    public async Task ClienteAlerta_SemCredencial_EntraPagina_ERenovaTokenRecusado()
    {
        var sem = await new ClienteAlerta(new HttpClient(new Resposta((_, _) => throw new InvalidOperationException())), new ConfiguracaoConsultaCar())
            .AlertasAsync(Codigo);
        Assert.Equal((SituacaoFonte.ForaDoAr, ClienteAlerta.SemCredencial), (sem.Situacao, sem.Motivo));

        var entradas = 0;
        var pagina1 = JsonNode.Parse(Amostra("car_alerta_camamu.json"))!;
        pagina1["data"]!["alerts"]!["metadata"]!["totalPages"] = 2;
        var handler = new Resposta((pedido, corpo) =>
        {
            if (corpo.Contains("signIn", StringComparison.Ordinal))
                return Task.FromResult(Json("{\"data\":{\"signIn\":{\"token\":\"t" + ++entradas + "\"}}}"));
            // O primeiro token é recusado (expirou do lado de lá): o cliente entra de novo uma vez
            if (pedido.Headers.Authorization?.Parameter != $"t{entradas}" || entradas < 2)
                return Task.FromResult(Json("""{"errors":[{"message":"Invalid token","extensions":{"code":"UNAUTHENTICATED"}}]}"""));
            return Task.FromResult(Json(corpo.Contains("\"pagina\":1", StringComparison.Ordinal) ? pagina1.ToJsonString()
                : """{"data":{"alerts":{"collection":[],"metadata":{"totalPages":2}}}}"""));
        });
        var config = new ConfiguracaoConsultaCar { AlertaEmail = "rebrota@exemplo.org", AlertaSenha = "x" };
        var r = await new ClienteAlerta(new HttpClient(handler), config).AlertasAsync(Codigo);
        Assert.Equal(SituacaoFonte.Ok, r.Situacao);
        Assert.Equal(3, r.Valor!.Count);
        Assert.Equal(2, entradas);
        var buscas = handler.Pedidos.Where(p => p.Corpo.Contains("alerts(", StringComparison.Ordinal)).ToList();
        Assert.Equal(3, buscas.Count);
        Assert.All(buscas, b => Assert.Contains(Codigo, b.Corpo, StringComparison.Ordinal));
        Assert.Equal("Bearer t2", buscas[^1].Autorizacao);
        Assert.All(handler.Pedidos, p => Assert.Equal(config.UrlAlerta, p.Url.ToString()));

        // Fora do ar no meio: fica o que veio, e a fonte diz que faltou
        var cai = new Resposta((_, corpo) => Task.FromResult(corpo.Contains("signIn", StringComparison.Ordinal)
            ? Json("""{"data":{"signIn":{"token":"t9"}}}""") : Json("", HttpStatusCode.BadGateway)));
        var caiu = await new ClienteAlerta(new HttpClient(cai), config).AlertasAsync(Codigo);
        Assert.Equal(SituacaoFonte.ForaDoAr, caiu.Situacao);
        Assert.Contains("502", caiu.Motivo, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ClienteAlerta_Falha_VaiParaOLogComOMotivo_ESemCredencialTambem()
    {
        var log = new LogDoAlerta();
        var sem = await new ClienteAlerta(new HttpClient(new Resposta((_, _) => throw new InvalidOperationException())), new ConfiguracaoConsultaCar(), log)
            .AlertasAsync(Codigo);
        Assert.Equal(SituacaoFonte.ForaDoAr, sem.Situacao);
        Assert.Contains(log.Linhas, l => l.Contains(ClienteAlerta.SemCredencial, StringComparison.Ordinal));

        // A busca recusa o token (o guardado de antes ou o novo) e a entrada recusa a senha: o motivo da plataforma vai junto
        var recusa = new Resposta((_, corpo) => Task.FromResult(corpo.Contains("signIn", StringComparison.Ordinal)
            ? Json("""{"errors":[{"message":"Invalid email or password"}],"data":{"signIn":null}}""")
            : Json("""{"errors":[{"message":"Invalid token","extensions":{"code":"UNAUTHENTICATED"}}]}""")));
        var config = new ConfiguracaoConsultaCar { AlertaEmail = "rebrota@exemplo.org", AlertaSenha = "senha-que-nao-vai-pro-log" };
        log.Linhas.Clear();
        var r = await new ClienteAlerta(new HttpClient(recusa), config, log).AlertasAsync(Codigo);
        Assert.Equal(SituacaoFonte.ForaDoAr, r.Situacao);
        Assert.Contains("Invalid email or password", r.Motivo, StringComparison.Ordinal);
        var linha = Assert.Single(log.Linhas);
        Assert.Contains("Invalid email or password", linha, StringComparison.Ordinal);
        Assert.DoesNotContain(config.AlertaSenha, linha, StringComparison.Ordinal);
        Assert.DoesNotContain(config.AlertaEmail, linha, StringComparison.Ordinal);
    }

    private sealed class LogDoAlerta : Microsoft.Extensions.Logging.ILogger<ClienteAlerta>
    {
        public List<string> Linhas { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(Microsoft.Extensions.Logging.LogLevel logLevel) => true;

        public void Log<TState>(Microsoft.Extensions.Logging.LogLevel logLevel, Microsoft.Extensions.Logging.EventId eventId, TState state,
            Exception? exception, Func<TState, Exception?, string> formatter) => Linhas.Add(formatter(state, exception));
    }

    [Fact]
    public async Task ClienteCarTemas_UmPedidoComTodasAsCamadas_EApiForaNaoDerruba()
    {
        var handler = new Resposta((pedido, _) => Task.FromResult(pedido.RequestUri!.AbsolutePath.Contains("totalizer", StringComparison.Ordinal)
            ? Json("", HttpStatusCode.InternalServerError) : Json(Amostra("car_temas_camamu.json"))));
        var r = await new ClienteCarTemas(new HttpClient(handler), new ConfiguracaoConsultaCar()).TemasAsync(Codigo);
        Assert.Equal(SituacaoFonte.Ok, r.Situacao);
        Assert.Equal(2, r.Valor!.Camadas.Count);
        var wfs = Uri.UnescapeDataString(handler.Pedidos.Single(p => p.Url.AbsolutePath.EndsWith("/wfs", StringComparison.Ordinal)).Url.Query);
        Assert.Contains("typeName=consulta_publica:app_area_altitude_superior_1800,", wfs, StringComparison.Ordinal);
        Assert.Contains("consulta_publica:arl_proposta", wfs, StringComparison.Ordinal);
        Assert.Equal(ClienteCarTemas.Camadas.Length, wfs.Split($"cod_imovel='{Codigo}'").Length - 1);
        Assert.Contains("propertyName=nu_retificacao,dt_atualizacao,geom", wfs, StringComparison.Ordinal);
        Assert.Contains(handler.Pedidos, p => p.Url.ToString().EndsWith($"/api/totalizer/getDeatilsByIdentifier/{Codigo}", StringComparison.Ordinal));

        var fora = await new ClienteCarTemas(new HttpClient(new Resposta((_, _) => Task.FromResult(Json("", HttpStatusCode.ServiceUnavailable)))),
            new ConfiguracaoConsultaCar()).TemasAsync(Codigo);
        Assert.Equal(SituacaoFonte.ForaDoAr, fora.Situacao);
    }

    [Fact]
    public async Task ClienteIncra_CamadasDaUf_EUmaQueFalhaGuardaAsOutras()
    {
        var handler = new Resposta((pedido, _) => Task.FromResult(Uri.UnescapeDataString(pedido.RequestUri!.Query).Contains("imoveiscertificados_publico_ba", StringComparison.Ordinal)
            ? Json("", HttpStatusCode.GatewayTimeout)
            : Json("""{"type":"FeatureCollection","features":[]}""")));
        var acervo = new ConfiguracaoConsultaCar
        {
            CamadasSigef = "certificada_sigef_particular_{uf},certificada_sigef_publico_{uf}",
            CamadasSnci = "imoveiscertificados_privado_{uf},imoveiscertificados_publico_{uf}",
        };
        var r = await new ClienteIncra(new HttpClient(handler), acervo)
            .CertificadasAsync("BA", new Retangulo(-39.3571, -14.0272, -39.3378, -14.0148));
        Assert.Equal(SituacaoFonte.ForaDoAr, r.Situacao);
        Assert.Empty(r.Valor!);
        var camadas = handler.Pedidos.Select(p => System.Text.RegularExpressions.Regex.Match(Uri.UnescapeDataString(p.Url.Query), "typeName=([^&]+)").Groups[1].Value)
            .Order(StringComparer.Ordinal);
        Assert.Equal(["certificada_sigef_particular_ba", "certificada_sigef_publico_ba", "imoveiscertificados_privado_ba", "imoveiscertificados_publico_ba"], camadas);
        Assert.All(handler.Pedidos, p => Assert.Contains("bbox=-39.3571,-14.0272,-39.3378,-14.0148", Uri.UnescapeDataString(p.Url.Query), StringComparison.Ordinal));
    }

    [Fact]
    public async Task ClienteIncra_GeoPortal_SoOSigef_SoCodigoDataESituacao()
    {
        var handler = new Resposta((_, _) => Task.FromResult(Json("""{"type":"FeatureCollection","features":[]}""")));
        var configuracao = new ConfiguracaoConsultaCar();
        Assert.False(configuracao.ConsultaSnci);
        var r = await new ClienteIncra(new HttpClient(handler), configuracao)
            .CertificadasAsync("BA", new Retangulo(-39.3571, -14.0272, -39.3378, -14.0148));
        Assert.Equal(SituacaoFonte.Ok, r.Situacao);
        var pedido = Assert.Single(handler.Pedidos).Url;
        var consulta = Uri.UnescapeDataString(pedido.Query);
        Assert.StartsWith("https://geoportal.incra.gov.br/geoserver/wfs?", pedido.ToString(), StringComparison.Ordinal);
        foreach (var parte in new[] { "typeName=geonode:sigef_geo", "outputFormat=application/json", "srsName=EPSG:4674",
                     $"propertyName={ClienteIncra.CamposIncra}", "bbox=-39.3571,-14.0272,-39.3378,-14.0148" })
            Assert.Contains(parte, consulta, StringComparison.Ordinal);
        // Nome do imóvel, matrícula e detentor não são pedidos
        Assert.DoesNotContain("nome", consulta, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("matricula", consulta, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ClienteRecortes_ChaveContornoUf_E422ViraSemDado()
    {
        const string contorno = """{"type":"Polygon","coordinates":[[[-39.35,-14.02],[-39.34,-14.02],[-39.34,-14.01],[-39.35,-14.02]]]}""";
        var naoConfigurado = await new ClienteRecortes(new HttpClient(new Resposta((_, _) => throw new InvalidOperationException())), new ConfiguracaoConsultaCar())
            .RelevoAsync(contorno, "BA");
        Assert.Equal((SituacaoFonte.ForaDoAr, ClienteRecortes.NaoConfigurado), (naoConfigurado.Situacao, naoConfigurado.Motivo));

        var handler = new Resposta((pedido, _) => Task.FromResult(pedido.RequestUri!.AbsolutePath switch
        {
            "/relevo" => Json(Amostra("car_recortes_relevo_camamu.json")),
            "/cobertura" => Json("""{"erro":"o mapa de uso do solo não cobre este local"}""", (HttpStatusCode)422),
            _ => Json("""{"erro":"não foi possível ler o mapa de pastagem"}""", HttpStatusCode.BadGateway),
        }));
        var cliente = new ClienteRecortes(new HttpClient(handler), new ConfiguracaoConsultaCar { UrlRecortes = "http://recortes:8080/", ChaveRecortes = "segredo" });
        Assert.Equal(SituacaoFonte.Ok, (await cliente.RelevoAsync(contorno, "BA")).Situacao);
        var cobertura = await cliente.CoberturaAsync(contorno, "BA");
        Assert.Equal((SituacaoFonte.SemDado, "o mapa de uso do solo não cobre este local"), (cobertura.Situacao, cobertura.Motivo));
        var pastagem = await cliente.PastagemAsync(contorno, "BA");
        Assert.Equal((SituacaoFonte.ForaDoAr, "não foi possível ler o mapa de pastagem"), (pastagem.Situacao, pastagem.Motivo));

        Assert.Equal(["http://recortes:8080/relevo", "http://recortes:8080/cobertura", "http://recortes:8080/pastagem"], handler.Pedidos.Select(p => p.Url.ToString()));
        Assert.All(handler.Pedidos, p => Assert.Equal("segredo", p.Chave));
        // Endereço da rede privada do Render, sem o http://
        var semEsquema = new Resposta((_, _) => Task.FromResult(Json(Amostra("car_recortes_relevo_camamu.json"))));
        await new ClienteRecortes(new HttpClient(semEsquema), new ConfiguracaoConsultaCar { UrlRecortes = "pasto-recortes:8080" }).RelevoAsync(contorno, "BA");
        Assert.Equal("http://pasto-recortes:8080/relevo", semEsquema.Pedidos.Single().Url.ToString());
        var enviado = JsonNode.Parse(handler.Pedidos[0].Corpo)!;
        Assert.Equal(("BA", "Polygon"), (enviado["uf"]!.GetValue<string>(), enviado["geometria"]!["type"]!.GetValue<string>()));
    }

    // ------------------------------------------------------------------ banco

    private sealed class SicarDeTeste : IClienteSicar
    {
        public Task<ResultadoFonte<ImovelSicar>> BuscarAsync(string codigo, CancellationToken cancelamento = default) =>
            Task.FromResult(LeitorSicar.Ler(Amostra("car_sicar_camamu.json"), Codigo));

        public Task<ResultadoFonte<IReadOnlyList<ImovelSicar>>> BuscarNoRetanguloAsync(string uf, Retangulo retangulo, CancellationToken cancelamento = default) =>
            Task.FromResult(Fonte.Certo<IReadOnlyList<ImovelSicar>>([]));
    }

    /// <summary>INPE e IBAMA sem nada no imóvel (os de Camamu estão em ConsultaCarTestes): o PRODES não acha nada depois do marco.</summary>
    private sealed class InpeVazio : IClienteInpe
    {
        public Task<ResultadoFonte<Bioma?>> BiomaAsync(Ponto ponto, IReadOnlyList<Bioma> candidatos, CancellationToken cancelamento = default) =>
            Task.FromResult(Fonte.Certo<Bioma?>(Bioma.MataAtlantica));

        public Task<ResultadoFonte<IReadOnlyList<PoligonoFonte>>> DesmatamentoAsync(Bioma bioma, Retangulo retangulo, CancellationToken cancelamento = default) =>
            Task.FromResult(Fonte.Certo<IReadOnlyList<PoligonoFonte>>([]));

        public Task<ResultadoFonte<IReadOnlyList<PoligonoFonte>>> AreasProtegidasAsync(Bioma bioma, Retangulo retangulo, CancellationToken cancelamento = default) =>
            Task.FromResult(Fonte.Certo<IReadOnlyList<PoligonoFonte>>([]));
    }

    private sealed class IbamaVazio : IClienteIbama, IClienteQueimadas
    {
        public Task<ResultadoFonte<IReadOnlyList<PoligonoFonte>>> EmbargosAsync(Retangulo retangulo, CancellationToken cancelamento = default) =>
            Task.FromResult(Fonte.Certo<IReadOnlyList<PoligonoFonte>>([]));

        public Task<ResultadoFonte<IReadOnlyList<PontoFonte>>> AutosAsync(Retangulo retangulo, CancellationToken cancelamento = default) =>
            Task.FromResult(Fonte.Certo<IReadOnlyList<PontoFonte>>([]));

        public Task<ResultadoFonte<IReadOnlyList<PontoFonte>>> FocosAsync(Retangulo retangulo, int desde, int anoAtual, CancellationToken cancelamento = default) =>
            Task.FromResult(Fonte.Certo<IReadOnlyList<PontoFonte>>([]));
    }

    private sealed class AlertaDeTeste(bool foraDoAr) : IClienteAlerta
    {
        public Task<ResultadoFonte<IReadOnlyList<PoligonoFonte>>> AlertasAsync(string codigo, CancellationToken cancelamento = default) =>
            Task.FromResult(foraDoAr ? Fonte.ForaDoAr<IReadOnlyList<PoligonoFonte>>("não respondeu em 20 segundos")
                : Fonte.Certo(LeitorAlerta.Ler(Amostra("car_alerta_camamu.json")).Alertas));
    }

    private sealed class CarTemasDeTeste(bool foraDoAr) : IClienteCarTemas
    {
        public Task<ResultadoFonte<TemasCar>> TemasAsync(string codigo, CancellationToken cancelamento = default) =>
            Task.FromResult(foraDoAr ? Fonte.ForaDoAr<TemasCar>("respondeu com erro 503")
                : LeitorCarTemas.Ler(Amostra("car_temas_camamu.json"), Amostra("car_temas_detalhe_camamu.json")));
    }

    private sealed class IncraDeTeste(bool foraDoAr) : IClienteIncra
    {
        public Task<ResultadoFonte<IReadOnlyList<PoligonoFonte>>> CertificadasAsync(string uf, Retangulo retangulo, CancellationToken cancelamento = default) =>
            Task.FromResult(foraDoAr ? Fonte.ForaDoAr<IReadOnlyList<PoligonoFonte>>("respondeu com erro 504") : Fonte.Certo<IReadOnlyList<PoligonoFonte>>([]));
    }

    /// <summary>
    /// Recortes de teste: o relevo real; a cobertura fora do ar (ou não); a pastagem, montada: o imóvel todo com 33 anos
    /// e vigor alto, e a idade 5 num quadrado fora do imóvel (o banco recorta e não grava).
    /// </summary>
    private sealed class RecortesDeTeste(bool foraDoAr) : IClienteRecortes
    {
        public Task<ResultadoFonte<RelevoImovel>> RelevoAsync(string geometria, string uf, CancellationToken cancelamento = default) =>
            Task.FromResult(foraDoAr ? Fonte.ForaDoAr<RelevoImovel>("não respondeu em 30 segundos") : LeitorRecortes.LerRelevo(Amostra("car_recortes_relevo_camamu.json")));

        public Task<ResultadoFonte<MapaClasses>> CoberturaAsync(string geometria, string uf, CancellationToken cancelamento = default) =>
            Task.FromResult(Fonte.ForaDoAr<MapaClasses>("não respondeu em 30 segundos"));

        public Task<ResultadoFonte<MapaClasses>> PastagemAsync(string geometria, string uf, CancellationToken cancelamento = default) =>
            Task.FromResult(foraDoAr ? Fonte.ForaDoAr<MapaClasses>("não respondeu em 30 segundos") : LeitorRecortes.LerPastagem($$$"""
                {"ano":2023,"idade":[{"classe":"33","geometria":{{{geometria}}}},
                  {"classe":"5","geometria":{"type":"Polygon","coordinates":[[[-39.30,-14.00],[-39.29,-14.00],[-39.29,-13.99],[-39.30,-14.00]]]}}],
                 "vigor":[{"classe":"3","geometria":{{{geometria}}}}]}
                """));
    }

    private static ConsultaPorCar Consultor(RepositorioConsultaCar repositorio, bool foraDoAr)
    {
        var vazio = new IbamaVazio();
        return new ConsultaPorCar(Regras, new SicarDeTeste(), new InpeVazio(), vazio, vazio, repositorio, new ConfiguracaoConsultaCar(),
            new AlertaDeTeste(foraDoAr), new CarTemasDeTeste(foraDoAr), new IncraDeTeste(foraDoAr), new RecortesDeTeste(foraDoAr));
    }

    [FatoComBanco]
    public async Task Consulta_DeCamamu_ComAsFontesNovas_ECadaUmaFora()
    {
        await using var c = await banco.Fabrica.AbrirAsync();
        var agente = await c.ExecuteScalarAsync<Guid>(
            "INSERT INTO usuario (nome, login, senha_hash, perfil) VALUES ('Agente', @login, 'x', 'credito') RETURNING id", new { login = Guid.NewGuid().ToString("N") });
        var repositorio = new RepositorioConsultaCar(banco.Fabrica);
        var agora = new DateTimeOffset(2026, 12, 2, 15, 0, 0, TimeSpan.Zero);

        // 1. Base da ANM nunca carregada: a fonte não está ligada (nada no relatório)
        var semBase = (await repositorio.ObterAsync((await Consultor(repositorio, foraDoAr: false).ConsultarAsync(agente, Codigo, true, agora)).Id!.Value))!;
        Assert.Null(semBase.SituacaoMineracao);

        // 2. Base carregada só de Minas e todas as fontes novas fora do ar: cada uma diz que não foi possível
        await c.ExecuteAsync("INSERT INTO base_carga (base, uf, registros, origem) VALUES ('sigmine', 'MG', 0, 'teste')");
        var fora = (await repositorio.ObterAsync((await Consultor(repositorio, foraDoAr: true).ConsultarAsync(agente, Codigo, true, agora)).Id!.Value))!;
        Assert.Equal(SituacaoFonte.ForaDoAr, fora.SituacaoMineracao);
        Assert.Equal([SituacaoFonte.ForaDoAr, SituacaoFonte.ForaDoAr, SituacaoFonte.ForaDoAr, SituacaoFonte.ForaDoAr, SituacaoFonte.ForaDoAr, SituacaoFonte.ForaDoAr],
            new[] { fora.SituacaoAlertas, fora.SituacaoCarTemas, fora.SituacaoCertificacao, fora.SituacaoCobertura, fora.SituacaoPastagem, fora.SituacaoRelevo }
                .Select(s => s!.Value));
        Assert.Empty(await repositorio.CamadasAsync(fora.Id));
        Assert.Null(fora.AltitudeMinimaM);
        var relatorioFora = Regras.Montar(fora, await repositorio.OcorrenciasAsync(fora.Id), [], await repositorio.CamadasAsync(fora.Id));
        Assert.Equal(7, relatorioFora.Faltou.Count);
        Assert.Equal(NivelSumario.Faltou, relatorioFora.Sumario.Single(l => l.Fonte == T.SumarioMarco).Nivel);

        // 3. Base da Bahia com os dois processos de pesquisa de ferro que cobrem o imóvel e se cruzam no meio
        await c.ExecuteAsync("""
            WITH i AS (SELECT ST_SetSRID(ST_GeomFromGeoJSON(@g), 4674) AS g),
                 e AS (SELECT ST_XMin(g) x0, ST_XMax(g) x1, ST_YMin(g) - 0.01 y0, ST_YMax(g) + 0.01 y1 FROM i)
            INSERT INTO base_mineracao_processo (uf, processo, fase, substancia, titular, uso, area_declarada_ha, geom)
            SELECT 'BA', '871398/2025', 'AUTORIZAÇÃO DE PESQUISA', 'MINÉRIO DE FERRO', 'BRAZIL IRON MINERAÇÃO LTDA', 'Industrial', 1000,
                   ST_Multi(ST_MakeEnvelope(x0 - 0.01, y0, x0 + (x1 - x0) * 0.6, y1, 4674)) FROM e
            UNION ALL
            SELECT 'BA', '871402/2025', 'AUTORIZAÇÃO DE PESQUISA', 'MINÉRIO DE FERRO', NULL, 'Industrial', 1000,
                   ST_Multi(ST_MakeEnvelope(x0 + (x1 - x0) * 0.45, y0, x1 + 0.01, y1, 4674)) FROM e
            UNION ALL
            SELECT 'BA', '800001/2010', 'LAVRA', 'AREIA', 'AREAL LONGE LTDA', 'Construção civil', 10,
                   ST_Multi(ST_MakeEnvelope(x1 + 0.1, y0, x1 + 0.2, y1, 4674)) FROM e;
            INSERT INTO base_carga (base, uf, registros, origem) VALUES ('sigmine', 'BA', 3, 'teste');
            """, new { g = LeitorSicar.Ler(Amostra("car_sicar_camamu.json"), Codigo).Valor!.GeometriaGeoJson });

        var feita = await Consultor(repositorio, foraDoAr: false).ConsultarAsync(agente, Codigo, true, agora);
        var gravada = (await repositorio.ObterAsync(feita.Id!.Value))!;
        Assert.Equal((SituacaoFonte.Ok, SituacaoFonte.Ok, SituacaoFonte.Ok, SituacaoFonte.Ok, SituacaoFonte.ForaDoAr, SituacaoFonte.Ok, SituacaoFonte.Ok),
            (gravada.SituacaoAlertas, gravada.SituacaoMineracao, gravada.SituacaoCarTemas, gravada.SituacaoCertificacao, gravada.SituacaoCobertura,
                gravada.SituacaoPastagem, gravada.SituacaoRelevo));
        Assert.Equal(HorarioOficial.Dia(DateTimeOffset.UtcNow), gravada.MineracaoBaseEm);
        Assert.Equal((0, (DateOnly?)null), (gravada.CarRetificacoes, gravada.CarUltimaRetificacao));
        Assert.Equal((121.8m, 338.5m, 28.1m), (gravada.AltitudeMinimaM, gravada.AltitudeMaximaM, gravada.DeclividadeMediaPct));
        Assert.Equal(2023, gravada.PastagemAno);

        var ocorrencias = await repositorio.OcorrenciasAsync(gravada.Id);
        // Alertas: o 332276 e o de antes do marco ficam; o de fora do imóvel não
        var alertas = ocorrencias.Where(o => o.Fonte == FonteOcorrencia.AlertaMapbiomas).OrderBy(o => o.Numero, StringComparer.Ordinal).ToList();
        Assert.Equal(["190001", "332276"], alertas.Select(a => a.Numero));
        var a332276 = alertas[1];
        Assert.Equal((new DateOnly(2021, 4, 27), new DateOnly(2021, 6, 15), "Agricultura", Bioma.MataAtlantica),
            (a332276.DataEvento, a332276.DataPublicacao, a332276.Descricao, a332276.Bioma));
        Assert.Equal(2.29m, Math.Round(a332276.AreaDentroHa, 2));
        Assert.Equal(2.29m, Math.Round(gravada.AreaDepoisDoMarcoHa, 2));

        // Processos: os dois do imóvel, com a área de cada um e a juntada (menor que a soma)
        var processos = ocorrencias.Where(o => o.Fonte == FonteOcorrencia.Mineracao).OrderBy(o => o.Numero, StringComparer.Ordinal).ToList();
        Assert.Equal(["871398/2025", "871402/2025"], processos.Select(p => p.Numero));
        Assert.Equal(("AUTORIZAÇÃO DE PESQUISA", "MINÉRIO DE FERRO", "BRAZIL IRON MINERAÇÃO LTDA", "Industrial"),
            (processos[0].Fase, processos[0].Substancia, processos[0].Titular, processos[0].Uso));
        Assert.Null(processos[1].Titular);
        Assert.True(processos.Sum(p => p.AreaDentroHa) > gravada.AreaMineracaoHa);
        Assert.Equal(Math.Round(gravada.AreaHa, 1), Math.Round(gravada.AreaMineracaoHa, 1));

        // Camadas recortadas pelo imóvel e medidas no banco; a pastagem de fora não entra
        var camadas = await repositorio.CamadasAsync(gravada.Id);
        decimal Ha(CamadaMapa camada, string classe) => camadas.Single(x => x.Camada == camada && x.Classe == classe).AreaHa;
        Assert.InRange(Ha(CamadaMapa.CarTema, "rl_proposta"), 26.25m, 26.35m);
        Assert.InRange(Ha(CamadaMapa.CarTema, "vegetacao_nativa"), 45.11m, 45.21m);
        Assert.Contains(camadas, x => x.Classe == "sem_declaracao");
        Assert.DoesNotContain(camadas, x => x.Camada == CamadaMapa.PastagemIdade && x.Classe == "5");
        Assert.InRange(Ha(CamadaMapa.PastagemIdade, "33"), 128.5m, 129m);
        Assert.InRange(camadas.Where(x => x.Camada == CamadaMapa.Declividade).Sum(x => x.AreaHa), 128.5m, 129m);
        Assert.All(camadas, x => Assert.Contains("Polygon", x.GeoJson, StringComparison.Ordinal));

        var r = Regras.Montar(gravada, ocorrencias, await repositorio.PontosAsync(gravada.Id), camadas);
        var marco = r.Sumario.Single(l => l.Fonte == T.SumarioMarco);
        Assert.Equal((NivelSumario.Alerta, "1 ocorrência"), (marco.Nivel, marco.Resultado));
        Assert.Contains("MapBiomas Alerta: 2,29 ha", marco.Detalhe, StringComparison.Ordinal);
        Assert.Equal("2 processos, 100,0% do imóvel", r.Sumario.Single(l => l.Fonte == T.SumarioMineracao).Resultado);
        // Configuração padrão: só o SIGEF (o GeoPortal do INCRA não tem o SNCI), e isso fica gravado na consulta
        Assert.Equal((false, false), (gravada.CertificacaoSnci, gravada.SnciConsultado));
        Assert.Equal(T.NaoPossuiSigef, r.Sumario.Single(l => l.Fonte == T.SumarioCertificacao).Resultado);
        var d = r.Declarado!;
        Assert.Equal((26.3m, 25.75m, 45.2m, 83.6m, 0m), (Math.Round(d.ReservaLegalHa, 1), d.ReservaLegalMinimaHa, Math.Round(d.VegetacaoNativaHa, 1),
            Math.Round(d.RegeneracaoHa, 1), d.UsoConsolidadoHa));
        Assert.Equal("Sem retificação; inscrito em 20/10/2017", d.Retificacao);
        Assert.Null(r.Cobertura);
        Assert.Equal([Frases.Preencher(T.FaltouFonte, ("fonte", T.NomeCobertura))], r.Faltou);
        Assert.Equal((33m, 100m), (r.Pastagem!.IdadeMedia, r.Pastagem.Vigor.Single(v => v.Classe == "3").Percentual));
        Assert.Equal("forte_ondulado", r.Relevo!.Classes.MaxBy(x => x.AreaHa)!.Classe);
        Assert.InRange(r.Relevo.Classes.Single(x => x.Classe == "forte_ondulado").Percentual, 60m, 72m);

        // A consulta é a foto de um momento: camada e ocorrência nova não se alteram nem se apagam
        await Assert.ThrowsAsync<PostgresException>(() => c.ExecuteAsync("DELETE FROM consulta_car_camada WHERE consulta_id = @id", new { id = gravada.Id }));
        await Assert.ThrowsAsync<PostgresException>(() => c.ExecuteAsync("UPDATE consulta_car_ocorrencia SET titular = 'X' WHERE consulta_id = @id", new { id = gravada.Id }));
        // Alerta sem data de detecção é recusado pelo banco
        await Assert.ThrowsAsync<PostgresException>(() => c.ExecuteAsync("""
            INSERT INTO consulta_car_ocorrencia (consulta_id, fonte, id_externo, geom)
            VALUES (@id, 'alerta_mapbiomas', 'sem-data', (SELECT geom FROM consulta_car WHERE id = @id))
            """, new { id = gravada.Id }));
    }
}
