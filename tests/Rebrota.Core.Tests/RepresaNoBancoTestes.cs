using Dapper;
using Rebrota.Core.Dados;
using Rebrota.Core.Servicos;
using Rebrota.Core.Dominio;

namespace Rebrota.Core.Tests;

/// <summary>Represa achada pelo script fora do desenho da fazenda (com --margem) entra desativada.</summary>
public sealed class RepresaNoBancoTestes(BancoDeTeste banco) : IClassFixture<BancoDeTeste>
{
    [FatoComBanco]
    public async Task ImportarRepresas_ForaDaFazenda_EntraDesativada()
    {
        await using var c = await banco.Fabrica.AbrirAsync();
        var usuario = await c.ExecuteScalarAsync<Guid>(
            "INSERT INTO usuario (nome, login, senha_hash, perfil) VALUES ('Cássio', @login, 'x', 'produtor') RETURNING id", new { login = Guid.NewGuid().ToString("N") });
        var fazenda = await c.ExecuteScalarAsync<Guid>("""
            INSERT INTO fazenda (nome, municipio, uf, usuario_id, geom)
            VALUES ('Campo Formoso', 'Jacobina', 'BA', @usuario, ST_GeomFromText('MULTIPOLYGON(((-41.71 -12.51,-41.69 -12.51,-41.69 -12.49,-41.71 -12.49,-41.71 -12.51)))', 4674))
            RETURNING id
            """, new { usuario });
        var repositorio = new RepositorioAgua(banco.Fabrica);
        RepresaDoScript[] represas =
        [
            new("represa_1", 3000, "POLYGON((-41.700 -12.500,-41.699 -12.500,-41.699 -12.499,-41.700 -12.499,-41.700 -12.500))"),
            // Uns 1,1 km ao norte da cerca
            new("represa_fora_1", 3100, "POLYGON((-41.700 -12.480,-41.699 -12.480,-41.699 -12.479,-41.700 -12.479,-41.700 -12.480))"),
        ];

        var (novas, atualizadas, fora) = await repositorio.ImportarRepresasAsync(fazenda, represas);

        Assert.Equal((2, 0), (novas, atualizadas));
        Assert.Equal(["Represa fora 1"], fora);
        var ativas = (await c.QueryAsync<(string, bool)>("SELECT nome_original, ativa FROM area WHERE fazenda_id = @fazenda ORDER BY nome_original", new { fazenda })).ToList();
        Assert.Equal([("represa_1", true), ("represa_fora_1", false)], ativas);

        // O administrador ativou (o gado bebe lá): mandar o arquivo de novo não desativa
        await c.ExecuteAsync("UPDATE area SET ativa = true WHERE fazenda_id = @fazenda AND nome_original = 'represa_fora_1'", new { fazenda });
        var deNovo = await repositorio.ImportarRepresasAsync(fazenda, represas);
        Assert.Equal((0, 2), (deNovo.Novas, deNovo.Atualizadas));
        Assert.Empty(deNovo.Fora);
        Assert.True(await c.ExecuteScalarAsync<bool>("SELECT ativa FROM area WHERE fazenda_id = @fazenda AND nome_original = 'represa_fora_1'", new { fazenda }));
    }

