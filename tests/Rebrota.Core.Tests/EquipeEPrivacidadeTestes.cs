using Dapper;
using Npgsql;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;

namespace Rebrota.Core.Tests;

/// <summary>Equipe da fazenda (gerente, vaqueiro) e privacidade (limpeza dos acessos, exportação, aceite do termo).</summary>
public sealed class EquipeEPrivacidadeTestes(BancoDeTeste banco) : IClassFixture<BancoDeTeste>
{
    [Fact]
    public void Fazenda_PapelDaEquipe()
    {
        var (dono, gerente, vaqueiro, outro) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var f = new Fazenda { UsuarioId = dono, Equipe = $"{gerente}:gerente;{vaqueiro}:vaqueiro" };
        Assert.Equal((PapelEquipe?)PapelEquipe.Gerente, f.PapelDe(gerente));
        Assert.Equal((PapelEquipe?)PapelEquipe.Vaqueiro, f.PapelDe(vaqueiro));
        Assert.Null(f.PapelDe(outro));
        Assert.Null(f.PapelDe(dono));
        Assert.True(f.EhDaFazenda(dono) && f.EhDaFazenda(vaqueiro));
        Assert.False(f.EhDaFazenda(outro));
        Assert.False(new Fazenda { UsuarioId = dono }.EhDaFazenda(outro));
    }

    private static async Task<Guid> UsuarioAsync(NpgsqlConnection c, string perfil = "produtor", bool suporte = false) =>
        await LiberacaoDoSuporte.ComAsync(c, suporte, t => c.ExecuteScalarAsync<Guid>("INSERT INTO usuario (nome, login, senha_hash, perfil, suporte) VALUES ('Pessoa', @login, 'x', @perfil, @suporte) RETURNING id",
            new { login = Guid.NewGuid().ToString("N"), perfil, suporte }, t));

    [FatoComBanco]
    public async Task Equipe_VeAFazenda_PapelPeloLoteOuAnimal_ENaoAceitaDonoNemAdmin()
    {
        await using var c = await banco.Fabrica.AbrirAsync();
        var (dono, vaqueiro, admin) = (await UsuarioAsync(c), await UsuarioAsync(c), await UsuarioAsync(c, "admin"));
        var fazenda = await c.ExecuteScalarAsync<Guid>("INSERT INTO fazenda (nome, municipio, uf, usuario_id) VALUES ('Campo', 'Capela', 'BA', @dono) RETURNING id", new { dono });
        var lote = await c.ExecuteScalarAsync<Guid>("INSERT INTO lote (fazenda_id, nome, categoria, quantidade) VALUES (@fazenda, 'Vacas', 'vaca', 5) RETURNING id", new { fazenda });
        var equipe = new RepositorioEquipe(banco.Fabrica);
        var fazendas = new RepositorioFazendas(banco.Fabrica);

        Assert.Empty(await fazendas.ListarAsync(vaqueiro));
        Assert.True(await equipe.AdicionarAsync(fazenda, vaqueiro, PapelEquipe.Vaqueiro, dono));
        Assert.False(await equipe.AdicionarAsync(fazenda, vaqueiro, PapelEquipe.Gerente, dono));
        var vista = Assert.Single(await fazendas.ListarAsync(vaqueiro));
        Assert.Equal((PapelEquipe?)PapelEquipe.Vaqueiro, vista.PapelDe(vaqueiro));
        Assert.Equal((PapelEquipe?)PapelEquipe.Vaqueiro, await equipe.PapelAsync(vaqueiro, lote));
        Assert.Equal((PapelEquipe?)PapelEquipe.Vaqueiro, await equipe.PapelAsync(vaqueiro, fazenda));
        Assert.Null(await equipe.PapelAsync(dono, fazenda));
        // O dono e o administrador não entram na equipe
        await Assert.ThrowsAsync<PostgresException>(() => equipe.AdicionarAsync(fazenda, dono, PapelEquipe.Gerente, dono));
        await Assert.ThrowsAsync<PostgresException>(() => equipe.AdicionarAsync(fazenda, admin, PapelEquipe.Gerente, dono));

        var membro = Assert.Single(await equipe.ListarAsync(fazenda));
        Assert.True(await equipe.RemoverAsync(fazenda, membro.Id, dono));
        Assert.Empty(await fazendas.ListarAsync(vaqueiro));
        Assert.Null(await equipe.PapelAsync(vaqueiro, lote));
        // Depois de sair, pode voltar com outro papel
        Assert.True(await equipe.AdicionarAsync(fazenda, vaqueiro, PapelEquipe.Gerente, dono));
    }

