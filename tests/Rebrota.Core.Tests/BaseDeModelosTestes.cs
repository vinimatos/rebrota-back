using System.Text;
using Dapper;
using Npgsql;
using Rebrota.Core.Dados;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Tests;

/// <summary>Base de ML (entrega 2): os arquivos dos modelos, o portão 1 e a gravação no banco.</summary>
public class BaseDeModelosTestes
{
    private const string CabecalhoPrevisoes = "modelo,alvo,zona,data_base,horizonte_dias,p10,p50,p90";
    private const string CabecalhoAvaliacao = "modelo,alvo,zona,horizonte_dias,testes,erro_modelo,erro_referencia,cobertura,inicio,fim";

    private static MemoryStream Csv(params string[] linhas) => new(Encoding.UTF8.GetBytes(string.Join("\n", linhas)));

    private static LinhaAvaliacao Avaliacao(int testes = 40, double erro = 0.020, double referencia = 0.030, double cobertura = 0.80) =>
        new(2, "pasto_lgbm_v1", AlvoModelo.Ndvi, "area_aberta", 30, testes, erro, referencia, cobertura, new(2019, 1, 1), new(2025, 12, 31));

    [Fact]
    public void Identificar_PeloCabecalho()
    {
        Assert.Equal(ArquivoDeModelo.Previsoes, ArquivosDeModelo.Identificar(CabecalhoPrevisoes));
        Assert.Equal(ArquivoDeModelo.Avaliacao, ArquivosDeModelo.Identificar("﻿" + CabecalhoAvaliacao));
        Assert.Equal(ArquivoDeModelo.Nenhum, ArquivosDeModelo.Identificar("data,item,zona,ndvi,ndti"));
    }

    [Fact]
    public void LerPrevisoes_FaixaEDataAlvo()
    {
        var linhas = ArquivosDeModelo.LerPrevisoes(Csv(CabecalhoPrevisoes, "pasto_lgbm_v1,ndvi,area_aberta,2026-11-08,30,0.18,0.22,0.27"));

        var p = Assert.Single(linhas);
        Assert.Equal(AlvoModelo.Ndvi, p.Alvo);
        Assert.Equal(new DateOnly(2026, 12, 8), p.DataAlvo);
        Assert.Equal((0.18, 0.22, 0.27), (p.P10, p.P50, p.P90));
    }

    [Theory]
    [InlineData("pasto_lgbm_v1,ndvi,area_aberta,2026-11-08,30,0.30,0.22,0.27", "linha 2: a faixa precisa estar em ordem")]
    [InlineData("pasto_lgbm_v1,ndvi,area_aberta,2026-11-08,30,0.18,0.22,1.7", "p90 fora de −1 a 1")]
    [InlineData("Pasto LGBM,ndvi,area_aberta,2026-11-08,30,0.18,0.22,0.27", "nome do modelo")]
    [InlineData("pasto_lgbm_v1,evi,area_aberta,2026-11-08,30,0.18,0.22,0.27", "ndvi ou ndti")]
    [InlineData("pasto_lgbm_v1,ndvi,area_aberta,08/11/2026,30,0.18,0.22,0.27", "data_base precisa ser uma data")]
    [InlineData("pasto_lgbm_v1,ndvi,area_aberta,2026-11-08,0,0.18,0.22,0.27", "horizonte vai de 1 a 365")]
    public void LerPrevisoes_LinhaRuimDerrubaOArquivoComALinha(string linha, string trecho)
    {
        var erro = Assert.Throws<ArquivoInvalidoException>(() => ArquivosDeModelo.LerPrevisoes(Csv(CabecalhoPrevisoes, linha)));
        Assert.Contains(trecho, erro.Message);
    }