    /// <summary>
    /// Represa do produtor: a de fora da cerca não entra nas listas do produtor; a de dentro da fazenda entra, mesmo fora de
    /// um pasto; a de fora nunca vale como água de lote (o lote ligado a ela de antes fica sem água, o vínculo fica no
    /// banco). A área técnica vê todas.
    /// </summary>
    [FatoComBanco]
    public async Task RepresaDoProdutor_SoAsQueTocamAFazenda_ENuncaAguaDeLoteDeFora()
    {
        await using var c = await banco.Fabrica.AbrirAsync();
        var usuario = await c.ExecuteScalarAsync<Guid>(
            "INSERT INTO usuario (nome, login, senha_hash, perfil) VALUES ('Cássio', @login, 'x', 'produtor') RETURNING id", new { login = Guid.NewGuid().ToString("N") });
        var fazenda = await c.ExecuteScalarAsync<Guid>("""
            INSERT INTO fazenda (nome, municipio, uf, usuario_id, geom)
            VALUES ('Campo Formoso', 'Jacobina', 'BA', @usuario, ST_GeomFromText('MULTIPOLYGON(((-41.71 -12.51,-41.69 -12.51,-41.69 -12.49,-41.71 -12.49,-41.71 -12.51)))', 4674))
            RETURNING id
            """, new { usuario });
        // Um pasto só na metade oeste: a leste fica uma faixa da fazenda sem pasto
        await c.ExecuteAsync("""
            INSERT INTO area (fazenda_id, nome, nome_original, tipo, geom)
            VALUES (@fazenda, 'Pasto Grande', 'pasto_grande', 'pasto', ST_GeomFromText('MULTIPOLYGON(((-41.71 -12.51,-41.70 -12.51,-41.70 -12.49,-41.71 -12.49,-41.71 -12.51)))', 4674))
            """, new { fazenda });
        async Task<Guid> Represa(string nome, string wkt) => await c.ExecuteScalarAsync<Guid>("""
            INSERT INTO area (fazenda_id, nome, nome_original, tipo, geom)
            VALUES (@fazenda, @nome, @nome, 'represa', ST_GeomFromText(@wkt, 4674)) RETURNING id
            """, new { fazenda, nome, wkt });
        var noPasto = await Represa("Açude", "MULTIPOLYGON(((-41.706 -12.506,-41.704 -12.506,-41.704 -12.504,-41.706 -12.504,-41.706 -12.506)))");
        var foraDoPasto = await Represa("Barreiro da estrada", "MULTIPOLYGON(((-41.692 -12.501,-41.691 -12.501,-41.691 -12.500,-41.692 -12.500,-41.692 -12.501)))");
        // Uns 900 m ao norte da cerca, ativa (como a "Represa 1" do relato)
        var foraDaCerca = await Represa("Represa 1", "MULTIPOLYGON(((-41.700 -12.482,-41.699 -12.482,-41.699 -12.481,-41.700 -12.481,-41.700 -12.482)))");
        var areas = new RepositorioAreas(banco.Fabrica);

        var doProdutor = (await areas.ListarDoProdutorAsync(fazenda)).Where(a => a.Tipo == Dominio.TipoArea.Represa).Select(a => a.Id).ToHashSet();
        Assert.Equal(new HashSet<Guid> { noPasto, foraDoPasto }, doProdutor);
        // O pasto continua
        Assert.Contains((await areas.ListarDoProdutorAsync(fazenda)), a => a.Nome == "Pasto Grande");
        // A área técnica continua vendo todas
        Assert.Contains(foraDaCerca, (await areas.ListarDaFazendaAsync(fazenda, soAtivas: true)).Select(a => a.Id));

        // Um lote ligado a ela antes (principal e reserva): ela continua fora da lista, e o lote lê como sem represa
        var lote = await c.ExecuteScalarAsync<Guid>("""
            INSERT INTO lote (fazenda_id, nome, categoria, quantidade, represa_id) VALUES (@fazenda, 'Garrotes', 'garrote', 20, @foraDaCerca) RETURNING id
            """, new { fazenda, foraDaCerca });
        Assert.DoesNotContain(foraDaCerca, (await areas.ListarDoProdutorAsync(fazenda)).Select(a => a.Id));
        var agua = new RepositorioAgua(banco.Fabrica);
        var doLote = await agua.AguaDoLoteAsync(fazenda, lote);
        Assert.Null(doLote!.Principal.Represa);
        Assert.Null(doLote.PrincipalNome);
        Assert.Null((await agua.LotesComFonteAsync(fazenda)).Single(l => l.Lote.Id == lote).RepresaId);
        // A ligação fica no banco (nada se apaga); só não conta
        Assert.Equal(foraDaCerca, await c.ExecuteScalarAsync<Guid?>("SELECT represa_id FROM lote WHERE id = @lote", new { lote }));
        // E não dá para escolher a de fora como água do lote (nem como reserva); a de dentro, sim
        Assert.False(await agua.DefinirAguaDoLoteAsync(fazenda, lote, new FonteDoLote(foraDaCerca, null), new FonteDoLote(null, null)));
        Assert.False(await agua.DefinirAguaDoLoteAsync(fazenda, lote, new FonteDoLote(noPasto, null), new FonteDoLote(foraDaCerca, null)));
        Assert.True(await agua.DefinirAguaDoLoteAsync(fazenda, lote, new FonteDoLote(noPasto, null), new FonteDoLote(foraDoPasto, null)));
        Assert.Equal(noPasto, (await agua.AguaDoLoteAsync(fazenda, lote))!.Principal.Represa);
    }

