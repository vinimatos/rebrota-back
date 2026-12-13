using System.Net;
using Dapper;
using Npgsql;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Tests;

/// <summary>
/// Consulta por CAR. As amostras são respostas reais do SICAR, do INPE e do IBAMA para um imóvel de Camamu-BA e arredores,
/// salvas em Dados/car_*.json, com o número do CAR trocado por um fictício (BA-2905800-0F3C9A71D2E84B6A9C05E1D7B4A28F63) e
/// a placa de veículo de um auto trocada por XXX 0000. As do IBAMA vieram só com os campos que o cliente pede (sem nome,
/// CPF ou CNPJ).
/// </summary>
public sealed class ConsultaCarTestes(BancoDeTeste banco) : IClassFixture<BancoDeTeste>
{
    private const string Codigo = "BA-2905800-0F3C9A71D2E84B6A9C05E1D7B4A28F63";
    private static readonly ServicoConsultaCar Regras = new(Frases.Padrao);

    private static string Amostra(string nome) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Dados", nome));

    // ------------------------------------------------------------------ código do CAR

    [Theory]
    [InlineData("BA-2905800-0F3C9A71D2E84B6A9C05E1D7B4A28F63")]
    [InlineData("BA-2905800-0F3C.9A71.D2E8.4B6A.9C05.E1D7.B4A2.8F63")]
    [InlineData("  ba-2905800-0f3c.9a71.d2e8.4b6a.9c05.e1d7.b4a2.8f63 ")]
    [InlineData("BA 2905800 0F3C 9A71 D2E8 4B6A 9C05 E1D7 B4A2 8F63")]
    [InlineData("BA29058000F3C9A71D2E84B6A9C05E1D7B4A28F63")]
    public void Codigo_ComPontosEspacosOuMinusculas_ViraOFormatoDoSicar(string digitado)
    {
        var (codigo, erro) = Regras.Normalizar(digitado);
        Assert.Null(erro);
        Assert.Equal(Codigo, codigo);
    }

    [Fact]
    public void Codigo_Invalido_DizOQueEstaErrado()
    {
        var t = Frases.Padrao.ConsultaCar;
        Assert.Equal(t.ErroVazio, Regras.Normalizar("  ").Erro);
        Assert.Equal(t.ErroFormato, Regras.Normalizar("BA-2905800-0F3C9A71D2E84B6A9C05E1D7B4A28F6").Erro);
        Assert.Equal(t.ErroFormato, Regras.Normalizar("BA-2905800-0F3C9A71D2E84B6A9C05E1D7B4A28F63G").Erro);
        Assert.Equal(t.ErroFormato, Regras.Normalizar("12-2905800-0F3C9A71D2E84B6A9C05E1D7B4A28F63").Erro);
        Assert.Contains("XX", Regras.Normalizar("XX-2905800-0F3C9A71D2E84B6A9C05E1D7B4A28F63").Erro, StringComparison.Ordinal);
        // O município 2905800 é da Bahia (29), não de Sergipe (28)
        Assert.Contains("2905800", Regras.Normalizar("SE-2905800-0F3C9A71D2E84B6A9C05E1D7B4A28F63").Erro, StringComparison.Ordinal);
        Assert.Equal(27, ServicoConsultaCar.Ufs.Count);
        Assert.All(ServicoConsultaCar.Ufs.Keys, uf => Assert.True(ServicoConsultaCar.BiomasDaUf.ContainsKey(uf), uf));
    }

    // ------------------------------------------------------------------ leitura das respostas

    [Fact]
    public void Sicar_RespostaReal_TrazOImovelDeCamamu()
    {
        var resultado = LeitorSicar.Ler(Amostra("car_sicar_camamu.json"), Codigo);
        Assert.Equal(SituacaoFonte.Ok, resultado.Situacao);
        var i = resultado.Valor!;
        Assert.Equal("AT", i.Status);
        Assert.Equal("Aguardando análise", i.Condicao);
        Assert.Equal(128.7496m, i.AreaHa);
        Assert.Equal("Camamu", i.Municipio);
        Assert.Equal(2905800, i.CodMunicipioIbge);
        Assert.Equal(6.7m, i.ModulosFiscais);
        Assert.Equal("IRU", i.Tipo);
        Assert.Equal(new DateOnly(2017, 10, 20), DateOnly.FromDateTime(i.CriadoEm!.Value.UtcDateTime));
        Assert.Null(i.AtualizadoEm);
        Assert.Contains("MultiPolygon", i.GeometriaGeoJson, StringComparison.Ordinal);
        Assert.Contains("cod_imovel", i.CamposJson, StringComparison.Ordinal);
    }

    [Fact]
    public void Sicar_ConsultaPublica_RespostaReal_MesmosCamposComOutrosNomes()
    {
        var resultado = LeitorSicar.Ler(Amostra("car_sicar_consulta_publica_camamu.json"), Codigo);
        Assert.Equal(SituacaoFonte.Ok, resultado.Situacao);
        var i = resultado.Valor!;
        Assert.Equal("AT", i.Status);
        Assert.Equal("Aguardando análise", i.Condicao);
        Assert.Equal(128.7496m, i.AreaHa);
        Assert.Equal("Camamu", i.Municipio);
        Assert.Equal(2905800, i.CodMunicipioIbge);
        Assert.Equal(6.7m, i.ModulosFiscais);
        Assert.Equal("IRU", i.Tipo);
        Assert.Equal(new DateOnly(2017, 10, 20), DateOnly.FromDateTime(i.CriadoEm!.Value.UtcDateTime));
        Assert.Null(i.AtualizadoEm);
        Assert.Contains("MultiPolygon", i.GeometriaGeoJson, StringComparison.Ordinal);
        Assert.Contains("situacao_analise", i.CamposJson, StringComparison.Ordinal);
        Assert.Single(LeitorSicar.LerVarios(Amostra("car_sicar_consulta_publica_camamu.json")).Valor!);
    }

    [Fact]
    public void Sicar_SemImovelOuFormatoDiferente()
    {
        Assert.Equal(SituacaoFonte.SemDado, LeitorSicar.Ler("""{"type":"FeatureCollection","features":[]}""", Codigo).Situacao);
        // Outro código na resposta não serve
        Assert.Equal(SituacaoFonte.SemDado, LeitorSicar.Ler(Amostra("car_sicar_camamu.json"), "BA-2905800-00000000000000000000000000000000").Situacao);
        // O GeoServer responde erro em XML com status 200
        var xml = LeitorSicar.Ler("<ows:ExceptionReport><ows:Exception/></ows:ExceptionReport>", Codigo);
        Assert.Equal(SituacaoFonte.ForaDoAr, xml.Situacao);
        Assert.Equal(LeitorSicar.FormatoMudou, xml.Motivo);
        Assert.Equal(SituacaoFonte.ForaDoAr, LeitorSicar.Ler("""{"resultado":[]}""", Codigo).Situacao);
    }

