using Dapper;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Tests;

/// <summary>
/// "Tirar cerca" no banco de verdade (PostGIS): juntar dois pastos vizinhos do KML (encostados ou com fresta da
/// divisa traçada à mão), desfazer a divisão quando os dois são as partes dela, e o que não junta.
/// Cada teste cria a própria fazenda: um quadrado de cerca de 2,2 km de lado com dois pastos, a oeste e a leste.
/// </summary>
public sealed class JuntarNoBancoTestes(BancoDeTeste banco) : IClassFixture<BancoDeTeste>
{
    private static readonly DateOnly Hoje = new(2026, 11, 18);
    private static readonly ServicoDivisao Regra = new(Frases.Padrao, new ConfiguracaoDivisao());
    private RepositorioDivisao Repositorio => new(banco.Fabrica, Regra);

    private sealed record Cenario(Guid UsuarioId, Guid FazendaId, Guid OesteId, Guid LesteId);

    private static string Retangulo(double oeste, double sul, double leste, double norte) =>
        FormattableString.Invariant($"MULTIPOLYGON((({oeste} {sul},{leste} {sul},{leste} {norte},{oeste} {norte},{oeste} {sul})))");

    /// <param name="fresta">Graus de longitude entre os dois pastos (0,00005° ≈ 5 m).</param>
    private async Task<Cenario> CriarFazendaAsync(double fresta = 0, string tipoLeste = "pasto")
    {
        await using var conexao = await banco.Fabrica.AbrirAsync();
        var usuario = await conexao.ExecuteScalarAsync<Guid>(
            "INSERT INTO usuario (nome, login, senha_hash, perfil) VALUES ('Cássio', @login, 'x', 'produtor') RETURNING id",
            new { login = Guid.NewGuid().ToString("N") });
        var fazenda = await conexao.ExecuteScalarAsync<Guid>("""
            INSERT INTO fazenda (nome, municipio, uf, usuario_id, geom) VALUES ('Campo Formoso', 'Jacobina', 'BA', @usuario, ST_GeomFromText(@geom, 4674))
            RETURNING id
            """, new { usuario, geom = Retangulo(-41.71, -12.51, -41.69, -12.49) });
        async Task<Guid> Area(string nome, string tipo, string geom) => await conexao.ExecuteScalarAsync<Guid>("""
            INSERT INTO area (fazenda_id, nome, nome_original, tipo, geom) VALUES (@fazenda, @nome, @nome, @tipo, ST_GeomFromText(@geom, 4674))
            RETURNING id
            """, new { fazenda, nome, tipo, geom });
        var oeste = await Area("Manga de cima", "pasto", Retangulo(-41.71, -12.51, -41.70, -12.49));
        var leste = await Area("Manga de baixo", tipoLeste, Retangulo(-41.70 + fresta, -12.51, -41.69, -12.49));
        return new Cenario(usuario, fazenda, oeste, leste);
    }

    private async Task<Guid> CriarLoteAsync(Cenario c, Guid areaId)
    {
        await using var conexao = await banco.Fabrica.AbrirAsync();
        var lote = await conexao.ExecuteScalarAsync<Guid>(
            "INSERT INTO lote (fazenda_id, nome, categoria, quantidade) VALUES (@FazendaId, 'Garrotes', 'garrote', 40) RETURNING id", c);
        await conexao.ExecuteAsync("INSERT INTO lote_local (lote_id, area_id, desde) VALUES (@lote, @areaId, @desde)",
            new { lote, areaId, desde = Hoje.AddDays(-30) });
        return lote;
    }

    private async Task<T> ConsultarAsync<T>(string sql, object? parametros = null)
    {
        await using var conexao = await banco.Fabrica.AbrirAsync();
        return await conexao.ExecuteScalarAsync<T>(sql, parametros) ?? throw new InvalidOperationException("Consulta sem resultado.");
    }