    [Fact]
    public void LerAvaliacoes_ConfereCoberturaEPeriodo()
    {
        var ok = ArquivosDeModelo.LerAvaliacoes(Csv(CabecalhoAvaliacao, "pasto_lgbm_v1,ndti,caatinga,60,48,0.012,0.019,0.79,2019-03-01,2025-11-30"));
        Assert.Equal(48, Assert.Single(ok).Testes);

        Assert.Contains("cobertura vai de 0 a 1", Assert.Throws<ArquivoInvalidoException>(() => ArquivosDeModelo.LerAvaliacoes(
            Csv(CabecalhoAvaliacao, "pasto_lgbm_v1,ndti,caatinga,60,48,0.012,0.019,79,2019-03-01,2025-11-30"))).Message);
        Assert.Contains("início do teste é depois do fim", Assert.Throws<ArquivoInvalidoException>(() => ArquivosDeModelo.LerAvaliacoes(
            Csv(CabecalhoAvaliacao, "pasto_lgbm_v1,ndti,caatinga,60,48,0.012,0.019,0.79,2026-03-01,2025-11-30"))).Message);
    }

    [Fact]
    public void Planejar_ZonaVaiParaAAreaDeMesmoNomeOriginal_OutrasSaoContadas()
    {
        var aberta = Guid.NewGuid();
        var previsoes = ArquivosDeModelo.LerPrevisoes(Csv(CabecalhoPrevisoes,
            "pasto_lgbm_v1,ndvi,area_aberta,2026-11-08,30,0.18,0.22,0.27",
            "pasto_lgbm_v1,ndvi,area_aberta,2026-11-08,30,0.19,0.23,0.28",
            "pasto_lgbm_v1,ndvi,fazenda,2026-11-08,30,0.18,0.22,0.27"));

        var plano = ArquivosDeModelo.Planejar(previsoes, [], [(aberta, "Área aberta")]);

        // A mesma chave repetida: vale a última linha
        var p = Assert.Single(plano.Previsoes);
        Assert.Equal((aberta, 0.23), (p.AreaId, p.Linha.P50));
        Assert.Equal(1, plano.ZonasIgnoradas["fazenda"]);
    }

    [Fact]
    public void Portao_PassaQuemGanhaDaReferenciaComFaixaHonesta()
    {
        var r = PortaoDoModelo.Avaliar(Avaliacao());
        Assert.True(r.Aprovado);
        Assert.Contains("Erra 33% menos", r.Motivo);
    }

    [Theory]
    [InlineData(19, 0.020, 0.030, 0.80, "Poucos testes")]
    [InlineData(40, 0.029, 0.030, 0.80, "Não ganha da referência")]
    [InlineData(40, 0.030, 0.030, 0.80, "Não ganha da referência")]
    [InlineData(40, 0.020, 0.030, 0.60, "acerta pouco")]
    [InlineData(40, 0.020, 0.030, 0.97, "larga demais")]
    public void Portao_Barra(int testes, double erro, double referencia, double cobertura, string motivo)
    {
        var r = PortaoDoModelo.Avaliar(Avaliacao(testes, erro, referencia, cobertura));
        Assert.False(r.Aprovado);
        Assert.Contains(motivo, r.Motivo);
    }

    [Fact]
    public void Liberadas_SoOPrazoAprovadoNaquelaArea()
    {
        var area = Guid.NewGuid();
        PrevisaoParaGravar Previsao(int horizonte) =>
            new(area, new LinhaPrevisao(2, "pasto_lgbm_v1", AlvoModelo.Ndvi, "area_aberta", new(2026, 11, 8), horizonte, 0.18, 0.22, 0.27));
        AvaliacaoParaGravar Teste(int horizonte, double erro) => new(area, Avaliacao(erro: erro) with { HorizonteDias = horizonte });

        var liberadas = PortaoDoModelo.Liberadas([Previsao(30), Previsao(90)], [Teste(30, 0.02), Teste(90, 0.035)]);

        Assert.Equal(30, Assert.Single(liberadas).Linha.HorizonteDias);
    }
}