    [Fact]
    public void Inpe_RespostaReal_OitoPoligonosNoRetangulo()
    {
        var resultado = LeitorInpe.LerDesmatamento(Amostra("car_inpe_prodes_camamu.json"), Bioma.MataAtlantica);
        Assert.Equal(SituacaoFonte.Ok, resultado.Situacao);
        var poligonos = resultado.Valor!;
        Assert.Equal(8, poligonos.Count);
        Assert.Equal([2004, 2004, 2004, 2004, 2008, 2016, 2017, 2020], poligonos.Select(p => p.Ano!.Value).Order());
        var p2016 = Assert.Single(poligonos, p => p.Ano == 2016);
        Assert.Equal("7f09327d-fd62-4532-a775-f01c39884355", p2016.IdExterno);
        Assert.Equal(new DateOnly(2016, 6, 16), p2016.DataImagem);
        Assert.Equal("Landsat8", p2016.Satelite);
        Assert.All(poligonos, p => Assert.Equal(FonteOcorrencia.Prodes, p.Fonte));

        Assert.Empty(LeitorInpe.LerDesmatamento(Amostra("car_inpe_vazio.json"), Bioma.Caatinga).Valor!);
        Assert.Equal(SituacaoFonte.ForaDoAr, LeitorInpe.LerDesmatamento("<html>erro</html>", Bioma.Caatinga).Situacao);
        Assert.Equal(1, LeitorInpe.LerContagem(Amostra("car_inpe_bioma_hits.xml")));
        Assert.Null(LeitorInpe.LerContagem("{}"));
        Assert.Equal(2004, LeitorInpe.AnoDaClasse("d2004"));
    }

    [Fact]
    public void Inpe_UnidadeETerraIndigena_ComNome()
    {
        var uc = Assert.Single(LeitorInpe.LerUnidades(Amostra("car_inpe_uc_exemplo.json"), Bioma.MataAtlantica).Valor!);
        Assert.Equal(FonteOcorrencia.UnidadeConservacao, uc.Fonte);
        Assert.Equal("uc-858", uc.IdExterno);
        Assert.StartsWith("APA DA ORLA", uc.Nome, StringComparison.Ordinal);
        var ti = Assert.Single(LeitorInpe.LerTerrasIndigenas(Amostra("car_inpe_ti_exemplo.json"), Bioma.MataAtlantica).Valor!);
        Assert.Equal("ti-65101", ti.IdExterno);
        Assert.Equal("Comexatibá (Pataxó, Delimitada)", ti.Nome);
    }

    // ------------------------------------------------------------------ marco e relatório

    private static OcorrenciaCar Desmate(int ano, DateOnly? data, decimal area) =>
        new(FonteOcorrencia.Prodes, Bioma.MataAtlantica, Guid.NewGuid().ToString(), null, ano, data, "Landsat8", "OLI", area, area);

    [Fact]
    public void Marco_SeparaPelaDataDaImagem_OuPeloAno()
    {
        Assert.False(ServicoConsultaCar.DepoisDoMarco(Desmate(2019, new DateOnly(2019, 7, 31), 1)));
        Assert.True(ServicoConsultaCar.DepoisDoMarco(Desmate(2019, new DateOnly(2019, 8, 1), 1)));
        Assert.True(ServicoConsultaCar.DepoisDoMarco(Desmate(2020, new DateOnly(2020, 7, 29), 1)));
        Assert.False(ServicoConsultaCar.DepoisDoMarco(Desmate(2019, null, 1)));
        Assert.True(ServicoConsultaCar.DepoisDoMarco(Desmate(2020, null, 1)));

        var (antes, depois) = ServicoConsultaCar.Separar([Desmate(2004, new(2004, 9, 3), 2), Desmate(2021, new(2021, 7, 1), 3),
            new OcorrenciaCar(FonteOcorrencia.UnidadeConservacao, Bioma.MataAtlantica, "uc-1", "APA", null, null, null, null, 10, 5)]);
        Assert.Single(antes);
        Assert.Equal(3, Assert.Single(depois).AreaDentroHa);
    }

    private static ConsultaCar Consulta(SituacaoFonte prodes = SituacaoFonte.Ok, SituacaoFonte areas = SituacaoFonte.Ok,
        SituacaoFonte? novas = SituacaoFonte.Ok) => new()
    {
        Codigo = Codigo, Uf = "BA", StatusImovel = "AT", Condicao = "Aguardando análise", TipoImovel = "IRU", AreaHa = 128.85m,
        Bioma = Bioma.MataAtlantica, SituacaoProdes = prodes, SituacaoAreasProtegidas = areas,
        SituacaoEmbargos = novas, SituacaoAutos = novas, SituacaoQueimadas = novas, QueimadasDesde = novas is null ? null : 2019,
        ConsultadoEm = new DateTimeOffset(2026, 12, 2, 15, 0, 0, TimeSpan.Zero),
    };

    [Fact]
    public void Relatorio_ComoODeCamamu_SemDesmatamentoDepoisDoMarco()
    {
        var t = Frases.Padrao.ConsultaCar;
        var r = Regras.Montar(Consulta(), [
            Desmate(2004, new(2004, 9, 3), 2.58m), Desmate(2004, new(2004, 9, 3), 0.92m), Desmate(2004, new(2004, 9, 3), 3.35m),
            Desmate(2004, new(2004, 9, 3), 3.21m), Desmate(2008, new(2008, 8, 29), 1.17m), Desmate(2016, new(2016, 6, 16), 0.10m)]);
        Assert.Equal(295.8m, r.Tarefas);
        Assert.Equal("Ativo (AT)", r.Status);
        Assert.Equal("Imóvel rural (IRU)", r.Tipo);
        Assert.Equal(6, r.PoligonosAntes);
        Assert.Equal(11.33m, r.AreaAntesHa);
        Assert.Equal(0, r.PoligonosDepois);
        Assert.Equal([(2004, 4), (2008, 1), (2016, 1)], r.PorAno.Select(a => (a.Ano, a.Poligonos)));
        Assert.Empty(r.Faltou);
        Assert.Equal(Enumerable.Repeat(NivelSumario.Ok, 8).Select((n, i) => i == 1 ? NivelSumario.Atencao : n), r.Sumario.Select(l => l.Nivel));
        // Os anos de queimada procurados aparecem todos, com zero também
        Assert.Equal(Enumerable.Range(2019, 8), r.FocosPorAno.Select(a => a.Ano));
        Assert.All(r.FocosPorAno, a => Assert.Equal((0, 0), (a.NoImovel, a.AoRedor)));
        Assert.Equal(t.NenhumEmbargo, r.Sumario[5].Resultado);
        Assert.Equal("Focos de queimada desde 2019", r.Sumario[7].Fonte);
        Assert.DoesNotContain(t.AvisoEmbargo, r.Avisos);
        Assert.Equal("6 ocorrências", r.Sumario[1].Resultado);
        Assert.DoesNotContain(t.AvisoMarco, r.Avisos);
        Assert.Contains(t.AvisoInpeLegal, r.Avisos);
        Assert.Contains(t.AvisoNaoSubstitui, r.Avisos);
        Assert.Contains(r.Avisos, a => a.Contains("Aguardando análise", StringComparison.Ordinal));
    }

    [Fact]
    public void Relatorio_DesmatamentoDepoisDoMarco_EFonteForaDoAr()
    {
        var t = Frases.Padrao.ConsultaCar;
        var r = Regras.Montar(Consulta(areas: SituacaoFonte.ForaDoAr), [Desmate(2004, new(2004, 9, 3), 2m), Desmate(2021, new(2021, 7, 1), 2.29m)]);
        Assert.Equal(1, r.PoligonosDepois);
        Assert.Equal(2.29m, r.AreaDepoisHa);
        Assert.Equal(NivelSumario.Alerta, r.Sumario[2].Nivel);
        Assert.Contains(t.AvisoMarco, r.Avisos);
        Assert.Equal([t.FaltouAreasForaDoAr], r.Faltou);
        Assert.Equal(NivelSumario.Faltou, r.Sumario.Single(l => l.Fonte == t.SumarioTerras).Nivel);
        Assert.Equal([(2004, false), (2021, true)], r.PorAno.Select(a => (a.Ano, a.DepoisDoMarco)));

        var semInpe = Regras.Montar(Consulta(SituacaoFonte.ForaDoAr, SituacaoFonte.ForaDoAr), []);
        Assert.Equal([t.FaltouProdesForaDoAr, t.FaltouAreasForaDoAr], semInpe.Faltou);
        Assert.All(semInpe.Sumario.Skip(1).Take(4), l => Assert.Equal(NivelSumario.Faltou, l.Nivel));
        Assert.Equal(t.FonteForaDoAr, semInpe.Sumario[1].Resultado);
    }