    private static PedidoJuncao Pedido(Cenario c, string nome = "Manga grande") => new(c.FazendaId, c.OesteId, c.LesteId, nome, c.UsuarioId, Hoje);

    [FatoComBanco]
    public async Task Juntar_PastosEncostados_UmPastoSoComOsLotesEOProcessamento()
    {
        var c = await CriarFazendaAsync();
        var lote = await CriarLoteAsync(c, c.LesteId);

        var previa = await Repositorio.PreverJuncaoAsync(c.FazendaId, c.OesteId, c.LesteId);
        Assert.Equal(ResultadoJuncao.Ok, previa.Resultado);
        Assert.Null(previa.Divisao);
        Assert.Contains("LineString", previa.Cerca);

        var (erro, nova) = await Repositorio.JuntarAsync(Pedido(c));
        Assert.Null(erro);
        Assert.NotNull(nova);
        Assert.Equal(0, await ConsultarAsync<int>("SELECT count(*)::int FROM area WHERE id IN (@OesteId, @LesteId) AND ativa", c));
        Assert.True(await ConsultarAsync<bool>("SELECT ativa AND leitura_liberada FROM area WHERE id = @nova", new { nova }));
        Assert.Equal("Manga grande", await ConsultarAsync<string>("SELECT nome FROM area WHERE id = @nova", new { nova }));
        // O desenho é o das duas juntas: um retângulo só, do tamanho da fazenda
        Assert.Equal(1, await ConsultarAsync<int>("SELECT ST_NumGeometries(geom) FROM area WHERE id = @nova", new { nova }));
        Assert.True(await ConsultarAsync<bool>("""
            SELECT abs(ST_Area(a.geom::geography) - ST_Area(f.geom::geography)) < 1 FROM area a, fazenda f WHERE a.id = @nova AND f.id = @FazendaId
            """, new { nova, c.FazendaId }));
        Assert.Equal(nova, await ConsultarAsync<Guid>("SELECT area_id FROM lote_local WHERE lote_id = @lote AND ate IS NULL", new { lote }));
        Assert.Equal(1, await ConsultarAsync<int>("SELECT count(*)::int FROM juncao_area WHERE area_nova_id = @nova AND processamento_id IS NOT NULL", new { nova }));
        // O pedido do satélite: o novo ou o que já estava na fila (o banco aceita um pendente por vez)
        Assert.Equal("pendente", await ConsultarAsync<string>("""
            SELECT p.status FROM juncao_area j JOIN processamento p ON p.id = j.processamento_id WHERE j.area_nova_id = @nova
            """, new { nova }));

        var juncao = Assert.Single(await Repositorio.JuncoesDaFazendaAsync(c.FazendaId));
        Assert.Equal(("Manga de cima", "Manga de baixo", "Manga grande"), (juncao.NomeA, juncao.NomeB, juncao.NomeNova));
        // O nome de um dos dois que saíram fica livre de novo
        Assert.DoesNotContain("Manga de cima", await Repositorio.NomesEmUsoAsync(c.FazendaId));
    }

    [FatoComBanco]
    public async Task Juntar_FrestaDaDivisaTracadaAMao_FechaAFresta()
    {
        // Uns 5 m entre os dois pastos (o KML desenhou a mesma cerca duas vezes, sem encostar)
        var c = await CriarFazendaAsync(fresta: 0.00005);
        var (erro, nova) = await Repositorio.JuntarAsync(Pedido(c));
        Assert.Null(erro);
        Assert.Equal(1, await ConsultarAsync<int>("SELECT ST_NumGeometries(geom) FROM area WHERE id = @nova", new { nova }));
        Assert.Equal(0, await ConsultarAsync<int>("SELECT ST_NRings(geom) - 1 FROM area WHERE id = @nova", new { nova }));
    }

