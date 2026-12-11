using Dapper;
using Npgsql;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Tests;

/// <summary>Primeiros passos e estoque mínimo no banco: o retrato conta o que foi lançado, as marcas e o mínimo por produto.</summary>
public sealed class PrimeirosPassosNoBancoTestes(BancoDeTeste banco) : IClassFixture<BancoDeTeste>
{
    private RepositorioPrimeirosPassos Repositorio => new(banco.Fabrica);
    private RepositorioEstoque Estoque => new(banco.Fabrica);

    private sealed record Cenario(Guid UsuarioId, Guid FazendaId, Guid RepresaId, Guid GarrotesId, Guid VacasId);

    private async Task<Cenario> CriarAsync()
    {
        await using var conexao = await banco.Fabrica.AbrirAsync();
        var usuario = await conexao.ExecuteScalarAsync<Guid>(
            "INSERT INTO usuario (nome, login, senha_hash, perfil) VALUES ('Cássio', @login, 'x', 'produtor') RETURNING id",
            new { login = Guid.NewGuid().ToString("N") });
        var fazenda = await conexao.ExecuteScalarAsync<Guid>("""
            INSERT INTO fazenda (nome, municipio, uf, usuario_id, geom)
            VALUES ('Campo Formoso', 'Jacobina', 'BA', @usuario, ST_GeomFromText('MULTIPOLYGON(((-41.71 -12.51,-41.69 -12.51,-41.69 -12.49,-41.71 -12.49,-41.71 -12.51)))', 4674))
            RETURNING id
            """, new { usuario });
        async Task<Guid> Area(string nome, string tipo, string wkt) => await conexao.ExecuteScalarAsync<Guid>("""
            INSERT INTO area (fazenda_id, nome, nome_original, tipo, geom) VALUES (@fazenda, @nome, @nome, @tipo, ST_GeomFromText(@wkt, 4674)) RETURNING id
            """, new { fazenda, nome, tipo, wkt });
        var pasto = await Area("Pasto de Cima", "pasto", "MULTIPOLYGON(((-41.71 -12.51,-41.70 -12.51,-41.70 -12.50,-41.71 -12.50,-41.71 -12.51)))");
        var represa = await Area("Açude", "represa", "MULTIPOLYGON(((-41.705 -12.495,-41.704 -12.495,-41.704 -12.494,-41.705 -12.494,-41.705 -12.495)))");
        async Task<Guid> Lote(string nome) => await conexao.ExecuteScalarAsync<Guid>(
            "INSERT INTO lote (fazenda_id, nome, categoria, quantidade) VALUES (@fazenda, @nome, 'garrote', 40) RETURNING id", new { fazenda, nome });
        var garrotes = await Lote("Garrotes");
        var vacas = await Lote("Vacas");
        await conexao.ExecuteAsync("INSERT INTO lote_local (lote_id, area_id, desde) VALUES (@garrotes, @pasto, '2026-01-10'), (@vacas, @pasto, '2026-01-10')",
            new { garrotes, vacas, pasto });
        return new(usuario, fazenda, represa, garrotes, vacas);
    }

    /// <summary>
    /// O botão do passo "Dizer onde cada lote bebe" leva à tela Água do lote (/lote/{id}/agua): o que ela grava tem que
    /// concluir o passo. Antes ela só gravava a reserva, e o passo continuava pedindo o lote para sempre.
    /// </summary>
    [FatoComBanco]
    public async Task AguaDoLote_GravadaPelaTelaDoLote_ConcluiOPasso_ESoAReservaNao()
    {
        var c = await CriarAsync();
        var agua = new RepositorioAgua(banco.Fabrica);
        var naRepresa = new FonteDoLote(c.RepresaId, null);
        await using (var conexao = await banco.Fabrica.AbrirAsync())
            await conexao.ExecuteAsync("UPDATE lote SET reserva_represa_id = @r WHERE id = @l", new { r = c.RepresaId, l = c.GarrotesId });

        Assert.Contains("Garrotes", (await Repositorio.RetratoAsync(c.FazendaId)).LotesSemAgua.Select(l => l.Nome));
        var soReserva = await agua.AguaDoLoteAsync(c.FazendaId, c.GarrotesId);
        Assert.True(soReserva!.Principal.Vazia);
        Assert.Equal("Açude", soReserva.ReservaNome);

        Assert.True(await agua.DefinirAguaDoLoteAsync(c.FazendaId, c.GarrotesId, naRepresa, default));

        var retrato = await Repositorio.RetratoAsync(c.FazendaId);
        Assert.Equal(["Vacas"], retrato.LotesSemAgua.Select(l => l.Nome));
        Assert.Equal(new AguaDoLote(naRepresa, "Açude", default, null), await agua.AguaDoLoteAsync(c.FazendaId, c.GarrotesId));
    }

