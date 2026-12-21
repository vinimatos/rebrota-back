using Dapper;
using Npgsql;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Tests;

/// <summary>
/// O preço da arroba nas praças para o produtor: só a busca automática e os lançados à mão, a mais nova de cada praça,
/// a distância até a fazenda calculada no banco e o ponto da praça que a área técnica completa.
/// </summary>
public sealed class PracasNoBancoTestes(BancoDeTeste banco) : IClassFixture<BancoDeTeste>
{
    private static readonly DateOnly Hoje = new(2026, 12, 3);

    [FatoComBanco]
    public async Task PrecosNasPracas_SoBuscaEMao_AMaisNovaDeCadaPraca_ComADistanciaAteAFazenda()
    {
        await using var c = await banco.Fabrica.AbrirAsync();
        var usuario = await c.ExecuteScalarAsync<Guid>(
            "INSERT INTO usuario (nome, login, senha_hash, perfil) VALUES ('Técnica', @login, 'x', 'admin') RETURNING id",
            new { login = Guid.NewGuid().ToString("N") });
        // Fazenda desenhada perto de Rio Verde (GO), longe das praças da Bahia que vêm nas migrations
        var fazenda = await c.ExecuteScalarAsync<Guid>("""
            INSERT INTO fazenda (nome, municipio, uf, usuario_id, geom)
            VALUES ('Cerrado', 'Rio Verde', 'GO', @usuario, ST_Multi(ST_Buffer(ST_SetSRID(ST_MakePoint(-50.95, -17.80), 4674), 0.01)))
            RETURNING id
            """, new { usuario });
        var semDesenho = await c.ExecuteScalarAsync<Guid>(
            "INSERT INTO fazenda (nome, municipio, uf, usuario_id) VALUES ('Sem desenho', 'Rio Verde', 'GO', @usuario) RETURNING id", new { usuario });
        var repositorio = new RepositorioCotacoes(banco.Fabrica);
        async Task Mao(Guid? daFazenda, string praca, DateOnly data, decimal preco, CategoriaCotacao categoria = CategoriaCotacao.BoiGordo) =>
            await repositorio.LancarAsync(daFazenda, categoria, UnidadeCotacao.Arroba, null, praca, "GO", data, preco, "Sindicato", null, usuario);

        await repositorio.GravarAutomaticasAsync([
            new CotacaoLida(new(2026, 12, 1), "Rio Verde", "GO", CategoriaCotacao.BoiGordo, UnidadeCotacao.Arroba, 300m),
            new CotacaoLida(new(2026, 12, 2), "Goiânia", "GO", CategoriaCotacao.BoiGordo, UnidadeCotacao.Arroba, 305m),
        ], "Teste", null);
        await Mao(null, "Rio Verde", new(2026, 11, 20), 310m);   // mais velha que a da busca
        await Mao(null, "Jataí", new(2026, 11, 10), 290m);
        await Mao(null, "Rio Verde", new(2026, 12, 3), 280m, CategoriaCotacao.VacaGorda); // outra categoria
        await Mao(fazenda, "Rio Verde", new(2026, 12, 3), 500m);  // o preço que ofereceram ao produtor: fora da lista pública
        await Mao(null, "Rio Verde", new(2026, 12, 3), 700m);     // lançada por engano e excluída
        await c.ExecuteAsync("UPDATE cotacao_arroba SET cancelado_em = now(), cancelado_por = @usuario WHERE preco = 700 AND uf = 'GO'", new { usuario });
        await c.ExecuteAsync("""
            INSERT INTO cotacao_arroba (categoria, unidade, praca, praca_chave, uf, data, preco, origem, fonte)
            VALUES ('boi_gordo', 'arroba', 'Rio Verde', 'rio verde', 'GO', '2026-12-02', 999, 'documento', 'Consultoria')
            """);
        await Mao(null, "Jataí", new(2026, 12, 9), 888m); // depois de hoje: fora
        await repositorio.GravarPontoDaPracaAsync("GO", "rio verde", -17.7923, -50.9192, usuario);
        await repositorio.GravarPontoDaPracaAsync("GO", "jatai", -17.8814, -51.7144, usuario);

        var precos = (await repositorio.PrecosNasPracasAsync(fazenda, CategoriaCotacao.BoiGordo, Hoje)).Where(p => p.Uf == "GO").OrderBy(p => p.PracaChave).ToList();
        Assert.Equal(["goiania", "jatai", "rio verde"], precos.Select(p => p.PracaChave));
        Assert.Equal([305m, 290m, 300m], precos.Select(p => p.Preco));
        Assert.Equal("Goiânia", precos[0].Praca);
        Assert.Null(precos[0].DistanciaKm); // Goiânia ainda sem ponto
        Assert.InRange(precos[1].DistanciaKm!.Value, 75, 90);
        Assert.InRange(precos[2].DistanciaKm!.Value, 0, 6);
        // A anterior de Rio Verde é a lançada à mão em 20/11: a excluída, a da fazenda, a do documento e a da vaca não contam
        Assert.Equal((new DateOnly(2026, 11, 20), 310m, -10m), (precos[2].DataAnterior!.Value, precos[2].PrecoAnterior!.Value, precos[2].Variacao!.Value));
        // Praça com uma cotação só (e a de Jataí depois de hoje não conta como a mais nova): sem anterior, sem variação
        Assert.All(precos.Take(2), p => Assert.True(p.DataAnterior is null && p.PrecoAnterior is null && p.Variacao is null));

        var ordem = ServicoCotacao.PracasPerto(CategoriaCotacao.BoiGordo, precos, "Rio Verde", "GO", Hoje, 15);
        Assert.Equal(["Rio Verde", "Jataí", "Goiânia"], ordem.Pracas.Select(p => p.Cotacao.Praca));
        Assert.Equal(300m, ordem.Sugerida?.Preco);
        Assert.True(ordem.Pracas[1].Velha);

        // A área técnica vê a praça sem ponto e completa
        var pracas = (await repositorio.PracasAsync()).Where(p => p.Uf == "GO").ToList();
        Assert.Equal("goiania", Assert.Single(pracas, p => !p.TemPonto).PracaChave);
        await repositorio.GravarPontoDaPracaAsync("GO", "goiania", -16.6869, -49.2648, usuario);
        await repositorio.GravarPontoDaPracaAsync("GO", "goiania", -16.6800, -49.2500, usuario); // corrigir não duplica
        Assert.All((await repositorio.PracasAsync()).Where(p => p.Uf == "GO"), p => Assert.True(p.TemPonto));
        var goiania = Assert.Single(await repositorio.PrecosNasPracasAsync(fazenda, CategoriaCotacao.BoiGordo, Hoje), p => p.PracaChave == "goiania");
        Assert.InRange(goiania.DistanciaKm!.Value, 190, 240);
        Assert.Equal(usuario, await c.ExecuteScalarAsync<Guid>("SELECT atualizado_por FROM praca_localizacao WHERE uf = 'GO' AND praca_chave = 'goiania'"));

        // Fazenda sem desenho: sem distância
        Assert.All((await repositorio.PrecosNasPracasAsync(semDesenho, CategoriaCotacao.BoiGordo, Hoje)).Where(p => p.Uf == "GO"), p => Assert.Null(p.DistanciaKm));
        // Ponto fora do Brasil: o banco recusa
        await Assert.ThrowsAsync<PostgresException>(() => repositorio.GravarPontoDaPracaAsync("GO", "jatai", 40.7, -74.0, usuario));
        // As praças da SEAGRI-BA já vêm com ponto
        Assert.Equal(10, await c.ExecuteScalarAsync<int>("""
            SELECT count(*) FROM praca_localizacao WHERE uf = 'BA' AND praca_chave IN ('feira de santana', 'jequie', 'itapetinga', 'salvador',
              'santo antonio de jesus', 'barreiras', 'luis eduardo magalhaes', 'vitoria da conquista', 'alagoinhas', 'juazeiro')
            """));
    }