    [FatoComBanco]
    public async Task Cercas_SoAsQueDaoParaTirar_ComALinhaDaDivisa()
    {
        // Encostados e com a fresta da divisa traçada à mão: uma cerca, a divisa de uns 2,2 km, com os nomes em ordem
        foreach (var fresta in new[] { 0, 0.00005 })
        {
            var c = await CriarFazendaAsync(fresta);
            var cerca = Assert.Single(await Repositorio.CercasEntreVizinhosAsync(c.FazendaId));
            Assert.Equal(("Manga de baixo", c.LesteId, "Manga de cima", c.OesteId), (cerca.NomeA, cerca.AreaA, cerca.NomeB, cerca.AreaB));
            Assert.Equal($"{c.LesteId},{c.OesteId}", cerca.Par);
            Assert.Contains("LineString", cerca.GeoJson);
            var metros = await ConsultarAsync<double>("SELECT ST_Length(ST_GeomFromGeoJSON(@g)::geography)", new { g = cerca.GeoJson });
            Assert.InRange(metros, 2100, 2300);
        }
        // Longe, de tipos diferentes ou só encostados na ponta: nenhuma cerca para tocar
        Assert.Empty(await Repositorio.CercasEntreVizinhosAsync((await CriarFazendaAsync(fresta: 0.0005)).FazendaId));
        Assert.Empty(await Repositorio.CercasEntreVizinhosAsync((await CriarFazendaAsync(tipoLeste: "caatinga")).FazendaId));
        var ponta = await CriarFazendaAsync();
        await using (var conexao = await banco.Fabrica.AbrirAsync())
        {
            // Oeste fica com a metade de baixo e leste com a de cima: só a ponta de um encosta na do outro
            await conexao.ExecuteAsync("UPDATE area SET geom = ST_GeomFromText(@geom, 4674) WHERE id = @OesteId",
                new { geom = Retangulo(-41.71, -12.51, -41.70, -12.50), ponta.OesteId });
            await conexao.ExecuteAsync("UPDATE area SET geom = ST_GeomFromText(@geom, 4674) WHERE id = @LesteId",
                new { geom = Retangulo(-41.70, -12.50, -41.69, -12.49), ponta.LesteId });
        }
        Assert.Empty(await Repositorio.CercasEntreVizinhosAsync(ponta.FazendaId));
    }

    [FatoComBanco]
    public async Task Juntar_PastosLonge_TiposDiferentes_MesmaArea_NaoJunta()
    {
        var longe = await CriarFazendaAsync(fresta: 0.0005); // uns 55 m
        Assert.Equal(ResultadoJuncao.NaoEncostam, (await Repositorio.PreverJuncaoAsync(longe.FazendaId, longe.OesteId, longe.LesteId)).Resultado);
        var (erro, nova) = await Repositorio.JuntarAsync(Pedido(longe));
        Assert.Equal(Frases.Padrao.Divisao.JuntarNaoEncostam, erro);
        Assert.Null(nova);
        Assert.Equal(2, await ConsultarAsync<int>("SELECT count(*)::int FROM area WHERE fazenda_id = @FazendaId AND ativa", longe));

        var tipos = await CriarFazendaAsync(tipoLeste: "caatinga");
        var previa = await Repositorio.PreverJuncaoAsync(tipos.FazendaId, tipos.OesteId, tipos.LesteId);
        Assert.Equal(ResultadoJuncao.TiposDiferentes, previa.Resultado);
        Assert.Contains("caatinga", Regra.Mensagem(previa));

        Assert.Equal(ResultadoJuncao.MesmaArea, (await Repositorio.PreverJuncaoAsync(tipos.FazendaId, tipos.OesteId, tipos.OesteId)).Resultado);
        // Pasto de outra fazenda: como se não existisse
        Assert.Equal(ResultadoJuncao.Indisponivel, (await Repositorio.PreverJuncaoAsync(tipos.FazendaId, tipos.OesteId, longe.LesteId)).Resultado);
    }