    private static PontoCar Ponto(FontePonto fonte, decimal distancia, DateOnly? data = null) =>
        new(fonte, Guid.NewGuid().ToString(), -39.35, -14.02, data ?? new DateOnly(2024, 2, 1), "1-D", "Teste", "Flora", "Lavrado", 1500m,
            "AQUA_M-T", distancia);

    private static OcorrenciaCar Embargo(decimal area) =>
        new(FonteOcorrencia.EmbargoIbama, null, "ibama-1", null, null, null, null, null, area * 2, area, "", "454357-C", new DateOnly(2006, 10, 5),
            "Fica embargada a área", LocalAproximado: true);

    [Fact]
    public void Relatorio_EmbargoAutoEFocos_NoSumarioENosAvisos()
    {
        var t = Frases.Padrao.ConsultaCar;
        var r = Regras.Montar(Consulta(), [Embargo(1.2m)], [
            Ponto(FontePonto.AutoInfracao, 350), Ponto(FontePonto.FocoQueimada, 0, new(2024, 2, 1)),
            Ponto(FontePonto.FocoQueimada, 800, new(2024, 9, 5)), Ponto(FontePonto.FocoQueimada, 0, new(2020, 1, 18))]);
        var embargo = r.Sumario.Single(l => l.Fonte == t.SumarioEmbargos);
        Assert.Equal((t.UmEmbargo, NivelSumario.Alerta), (embargo.Resultado, embargo.Nivel));
        Assert.StartsWith("1,20 ha", embargo.Detalhe, StringComparison.Ordinal);
        // Auto só em volta: atenção; no imóvel seria alerta
        var autos = r.Sumario.Single(l => l.Fonte == t.SumarioAutos);
        Assert.Equal((t.NenhumNoImovel, "1 a até 1 km do imóvel", NivelSumario.Atencao), (autos.Resultado, autos.Detalhe, autos.Nivel));
        var focos = r.Sumario.Single(l => l.Fonte.StartsWith("Focos", StringComparison.Ordinal));
        Assert.Equal(("2 no imóvel", NivelSumario.Atencao), (focos.Resultado, focos.Nivel));
        Assert.Equal(new AnoFocos(2024, 1, 1), r.FocosPorAno.Single(a => a.Ano == 2024));
        Assert.Equal(new AnoFocos(2020, 1, 0), r.FocosPorAno.Single(a => a.Ano == 2020));
        Assert.Contains(t.AvisoEmbargo, r.Avisos);
        Assert.Contains(t.AvisoAutos, r.Avisos);
        Assert.Contains(t.AvisoFocos, r.Avisos);
        Assert.Equal(t.AvisoNaoSubstitui, r.Avisos[^1]);
        // Desmatamento não mistura com embargo
        Assert.Empty(r.Desmatamento);
        Assert.Single(r.Embargos);

        var noImovel = Regras.Montar(Consulta(), [], [Ponto(FontePonto.AutoInfracao, 0)]);
        Assert.Equal(NivelSumario.Alerta, noImovel.Sumario.Single(l => l.Fonte == t.SumarioAutos).Nivel);
    }

    [Fact]
    public void Relatorio_ConsultaAntiga_OuIbamaForaDoAr()
    {
        var t = Frases.Padrao.ConsultaCar;
        var antiga = Regras.Montar(Consulta(novas: null), []);
        Assert.Equal([t.FaltouAntiga], antiga.Faltou);
        Assert.Equal(5, antiga.Sumario.Count);
        Assert.Empty(antiga.FocosPorAno);

        var semIbama = Regras.Montar(new ConsultaCar
        {
            Codigo = Codigo, Uf = "BA", StatusImovel = "AT", AreaHa = 10, SituacaoProdes = SituacaoFonte.Ok,
            SituacaoAreasProtegidas = SituacaoFonte.Ok, SituacaoEmbargos = SituacaoFonte.ForaDoAr, SituacaoAutos = SituacaoFonte.ForaDoAr,
            SituacaoQueimadas = SituacaoFonte.Ok, QueimadasDesde = 2019, ConsultadoEm = new DateTimeOffset(2026, 12, 2, 15, 0, 0, TimeSpan.Zero),
        }, [Embargo(1)]);
        Assert.Equal([t.FaltouEmbargos, t.FaltouAutos], semIbama.Faltou);
        // O embargo que veio aparece mesmo com a outra metade fora do ar; os autos, sem nada, ficam como "fora do ar"
        Assert.Equal(NivelSumario.Alerta, semIbama.Sumario.Single(l => l.Fonte == t.SumarioEmbargos).Nivel);
        var autos = semIbama.Sumario.Single(l => l.Fonte == t.SumarioAutos);
        Assert.Equal((t.FonteForaDoAr, NivelSumario.Faltou), (autos.Resultado, autos.Nivel));
    }

    [Fact]
    public void Ibama_RespostasReais_SemNomeNemDocumento()
    {
        var embargos = LeitorIbama.LerEmbargosIbama(Amostra("car_ibama_embargos.json"));
        // A amostra pediu 3 de muitos: o serviço avisa que cortou, e o que veio fica
        Assert.Equal(SituacaoFonte.ForaDoAr, embargos.Situacao);
        Assert.Equal(LeitorIbama.Cortada, embargos.Motivo);
        Assert.Equal(3, embargos.Valor!.Count);
        var primeiro = embargos.Valor[0];
        Assert.Equal(("ibama-242849", "454357-C", new DateOnly(2006, 10, 5), 4674, FonteOcorrencia.EmbargoIbama, false),
            (primeiro.IdExterno, primeiro.Numero, primeiro.DataEvento, primeiro.Srid, primeiro.Fonte, primeiro.LocalAproximado));
        Assert.StartsWith("Fica embargada", primeiro.Descricao, StringComparison.Ordinal);
        Assert.Contains("Polygon", primeiro.GeometriaGeoJson, StringComparison.Ordinal);

        var icmbio = LeitorIbama.LerEmbargosIcmbio(Amostra("car_icmbio_embargos.json")).Valor!;
        Assert.Equal(("icmbio-8266", "038303-A", "FLONA do Jamanxim"), (icmbio[0].IdExterno, icmbio[0].Numero, icmbio[0].Nome));
        // O ICMBio grava só o dia, à meia-noite UTC: 04/11/2013, não 03/11 no horário de Brasília
        Assert.Equal(new DateOnly(2013, 11, 4), icmbio[0].DataEvento);

        var autos = LeitorIbama.LerAutos(Amostra("car_ibama_autos.json"));
        Assert.Equal(SituacaoFonte.Ok, autos.Situacao);
        var auto = Assert.Single(autos.Valor!);
        Assert.Equal(("ai-1301725", "475755-D", new DateOnly(2010, 3, 23), "Flora", "Lavrado", 1500m),
            (auto.IdExterno, auto.Numero, auto.Data, auto.Tipo, auto.Situacao, auto.Valor));
        Assert.Equal((-39.353417, -13.981833), (Math.Round(auto.Lon, 6), Math.Round(auto.Lat, 6)));

        foreach (var amostra in new[] { "car_ibama_embargos.json", "car_icmbio_embargos.json", "car_ibama_autos.json" })
        {
            var texto = Amostra(amostra);
            foreach (var campo in new[] { "cpf", "cnpj", "autuado", "nome_embargado", "nome_infrator", "nome_imovel" })
                Assert.DoesNotContain(campo, texto, StringComparison.OrdinalIgnoreCase);
        }

        var erro = LeitorIbama.LerAutos("""{"error":{"code":400,"message":"Invalid query"}}""");
        Assert.Equal((SituacaoFonte.ForaDoAr, "respondeu com erro 400"), (erro.Situacao, erro.Motivo));
    }

