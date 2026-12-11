using Dapper;
using Npgsql;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Tests;

/// <summary>
/// O curral no banco: a área calculada, o envio repetido, a fonte e o ponto da própria fazenda, a correção com a versão,
/// a exclusão lógica (com gado dentro, não sai) e o lote que entra no curral pelo lugar do lote.
/// </summary>
public sealed class CurralNoBancoTestes(BancoDeTeste banco) : IClassFixture<BancoDeTeste>
{
    private static readonly DateOnly Hoje = new(2026, 12, 3);
    private const string Contorno = "MULTIPOLYGON(((-41.71 -12.51,-41.69 -12.51,-41.69 -12.49,-41.71 -12.49,-41.71 -12.51)))";

    private RepositorioCurrais Currais => new(banco.Fabrica);
    private RepositorioGado Gado => new(banco.Fabrica);
    private RepositorioManutencao Manutencao => new(banco.Fabrica);

    private async Task<(Guid Usuario, Guid Fazenda, Guid Represa)> CriarAsync()
    {
        await using var c = await banco.Fabrica.AbrirAsync();
        var usuario = await c.ExecuteScalarAsync<Guid>(
            "INSERT INTO usuario (nome, login, senha_hash, perfil) VALUES ('Cássio', @login, 'x', 'produtor') RETURNING id",
            new { login = Guid.NewGuid().ToString("N") });
        var fazenda = await c.ExecuteScalarAsync<Guid>("""
            INSERT INTO fazenda (nome, municipio, uf, usuario_id, geom)
            VALUES ('Campo Formoso', 'Jacobina', 'BA', @usuario, ST_GeomFromText(@Contorno, 4674))
            RETURNING id
            """, new { usuario, Contorno });
        var represa = await c.ExecuteScalarAsync<Guid>("""
            INSERT INTO area (fazenda_id, nome, nome_original, tipo, geom)
            VALUES (@fazenda, 'Represa Grande', 'Represa Grande', 'represa',
                    ST_GeomFromText('MULTIPOLYGON(((-41.705 -12.505,-41.704 -12.505,-41.704 -12.504,-41.705 -12.504,-41.705 -12.505)))', 4674))
            RETURNING id
            """, new { fazenda });
        return (usuario, fazenda, represa);
    }

    private static CurralNovo Novo(string nome = "Curral 1", Guid? represa = null, long? estrutura = null, PontoNoMapa? ponto = null) =>
        new(nome, 30m, 20m, 15m, true, 10m, 5m, represa, estrutura, ponto);

    [FatoComBanco]
    public async Task Cadastro_AreaCalculadaNoBanco_MesmoEnvioDevolveOMesmo_EFonteComOTamanho()
    {
        var (usuario, fazenda, _) = await CriarAsync();
        var cisterna = await Manutencao.CriarEstruturaAsync(fazenda, TipoEstrutura.Cisterna, "Cisterna da casa", null, null, null, usuario);
        await Manutencao.SalvarAguaAsync(fazenda, cisterna, 16000, null, []);
        var envio = Guid.NewGuid();

        var id = await Currais.CadastrarAsync(fazenda, Novo(estrutura: cisterna, ponto: new PontoNoMapa(-12.50, -41.70)), usuario, envio);
        Assert.Equal(id, await Currais.CadastrarAsync(fazenda, Novo(estrutura: cisterna), usuario, envio));

        var curral = Assert.Single(await Currais.ListarAsync(fazenda));
        Assert.Equal((id, 600m, 50m, 15m, true), (curral.Id, curral.AreaM2, curral.SombraM2, curral.CochoM, curral.CochoDoisLados));
        Assert.Equal(new FonteDoCurral(null, cisterna, "Cisterna da casa", TipoEstrutura.Cisterna, 16000), curral.Fonte);
        Assert.Equal((-12.50, -41.70), (Math.Round(curral.Ponto!.Value.Latitude, 2), Math.Round(curral.Ponto.Value.Longitude, 2)));
        Assert.Empty(curral.Lotes);
        Assert.True(await Currais.NomeEmUsoAsync(fazenda, " curral 1 "));
        Assert.False(await Currais.NomeEmUsoAsync(fazenda, "Curral 1", exceto: id));
    }