    [FatoComBanco]
    public async Task Juntar_PartesDeUmaDivisao_DesfazADivisaoEDaONome()
    {
        var c = await CriarFazendaAsync();
        var lote = await CriarLoteAsync(c, c.OesteId);
        var dividiu = await Repositorio.DividirAsync(new PedidoDivisao(c.FazendaId, c.OesteId, [new(-41.705, -12.485), new(-41.705, -12.515)],
            "Piquete 1", "Piquete 2", new Dictionary<Guid, int> { [lote] = 1 }, c.UsuarioId, Hoje), aprovarAgora: true);
        Assert.True(dividiu.Gravou, dividiu.Erro);
        var divisao = (await Repositorio.ObterAsync(dividiu.DivisaoId!.Value))!;

        var previa = await Repositorio.PreverJuncaoAsync(c.FazendaId, divisao.AreaAId, divisao.AreaBId);
        Assert.Equal(divisao.Id, previa.Divisao);
        Assert.Equal("Manga de cima", previa.NomeOriginal);

        var (erro, area) = await Repositorio.JuntarAsync(new PedidoJuncao(c.FazendaId, divisao.AreaBId, divisao.AreaAId, "Manga do curral", c.UsuarioId, Hoje));
        Assert.Null(erro);
        // A área original volta (com as leituras dela), com o nome novo, e o lote volta para ela
        Assert.Equal(c.OesteId, area);
        Assert.Equal("Manga do curral", await ConsultarAsync<string>("SELECT nome FROM area WHERE id = @OesteId AND ativa", c));
        Assert.Equal(c.OesteId, await ConsultarAsync<Guid>("SELECT area_id FROM lote_local WHERE lote_id = @lote AND ate IS NULL", new { lote }));
        Assert.True((await Repositorio.ObterAsync(divisao.Id))!.Desfeita);
        Assert.Empty(await Repositorio.JuncoesDaFazendaAsync(c.FazendaId));
    }

    [FatoComBanco]
    public async Task Juntar_NomeDeOutraArea_NaoJunta()
    {
        var c = await CriarFazendaAsync();
        await using (var conexao = await banco.Fabrica.AbrirAsync())
            await conexao.ExecuteAsync("""
                INSERT INTO area (fazenda_id, nome, nome_original, tipo, geom)
                VALUES (@FazendaId, 'Represa', 'Represa', 'represa', ST_GeomFromText('MULTIPOLYGON(((-41.705 -12.50,-41.704 -12.50,-41.704 -12.499,-41.705 -12.499,-41.705 -12.50)))', 4674))
                """, c);
        var (erro, _) = await Repositorio.JuntarAsync(Pedido(c, "represa"));
        Assert.Contains("já existe", erro, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(2, await ConsultarAsync<int>("SELECT count(*)::int FROM area WHERE fazenda_id = @FazendaId AND ativa AND tipo = 'pasto'", c));
    }
}

/// <summary>"Mudar cerca de lugar", a cerca começada guardada no sistema e a medição dos toques em "Terminar cerca".</summary>
public sealed class MudarCercaNoBancoTestes(BancoDeTeste banco) : IClassFixture<BancoDeTeste>
{
    private static readonly DateOnly Hoje = new(2026, 11, 18);
    private static readonly ServicoDivisao Regra = new(Frases.Padrao, new ConfiguracaoDivisao());
    private RepositorioDivisao Repositorio => new(banco.Fabrica, Regra);

    private static string Retangulo(double oeste, double sul, double leste, double norte) =>
        FormattableString.Invariant($"MULTIPOLYGON((({oeste} {sul},{leste} {sul},{leste} {norte},{oeste} {norte},{oeste} {sul})))");