    [FatoComBanco]
    public async Task PracasSemAtualizacao_SoAsAcompanhadas_PassadoOLimite_SoAPublicaDoBoiGordoConta()
    {
        await using var c = await banco.Fabrica.AbrirAsync();
        var usuario = await c.ExecuteScalarAsync<Guid>(
            "INSERT INTO usuario (nome, login, senha_hash, perfil) VALUES ('Técnica', @login, 'x', 'admin') RETURNING id",
            new { login = Guid.NewGuid().ToString("N") });
        var fazenda = await c.ExecuteScalarAsync<Guid>(
            "INSERT INTO fazenda (nome, municipio, uf, usuario_id) VALUES ('Boa Vista', 'Alagoinhas', 'BA', @usuario) RETURNING id", new { usuario });
        var repositorio = new RepositorioCotacoes(banco.Fabrica);
        async Task Mao(Guid? daFazenda, string praca, DateOnly data, CategoriaCotacao categoria = CategoriaCotacao.BoiGordo) =>
            await repositorio.LancarAsync(daFazenda, categoria, UnidadeCotacao.Arroba, null, praca, "BA", data, 400m, "Agrolink", null, usuario);

        // As quatro da migration, sem cotação nova: Feira (24/11) e Alagoinhas (19/11) vêm do documento; Salvador e
        // Santo Antônio de Jesus nunca tiveram, e vêm primeiro
        var antes = await repositorio.PracasSemAtualizacaoAsync(Hoje, ServicoCotacao.DiasSemAtualizarPraca);
        Assert.Equal(["salvador", "santo antonio de jesus", "alagoinhas", "feira de santana"], antes.Select(p => p.PracaChave));
        Assert.Null(antes[0].UltimaCotacao);
        Assert.Null(antes[0].DiasSemAtualizar);
        Assert.Equal("Alagoinhas", antes[2].Praca);
        Assert.Equal(new DateOnly(2026, 11, 19), antes[2].UltimaCotacao);
        Assert.Equal(14, antes[2].DiasSemAtualizar);

        await Mao(null, "Feira de Santana", new(2026, 12, 1));            // 2 dias: em dia
        await Mao(null, "Salvador", new(2026, 11, 30));                   // 3 dias: ainda no limite
        await Mao(fazenda, "Alagoinhas", new(2026, 12, 3));               // oferta ao produtor: não é o preço da praça
        await Mao(null, "Alagoinhas", new(2026, 12, 3), CategoriaCotacao.VacaGorda); // outra categoria
        await Mao(null, "Santo Antônio de Jesus", new(2026, 12, 3));      // lançada e excluída: não conta
        await c.ExecuteAsync(
            "UPDATE cotacao_arroba SET cancelado_em = now(), cancelado_por = @usuario WHERE praca_chave = 'santo antonio de jesus' AND origem = 'manual'",
            new { usuario });
        await Mao(null, "Itapetinga", new(2026, 10, 1));                  // não acompanhada

        var depois = await repositorio.PracasSemAtualizacaoAsync(Hoje, ServicoCotacao.DiasSemAtualizarPraca);
        Assert.Equal(["santo antonio de jesus", "alagoinhas"], depois.Select(p => p.PracaChave));
        Assert.Equal("Santo Antônio de Jesus", depois[0].Praca); // o nome do cadastro, mesmo sem cotação
        Assert.Null(depois[0].UltimaCotacao);
        Assert.Equal("Salvador", antes[0].Praca);
        Assert.Equal(14, depois[1].DiasSemAtualizar);
        // Com o limite menor, Salvador entra
        Assert.Contains(await repositorio.PracasSemAtualizacaoAsync(Hoje, 2), p => p is { PracaChave: "salvador", DiasSemAtualizar: 3 });
    }
}
