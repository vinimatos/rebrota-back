using Dapper;
using Npgsql;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Tests;

/// <summary>
/// Avisos do mercado no banco: o pedido é de cada pessoa (só o dono e o gerente), não se apaga e para com a data; o aviso
/// no sino só a pessoa vê; o preço guardado de cada lote.
/// </summary>
public sealed class AvisosDoMercadoNoBancoTestes(BancoDeTeste banco) : IClassFixture<BancoDeTeste>
{
    private static readonly DateOnly Hoje = new(2026, 12, 8);

    private static async Task<Guid> UsuarioAsync(NpgsqlConnection c) =>
        await c.ExecuteScalarAsync<Guid>("INSERT INTO usuario (nome, login, senha_hash, perfil) VALUES ('Pessoa', @login, 'x', 'produtor') RETURNING id",
            new { login = Guid.NewGuid().ToString("N") });

    private static NovaNotificacao Aviso(Guid pessoa, string chave) =>
        new(TipoNotificacao.Mercado, chave, Hoje, "A arroba subiu: o lote Represa vai dar mais", "...", "/fazenda/x/mercado", pessoa);

    [FatoComBanco]
    public async Task Pedido_SoDonoEGerente_NaoRepete_ParaComAData_ENaoSeApaga()
    {
        await using var c = await banco.Fabrica.AbrirAsync();
        var (dono, gerente, vaqueiro, outro) = (await UsuarioAsync(c), await UsuarioAsync(c), await UsuarioAsync(c), await UsuarioAsync(c));
        var fazenda = await c.ExecuteScalarAsync<Guid>("INSERT INTO fazenda (nome, municipio, uf, usuario_id) VALUES ('Campo', 'Capela', 'BA', @dono) RETURNING id", new { dono });
        var equipe = new RepositorioEquipe(banco.Fabrica);
        await equipe.AdicionarAsync(fazenda, gerente, PapelEquipe.Gerente, dono);
        await equipe.AdicionarAsync(fazenda, vaqueiro, PapelEquipe.Vaqueiro, dono);
        var avisos = new RepositorioAvisosDoMercado(banco.Fabrica);

        Assert.True(await avisos.PedirAsync(fazenda, dono));
        Assert.False(await avisos.PedirAsync(fazenda, dono));
        Assert.True(await avisos.PedirAsync(fazenda, gerente));
        // O vaqueiro não vê dinheiro; quem não é da fazenda, menos ainda
        Assert.False(await avisos.PedirAsync(fazenda, vaqueiro));
        Assert.False(await avisos.PedirAsync(fazenda, outro));
        Assert.NotNull(await avisos.PedidoEmAsync(fazenda, dono));
        Assert.Null(await avisos.PedidoEmAsync(fazenda, vaqueiro));
        Assert.Equal([dono, gerente], await avisos.DestinatariosAsync(fazenda));
        Assert.Contains(fazenda, await avisos.FazendasAsync());

        Assert.True(await avisos.PararAsync(fazenda, gerente));
        Assert.False(await avisos.PararAsync(fazenda, gerente));
        Assert.Equal([dono], await avisos.DestinatariosAsync(fazenda));
        // Pode voltar a pedir: um pedido novo, o parado fica
        Assert.True(await avisos.PedirAsync(fazenda, gerente));
        Assert.Equal(3, await c.ExecuteScalarAsync<int>("SELECT count(*) FROM mercado_aviso_pedido WHERE fazenda_id = @fazenda", new { fazenda }));

        // O pedido não se apaga nem volta a valer depois de parado
        await Assert.ThrowsAsync<PostgresException>(() => c.ExecuteAsync("DELETE FROM mercado_aviso_pedido WHERE usuario_id = @dono", new { dono }));
        await Assert.ThrowsAsync<PostgresException>(() =>
            c.ExecuteAsync("UPDATE mercado_aviso_pedido SET parado_em = NULL WHERE usuario_id = @gerente AND parado_em IS NOT NULL", new { gerente }));

        // O gerente que vira vaqueiro (ou sai) para de receber sem precisar parar
        await c.ExecuteAsync("UPDATE fazenda_acesso SET papel = 'vaqueiro' WHERE usuario_id = @gerente", new { gerente });
        Assert.Equal([dono], await avisos.DestinatariosAsync(fazenda));
        Assert.Null(await avisos.PedidoEmAsync(fazenda, gerente));
    }

