using Dapper;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Tests;

/// <summary>
/// O histórico da praça para o "Mercado do boi": um preço por dia, só os públicos da busca automática e os lançados à
/// mão, sem o documento técnico, o oferecido a uma fazenda, o excluído, outra praça, outra categoria ou dia que não chegou.
/// </summary>
public sealed class MercadoNoBancoTestes(BancoDeTeste banco) : IClassFixture<BancoDeTeste>
{
    private static readonly DateOnly Hoje = new(2026, 12, 8);

    [FatoComBanco]
    public async Task HistoricoDaPraca_UmPorDia_SoOsPublicosQueValem()
    {
        await using var c = await banco.Fabrica.AbrirAsync();
        var usuario = await c.ExecuteScalarAsync<Guid>(
            "INSERT INTO usuario (nome, login, senha_hash, perfil) VALUES ('Técnica', @login, 'x', 'admin') RETURNING id",
            new { login = Guid.NewGuid().ToString("N") });
        var fazenda = await c.ExecuteScalarAsync<Guid>(
            "INSERT INTO fazenda (nome, municipio, uf, usuario_id) VALUES ('Boa Vista', 'Feira de Santana', 'BA', @usuario) RETURNING id", new { usuario });
        async Task Inserir(string data, decimal preco, string origem = "automatica", string praca = "jequie", string categoria = "boi_gordo",
            Guid? daFazenda = null, bool excluida = false) =>
            await c.ExecuteAsync("""
                INSERT INTO cotacao_arroba (fazenda_id, categoria, unidade, praca, praca_chave, uf, data, preco, origem, fonte, usuario_id,
                                            cancelado_em, cancelado_por)
                VALUES (@daFazenda, @categoria, 'arroba', @praca, @praca, 'BA', @data::date, @preco, @origem, 'SEAGRI-BA',
                        CASE WHEN @origem = 'manual' THEN @usuario END, CASE WHEN @excluida THEN now() END, CASE WHEN @excluida THEN @usuario END)
                """, new { daFazenda, categoria, praca, data, preco, origem, usuario, excluida });

        await Inserir("2026-11-05", 300m);
        // No mesmo dia, a da busca automática vale; a lançada à mão fica de fora
        await Inserir("2026-12-05", 312m);
        await Inserir("2026-12-05", 999m, origem: "manual");
        // Só à mão num dia: entra
        await Inserir("2026-12-06", 315m, origem: "manual");
        // Ficam de fora: excluída, documento, oferta à fazenda, outra praça, outra categoria, antes do começo e depois de hoje
        await Inserir("2026-12-07", 1m, origem: "manual", excluida: true);
        await Inserir("2026-12-07", 2m, origem: "documento");
        await Inserir("2026-12-07", 3m, origem: "manual", daFazenda: fazenda);
        await Inserir("2026-12-07", 4m, praca: "feira de santana");
        await Inserir("2026-12-07", 5m, categoria: "vaca_gorda");
        await Inserir("2025-11-01", 6m);
        await Inserir("2026-12-09", 7m);

        var historico = await new RepositorioCotacoes(banco.Fabrica).HistoricoDaPracaAsync("BA", "jequie", CategoriaCotacao.BoiGordo,
            new DateOnly(2025, 12, 1), Hoje);
        Assert.Equal([new PrecoDoDia(new(2026, 11, 5), 300m), new PrecoDoDia(new(2026, 12, 5), 312m), new PrecoDoDia(new(2026, 12, 6), 315m)], historico);
        Assert.Equal(RumoDoPreco.Subiu, ServicoMercado.Tendencia(historico, Hoje)!.Rumo);
    }

    [FatoComBanco]
    public async Task MediasDoEstado_ABahiaDesde2017_ComAsMediasDoAnoDaFonte()
    {
        var repositorio = new RepositorioCotacoes(banco.Fabrica);
        var meses = await repositorio.MediasDoEstadoAsync("ba", CategoriaCotacao.BoiGordo, new DateOnly(2026, 12, 21));
        Assert.Equal(120, meses.Count);
        Assert.Equal(new MediaDoMes(2017, 1, 154.24m, "Agrolink"), meses[0]);
        Assert.Equal(new MediaDoMes(2026, 12, 392.15m, "Agrolink"), meses[^1]);

        // As médias do ano batem com as que a fonte publica (Agrolink, médias mensais estaduais da Bahia)
        Assert.Equal([142.09m, 144.70m, 157.54m, 218.12m, 286.69m, 283.16m, 228.46m, 233.23m, 284.25m, 333.38m],
            ServicoMediaDoEstado.Anos(meses).Select(a => a.Media));
        var epoca = ServicoMediaDoEstado.Epoca(meses);
        Assert.Equal([11, 12], epoca!.Altos);
        Assert.Equal([6, 7], epoca.Baixos);

        // O mês que ainda não chegou fica de fora; outro estado e outra categoria não têm
        Assert.Equal(119, (await repositorio.MediasDoEstadoAsync("BA", CategoriaCotacao.BoiGordo, new DateOnly(2026, 11, 30))).Count);
        Assert.Empty(await repositorio.MediasDoEstadoAsync("PE", CategoriaCotacao.BoiGordo, Hoje));
        Assert.Empty(await repositorio.MediasDoEstadoAsync("BA", CategoriaCotacao.VacaGorda, Hoje));
    }
}