    [FatoComBanco]
    public async Task FontesDeAgua_RepresasEEstruturasDeAgua()
    {
        var (usuario, fazenda, represa) = await CriarAsync();
        var poco = await Manutencao.CriarEstruturaAsync(fazenda, TipoEstrutura.Poco, "Poço", null, null, null, usuario);
        await Manutencao.CriarEstruturaAsync(fazenda, TipoEstrutura.Cerca, "Cerca da frente", null, null, null, usuario);

        var fontes = await Currais.FontesDeAguaAsync(fazenda);

        Assert.Equal([$"r:{represa}", $"e:{poco}"], fontes.Select(f => f.Valor));
    }

    [FatoComBanco]
    public async Task Banco_RecusaFonteDeOutraFazenda_EstruturaQueNaoDaAgua_EPontoFora()
    {
        var (usuario, fazenda, _) = await CriarAsync();
        var (_, outra, represaDeOutra) = await CriarAsync();
        var cerca = await Manutencao.CriarEstruturaAsync(fazenda, TipoEstrutura.Cerca, "Cerca", null, null, null, usuario);
        var pocoDeOutra = await Manutencao.CriarEstruturaAsync(outra, TipoEstrutura.Poco, "Poço", null, null, null, usuario);

        await Assert.ThrowsAsync<PostgresException>(() => Currais.CadastrarAsync(fazenda, Novo(represa: represaDeOutra), usuario));
        await Assert.ThrowsAsync<PostgresException>(() => Currais.CadastrarAsync(fazenda, Novo(estrutura: cerca), usuario));
        await Assert.ThrowsAsync<PostgresException>(() => Currais.CadastrarAsync(fazenda, Novo(estrutura: pocoDeOutra), usuario));
        var longe = new PontoNoMapa(-12.0, -41.0);
        Assert.False(await Currais.PontoNaFazendaAsync(fazenda, longe));
        Assert.True(await Currais.PontoNaFazendaAsync(fazenda, new PontoNoMapa(-12.50, -41.70)));
        await Assert.ThrowsAsync<PostgresException>(() => Currais.CadastrarAsync(fazenda, Novo(ponto: longe), usuario));
        Assert.Empty(await Currais.ListarAsync(fazenda));
    }

    [FatoComBanco]
    public async Task Correcao_NoLugar_RecusaVersaoVelha()
    {
        var (usuario, fazenda, represa) = await CriarAsync();
        var id = await Currais.CadastrarAsync(fazenda, Novo(), usuario);
        var aberto = (await Currais.ObterAsync(fazenda, id))!;

        Assert.Equal(ResultadoCorrecao.Corrigido, await Currais.CorrigirAsync(fazenda, id, Novo("Curral do fundo", represa: represa) with { CochoM = null },
            usuario, aberto.Versao));
        var corrigido = (await Currais.ObterAsync(fazenda, id))!;
        Assert.Equal(("Curral do fundo", (decimal?)null, represa), (corrigido.Nome, corrigido.CochoM, corrigido.Fonte!.RepresaId));
        Assert.Equal("Represa Grande", corrigido.Fonte.Nome);

        // O formulário aberto antes da correção não passa por cima
        Assert.Equal(ResultadoCorrecao.AlteradoPorOutro, await Currais.CorrigirAsync(fazenda, id, Novo(), usuario, aberto.Versao));
        // Curral de outra fazenda: não existe para esta
        var (_, outra, _) = await CriarAsync();
        Assert.Equal(ResultadoCorrecao.NaoEncontrado, await Currais.CorrigirAsync(outra, id, Novo(), usuario));
        Assert.Null(await Currais.ObterAsync(outra, id));
    }