    private async Task<(Guid Usuario, Guid Fazenda, Guid Oeste, Guid Leste)> CriarFazendaAsync()
    {
        await using var conexao = await banco.Fabrica.AbrirAsync();
        var usuario = await conexao.ExecuteScalarAsync<Guid>(
            "INSERT INTO usuario (nome, login, senha_hash, perfil) VALUES ('Cássio', @login, 'x', 'produtor') RETURNING id",
            new { login = Guid.NewGuid().ToString("N") });
        var fazenda = await conexao.ExecuteScalarAsync<Guid>("""
            INSERT INTO fazenda (nome, municipio, uf, usuario_id, geom) VALUES ('Campo Formoso', 'Jacobina', 'BA', @usuario, ST_GeomFromText(@geom, 4674))
            RETURNING id
            """, new { usuario, geom = Retangulo(-41.71, -12.51, -41.69, -12.49) });
        async Task<Guid> Area(string nome, string geom) => await conexao.ExecuteScalarAsync<Guid>("""
            INSERT INTO area (fazenda_id, nome, nome_original, tipo, geom) VALUES (@fazenda, @nome, @nome, 'pasto', ST_GeomFromText(@geom, 4674))
            RETURNING id
            """, new { fazenda, nome, geom });
        return (usuario, fazenda, await Area("Manga de cima", Retangulo(-41.71, -12.51, -41.70, -12.49)),
            await Area("Manga de baixo", Retangulo(-41.70, -12.51, -41.69, -12.49)));
    }

    private async Task<T> ConsultarAsync<T>(string sql, object? parametros = null)
    {
        await using var conexao = await banco.Fabrica.AbrirAsync();
        return await conexao.ExecuteScalarAsync<T>(sql, parametros) ?? throw new InvalidOperationException("Consulta sem resultado.");
    }

    [FatoComBanco]
    public async Task MudarCerca_ComecaNaCercaDeHojeEPassaOsLotes()
    {
        var (usuario, fazenda, oeste, leste) = await CriarFazendaAsync();
        await using (var conexao = await banco.Fabrica.AbrirAsync())
            await conexao.ExecuteAsync("""
                WITH l AS (INSERT INTO lote (fazenda_id, nome, categoria, quantidade) VALUES (@fazenda, 'Vacas', 'vaca', 30) RETURNING id)
                INSERT INTO lote_local (lote_id, area_id, desde) SELECT id, @oeste, '2026-11-01' FROM l
                """, new { fazenda, oeste });

        // A cerca de hoje: a divisa de norte a sul em −41,70
        var (previa, linha) = await Repositorio.CercaAtualAsync(fazenda, oeste, leste);
        Assert.Equal(ResultadoJuncao.Ok, previa.Resultado);
        var pontos = ServicoDivisao.LerLinha(linha)!;
        Assert.All(pontos, p => Assert.Equal(-41.70, p.Lon, 4));

        // Muda para −41,703: o pasto de oeste fica menor e o de leste, maior; os nomes ficam
        List<PontoDaLinha> nova = [new(-41.703, -12.49), new(-41.703, -12.51)];
        var conferir = await Repositorio.PreverMudancaAsync(fazenda, oeste, leste, nova);
        Assert.Equal(ResultadoCorte.Ok, conferir.Corte);
        Assert.True(conferir.Partes[0].Tarefas < conferir.Partes[1].Tarefas, "a primeira parte é a de oeste");

        var (corte, erro, novas) = await Repositorio.MudarCercaAsync(new PedidoMudanca(fazenda, oeste, leste, nova, "Manga de cima", "Manga de baixo", usuario, Hoje));
        Assert.Equal(ResultadoCorte.Ok, corte);
        Assert.Null(erro);
        Assert.Equal(2, novas!.Count);
        Assert.Equal(0, await ConsultarAsync<int>("SELECT count(*)::int FROM area WHERE id IN (@oeste, @leste) AND ativa", new { oeste, leste }));
        Assert.Equal("Manga de cima", await ConsultarAsync<string>("SELECT nome FROM area WHERE id = @id AND ativa AND leitura_liberada", new { id = novas[0] }));
        Assert.Equal(novas[0], await ConsultarAsync<Guid>("SELECT area_id FROM lote_local WHERE ate IS NULL AND area_id = ANY(@novas)", new { novas = novas.ToArray() }));
        var mudada = Assert.Single(await Repositorio.CercasMudadasAsync(fazenda));
        Assert.Equal(("Manga de cima", "Manga de baixo", oeste), (mudada.NomeA, mudada.NomeB, mudada.AreaAId));
    }