    [FatoComBanco]
    public async Task AguaDoLote_RepresaDeOutraFazenda_NaoGrava()
    {
        var c = await CriarAsync();
        var outra = await CriarAsync();
        var agua = new RepositorioAgua(banco.Fabrica);

        Assert.False(await agua.DefinirAguaDoLoteAsync(c.FazendaId, c.GarrotesId, new FonteDoLote(outra.RepresaId, null), default));
        Assert.True((await agua.AguaDoLoteAsync(c.FazendaId, c.GarrotesId))!.Principal.Vazia);
        Assert.Null(await agua.AguaDoLoteAsync(outra.FazendaId, c.GarrotesId));
    }

    [FatoComBanco]
    public async Task FazerDepois_GravaEDesfaz_ESoOsPastosSeConfirmam()
    {
        var c = await CriarAsync();

        await Repositorio.AdiarAsync(c.FazendaId, PassoInicial.AguaDoLote, c.UsuarioId);
        await Repositorio.AdiarAsync(c.FazendaId, PassoInicial.Pastos, c.UsuarioId);
        Assert.Equal(new HashSet<PassoInicial> { PassoInicial.AguaDoLote, PassoInicial.Pastos }, (await Repositorio.RetratoAsync(c.FazendaId)).Adiados);

        // Conferir os pastos depois de adiar troca a marca
        await Repositorio.ConfirmarPastosAsync(c.FazendaId, c.UsuarioId);
        await Repositorio.DesmarcarAsync(c.FazendaId, PassoInicial.AguaDoLote);
        var retrato = await Repositorio.RetratoAsync(c.FazendaId);
        Assert.Empty(retrato.Adiados);
        Assert.True(retrato.PastosConfirmados);

        // As regras de antes continuam: "não uso" nos pastos e no rebanho, nem "confirmado" fora dos pastos
        await Assert.ThrowsAsync<PostgresException>(() => Repositorio.NaoUsoAsync(c.FazendaId, PassoInicial.Pastos, c.UsuarioId));
        await Assert.ThrowsAsync<PostgresException>(() => Repositorio.NaoUsoAsync(c.FazendaId, PassoInicial.Rebanho, c.UsuarioId));
        await using var conexao = await banco.Fabrica.AbrirAsync();
        await Assert.ThrowsAsync<PostgresException>(() => conexao.ExecuteAsync(
            "INSERT INTO passo_inicial (fazenda_id, passo, situacao, usuario_id) VALUES (@f, 'pesagem', 'confirmado', @u)",
            new { f = c.FazendaId, u = c.UsuarioId }));
    }

    /// <summary>
    /// A água guardada pede o que a conta precisa: a represa cadastrada pelo produtor, o tamanho de cheia e o nível; a coberta
    /// de plantas, o nível também; a aguada vizinha (fora da fazenda), nada, nem com um lote ligado a ela.
    /// </summary>
    [FatoComBanco]
    public async Task AguaGuardada_PedeOQueAContaPrecisa_ENadaDaRepresaDeFora()
    {
        var c = await CriarAsync();
        var agua = new RepositorioAgua(banco.Fabrica);
        Guid pasto, vizinha;
        await using (var conexao = await banco.Fabrica.AbrirAsync())
        {
            pasto = await conexao.ExecuteScalarAsync<Guid>("SELECT id FROM area WHERE fazenda_id = @f AND nome = 'Pasto de Cima'", new { f = c.FazendaId });
            // Uns 1,5 km ao norte da cerca
            vizinha = await conexao.ExecuteScalarAsync<Guid>("""
                INSERT INTO area (fazenda_id, nome, nome_original, tipo, geom)
                VALUES (@f, 'Açude do vizinho', 'represa_fora_1', 'represa', ST_GeomFromText('MULTIPOLYGON(((-41.700 -12.475,-41.699 -12.475,-41.699 -12.474,-41.700 -12.474,-41.700 -12.475)))', 4674))
                RETURNING id
                """, new { f = c.FazendaId });
            await conexao.ExecuteAsync("UPDATE area SET profundidade_m = 3, profundidade_informada_em = now() WHERE id = @r", new { r = c.RepresaId });
        }
        var semTamanho = Guid.NewGuid();
        var completa = Guid.NewGuid();
        await agua.CadastrarAsync(c.FazendaId, semTamanho, "Barreiro do 4", pasto, null, null, 60, new DateOnly(2026, 12, 1), c.UsuarioId);
        await agua.CadastrarAsync(c.FazendaId, completa, "Barreiro do 3", pasto, 600, null, 50, new DateOnly(2026, 12, 1), c.UsuarioId);

        // A aguada vizinha não é represa do produtor
        Assert.DoesNotContain(vizinha, (await new RepositorioAreas(banco.Fabrica).ListarDoProdutorAsync(c.FazendaId)).Select(a => a.Id));
        var retrato = await Repositorio.RetratoAsync(c.FazendaId);
        Assert.Equal(["Barreiro do 4"], retrato.RepresasSemProfundidade.Select(r => r.Nome));
        // A aguada vizinha nem conta como fonte da fazenda: só o açude e os dois barreiros
        Assert.Equal(3, retrato.Represas);

        // Coberta de plantas sem nível: pede o nível, mesmo com a profundidade informada
        await agua.MarcarCobertaAsync(c.RepresaId, true);
        Assert.Equal(["Açude", "Barreiro do 4"], (await Repositorio.RetratoAsync(c.FazendaId)).RepresasSemProfundidade.Select(r => r.Nome));
        await agua.MarcarCobertaAsync(c.RepresaId, false);

        // A aguada vizinha nem se escolhe como água do lote (nem como reserva)
        Assert.False(await agua.DefinirAguaDoLoteAsync(c.FazendaId, c.GarrotesId, new FonteDoLote(c.RepresaId, null), new FonteDoLote(vizinha, null)));

        // E um lote ligado a ela de antes (o vínculo fica no banco) conta como sem água: ela continua fora da conta
        await using (var conexao = await banco.Fabrica.AbrirAsync())
            await conexao.ExecuteAsync("UPDATE lote SET represa_id = @r WHERE id = @l", new { r = vizinha, l = c.GarrotesId });
        retrato = await Repositorio.RetratoAsync(c.FazendaId);
        Assert.Equal(["Barreiro do 4"], retrato.RepresasSemProfundidade.Select(r => r.Nome));
        Assert.Equal(3, retrato.Represas);
        Assert.Contains("Garrotes", retrato.LotesSemAgua.Select(l => l.Nome));
    }