    [FatoComBanco]
    public async Task Vinculos_MostramDonoEEquipe_EQuemNaoTemFazenda()
    {
        await using var c = await banco.Fabrica.AbrirAsync();
        var (dono, gerente, semFazenda) = (await UsuarioAsync(c), await UsuarioAsync(c), await UsuarioAsync(c));
        var fazenda = await c.ExecuteScalarAsync<Guid>("INSERT INTO fazenda (nome, municipio, uf, usuario_id) VALUES ('Formoso', 'Capela', 'BA', @dono) RETURNING id", new { dono });
        var equipe = new RepositorioEquipe(banco.Fabrica);
        var fazendas = new RepositorioFazendas(banco.Fabrica);
        Assert.True(await equipe.AdicionarAsync(fazenda, gerente, PapelEquipe.Gerente, dono));

        var vinculos = (await fazendas.VinculosAsync()).ToLookup(v => v.UsuarioId);
        Assert.Equal(new VinculoComFazenda(dono, fazenda, "Formoso", null), Assert.Single(vinculos[dono]));
        Assert.Equal(new VinculoComFazenda(gerente, fazenda, "Formoso", PapelEquipe.Gerente), Assert.Single(vinculos[gerente]));
        Assert.Empty(vinculos[semFazenda]);
        // Quem sai da equipe deixa de aparecer
        var membro = Assert.Single(await equipe.ListarAsync(fazenda));
        Assert.True(await equipe.RemoverAsync(fazenda, membro.Id, dono));
        Assert.DoesNotContain(await fazendas.VinculosAsync(), v => v.UsuarioId == gerente);

        Assert.True(await fazendas.EhDonoAsync(dono, fazenda));
        Assert.False(await fazendas.EhDonoAsync(gerente, fazenda));
    }