    [FatoComBanco]
    public async Task MudarCerca_LinhaQueNaoAtravessa_NaoMudaNada()
    {
        var (usuario, fazenda, oeste, leste) = await CriarFazendaAsync();
        List<PontoDaLinha> curta = [new(-41.703, -12.49), new(-41.703, -12.50)];
        var (corte, erro, novas) = await Repositorio.MudarCercaAsync(new PedidoMudanca(fazenda, oeste, leste, curta, "A", "B", usuario, Hoje));
        Assert.Equal(ResultadoCorte.NaoAtravessou, corte);
        Assert.NotNull(erro);
        Assert.Null(novas);
        Assert.Equal(2, await ConsultarAsync<int>("SELECT count(*)::int FROM area WHERE id IN (@oeste, @leste) AND ativa", new { oeste, leste }));
    }

    [FatoComBanco]
    public async Task Rascunho_GuardaContinuaEApagaAoDividir()
    {
        var (usuario, fazenda, oeste, _) = await CriarFazendaAsync();
        Assert.True(await Repositorio.GuardarRascunhoAsync(fazenda, oeste, [new(-41.705, -12.489)], usuario));
        Assert.True(await Repositorio.GuardarRascunhoAsync(fazenda, oeste, [new(-41.705, -12.489), new(-41.705, -12.50)], usuario));
        var rascunho = await Repositorio.RascunhoAsync(oeste);
        Assert.Equal(2, ServicoDivisao.LerRascunho(rascunho!.Linha)!.Count);
        Assert.Equal("Manga de cima", Assert.Single(await Repositorio.RascunhosAsync(fazenda)).AreaNome);
        // Área de outra fazenda: não guarda
        Assert.False(await Repositorio.GuardarRascunhoAsync(Guid.NewGuid(), oeste, [new(-41.705, -12.489)], usuario));

        var dividiu = await Repositorio.DividirAsync(new PedidoDivisao(fazenda, oeste, [new(-41.705, -12.485), new(-41.705, -12.515)],
            "Piquete 1", "Piquete 2", new Dictionary<Guid, int>(), usuario, Hoje), aprovarAgora: true);
        Assert.True(dividiu.Gravou, dividiu.Erro);
        Assert.Null(await Repositorio.RascunhoAsync(oeste));
    }

    [FatoComBanco]
    public async Task Tentativas_ContaOsErrosPorCercaSalva()
    {
        var (_, fazenda, _, _) = await CriarFazendaAsync();
        var desde = DateTimeOffset.UtcNow.AddMinutes(-1);
        await Repositorio.RegistrarTentativaAsync(fazenda, "dividir", ResultadoTentativa.BarradaFim);
        await Repositorio.RegistrarTentativaAsync(fazenda, "dividir", ResultadoTentativa.BarradaNo);
        await Repositorio.RegistrarTentativaAsync(fazenda, "dividir", ResultadoTentativa.Recusada, "nao_atravessou");
        await Repositorio.RegistrarTentativaAsync(fazenda, "dividir", ResultadoTentativa.Conferida);
        await Repositorio.RegistrarTentativaAsync(fazenda, "mudar", ResultadoTentativa.Salva);
        await Repositorio.RegistrarTentativaAsync(fazenda, "dividir", ResultadoTentativa.Salva);

        var resumo = await Repositorio.ResumoTentativasAsync(desde);
        Assert.Equal(2, resumo.Barradas);
        Assert.Equal(3, resumo.Erros);
        Assert.Equal(2, resumo.Salvas);
        Assert.Equal(1.5m, resumo.ErrosPorCerca);
        Assert.Equal(1, resumo.Recusas["nao_atravessou"]);
    }
}

/// <summary>A trava do banco: o desenho de uma fazenda não entra na fazenda vizinha já cadastrada (o KML do administrador).</summary>
public sealed class VizinhasNoBancoTestes(BancoDeTeste banco) : IClassFixture<BancoDeTeste>
{
    private static string Retangulo(double oeste, double sul, double leste, double norte) =>
        FormattableString.Invariant($"MULTIPOLYGON((({oeste} {sul},{leste} {sul},{leste} {norte},{oeste} {norte},{oeste} {sul})))");