    [Fact]
    public void Queimadas_RespostaReal_EORetanguloComFolga()
    {
        var focos = LeitorQueimadas.LerFocos(Amostra("car_queimadas_focos.json"));
        Assert.Equal(SituacaoFonte.Ok, focos.Situacao);
        Assert.Equal(4, focos.Valor!.Count);
        var primeiro = focos.Valor[0];
        Assert.Equal(("4f559de4-c1cb-3013-8ff3-345e7e60dbaf", new DateOnly(2024, 2, 1), "AQUA_M-T", FontePonto.FocoQueimada),
            (primeiro.IdExterno, primeiro.Data, primeiro.Satelite, primeiro.Fonte));
        // Foco de madrugada em UTC é do dia anterior no horário de Brasília
        var madrugada = LeitorQueimadas.LerFocos("""
            {"type":"FeatureCollection","features":[{"type":"Feature","geometry":{"type":"Point","coordinates":[-39.3,-14.0]},
             "properties":{"foco_id":"x","data_hora_gmt":"2024-09-05T02:10:00Z","satelite":"AQUA_M-T"}}]}
            """).Valor!;
        Assert.Equal(new DateOnly(2024, 9, 4), madrugada[0].Data);

        var r = new Retangulo(-39.3571, -14.0272, -39.3378, -14.0148).Ampliado(1000);
        Assert.Equal(-14.0362, Math.Round(r.MinLat, 4));
        Assert.Equal(-39.3664, Math.Round(r.MinLon, 4));
    }

    // ------------------------------------------------------------------ clientes HTTP

    private sealed class Resposta(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> responder) : HttpMessageHandler
    {
        public List<Uri> Pedidos { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Pedidos.Add(request.RequestUri!);
            return responder(request, cancellationToken);
        }
    }

    private static HttpResponseMessage Json(string corpo, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = new StringContent(corpo) };

    [Fact]
    public async Task ClienteSicar_PedeAsCamadasDaConsultaPublica_ETrataQuedaEDemora()
    {
        var handler = new Resposta((_, _) => Task.FromResult(Json(Amostra("car_sicar_consulta_publica_camamu.json"))));
        var certo = await new ClienteSicar(new HttpClient(handler), new ConfiguracaoConsultaCar()).BuscarAsync(Codigo);
        Assert.Equal(SituacaoFonte.Ok, certo.Situacao);
        var enderecado = handler.Pedidos.Single();
        Assert.Equal("consulta.car.gov.br", enderecado.Host);
        var pedido = Uri.UnescapeDataString(enderecado.Query);
        Assert.Contains("typeName=consulta_publica:mv_iru,consulta_publica:mv_ast,consulta_publica:mv_pct", pedido, StringComparison.Ordinal);
        Assert.Contains($"CQL_FILTER=cod_imovel='{Codigo}';cod_imovel='{Codigo}';cod_imovel='{Codigo}'", pedido, StringComparison.Ordinal);
        Assert.Contains("srsName=EPSG:4674", pedido, StringComparison.Ordinal);

        // O WFS antigo continua possível pela configuração ({uf} vira a sigla)
        var antigo = new Resposta((_, _) => Task.FromResult(Json(Amostra("car_sicar_camamu.json"))));
        var configAntiga = new ConfiguracaoConsultaCar
        {
            UrlSicar = "https://geoserver.car.gov.br/geoserver/sicar/wfs", CamadasSicar = "sicar:sicar_imoveis_{uf}", CampoDesenhoSicar = "geo_area_imovel",
        };
        Assert.Equal(SituacaoFonte.Ok, (await new ClienteSicar(new HttpClient(antigo), configAntiga).BuscarAsync(Codigo)).Situacao);
        var pedidoAntigo = Uri.UnescapeDataString(antigo.Pedidos.Single().Query);
        Assert.Contains("typeName=sicar:sicar_imoveis_ba&", pedidoAntigo, StringComparison.Ordinal);
        Assert.EndsWith($"CQL_FILTER=cod_imovel='{Codigo}'", pedidoAntigo, StringComparison.Ordinal);

        var erro = await new ClienteSicar(new HttpClient(new Resposta((_, _) => Task.FromResult(Json("", HttpStatusCode.ServiceUnavailable)))),
            new ConfiguracaoConsultaCar()).BuscarAsync(Codigo);
        Assert.Equal(SituacaoFonte.ForaDoAr, erro.Situacao);
        Assert.Contains("503", erro.Motivo, StringComparison.Ordinal);

        var lento = new Resposta(async (_, c) => { await Task.Delay(TimeSpan.FromSeconds(30), c); return Json("{}"); });
        var demorou = await new ClienteSicar(new HttpClient(lento), new ConfiguracaoConsultaCar { SegundosSicar = 1 }).BuscarAsync(Codigo);
        Assert.Equal(SituacaoFonte.ForaDoAr, demorou.Situacao);
        Assert.Equal("não respondeu em 1 segundos", demorou.Motivo);
    }

    [Fact]
    public async Task ClienteSicar_ConexaoDerrubadaTentaDeNovo_ErroDoServidorNao_ETudoVaiProLog()
    {
        var semPausa = new ConfiguracaoConsultaCar { SegundosEntreTentativas = 0 };
        var quedas = 0;
        var voltou = new Resposta((_, _) => ++quedas <= 2
            ? throw new HttpRequestException("The SSL connection could not be established.")
            : Task.FromResult(Json(Amostra("car_sicar_camamu.json"))));
        var log = new LogDeTeste();
        var certo = await new ClienteSicar(new HttpClient(voltou), semPausa, log).BuscarAsync(Codigo);
        Assert.Equal(SituacaoFonte.Ok, certo.Situacao);
        Assert.Equal(3, voltou.Pedidos.Count);
        Assert.Equal(2, log.Linhas.Count);
        Assert.Contains("consulta.car.gov.br/geoserver/consulta_publica/wfs", log.Linhas[0], StringComparison.Ordinal);
        Assert.Contains("SSL connection", log.Linhas[0], StringComparison.Ordinal);

        var foraDoAr = new Resposta((_, _) => throw new HttpRequestException("Connection reset by peer"));
        var desistiu = await new ClienteSicar(new HttpClient(foraDoAr), semPausa).BuscarAsync(Codigo);
        Assert.Equal(SituacaoFonte.ForaDoAr, desistiu.Situacao);
        Assert.Equal("o serviço do governo derrubou a conexão 3 vezes seguidas", desistiu.Motivo);
        Assert.Equal(3, foraDoAr.Pedidos.Count);

        // Erro com resposta (o servidor respondeu) não se repete
        var comErro = new Resposta((_, _) => Task.FromResult(Json("", HttpStatusCode.BadGateway)));
        Assert.Equal(SituacaoFonte.ForaDoAr, (await new ClienteSicar(new HttpClient(comErro), semPausa).BuscarAsync(Codigo)).Situacao);
        Assert.Single(comErro.Pedidos);
    }

    private sealed class LogDeTeste : Microsoft.Extensions.Logging.ILogger<ClienteSicar>
    {
        public List<string> Linhas { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(Microsoft.Extensions.Logging.LogLevel logLevel) => true;

        public void Log<TState>(Microsoft.Extensions.Logging.LogLevel logLevel, Microsoft.Extensions.Logging.EventId eventId, TState state,
            Exception? exception, Func<TState, Exception?, string> formatter) => Linhas.Add($"{formatter(state, exception)} {exception?.Message}");
    }