    [FatoComBanco]
    public async Task FazendasDoUsuario_MostramDonoEPapel_ETrocaDePapelGuardaOAntes()
    {
        await using var c = await banco.Fabrica.AbrirAsync();
        var (dono, outroDono, pessoa, suporte) = (await UsuarioAsync(c), await UsuarioAsync(c), await UsuarioAsync(c), await UsuarioAsync(c, "admin", suporte: true));
        var propria = await c.ExecuteScalarAsync<Guid>("INSERT INTO fazenda (nome, municipio, uf, usuario_id) VALUES ('Sossego', 'Capela', 'BA', @pessoa) RETURNING id", new { pessoa });
        var fazenda = await c.ExecuteScalarAsync<Guid>("INSERT INTO fazenda (nome, municipio, uf, usuario_id) VALUES ('Boa Vista', 'Capela', 'BA', @dono) RETURNING id", new { dono });
        var outra = await c.ExecuteScalarAsync<Guid>("INSERT INTO fazenda (nome, municipio, uf, usuario_id) VALUES ('Aroeira', 'Capela', 'BA', @outroDono) RETURNING id", new { outroDono });
        var equipe = new RepositorioEquipe(banco.Fabrica);
        Assert.True(await equipe.AdicionarAsync(fazenda, pessoa, PapelEquipe.Vaqueiro, dono));
        Assert.True(await equipe.AdicionarAsync(outra, pessoa, PapelEquipe.Gerente, outroDono));

        // A dele primeiro, depois as da equipe por nome
        var vinculos = await equipe.FazendasDoUsuarioAsync(pessoa);
        Assert.Equal([propria, outra, fazenda], vinculos.Select(v => v.FazendaId));
        Assert.True(vinculos[0].Dono);
        Assert.Null(vinculos[0].Papel);
        var vaqueiro = vinculos[2];
        Assert.Equal((PapelEquipe?)PapelEquipe.Vaqueiro, vaqueiro.Papel);
        Assert.NotNull(vaqueiro.Desde);

        // Trocar o papel: a linha antiga sai (com quem tirou) e entra outra; o mesmo papel não muda nada
        Assert.False(await equipe.TrocarPapelAsync(vaqueiro.AcessoId!.Value, PapelEquipe.Vaqueiro, suporte));
        Assert.True(await equipe.TrocarPapelAsync(vaqueiro.AcessoId.Value, PapelEquipe.Gerente, suporte));
        Assert.False(await equipe.TrocarPapelAsync(vaqueiro.AcessoId.Value, PapelEquipe.Vaqueiro, suporte));
        Assert.Equal((PapelEquipe?)PapelEquipe.Gerente, await equipe.PapelAsync(pessoa, fazenda));
        var historico = (await c.QueryAsync<(string Papel, Guid? RemovidoPor)>(
            "SELECT papel, removido_por FROM fazenda_acesso WHERE fazenda_id = @fazenda AND usuario_id = @pessoa ORDER BY id", new { fazenda, pessoa })).ToList();
        Assert.Equal([("vaqueiro", (Guid?)suporte), ("gerente", (Guid?)null)], historico);
        Assert.Equal(3, (await equipe.FazendasDoUsuarioAsync(pessoa)).Count);
        Assert.Empty(await equipe.FazendasDoUsuarioAsync(suporte));
    }

    [FatoComBanco]
    public async Task Privacidade_LimpaSoAcessosVelhos_ExportaEGuardaOAceite()
    {
        await using var c = await banco.Fabrica.AbrirAsync();
        var dono = await UsuarioAsync(c);
        await c.ExecuteAsync("""
            INSERT INTO acesso (quando, usuario_id, login, resultado, ip) VALUES
              (now() - interval '7 months', @dono, 'x', 'entrou', '10.0.0.1'), (now() - interval '1 month', @dono, 'x', 'entrou', '10.0.0.2')
            """, new { dono });
        var privacidade = new RepositorioPrivacidade(banco.Fabrica);
        Assert.True(await privacidade.LimparAcessosAntigosAsync() >= 1);
        Assert.Equal(["10.0.0.2"], await c.QueryAsync<string>("SELECT ip FROM acesso WHERE usuario_id = @dono", new { dono }));
        // Fora da função, a trava continua
        await Assert.ThrowsAsync<PostgresException>(() => c.ExecuteAsync("DELETE FROM acesso WHERE usuario_id = @dono", new { dono }));

        var fazenda = await c.ExecuteScalarAsync<Guid>("INSERT INTO fazenda (nome, municipio, uf, usuario_id) VALUES ('Campo', 'Capela', 'BA', @dono) RETURNING id", new { dono });
        await c.ExecuteAsync("INSERT INTO lote (fazenda_id, nome, categoria, quantidade) VALUES (@fazenda, 'Vacas', 'vaca', 5)", new { fazenda });
        var json = await privacidade.ExportarAsync(fazenda);
        Assert.Contains("\"Vacas\"", json);
        Assert.Contains("\"pesagens_dos_lotes\"", json);
        Assert.DoesNotContain("\"geom\"", json);

        Assert.False(await privacidade.AceitouAsync(dono, "2026-11"));
        await privacidade.AceitarAsync(dono, "2026-11");
        await privacidade.AceitarAsync(dono, "2026-11");
        Assert.True(await privacidade.AceitouAsync(dono, "2026-11"));
        Assert.False(await privacidade.AceitouAsync(dono, "2027-01"));
    }
}