    [FatoComBanco]
    public async Task AvisoNoSino_SoAPessoaVe_EnquantoForDonoOuGerente()
    {
        await using var c = await banco.Fabrica.AbrirAsync();
        var (dono, gerente, vaqueiro) = (await UsuarioAsync(c), await UsuarioAsync(c), await UsuarioAsync(c));
        var fazenda = await c.ExecuteScalarAsync<Guid>("INSERT INTO fazenda (nome, municipio, uf, usuario_id) VALUES ('Campo', 'Capela', 'BA', @dono) RETURNING id", new { dono });
        var equipe = new RepositorioEquipe(banco.Fabrica);
        await equipe.AdicionarAsync(fazenda, gerente, PapelEquipe.Gerente, dono);
        await equipe.AdicionarAsync(fazenda, vaqueiro, PapelEquipe.Vaqueiro, dono);
        var notificacoes = new RepositorioNotificacoes(banco.Fabrica);

        Assert.Equal(2, await notificacoes.GravarAsync(fazenda, [Aviso(dono, "mercado:a"), Aviso(gerente, "mercado:b")]));
        Assert.Equal(1, await notificacoes.NaoLidasAsync(dono));
        Assert.Equal(TipoNotificacao.Mercado, Assert.Single(await notificacoes.DoUsuarioAsync(dono)).Tipo);
        Assert.Equal(1, await notificacoes.NaoLidasAsync(gerente));
        Assert.Equal(0, await notificacoes.NaoLidasAsync(vaqueiro));
        // A do outro não abre
        var doGerente = Assert.Single(await notificacoes.DoUsuarioAsync(gerente)).Id;
        Assert.False((await notificacoes.AbrirAsync(doGerente, dono)).Existe);

        // Virou vaqueiro: o aviso de dinheiro some do sino dele
        await c.ExecuteAsync("UPDATE fazenda_acesso SET papel = 'vaqueiro' WHERE usuario_id = @gerente", new { gerente });
        Assert.Equal(0, await notificacoes.NaoLidasAsync(gerente));

        // O aviso do mercado é sempre de uma pessoa, e as outras notificações nunca
        await Assert.ThrowsAsync<PostgresException>(() => notificacoes.GravarAsync(fazenda, [Aviso(dono, "mercado:c") with { UsuarioId = null }]));
        await Assert.ThrowsAsync<PostgresException>(() =>
            notificacoes.GravarAsync(fazenda, [new(TipoNotificacao.FotoNova, "foto:x", Hoje, "Foto", "...", null, dono)]));
    }

    [FatoComBanco]
    public async Task PrecoGuardado_PrimeiraBase_Aviso_EPedidoNovoComecaDoZero()
    {
        await using var c = await banco.Fabrica.AbrirAsync();
        var dono = await UsuarioAsync(c);
        var fazenda = await c.ExecuteScalarAsync<Guid>("INSERT INTO fazenda (nome, municipio, uf, usuario_id) VALUES ('Campo', 'Capela', 'BA', @dono) RETURNING id", new { dono });
        var outra = await c.ExecuteScalarAsync<Guid>("INSERT INTO fazenda (nome, municipio, uf, usuario_id) VALUES ('Outra', 'Capela', 'BA', @dono) RETURNING id", new { dono });
        var lote = await c.ExecuteScalarAsync<Guid>("INSERT INTO lote (fazenda_id, nome, categoria, quantidade) VALUES (@fazenda, 'Represa', 'boi', 40) RETURNING id", new { fazenda });
        var daOutra = await c.ExecuteScalarAsync<Guid>("INSERT INTO lote (fazenda_id, nome, categoria, quantidade) VALUES (@outra, 'Baixa', 'boi', 10) RETURNING id", new { outra });
        var avisos = new RepositorioAvisosDoMercado(banco.Fabrica);

        // Lote de outra fazenda não entra
        await avisos.GravarRodadaAsync(fazenda, new([], [(lote, 300m), (daOutra, 300m)]), Hoje.AddDays(-10));
        var b = Assert.Single(await avisos.BasesAsync(fazenda)).Value;
        Assert.Equal(new BaseDoLote(lote, 300m, Hoje.AddDays(-10), null), b);

        await avisos.GravarRodadaAsync(fazenda, new([new(lote, "Represa", MotivoAvisoDoLote.PassouALucro, 300m, 320m, 20000m)], []), Hoje);
        Assert.Equal(new BaseDoLote(lote, 320m, Hoje, Hoje), (await avisos.BasesAsync(fazenda))[lote]);

        // Ninguém mais recebe e alguém volta a pedir: o preço guardado sai (compara com o de agora, não com o de meses atrás)
        Assert.True(await avisos.PedirAsync(fazenda, dono));
        Assert.Empty(await avisos.BasesAsync(fazenda));
    }
}