    [FatoComBanco]
    public async Task Retrato_ContaOQueFoiLancado()
    {
        var c = await CriarAsync();
        var antes = await Repositorio.RetratoAsync(c.FazendaId);

        Assert.True(antes.TemDesenho);
        Assert.False(antes.TemFoto);
        Assert.False(antes.PastosMexidos);
        Assert.Equal(["Garrotes", "Vacas"], antes.Lotes.Select(l => l.Nome));
        Assert.Equal(2, antes.LotesSemPeso.Count);
        Assert.Equal(2, antes.LotesSemAgua.Count);
        Assert.Equal(2, antes.LotesSemComida.Count);
        Assert.Equal(1, antes.Represas);
        Assert.Equal(c.RepresaId.ToString(), Assert.Single(antes.RepresasSemProfundidade).Id);

        await using (var conexao = await banco.Fabrica.AbrirAsync())
        {
            // Garrotes: pesado, bebe no açude e come sal; Vacas: pesagem anulada (não conta) e cisterna sem capacidade
            await conexao.ExecuteAsync("INSERT INTO pesagem (lote_id, data, peso_medio_kg, qtd_animais, usuario_id) VALUES (@l, '2026-11-02', 300, 20, @u)",
                new { l = c.GarrotesId, u = c.UsuarioId });
            var errada = await conexao.ExecuteScalarAsync<long>(
                "INSERT INTO pesagem (lote_id, data, peso_medio_kg, qtd_animais, usuario_id) VALUES (@l, '2026-11-02', 300, 20, @u) RETURNING id",
                new { l = c.VacasId, u = c.UsuarioId });
            await conexao.ExecuteAsync("""
                INSERT INTO pesagem (lote_id, data, peso_medio_kg, qtd_animais, usuario_id, corrige_id, anula) VALUES (@l, '2026-11-02', 300, 20, @u, @errada, true)
                """, new { l = c.VacasId, u = c.UsuarioId, errada });
            await conexao.ExecuteAsync("UPDATE lote SET represa_id = @r WHERE id = @l", new { r = c.RepresaId, l = c.GarrotesId });
            await conexao.ExecuteAsync("INSERT INTO suplemento (lote_id, tipo, kg_dia_por_animal, desde) VALUES (@l, 'sal_mineral', 0.1, '2026-11-01')", new { l = c.GarrotesId });
            await conexao.ExecuteAsync("UPDATE area SET profundidade_m = 3, profundidade_informada_em = now() WHERE id = @r", new { r = c.RepresaId });
            await conexao.ExecuteAsync("INSERT INTO estrutura (fazenda_id, tipo, nome, usuario_id) VALUES (@f, 'cisterna', 'Cisterna da casa', @u)",
                new { f = c.FazendaId, u = c.UsuarioId });
            await conexao.ExecuteAsync("INSERT INTO racao_compra (fazenda_id, tipo, nome, kg, valor, data, usuario_id) VALUES (@f, 'racao', 'Boi Forte', 1000, 500, '2026-11-01', @u)",
                new { f = c.FazendaId, u = c.UsuarioId });
            await conexao.ExecuteAsync("INSERT INTO chuva_diaria (fazenda_id, data, mm, fonte) VALUES (@f, '2026-11-01', 12, 'pluviometro')", new { f = c.FazendaId });
        }
        var depois = await Repositorio.RetratoAsync(c.FazendaId);

        Assert.Equal(["Vacas"], depois.LotesSemPeso.Select(l => l.Nome));
        Assert.Equal(["Vacas"], depois.LotesSemAgua.Select(l => l.Nome));
        Assert.Equal(["Vacas"], depois.LotesSemComida.Select(l => l.Nome));
        Assert.Empty(depois.RepresasSemProfundidade);
        Assert.Equal(1, depois.Reservatorios);
        Assert.Equal("Cisterna da casa", Assert.Single(depois.ReservatoriosSemCapacidade).Nome);
        Assert.Equal(1, depois.ProdutosNoEstoque);
        Assert.Equal(0, depois.Contagens);
        Assert.Equal(1, depois.Estruturas);
        Assert.Equal(1, depois.DiasDePluviometro);
        // A regra em cima do retrato do banco
        var guia = new ServicoPrimeirosPassos(Frases.Padrao).Montar(depois);
        Assert.Equal(PassoInicial.Pastos, guia.Proximo?.Tipo);
        Assert.Equal(1, guia.EssenciaisProntos); // só o rebanho
    }