/// <summary>Previsões e testes no banco: reenviar não duplica, a mais recente vale e o banco recusa faixa invertida.</summary>
public sealed class BaseDeModelosNoBancoTestes(BancoDeTeste banco) : IClassFixture<BancoDeTeste>
{
    private async Task<(Guid Fazenda, Guid Area)> CriarAsync()
    {
        await using var c = await banco.Fabrica.AbrirAsync();
        var usuario = await c.ExecuteScalarAsync<Guid>(
            "INSERT INTO usuario (nome, login, senha_hash, perfil) VALUES ('Cássio', @login, 'x', 'produtor') RETURNING id",
            new { login = Guid.NewGuid().ToString("N") });
        var fazenda = await c.ExecuteScalarAsync<Guid>(
            "INSERT INTO fazenda (nome, municipio, uf, usuario_id) VALUES ('Campo Formoso', 'Jacobina', 'BA', @usuario) RETURNING id", new { usuario });
        var area = await c.ExecuteScalarAsync<Guid>("""
            INSERT INTO area (fazenda_id, nome, nome_original, tipo, geom)
            VALUES (@fazenda, 'Área aberta', 'Área aberta', 'pasto',
                    ST_Multi(ST_GeomFromText('POLYGON((-40.30 -12.50, -40.29 -12.50, -40.29 -12.51, -40.30 -12.51, -40.30 -12.50))', 4674)))
            RETURNING id
            """, new { fazenda });
        return (fazenda, area);
    }

    private static PrevisaoParaGravar Previsao(Guid area, DateOnly dataBase, double p50) =>
        new(area, new LinhaPrevisao(2, "pasto_lgbm_v1", AlvoModelo.Ndvi, "area_aberta", dataBase, 30, p50 - 0.04, p50, p50 + 0.05));

    [FatoComBanco]
    public async Task Gravar_ReenviarAtualizaEAMaisRecenteVale()
    {
        var (fazenda, area) = await CriarAsync();
        var repositorio = new RepositorioModelos(banco.Fabrica);
        var teste = new AvaliacaoParaGravar(area, new LinhaAvaliacao(2, "pasto_lgbm_v1", AlvoModelo.Ndvi, "area_aberta", 30, 40,
            0.02, 0.03, 0.8, new(2019, 1, 1), new(2025, 12, 31)));

        await repositorio.GravarAsync(new PlanoModelo([Previsao(area, new(2026, 10, 24), 0.25), Previsao(area, new(2026, 11, 8), 0.22)], [teste], new Dictionary<string, int>()));
        await repositorio.GravarAsync(new PlanoModelo([Previsao(area, new(2026, 11, 8), 0.21)], [teste with { Linha = teste.Linha with { Testes = 41 } }], new Dictionary<string, int>()));

        var recente = Assert.Single(await repositorio.MaisRecentesAsync(fazenda));
        Assert.Equal((new DateOnly(2026, 11, 8), 0.21), (recente.Linha.DataBase, recente.Linha.P50));
        var avaliacao = Assert.Single(await repositorio.AvaliacoesAsync(fazenda));
        Assert.Equal(("Área aberta", 41), (avaliacao.AreaNome, avaliacao.Avaliacao.Linha.Testes));

        await using var c = await banco.Fabrica.AbrirAsync();
        Assert.Equal(2, await c.ExecuteScalarAsync<int>("SELECT count(*)::int FROM previsao_modelo WHERE area_id = @area", new { area }));
    }

    [FatoComBanco]
    public async Task Banco_RecusaFaixaInvertida()
    {
        var (_, area) = await CriarAsync();
        await using var c = await banco.Fabrica.AbrirAsync();
        var erro = await Assert.ThrowsAsync<PostgresException>(() => c.ExecuteAsync("""
            INSERT INTO previsao_modelo (area_id, modelo, alvo, data_base, horizonte_dias, p10, p50, p90)
            VALUES (@area, 'pasto_lgbm_v1', 'ndvi', '2026-11-08', 30, 0.3, 0.2, 0.25)
            """, new { area }));
        Assert.Equal(PostgresErrorCodes.CheckViolation, erro.SqlState);
    }
}