    private async Task<Guid> FazendaAsync(string nome, string? geom)
    {
        await using var conexao = await banco.Fabrica.AbrirAsync();
        var usuario = await conexao.ExecuteScalarAsync<Guid>(
            "INSERT INTO usuario (nome, login, senha_hash, perfil) VALUES ('Vizinho', @login, 'x', 'produtor') RETURNING id",
            new { login = Guid.NewGuid().ToString("N") });
        return await conexao.ExecuteScalarAsync<Guid>("""
            INSERT INTO fazenda (nome, municipio, uf, usuario_id, geom)
            VALUES (@nome, 'Jacobina', 'BA', @usuario, CASE WHEN @geom IS NULL THEN NULL ELSE ST_GeomFromText(@geom, 4674) END)
            RETURNING id
            """, new { nome, usuario, geom });
    }

    [FatoComBanco]
    public async Task FazendaPorCimaDaVizinha_ORecusadoComONome()
    {
        // De antes da trava: duas fazendas encavaladas (longe das outras) aparecem no aviso da área técnica
        var antiga = await FazendaAsync("Antiga", Retangulo(-40.21, -12.51, -40.19, -12.49));
        await FazendaAsync("Encavalada", Retangulo(-40.195, -12.51, -40.17, -12.49));
        var (nome, tarefas) = Assert.Single(await new RepositorioFazendas(banco.Fabrica).VizinhasInvadidasAsync(antiga));
        Assert.Equal("Encavalada", nome);
        Assert.InRange(tarefas, 200m, 400m); // a faixa encavalada: uns 550 m por 2,2 km

        await banco.LigarTravaDasVizinhasAsync();
        await FazendaAsync("Campo Formoso", Retangulo(-41.71, -12.51, -41.69, -12.49));
        // Divisa que encosta (folga da cerca traçada à mão): aceita
        await FazendaAsync("Vizinha de leste", Retangulo(-41.69002, -12.51, -41.67, -12.49));

        // Entra uns 200 m na Campo Formoso: recusada, com o nome dela e quanto entra
        var erro = await Assert.ThrowsAsync<Npgsql.PostgresException>(() => FazendaAsync("Invasora", Retangulo(-41.73, -12.51, -41.708, -12.49)));
        Assert.Equal(Npgsql.PostgresErrorCodes.CheckViolation, erro.SqlState);
        Assert.Contains("Campo Formoso", erro.MessageText);
        Assert.Contains("tarefas", erro.MessageText);

        // O KML que chega depois (fazenda cadastrada sem desenho) passa pela mesma trava
        var semDesenho = await FazendaAsync("Sem desenho", null);
        await using var conexao = await banco.Fabrica.AbrirAsync();
        await Assert.ThrowsAsync<Npgsql.PostgresException>(() => conexao.ExecuteAsync(
            "UPDATE fazenda SET geom = ST_GeomFromText(@geom, 4674) WHERE id = @semDesenho",
            new { geom = Retangulo(-41.70, -12.50, -41.68, -12.48), semDesenho }));
    }
}