    /// <summary>
    /// O produtor tira da lista a represa que não é represa: some das listas, o lote que bebia nela pede a água, nada se
    /// apaga, fica quem e quando; volta com tudo. A de fora da cerca, a já desligada pela área técnica e o pasto não entram.
    /// </summary>
    [FatoComBanco]
    public async Task TirarDaLista_SoSaiDaLista_ComQuemEQuando_EVoltaComTudo()
    {
        await using var c = await banco.Fabrica.AbrirAsync();
        var usuario = await c.ExecuteScalarAsync<Guid>(
            "INSERT INTO usuario (nome, login, senha_hash, perfil) VALUES ('Cássio', @login, 'x', 'produtor') RETURNING id", new { login = Guid.NewGuid().ToString("N") });
        var fazenda = await c.ExecuteScalarAsync<Guid>("""
            INSERT INTO fazenda (nome, municipio, uf, usuario_id, geom)
            VALUES ('Campo Formoso', 'Jacobina', 'BA', @usuario, ST_GeomFromText('MULTIPOLYGON(((-41.71 -12.51,-41.69 -12.51,-41.69 -12.49,-41.71 -12.49,-41.71 -12.51)))', 4674))
            RETURNING id
            """, new { usuario });
        var pasto = await c.ExecuteScalarAsync<Guid>("""
            INSERT INTO area (fazenda_id, nome, nome_original, tipo, geom)
            VALUES (@fazenda, 'Pasto Grande', 'pasto_grande', 'pasto', ST_GeomFromText('MULTIPOLYGON(((-41.71 -12.51,-41.70 -12.51,-41.70 -12.49,-41.71 -12.49,-41.71 -12.51)))', 4674))
            RETURNING id
            """, new { fazenda });
        async Task<Guid> Represa(string nome, string wkt, bool ativa = true) => await c.ExecuteScalarAsync<Guid>("""
            INSERT INTO area (fazenda_id, nome, nome_original, tipo, geom, ativa)
            VALUES (@fazenda, @nome, @nome, 'represa', ST_GeomFromText(@wkt, 4674), @ativa) RETURNING id
            """, new { fazenda, nome, wkt, ativa });
        var baixada = await Represa("Baixada", "MULTIPOLYGON(((-41.706 -12.506,-41.704 -12.506,-41.704 -12.504,-41.706 -12.504,-41.706 -12.506)))");
        var foraDaCerca = await Represa("Represa 1", "MULTIPOLYGON(((-41.700 -12.482,-41.699 -12.482,-41.699 -12.481,-41.700 -12.481,-41.700 -12.482)))");
        var desligada = await Represa("Lagoa velha", "MULTIPOLYGON(((-41.708 -12.508,-41.707 -12.508,-41.707 -12.507,-41.708 -12.507,-41.708 -12.508)))", ativa: false);
        await c.ExecuteAsync("UPDATE area SET profundidade_m = 2, profundidade_informada_em = now() WHERE id = @baixada", new { baixada });
        var lote = await c.ExecuteScalarAsync<Guid>(
            "INSERT INTO lote (fazenda_id, nome, categoria, quantidade, represa_id) VALUES (@fazenda, 'Garrotes', 'garrote', 20, @baixada) RETURNING id", new { fazenda, baixada });
        var areas = new RepositorioAreas(banco.Fabrica);
        var agua = new RepositorioAgua(banco.Fabrica);

        Assert.True(await agua.TirarDaListaAsync(fazenda, baixada, usuario));
        // Sai das listas do produtor; o lote pede a água; nada se apaga
        Assert.DoesNotContain(baixada, (await areas.ListarDoProdutorAsync(fazenda)).Select(a => a.Id));
        Assert.Null((await agua.AguaDoLoteAsync(fazenda, lote))!.Principal.Represa);
        var (represaDoLote, profundidade, quem) = await c.QuerySingleAsync<(Guid?, decimal?, Guid?)>(
            "SELECT l.represa_id, a.profundidade_m, a.tirada_por FROM lote l, area a WHERE l.id = @lote AND a.id = @baixada", new { lote, baixada });
        Assert.Equal((baixada, 2m, usuario), (represaDoLote, profundidade, quem));
        var tirada = Assert.Single(await agua.TiradasAsync(fazenda));
        Assert.Equal((baixada, "Baixada", "Cássio"), (tirada.Id, tirada.Nome, tirada.Quem));
        // Duas vezes não tira de novo
        Assert.False(await agua.TirarDaListaAsync(fazenda, baixada, usuario));

        // A de fora da cerca, a desligada pela área técnica e o pasto: nada
        Assert.False(await agua.TirarDaListaAsync(fazenda, foraDaCerca, usuario));
        Assert.False(await agua.TirarDaListaAsync(fazenda, pasto, usuario));
        Assert.False(await agua.VoltarParaListaAsync(fazenda, desligada));
        // O banco também recusa "tirada" num pasto ou numa represa na lista
        await Assert.ThrowsAsync<Npgsql.PostgresException>(() => c.ExecuteAsync(
            "UPDATE area SET ativa = false, tirada_em = now(), tirada_por = @usuario WHERE id = @pasto", new { usuario, pasto }));
        await Assert.ThrowsAsync<Npgsql.PostgresException>(() => c.ExecuteAsync(
            "UPDATE area SET tirada_em = now(), tirada_por = @usuario WHERE id = @foraDaCerca", new { usuario, foraDaCerca }));

        // Volta com tudo: na lista, o lote bebe nela de novo e o quem/quando sai
        Assert.True(await agua.VoltarParaListaAsync(fazenda, baixada));
        Assert.Contains(baixada, (await areas.ListarDoProdutorAsync(fazenda)).Select(a => a.Id));
        Assert.Equal(baixada, (await agua.AguaDoLoteAsync(fazenda, lote))!.Principal.Represa);
        Assert.Empty(await agua.TiradasAsync(fazenda));
        Assert.Null(await c.ExecuteScalarAsync<DateTime?>("SELECT tirada_em FROM area WHERE id = @baixada", new { baixada }));
    }
}
