using Dapper;
using Npgsql;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;

namespace Rebrota.Core.Tests;

/// <summary>Notificações gravadas: sem repetir pela chave, quem vê (dono e equipe) e o "lida" de cada pessoa.</summary>
public sealed class NotificacoesNoBancoTestes(BancoDeTeste banco) : IClassFixture<BancoDeTeste>
{
    private static async Task<Guid> UsuarioAsync(NpgsqlConnection c, string perfil = "produtor") =>
        await c.ExecuteScalarAsync<Guid>("INSERT INTO usuario (nome, login, senha_hash, perfil) VALUES ('Pessoa', @login, 'x', @perfil) RETURNING id",
            new { login = Guid.NewGuid().ToString("N"), perfil });

    private static NovaNotificacao Foto(string chave) =>
        new(TipoNotificacao.FotoNova, chave, new(2026, 11, 20), "Foto nova do satélite: 20 de novembro", "Em 12 dias...", "/fazenda/x/pastos/mudou");

    [FatoComBanco]
    public async Task Notificacao_NaoRepete_VaiParaDonoEEquipe_ELidaEDeCadaUm()
    {
        await using var c = await banco.Fabrica.AbrirAsync();
        var (dono, vaqueiro, outro, admin) = (await UsuarioAsync(c), await UsuarioAsync(c), await UsuarioAsync(c), await UsuarioAsync(c, "admin"));
        var fazenda = await c.ExecuteScalarAsync<Guid>("INSERT INTO fazenda (nome, municipio, uf, usuario_id) VALUES ('Campo', 'Capela', 'BA', @dono) RETURNING id", new { dono });
        await new RepositorioEquipe(banco.Fabrica).AdicionarAsync(fazenda, vaqueiro, PapelEquipe.Vaqueiro, dono);
        var repositorio = new RepositorioNotificacoes(banco.Fabrica);

        Assert.Equal(2, await repositorio.GravarAsync(fazenda, [Foto("foto:2026-11-20"), Foto("descanso:2026-11-20")]));
        // A rodada seguinte não duplica
        Assert.Equal(0, await repositorio.GravarAsync(fazenda, [Foto("foto:2026-11-20")]));

        Assert.Equal(2, await repositorio.NaoLidasAsync(dono));
        Assert.Equal(2, await repositorio.NaoLidasAsync(vaqueiro));
        Assert.Equal(0, await repositorio.NaoLidasAsync(outro));
        // O administrador vê a fazenda, mas o sino é de quem é da fazenda
        Assert.Equal(0, await repositorio.NaoLidasAsync(admin));

        var lista = await repositorio.DoUsuarioAsync(dono);
        Assert.Equal("Campo", lista[0].FazendaNome);
        Assert.Equal(TipoNotificacao.FotoNova, lista[0].Tipo);
        var (existe, link) = await repositorio.AbrirAsync(lista[0].Id, dono);
        Assert.True(existe);
        Assert.Equal("/fazenda/x/pastos/mudou", link);
        Assert.Equal(1, await repositorio.NaoLidasAsync(dono));
        Assert.Equal(2, await repositorio.NaoLidasAsync(vaqueiro));
        // Quem não é da fazenda não abre (nem descobre que existe)
        Assert.False((await repositorio.AbrirAsync(lista[0].Id, outro)).Existe);

        await repositorio.MarcarTodasAsync(vaqueiro);
        Assert.Equal(0, await repositorio.NaoLidasAsync(vaqueiro));
        Assert.All(await repositorio.DoUsuarioAsync(vaqueiro), n => Assert.True(n.Lida));
        // Endereço de fora não entra
        await Assert.ThrowsAsync<PostgresException>(() => repositorio.GravarAsync(fazenda, [Foto("x") with { Link = "//golpe.com" }]));
    }

    [FatoComBanco]
    public async Task Sino_ContaAsNaoLidasEDizAMaisNovaQueAPessoaVe()
    {
        await using var c = await banco.Fabrica.AbrirAsync();
        var (dono, outro) = (await UsuarioAsync(c), await UsuarioAsync(c));
        var fazenda = await c.ExecuteScalarAsync<Guid>("INSERT INTO fazenda (nome, municipio, uf, usuario_id) VALUES ('Campo', 'Capela', 'BA', @dono) RETURNING id", new { dono });
        var repositorio = new RepositorioNotificacoes(banco.Fabrica);

        // Sem nenhuma: zero e sem a mais nova
        Assert.Equal(new SinoDaPessoa(0, null), await repositorio.SinoAsync(dono));

        await repositorio.GravarAsync(fazenda, [Foto("foto:2026-11-20"), Foto("descanso:2026-11-20")]);
        var maisNova = (await repositorio.DoUsuarioAsync(dono)).Max(n => n.Id);
        Assert.Equal(new SinoDaPessoa(2, maisNova), await repositorio.SinoAsync(dono));
        // Quem não é da fazenda não vê nem a mais nova
        Assert.Equal(new SinoDaPessoa(0, null), await repositorio.SinoAsync(outro));

        // Lida continua sendo a mais nova (o app só quer saber se chegou outra)
        await repositorio.MarcarTodasAsync(dono);
        Assert.Equal(new SinoDaPessoa(0, maisNova), await repositorio.SinoAsync(dono));

        await repositorio.GravarAsync(fazenda, [Foto("foto:2026-11-25")]);
        var sino = await repositorio.SinoAsync(dono);
        Assert.Equal(1, sino.NaoLidas);
        Assert.True(sino.Ultima > maisNova);
    }

    [FatoComBanco]
    public async Task Ocupacoes_TrazemOsLotesDosPastosComQuantidade()
    {
        await using var c = await banco.Fabrica.AbrirAsync();
        var dono = await UsuarioAsync(c);
        var fazenda = await c.ExecuteScalarAsync<Guid>("INSERT INTO fazenda (nome, municipio, uf, usuario_id) VALUES ('Campo', 'Capela', 'BA', @dono) RETURNING id", new { dono });
        var area = await c.ExecuteScalarAsync<Guid>("""
            INSERT INTO area (fazenda_id, nome, nome_original, tipo, geom) VALUES (@fazenda, 'Baixa', 'Baixa', 'pasto', ST_Multi(ST_GeomFromText('POLYGON((-40 -10,-40 -10.01,-40.01 -10.01,-40 -10))', 4674))) RETURNING id
            """, new { fazenda });
        var lote = await c.ExecuteScalarAsync<Guid>("INSERT INTO lote (fazenda_id, nome, categoria, quantidade) VALUES (@fazenda, 'Garrotes', 'garrote', 40) RETURNING id", new { fazenda });
        await c.ExecuteAsync("INSERT INTO lote_local (lote_id, area_id, desde, ate) VALUES (@lote, @area, '2026-09-01', '2026-10-16')", new { lote, area });
        await c.ExecuteAsync("INSERT INTO lote_local (lote_id, area_id, desde) VALUES (@lote, NULL, '2026-10-16')", new { lote });

        var ocupacoes = await new RepositorioGado(banco.Fabrica).OcupacoesAsync(fazenda, new(2026, 11, 8));

        var o = Assert.Single(ocupacoes);
        Assert.Equal(new OcupacaoDaArea(area, "Garrotes", 40, new(2026, 9, 1), new(2026, 10, 16)), o);
    }
}