    [Fact]
    public async Task ClienteInpe_BiomaPeloPonto_EAreasProtegidasPelaMetade()
    {
        var handler = new Resposta((pedido, _) =>
        {
            var url = Uri.UnescapeDataString(pedido.RequestUri!.Query);
            if (url.Contains("resultType=hits", StringComparison.Ordinal))
                return Task.FromResult(Json(url.Contains("mata-atlantica", StringComparison.Ordinal)
                    ? Amostra("car_inpe_bioma_hits.xml")
                    : Amostra("car_inpe_bioma_hits.xml").Replace("numberOfFeatures=\"1\"", "numberOfFeatures=\"0\"", StringComparison.Ordinal)));
            if (url.Contains("indigenous", StringComparison.Ordinal)) return Task.FromResult(Json("", HttpStatusCode.BadGateway));
            return Task.FromResult(Json(Amostra("car_inpe_vazio.json")));
        });
        var cliente = new ClienteInpe(new HttpClient(handler), new ConfiguracaoConsultaCar());
        var bioma = await cliente.BiomaAsync(new Ponto(-39.347, -14.021), ServicoConsultaCar.BiomasDaUf["BA"]);
        Assert.Equal(Bioma.MataAtlantica, bioma.Valor);
        Assert.Contains(handler.Pedidos, u => Uri.UnescapeDataString(u.Query).Contains("POINT(-39.347 -14.021)", StringComparison.Ordinal));

        var nenhum = await cliente.BiomaAsync(new Ponto(-39.347, -14.021), [Bioma.Caatinga, Bioma.Cerrado]);
        Assert.Equal(SituacaoFonte.Ok, nenhum.Situacao);
        Assert.Null(nenhum.Valor);

        var areas = await cliente.AreasProtegidasAsync(Bioma.MataAtlantica, new Retangulo(-39.36, -14.03, -39.33, -14.01));
        Assert.Equal(SituacaoFonte.ForaDoAr, areas.Situacao);
        Assert.Empty(areas.Valor!);
        Assert.Contains(handler.Pedidos, u => Uri.UnescapeDataString(u.Query).Contains("bbox=-39.36,-14.03,-39.33,-14.01,EPSG:4326", StringComparison.Ordinal));
    }