    [FatoComBanco]
    public async Task Marcas_ConfirmarNaoUsoEDesfazer_EOBancoRecusaNaoUsoNoRebanho()
    {
        var c = await CriarAsync();

        await Repositorio.ConfirmarPastosAsync(c.FazendaId, c.UsuarioId);
        await Repositorio.NaoUsoAsync(c.FazendaId, PassoInicial.ContagemEstoque, c.UsuarioId);
        await Repositorio.NaoUsoAsync(c.FazendaId, PassoInicial.ContagemEstoque, c.UsuarioId);
        var marcado = await Repositorio.RetratoAsync(c.FazendaId);
        Assert.True(marcado.PastosConfirmados);
        Assert.Equal([PassoInicial.ContagemEstoque], marcado.NaoUsa);

        await Repositorio.DesmarcarAsync(c.FazendaId, PassoInicial.ContagemEstoque);
        Assert.Empty((await Repositorio.RetratoAsync(c.FazendaId)).NaoUsa);

        var erro = await Assert.ThrowsAsync<PostgresException>(() => Repositorio.NaoUsoAsync(c.FazendaId, PassoInicial.Rebanho, c.UsuarioId));
        Assert.Equal(PostgresErrorCodes.CheckViolation, erro.SqlState);
        await Assert.ThrowsAsync<PostgresException>(() => Repositorio.NaoUsoAsync(c.FazendaId, PassoInicial.Pastos, c.UsuarioId));
    }

    [FatoComBanco]
    public async Task EstoqueMinimo_UmPorProdutoMudaNoLugarETiraSemApagar()
    {
        var c = await CriarAsync();
        var boiForte = new ProdutoRacao(TipoSuplemento.Racao, "Boi Forte");

        await Estoque.DefinirMinimoAsync(c.FazendaId, boiForte, 500, c.UsuarioId);
        await Estoque.DefinirMinimoAsync(c.FazendaId, new ProdutoRacao(TipoSuplemento.Racao, " boi forte "), 800, c.UsuarioId);
        await Estoque.DefinirMinimoAsync(c.FazendaId, new ProdutoRacao(TipoSuplemento.SalMineral, null), 50, c.UsuarioId);

        var minimos = await Estoque.MinimosAsync(c.FazendaId);
        Assert.Equal(2, minimos.Count);
        Assert.Equal(800m, minimos.Single(m => m.Produto.Chave == boiForte.Chave).Kg);
        Assert.Equal(2, (await Repositorio.RetratoAsync(c.FazendaId)).Minimos);

        Assert.True(await Estoque.TirarMinimoAsync(c.FazendaId, boiForte, c.UsuarioId));
        Assert.False(await Estoque.TirarMinimoAsync(c.FazendaId, boiForte, c.UsuarioId));
        Assert.Single(await Estoque.MinimosAsync(c.FazendaId));

        // Tirado fica guardado; definir de novo cria outro valendo
        await Estoque.DefinirMinimoAsync(c.FazendaId, boiForte, 300, c.UsuarioId);
        await using var conexao = await banco.Fabrica.AbrirAsync();
        Assert.Equal(3, await conexao.ExecuteScalarAsync<int>("SELECT count(*) FROM racao_minimo WHERE fazenda_id = @f", new { f = c.FazendaId }));
        Assert.Equal(300m, (await Estoque.MinimosAsync(c.FazendaId)).Single(m => m.Produto.Chave == boiForte.Chave).Kg);
    }
}
