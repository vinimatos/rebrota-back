using Dapper;
using Npgsql;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;

namespace Rebrota.Core.Tests;

/// <summary>
/// Avisos do estoque por e-mail no banco: o pedido é de cada pessoa da fazenda (a equipe toda: o estoque não é dinheiro),
/// não se apaga e para com a data; recebe só quem tem e-mail. O aviso no sino é da fazenda toda e a chave não repete.
/// </summary>
public sealed class AvisosDoEstoqueNoBancoTestes(BancoDeTeste banco) : IClassFixture<BancoDeTeste>
{
    private static async Task<Guid> UsuarioAsync(NpgsqlConnection c, string? email = null) =>
        await c.ExecuteScalarAsync<Guid>("""
            INSERT INTO usuario (nome, login, senha_hash, perfil, email) VALUES ('Pessoa', @login, 'x', 'produtor', @email) RETURNING id
            """, new { login = Guid.NewGuid().ToString("N"), email });

    [FatoComBanco]
    public async Task Pedido_DaEquipe_SoComEmail_ParaComAData_ENaoSeApaga()
    {
        await using var c = await banco.Fabrica.AbrirAsync();
        var (dono, vaqueiro, semEmail, outro) =
            (await UsuarioAsync(c, "dono@teste.com"), await UsuarioAsync(c, "vaqueiro@teste.com"), await UsuarioAsync(c), await UsuarioAsync(c, "o@teste.com"));
        var fazenda = await c.ExecuteScalarAsync<Guid>("INSERT INTO fazenda (nome, municipio, uf, usuario_id) VALUES ('Campo', 'Capela', 'BA', @dono) RETURNING id", new { dono });
        var equipe = new RepositorioEquipe(banco.Fabrica);
        await equipe.AdicionarAsync(fazenda, vaqueiro, PapelEquipe.Vaqueiro, dono);
        await equipe.AdicionarAsync(fazenda, semEmail, PapelEquipe.Gerente, dono);
        var avisos = new RepositorioAvisosDoEstoque(banco.Fabrica);

        Assert.True(await avisos.PedirAsync(fazenda, dono));
        Assert.False(await avisos.PedirAsync(fazenda, dono));
        Assert.True(await avisos.PedirAsync(fazenda, vaqueiro));
        Assert.True(await avisos.PedirAsync(fazenda, semEmail));
        Assert.False(await avisos.PedirAsync(fazenda, outro));
        Assert.True(await avisos.PediuAsync(fazenda, vaqueiro));
        Assert.False(await avisos.PediuAsync(fazenda, outro));
        // Sem e-mail na conta não há para onde mandar
        Assert.Equal(["dono@teste.com", "vaqueiro@teste.com"], (await avisos.DestinatariosAsync(fazenda)).Select(d => d.Email));

        Assert.True(await avisos.PararAsync(fazenda, vaqueiro));
        Assert.False(await avisos.PararAsync(fazenda, vaqueiro));
        Assert.Equal([dono], (await avisos.DestinatariosAsync(fazenda)).Select(d => d.UsuarioId));
        await Assert.ThrowsAsync<PostgresException>(() => c.ExecuteAsync("DELETE FROM estoque_aviso_email WHERE usuario_id = @dono", new { dono }));
        await Assert.ThrowsAsync<PostgresException>(() =>
            c.ExecuteAsync("UPDATE estoque_aviso_email SET parado_em = NULL WHERE usuario_id = @vaqueiro", new { vaqueiro }));

        // Quem sai da fazenda para de receber sem precisar parar
        Assert.True(await avisos.PedirAsync(fazenda, vaqueiro));
        await c.ExecuteAsync("UPDATE fazenda_acesso SET removido_em = now(), removido_por = @dono WHERE usuario_id = @vaqueiro", new { vaqueiro, dono });
        Assert.Equal([dono], (await avisos.DestinatariosAsync(fazenda)).Select(d => d.UsuarioId));

        // O aviso do sino é da fazenda toda; a mesma chave não entra duas vezes e só a nova volta para o e-mail
        var notificacoes = new RepositorioNotificacoes(banco.Fabrica);
        var aviso = new NovaNotificacao(TipoNotificacao.Estoque, "estoque:abc:15d:2026-11-01", new DateOnly(2026, 12, 13),
            "Boi Forte: o estoque acaba em cerca de 10 dias", "Deve ter cerca de 300 kg.", $"/fazenda/{fazenda}/estoque");
        Assert.Single(await notificacoes.GravarNovasAsync(fazenda, [aviso]));
        Assert.Empty(await notificacoes.GravarNovasAsync(fazenda, [aviso]));
        Assert.Contains(await notificacoes.DoUsuarioAsync(semEmail), n => n.Tipo == TipoNotificacao.Estoque && n.FazendaId == fazenda);
    }
}