    [Fact]
    public async Task ClienteIbama_PedeSoOsCamposUsados_EGuardaAMetadeQueVeio()
    {
        var handler = new Resposta((pedido, _) =>
        {
            var url = pedido.RequestUri!.AbsolutePath;
            if (url.Contains("adm_embargo_icmbio_a", StringComparison.Ordinal)) return Task.FromResult(Json("", HttpStatusCode.BadGateway));
            if (url.Contains("adm_auto_infracao_p", StringComparison.Ordinal)) return Task.FromResult(Json(Amostra("car_ibama_autos.json")));
            return Task.FromResult(Json(Amostra("car_ibama_embargos.json").Replace("\"exceededTransferLimit\":true", "\"exceededTransferLimit\":false",
                StringComparison.Ordinal)));
        });
        var cliente = new ClienteIbama(new HttpClient(handler), new ConfiguracaoConsultaCar());
        var retangulo = new Retangulo(-39.36, -14.03, -39.33, -14.01);
        var embargos = await cliente.EmbargosAsync(retangulo);
        Assert.Equal(SituacaoFonte.ForaDoAr, embargos.Situacao);
        Assert.Contains("502", embargos.Motivo, StringComparison.Ordinal);
        Assert.Equal(3, embargos.Valor!.Count);
        var autos = await cliente.AutosAsync(retangulo);
        Assert.Single(autos.Valor!);

        Assert.Equal(3, handler.Pedidos.Count);
        foreach (var pedido in handler.Pedidos)
        {
            var url = Uri.UnescapeDataString(pedido.ToString());
            Assert.StartsWith("https://pamgia.ibama.gov.br/server/rest/services/", url, StringComparison.Ordinal);
            Assert.Contains("/FeatureServer/0/query?", url, StringComparison.Ordinal);
            Assert.Contains("geometry=-39.36,-14.03,-39.33,-14.01&geometryType=esriGeometryEnvelope&inSR=4674&outSR=4674", url, StringComparison.Ordinal);
            Assert.Contains("f=geojson", url, StringComparison.Ordinal);
            Assert.DoesNotContain("outFields=*", url, StringComparison.Ordinal);
            foreach (var campo in new[] { "cpf", "cnpj", "autuado", "nome_embargado", "nome_infrator", "nome_imovel" })
                Assert.DoesNotContain(campo, url, StringComparison.OrdinalIgnoreCase);
        }
        Assert.Contains(handler.Pedidos, u => Uri.UnescapeDataString(u.Query).Contains("origem_geom <> 'Sem Geometria'", StringComparison.Ordinal));
        Assert.Contains(handler.Pedidos, u => Uri.UnescapeDataString(u.Query).Contains("sit_cancelado <> 'S'", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ClienteQueimadas_UmPedidoPorAno_EUmAnoQueFalhaNaoApagaOsOutros()
    {
        var handler = new Resposta((pedido, _) =>
        {
            var url = Uri.UnescapeDataString(pedido.RequestUri!.Query);
            if (url.Contains("focos_2021_", StringComparison.Ordinal))
                return Task.FromResult(Json("<ows:ExceptionReport><ows:Exception>Unknown featuretype</ows:Exception></ows:ExceptionReport>"));
            return Task.FromResult(Json(url.Contains("focos_2024_", StringComparison.Ordinal) ? Amostra("car_queimadas_focos.json") : Amostra("car_inpe_vazio.json")));
        });
        var focos = await new ClienteQueimadas(new HttpClient(handler), new ConfiguracaoConsultaCar())
            .FocosAsync(new Retangulo(-39.41, -14.08, -39.28, -13.96), 2019, 2026);
        Assert.Equal(SituacaoFonte.ForaDoAr, focos.Situacao);
        Assert.Equal(LeitorSicar.FormatoMudou, focos.Motivo);
        Assert.Equal(4, focos.Valor!.Count);
        var camadas = handler.Pedidos.Select(u => System.Text.RegularExpressions.Regex.Match(Uri.UnescapeDataString(u.Query), "typeName=([^&]+)").Groups[1].Value)
            .Order(StringComparer.Ordinal).ToList();
        Assert.Equal([.. Enumerable.Range(2019, 7).Select(a => $"dados_abertos:focos_{a}_br_satref"), "dados_abertos:focos_ano_atual_br_satref"], camadas);
        Assert.All(handler.Pedidos, u => Assert.Contains("CQL_FILTER=longitude BETWEEN -39.41 AND -39.28 AND latitude BETWEEN -14.08 AND -13.96",
            Uri.UnescapeDataString(u.Query), StringComparison.Ordinal));
    }

    // ------------------------------------------------------------------ banco

    private sealed class SicarDeTeste(ResultadoFonte<ImovelSicar> resposta) : IClienteSicar
    {
        public int Pedidos { get; private set; }

        public Task<ResultadoFonte<ImovelSicar>> BuscarAsync(string codigo, CancellationToken cancelamento = default)
        {
            Pedidos++;
            return Task.FromResult(resposta);
        }

        public Task<ResultadoFonte<IReadOnlyList<ImovelSicar>>> BuscarNoRetanguloAsync(string uf, Retangulo retangulo, CancellationToken cancelamento = default) =>
            Task.FromResult(Fonte.Certo<IReadOnlyList<ImovelSicar>>(resposta.Valor is { } i ? [i] : []));
    }

    private sealed class InpeDeTeste(bool foraDoAr = false) : IClienteInpe
    {
        public Ponto? PontoPedido { get; private set; }

        public Task<ResultadoFonte<Bioma?>> BiomaAsync(Ponto ponto, IReadOnlyList<Bioma> candidatos, CancellationToken cancelamento = default)
        {
            PontoPedido = ponto;
            return Task.FromResult(foraDoAr ? Fonte.ForaDoAr<Bioma?>("não respondeu em 20 segundos")
                : Fonte.Certo<Bioma?>(candidatos.Contains(Bioma.MataAtlantica) ? Bioma.MataAtlantica : null));
        }

        public Task<ResultadoFonte<IReadOnlyList<PoligonoFonte>>> DesmatamentoAsync(Bioma bioma, Retangulo retangulo, CancellationToken cancelamento = default)
        {
            var lidos = LeitorInpe.LerDesmatamento(Amostra("car_inpe_prodes_camamu.json"), bioma).Valor!;
            // O mesmo polígono duas vezes (o INPE às vezes repete na divisa entre cenas) entra uma vez
            return Task.FromResult(Fonte.Certo<IReadOnlyList<PoligonoFonte>>([.. lidos, lidos[0]]));
        }

        public Task<ResultadoFonte<IReadOnlyList<PoligonoFonte>>> AreasProtegidasAsync(Bioma bioma, Retangulo retangulo, CancellationToken cancelamento = default) =>
            Task.FromResult(Fonte.Certo<IReadOnlyList<PoligonoFonte>>([
                .. LeitorInpe.LerUnidades(Amostra("car_inpe_uc_exemplo.json"), bioma).Valor!,
                .. LeitorInpe.LerTerrasIndigenas(Amostra("car_inpe_ti_exemplo.json"), bioma).Valor!]));
    }

    /// <summary>
    /// IBAMA de teste: as amostras reais (longe do imóvel, não entram) e, montados em volta de um ponto dentro do imóvel,
    /// um embargo, um auto no ponto e outro a ~430 m a leste da divisa.
    /// </summary>
    private sealed class IbamaDeTeste(Ponto? dentro = null, Ponto? leste = null, bool foraDoAr = false) : IClienteIbama
    {
        public Task<ResultadoFonte<IReadOnlyList<PoligonoFonte>>> EmbargosAsync(Retangulo retangulo, CancellationToken cancelamento = default)
        {
            if (foraDoAr) return Task.FromResult(Fonte.ForaDoAr<IReadOnlyList<PoligonoFonte>>("não respondeu em 20 segundos"));
            List<PoligonoFonte> lista = [.. LeitorIbama.LerEmbargosIbama(Amostra("car_ibama_embargos.json")).Valor!];
            if (dentro is { } p)
                lista.Add(new PoligonoFonte(FonteOcorrencia.EmbargoIbama, null, "ibama-teste", Quadrado(p, 0.0005), Numero: "1-C",
                    DataEvento: new DateOnly(2025, 3, 10), Descricao: "Fica embargada a área de teste", LocalAproximado: true, Srid: 4674));
            return Task.FromResult(Fonte.Certo<IReadOnlyList<PoligonoFonte>>(lista));
        }

        public Task<ResultadoFonte<IReadOnlyList<PontoFonte>>> AutosAsync(Retangulo retangulo, CancellationToken cancelamento = default)
        {
            if (foraDoAr) return Task.FromResult(Fonte.ForaDoAr<IReadOnlyList<PontoFonte>>("não respondeu em 20 segundos"));
            List<PontoFonte> lista = [.. LeitorIbama.LerAutos(Amostra("car_ibama_autos.json")).Valor!];
            if (dentro is { } p) lista.Add(new PontoFonte(FontePonto.AutoInfracao, "ai-dentro", p.Lon, p.Lat, new DateOnly(2025, 3, 10), "2-D", Tipo: "Flora"));
            if (leste is { } l) lista.Add(new PontoFonte(FontePonto.AutoInfracao, "ai-leste", l.Lon, l.Lat, new DateOnly(2023, 5, 2), "3-D"));
            return Task.FromResult(Fonte.Certo<IReadOnlyList<PontoFonte>>(lista));
        }

        private static string Quadrado(Ponto p, double meio) => FormattableString.Invariant(
            $$"""{"type":"Polygon","coordinates":[[[{{p.Lon - meio}},{{p.Lat - meio}}],[{{p.Lon + meio}},{{p.Lat - meio}}],[{{p.Lon + meio}},{{p.Lat + meio}}],[{{p.Lon - meio}},{{p.Lat + meio}}],[{{p.Lon - meio}},{{p.Lat - meio}}]]]}""");
    }

    /// <summary>Queimadas de teste: os focos reais de 2024 (a mais de 1 km, não entram) e um no ponto dentro do imóvel.</summary>
    private sealed class QueimadasDeTeste(Ponto? dentro = null) : IClienteQueimadas
    {
        public (Retangulo Retangulo, int Desde, int AnoAtual)? Pedido { get; private set; }

        public Task<ResultadoFonte<IReadOnlyList<PontoFonte>>> FocosAsync(Retangulo retangulo, int desde, int anoAtual, CancellationToken cancelamento = default)
        {
            Pedido = (retangulo, desde, anoAtual);
            List<PontoFonte> lista = [.. LeitorQueimadas.LerFocos(Amostra("car_queimadas_focos.json")).Valor!];
            if (dentro is { } p) lista.Add(new PontoFonte(FontePonto.FocoQueimada, "foco-dentro", p.Lon, p.Lat, new DateOnly(2024, 9, 5), Satelite: "AQUA_M-T"));
            return Task.FromResult(Fonte.Certo<IReadOnlyList<PontoFonte>>(lista));
        }
    }

    private static async Task<Guid> UsuarioAsync(NpgsqlConnection c, string perfil) =>
        await c.ExecuteScalarAsync<Guid>("INSERT INTO usuario (nome, login, senha_hash, perfil) VALUES ('Técnica', @login, 'x', @perfil) RETURNING id",
            new { login = Guid.NewGuid().ToString("N"), perfil });

    [FatoComBanco]
    public async Task Consulta_DeCamamu_SeisOcorrenciasDentro_ComAreaDoBanco()
    {
        await using var c = await banco.Fabrica.AbrirAsync();
        var tecnico = await UsuarioAsync(c, "tecnico");
        Assert.Equal(Perfil.Tecnico, (await new RepositorioUsuarios(banco.Fabrica).ObterAsync(tecnico))!.Perfil);
        var repositorio = new RepositorioConsultaCar(banco.Fabrica);
        var sicar = new SicarDeTeste(LeitorSicar.Ler(Amostra("car_sicar_camamu.json"), Codigo));
        var inpe = new InpeDeTeste();
        var consulta = new ConsultaPorCar(Regras, sicar, inpe, new IbamaDeTeste(), new QueimadasDeTeste(), repositorio, new ConfiguracaoConsultaCar());
        var agora = DateTimeOffset.UtcNow;

        var feita = await consulta.ConsultarAsync(tecnico, "BA-2905800-0F3C.9A71.D2E8.4B6A.9C05.E1D7.B4A2.8F63", deNovo: false, agora);
        Assert.Equal(DesfechoConsulta.Feita, feita.Desfecho);
        // O ponto do bioma fica dentro do imóvel
        Assert.InRange(inpe.PontoPedido!.Value.Lon, -39.3571, -39.3378);
        Assert.InRange(inpe.PontoPedido!.Value.Lat, -14.0272, -14.0148);

        var gravada = (await repositorio.ObterAsync(feita.Id!.Value))!;
        Assert.Equal(Codigo, gravada.Codigo);
        Assert.Equal("BA", gravada.Uf);
        Assert.Equal(128.85m, Math.Round(gravada.AreaHa, 2));
        Assert.Equal(128.7496m, gravada.AreaDeclaradaHa);
        Assert.Equal(Bioma.MataAtlantica, gravada.Bioma);
        Assert.Equal(SituacaoFonte.Ok, gravada.SituacaoProdes);
        Assert.Contains("MultiPolygon", gravada.GeoJson, StringComparison.Ordinal);

        var ocorrencias = await repositorio.OcorrenciasAsync(gravada.Id);
        var desmatamento = ocorrencias.Where(o => o.Fonte == FonteOcorrencia.Prodes).ToList();
        // 2004 (4), 2008 e 2016 dentro; 2017 e 2020 ficam do lado de fora e não aparecem
        Assert.Equal([2004, 2004, 2004, 2004, 2008, 2016], desmatamento.Select(o => o.Ano!.Value));
        Assert.Equal(11.32m, Math.Round(desmatamento.Sum(o => o.AreaDentroHa), 2));
        Assert.Equal(0.10m, Math.Round(desmatamento.Single(o => o.Ano == 2016).AreaDentroHa, 2));
        // O polígono de 2016 inteiro: 8,81 ha geodésico no PostGIS (o INPE informa 0,0885 km² na projeção dele)
        Assert.Equal(8.81m, Math.Round(desmatamento.Single(o => o.Ano == 2016).AreaPoligonoHa, 2));
        Assert.All(desmatamento, o => Assert.Contains("Polygon", o.GeoJsonDentro, StringComparison.Ordinal));
        // A APA, a terra indígena, os embargos, os autos e os focos de exemplo ficam longe do imóvel (o auto a ~3,7 km, os focos a mais de 1 km)
        Assert.DoesNotContain(ocorrencias, o => o.Fonte != FonteOcorrencia.Prodes);
        Assert.Empty(await repositorio.PontosAsync(gravada.Id));
        Assert.Equal((SituacaoFonte.Ok, SituacaoFonte.Ok, SituacaoFonte.Ok, 2019),
            (gravada.SituacaoEmbargos, gravada.SituacaoAutos, gravada.SituacaoQueimadas, gravada.QueimadasDesde));

        var relatorio = Regras.Montar(gravada, ocorrencias);
        Assert.Equal(6, relatorio.PoligonosAntes);
        Assert.Equal(0, relatorio.PoligonosDepois);
        Assert.Equal(295.8m, relatorio.Tarefas);

        // O mesmo CAR em menos de 24 horas reaproveita, sem ir ao SICAR; "Consultar de novo" faz outra
        var reaproveitada = await consulta.ConsultarAsync(tecnico, Codigo, deNovo: false, agora.AddHours(1));
        Assert.Equal(DesfechoConsulta.Reaproveitada, reaproveitada.Desfecho);
        Assert.Equal(feita.Id, reaproveitada.Id);
        Assert.Equal(1, sicar.Pedidos);
        Assert.Equal(DesfechoConsulta.Feita, (await consulta.ConsultarAsync(tecnico, Codigo, deNovo: true, agora.AddHours(1))).Desfecho);
        // Outra pessoa não reaproveita a consulta de quem fez
        var agente = await UsuarioAsync(c, "credito");
        Assert.Equal(DesfechoConsulta.Feita, (await consulta.ConsultarAsync(agente, Codigo, deNovo: false, agora)).Desfecho);

        var (lista, porConsulta, _) = await repositorio.ListarAsync(tecnico, 50);
        Assert.Equal(2, lista.Count);
        Assert.Equal(6, porConsulta[lista[0].Id].Count(o => o.Fonte == FonteOcorrencia.Prodes));
        Assert.Equal("Camamu", lista[0].Municipio);

        // A consulta é a foto de um momento: o banco não deixa alterar nem apagar
        await Assert.ThrowsAsync<PostgresException>(() => c.ExecuteAsync("UPDATE consulta_car SET municipio = 'Outro' WHERE id = @id", new { id = gravada.Id }));
        await Assert.ThrowsAsync<PostgresException>(() => c.ExecuteAsync("DELETE FROM consulta_car_ocorrencia WHERE consulta_id = @id", new { id = gravada.Id }));
    }

    [FatoComBanco]
    public async Task Consulta_LimitePorHora_CodigoNoBanco_EInpeForaDoAr()
    {
        await using var c = await banco.Fabrica.AbrirAsync();
        var agente = await UsuarioAsync(c, "credito");
        var repositorio = new RepositorioConsultaCar(banco.Fabrica);
        var imovel = LeitorSicar.Ler(Amostra("car_sicar_camamu.json"), Codigo);
        var consulta = new ConsultaPorCar(Regras, new SicarDeTeste(imovel), new InpeDeTeste(foraDoAr: true), new IbamaDeTeste(foraDoAr: true),
            new QueimadasDeTeste(), repositorio, new ConfiguracaoConsultaCar { LimitePorHora = 2 });
        var agora = DateTimeOffset.UtcNow;

        var feita = await consulta.ConsultarAsync(agente, Codigo, deNovo: true, agora);
        Assert.Equal(DesfechoConsulta.Feita, feita.Desfecho);
        var gravada = (await repositorio.ObterAsync(feita.Id!.Value))!;
        Assert.Equal(SituacaoFonte.ForaDoAr, gravada.SituacaoProdes);
        Assert.Equal(SituacaoFonte.ForaDoAr, gravada.SituacaoAreasProtegidas);
        Assert.Null(gravada.Bioma);
        Assert.Empty(await repositorio.OcorrenciasAsync(gravada.Id));
        Assert.Equal((SituacaoFonte.ForaDoAr, SituacaoFonte.ForaDoAr, SituacaoFonte.Ok), (gravada.SituacaoEmbargos, gravada.SituacaoAutos, gravada.SituacaoQueimadas));
        Assert.Equal(4, Regras.Montar(gravada, []).Faltou.Count);

        Assert.Equal(DesfechoConsulta.Feita, (await consulta.ConsultarAsync(agente, Codigo, deNovo: true, agora)).Desfecho);
        var limite = await consulta.ConsultarAsync(agente, Codigo, deNovo: true, agora);
        Assert.Equal(DesfechoConsulta.Limite, limite.Desfecho);
        Assert.Contains("2 consultas", limite.Mensagem, StringComparison.Ordinal);

        // Código inválido não chega ao SICAR; imóvel que não existe e SICAR fora do ar não gravam nada
        Assert.Equal(DesfechoConsulta.CodigoInvalido, (await consulta.ConsultarAsync(agente, "BA-123", false, agora)).Desfecho);
        var outro = await UsuarioAsync(c, "tecnico");
        var naoAchado = new ConsultaPorCar(Regras, new SicarDeTeste(Fonte.SemDado<ImovelSicar>()), new InpeDeTeste(), new IbamaDeTeste(),
            new QueimadasDeTeste(), repositorio, new ConfiguracaoConsultaCar());
        Assert.Equal(DesfechoConsulta.NaoAchado, (await naoAchado.ConsultarAsync(outro, Codigo, false, agora)).Desfecho);
        var foraDoAr = new ConsultaPorCar(Regras, new SicarDeTeste(Fonte.ForaDoAr<ImovelSicar>("não respondeu em 10 segundos")), new InpeDeTeste(),
            new IbamaDeTeste(), new QueimadasDeTeste(), repositorio, new ConfiguracaoConsultaCar());
        var semSicar = await foraDoAr.ConsultarAsync(outro, Codigo, false, agora);
        Assert.Equal(DesfechoConsulta.SicarForaDoAr, semSicar.Desfecho);
        Assert.Contains("não respondeu em 10 segundos", semSicar.Mensagem, StringComparison.Ordinal);
        Assert.Equal(0, await repositorio.ContarDesdeAsync(outro, agora.AddHours(-1)));

        // As regras também no banco: formato do código, município da UF, área e perfil
        await Assert.ThrowsAsync<PostgresException>(() => c.ExecuteAsync("""
            INSERT INTO consulta_car (usuario_id, codigo, sicar_campos, geom, situacao_prodes, situacao_areas_protegidas)
            VALUES (@agente, 'BA-2905800-0f3c', '{}', ST_Multi(ST_GeomFromText('POLYGON((0 0,1 0,1 1,0 0))', 4674)), 'ok', 'ok')
            """, new { agente }));
        await Assert.ThrowsAsync<PostgresException>(() => c.ExecuteAsync("""
            INSERT INTO consulta_car (usuario_id, codigo, cod_municipio_ibge, sicar_campos, geom, situacao_prodes, situacao_areas_protegidas)
            VALUES (@agente, @codigo, 2800308, '{}', ST_Multi(ST_GeomFromText('POLYGON((0 0,1 0,1 1,0 0))', 4674)), 'ok', 'ok')
            """, new { agente, codigo = Codigo }));
        await Assert.ThrowsAsync<PostgresException>(() => c.ExecuteAsync("""
            INSERT INTO consulta_car (usuario_id, codigo, area_declarada_ha, sicar_campos, geom, situacao_prodes, situacao_areas_protegidas)
            VALUES (@agente, @codigo, -1, '{}', ST_Multi(ST_GeomFromText('POLYGON((0 0,1 0,1 1,0 0))', 4674)), 'ok', 'ok')
            """, new { agente, codigo = Codigo }));
        await Assert.ThrowsAsync<PostgresException>(() => UsuarioAsync(c, "vaqueiro"));
        // Polígono que não toca o imóvel é recusado pelo banco, mesmo que a aplicação tente gravar
        await Assert.ThrowsAsync<PostgresException>(() => c.ExecuteAsync("""
            INSERT INTO consulta_car_ocorrencia (consulta_id, fonte, id_externo, ano, geom)
            VALUES (@id, 'prodes', 'longe', 2020, ST_Multi(ST_GeomFromText('POLYGON((0 0,1 0,1 1,0 0))', 4674)))
            """, new { id = gravada.Id }));
    }

    [FatoComBanco]
    public async Task Consulta_EmbargoAutoEFoco_DentroEEmVolta_ComDistanciaDoBanco()
    {
        await using var c = await banco.Fabrica.AbrirAsync();
        var agente = await UsuarioAsync(c, "credito");
        var repositorio = new RepositorioConsultaCar(banco.Fabrica);
        var imovel = LeitorSicar.Ler(Amostra("car_sicar_camamu.json"), Codigo);
        var (dentro, _) = await repositorio.PontoERetanguloAsync(imovel.Valor!.GeometriaGeoJson);
        // O vértice mais a leste do imóvel, e um ponto ~430 m a leste dele (fora do imóvel, a menos de 1 km)
        var vertice = await c.QuerySingleAsync<(double Lon, double Lat)>("""
            SELECT ST_X(d.geom), ST_Y(d.geom) FROM ST_DumpPoints(ST_GeomFromGeoJSON(@g)) d ORDER BY ST_X(d.geom) DESC LIMIT 1
            """, new { g = imovel.Valor.GeometriaGeoJson });
        var leste = new Ponto(vertice.Lon + 0.004, vertice.Lat);
        var queimadas = new QueimadasDeTeste(dentro);
        var consulta = new ConsultaPorCar(Regras, new SicarDeTeste(imovel), new InpeDeTeste(), new IbamaDeTeste(dentro, leste), queimadas,
            repositorio, new ConfiguracaoConsultaCar());
        var agora = new DateTimeOffset(2026, 12, 2, 15, 0, 0, TimeSpan.Zero);

        var feita = await consulta.ConsultarAsync(agente, Codigo, deNovo: true, agora);
        Assert.Equal(DesfechoConsulta.Feita, feita.Desfecho);
        // Os focos foram pedidos de 2019 até o ano da consulta, com 1 km de folga em volta do imóvel
        Assert.Equal((2019, 2026), (queimadas.Pedido!.Value.Desde, queimadas.Pedido.Value.AnoAtual));
        Assert.True(queimadas.Pedido.Value.Retangulo.MaxLon > vertice.Lon + 0.009);

        var ocorrencias = await repositorio.OcorrenciasAsync(feita.Id!.Value);
        var embargo = Assert.Single(ocorrencias, o => o.Fonte == FonteOcorrencia.EmbargoIbama);
        Assert.Equal(("ibama-teste", "1-C", new DateOnly(2025, 3, 10), true), (embargo.IdExterno, embargo.Numero, embargo.DataEvento, embargo.LocalAproximado));
        Assert.InRange(embargo.AreaDentroHa, 0.01m, embargo.AreaPoligonoHa);
        Assert.Contains("Polygon", embargo.GeoJsonDentro, StringComparison.Ordinal);

        var pontos = await repositorio.PontosAsync(feita.Id.Value);
        Assert.Equal(["ai-dentro", "ai-leste", "foco-dentro"], pontos.Select(p => p.IdExterno).Order(StringComparer.Ordinal));
        Assert.Equal(0m, pontos.Single(p => p.IdExterno == "ai-dentro").DistanciaM);
        Assert.InRange(pontos.Single(p => p.IdExterno == "ai-leste").DistanciaM, 300m, 450m);
        Assert.Equal(new DateOnly(2024, 9, 5), pontos.Single(p => p.IdExterno == "foco-dentro").Data);

        var relatorio = Regras.Montar((await repositorio.ObterAsync(feita.Id.Value))!, ocorrencias, pontos);
        Assert.Equal(NivelSumario.Alerta, relatorio.Sumario.Single(l => l.Fonte == Regras.Textos.SumarioEmbargos).Nivel);
        Assert.Equal("1 no imóvel", relatorio.Sumario.Single(l => l.Fonte == Regras.Textos.SumarioAutos).Resultado);
        Assert.Equal(new AnoFocos(2024, 1, 0), relatorio.FocosPorAno.Single(a => a.Ano == 2024));
        var (_, porConsulta, _) = await repositorio.ListarAsync(agente, 50);
        Assert.Contains(porConsulta[feita.Id.Value], o => o.Fonte == FonteOcorrencia.EmbargoIbama);

        // O banco recusa ponto a mais de 1 km e não deixa alterar nem apagar
        await Assert.ThrowsAsync<PostgresException>(() => c.ExecuteAsync("""
            INSERT INTO consulta_car_ponto (consulta_id, fonte, id_externo, geom)
            VALUES (@id, 'foco_queimada', 'longe', ST_SetSRID(ST_MakePoint(@lon, @lat), 4674))
            """, new { id = feita.Id.Value, lon = vertice.Lon + 0.02, lat = vertice.Lat }));
        await Assert.ThrowsAsync<PostgresException>(() => c.ExecuteAsync("DELETE FROM consulta_car_ponto WHERE consulta_id = @id", new { id = feita.Id.Value }));
        await Assert.ThrowsAsync<PostgresException>(() => c.ExecuteAsync("""
            INSERT INTO consulta_car_ocorrencia (consulta_id, fonte, id_externo, geom)
            VALUES (@id, 'embargo_sema', 'x', (SELECT geom FROM consulta_car WHERE id = @id))
            """, new { id = feita.Id.Value }));
    }
}