    [FatoComBanco]
    public async Task LoteNoCurral_EntraPeloLugarDoLote_ComGadoDentroNaoSaiEOExcluidoNaoRecebe()
    {
        var (usuario, fazenda, _) = await CriarAsync();
        var curral = await Currais.CadastrarAsync(fazenda, Novo(), usuario);
        var lote = await Gado.CriarAsync(fazenda, "Garrotes", CategoriaLote.Garrote, 18, 380m, null, Hoje.AddDays(-30));

        var (mudanca, erro, _) = ServicoGado.MudarDeArea(await Gado.LocaisAsync(lote), null, Hoje, Hoje, curral);
        Assert.Null(erro);
        await Gado.MudarDeAreaAsync(lote, mudanca!);

        var dentro = Assert.Single(Assert.Single(await Currais.ListarAsync(fazenda)).Lotes);
        Assert.Equal(new LoteNoCurral(lote, "Garrotes", 18, Hoje), dentro);
        var resumo = (await Gado.ResumoAsync(lote))!;
        Assert.Equal(((Guid?)null, (Guid?)curral, "Curral 1", "Curral 1"), (resumo.AreaId, resumo.CurralId, resumo.CurralNome, resumo.Lugar));
        Assert.Equal("Curral 1", (await Gado.LocaisAsync(lote)).Single(l => l.Aberto).Lugar);

        // Com gado dentro, o curral não sai
        Assert.Equal(ExclusaoDoCurral.ComGado, await Currais.ExcluirAsync(fazenda, curral, usuario));
        Assert.Single(await Currais.ListarAsync(fazenda));

        // O lote vendido sai do curral; aí o curral sai, e o excluído não recebe gado nem se corrige
        await Gado.EncerrarAsync(lote, MotivoEncerramento.Vendido, Hoje);
        Assert.Empty(Assert.Single(await Currais.ListarAsync(fazenda)).Lotes);
        Assert.Equal(ExclusaoDoCurral.Excluido, await Currais.ExcluirAsync(fazenda, curral, usuario));
        Assert.Equal(ExclusaoDoCurral.NaoEncontrado, await Currais.ExcluirAsync(fazenda, curral, usuario));
        Assert.Empty(await Currais.ListarAsync(fazenda));
        Assert.Equal(ResultadoCorrecao.NaoEncontrado, await Currais.CorrigirAsync(fazenda, curral, Novo(), usuario));
        // O nome volta a ficar livre
        Assert.False(await Currais.NomeEmUsoAsync(fazenda, "Curral 1"));
        var outroLote = await Gado.CriarAsync(fazenda, "Bois", CategoriaLote.Boi, 10, 450m, null, Hoje);
        var aberto = (await Gado.LocaisAsync(outroLote)).Single(l => l.Aberto);
        await Assert.ThrowsAsync<PostgresException>(() => Gado.MudarDeAreaAsync(outroLote, new MudancaDeArea(aberto.Id, null, Hoje, curral)));
    }

    [FatoComBanco]
    public async Task LugarDoLote_UmLugarSo_CurralDaMesmaFazenda_EHistoricoNaoSeEdita()
    {
        var (usuario, fazenda, represa) = await CriarAsync();
        var (_, outra, _) = await CriarAsync();
        var curral = await Currais.CadastrarAsync(fazenda, Novo(), usuario);
        var curralDeOutra = await Currais.CadastrarAsync(outra, Novo(), usuario);
        var lote = await Gado.CriarAsync(fazenda, "Garrotes", CategoriaLote.Garrote, 18, 380m, null, Hoje.AddDays(-30));
        var aberto = (await Gado.LocaisAsync(lote)).Single(l => l.Aberto);

        await Assert.ThrowsAsync<PostgresException>(() => Gado.MudarDeAreaAsync(lote, new MudancaDeArea(aberto.Id, null, Hoje, curralDeOutra)));
        await Assert.ThrowsAsync<PostgresException>(() => Gado.MudarDeAreaAsync(lote, new MudancaDeArea(aberto.Id, represa, Hoje, curral)));

        await Gado.MudarDeAreaAsync(lote, new MudancaDeArea(aberto.Id, null, Hoje, curral));
        var noCurral = (await Gado.LocaisAsync(lote)).Single(l => l.Aberto);
        await using var c = await banco.Fabrica.AbrirAsync();
        await Assert.ThrowsAsync<PostgresException>(() => c.ExecuteAsync("UPDATE lote_local SET curral_id = NULL, ate = @Hoje WHERE id = @id",
            new { Hoje, id = noCurral.Id }));
        await Assert.ThrowsAsync<PostgresException>(() => c.ExecuteAsync("UPDATE curral SET cancelado_em = now(), cancelado_por = @usuario WHERE id = @curral",
            new { usuario, curral }));
        await Assert.ThrowsAsync<PostgresException>(() => c.ExecuteAsync("DELETE FROM curral WHERE id = @curral", new { curral }));
    }
}
