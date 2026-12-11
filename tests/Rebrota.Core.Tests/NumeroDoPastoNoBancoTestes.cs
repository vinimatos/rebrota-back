using Dapper;
using Npgsql;

namespace Rebrota.Core.Tests;

/// <summary>Número fixo de cada pasto (gatilho area_numerar): o menor livre, herdado na divisão e na junção.</summary>
public sealed class NumeroDoPastoNoBancoTestes(BancoDeTeste banco) : IClassFixture<BancoDeTeste>
{
    private int _desenhos;

    // Cada área num lugar (o banco não deixa uma área ativa por cima de outra)
    private Task<Guid> AreaAsync(NpgsqlConnection c, Guid fazenda, string nome, string tipo = "pasto")
    {
        var x = -40 - 0.02 * _desenhos++;
        return c.ExecuteScalarAsync<Guid>("""
            INSERT INTO area (fazenda_id, nome, nome_original, tipo, geom)
            VALUES (@fazenda, @nome, @nome, @tipo, ST_Multi(ST_MakeEnvelope(@x, -10.01, @x + 0.01, -10, 4674)))
            RETURNING id
            """, new { fazenda, nome, tipo, x });
    }

    private static Task<int?> NumeroAsync(NpgsqlConnection c, Guid area) =>
        c.ExecuteScalarAsync<int?>("SELECT numero FROM area WHERE id = @area", new { area });

    [FatoComBanco]
    public async Task Numero_MenorLivre_HerdadoAoDividirEJuntar_VoltaAoDesfazer()
    {
        await using var c = await banco.Fabrica.AbrirAsync();
        var dono = await c.ExecuteScalarAsync<Guid>("INSERT INTO usuario (nome, login, senha_hash, perfil) VALUES ('Pessoa', @login, 'x', 'produtor') RETURNING id",
            new { login = Guid.NewGuid().ToString("N") });
        var fazenda = await c.ExecuteScalarAsync<Guid>("INSERT INTO fazenda (nome, municipio, uf, usuario_id) VALUES ('Campo', 'Capela', 'BA', @dono) RETURNING id", new { dono });
        var (a, b, d) = (await AreaAsync(c, fazenda, "Baixa"), await AreaAsync(c, fazenda, "Alto"), await AreaAsync(c, fazenda, "Manga"));
        var represa = await AreaAsync(c, fazenda, "Represa", "represa");
        Assert.Equal(1, await NumeroAsync(c, a));
        Assert.Equal(2, await NumeroAsync(c, b));
        Assert.Equal(3, await NumeroAsync(c, d));
        Assert.Null(await NumeroAsync(c, represa));

        // Dividir o 2: a área sai antes de as partes entrarem; a primeira parte fica com o 2, a segunda com o 4
        await c.ExecuteAsync("UPDATE area SET ativa = false WHERE id = @b", new { b });
        var (parte1, parte2) = (await AreaAsync(c, fazenda, "Alto 1"), await AreaAsync(c, fazenda, "Alto 2"));
        Assert.Equal(2, await NumeroAsync(c, parte1));
        Assert.Equal(4, await NumeroAsync(c, parte2));
        // A área desativada guarda o número
        Assert.Equal(2, await NumeroAsync(c, b));

        // Desfazer: as partes saem e a área volta com o 2
        await c.ExecuteAsync("UPDATE area SET ativa = false WHERE id IN (@parte1, @parte2)", new { parte1, parte2 });
        await c.ExecuteAsync("UPDATE area SET ativa = true WHERE id = @b", new { b });
        Assert.Equal(2, await NumeroAsync(c, b));

        // Juntar o 1 e o 3: o pasto novo fica com o 1
        await c.ExecuteAsync("UPDATE area SET ativa = false WHERE id IN (@a, @d)", new { a, d });
        var junto = await AreaAsync(c, fazenda, "Baixa e Manga");
        Assert.Equal(1, await NumeroAsync(c, junto));

        // Reativar uma área cujo número já foi pego: ganha o menor livre
        await c.ExecuteAsync("UPDATE area SET ativa = true WHERE id = @a", new { a });
        Assert.Equal(3, await NumeroAsync(c, a));
        Assert.Equal(0, await c.ExecuteScalarAsync<int>("""
            SELECT count(*)::int FROM (SELECT numero FROM area WHERE fazenda_id = @fazenda AND ativa AND numero IS NOT NULL GROUP BY numero HAVING count(*) > 1) x
            """, new { fazenda }));
    }
}
