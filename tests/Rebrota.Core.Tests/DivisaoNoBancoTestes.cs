using Dapper;
using Npgsql;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Tests;

/// <summary>
/// Divisão de área no banco de verdade (PostGIS): o corte, as travas do banco (dentro da fazenda, sem
/// sobreposição), a área de outra fazenda e a aprovação com um único pedido de processamento.
/// Cada teste cria a própria fazenda: um quadrado de cerca de 2,2 km de lado, com a "Área aberta" a oeste
/// (de −41,71 a −41,695) e a "Caatinga" a leste (de −41,695 a −41,69).
/// </summary>
public sealed class DivisaoNoBancoTestes(BancoDeTeste banco) : IClassFixture<BancoDeTeste>
{
    private static readonly DateOnly Hoje = new(2026, 11, 17);
    private static readonly ServicoDivisao Regra = new(Frases.Padrao, new ConfiguracaoDivisao());

    private RepositorioDivisao Repositorio => new(banco.Fabrica, Regra);

    private sealed record Cenario(Guid UsuarioId, Guid FazendaId, Guid AreaAbertaId, Guid CaatingaId);

    private static string Retangulo(double oeste, double sul, double leste, double norte) =>
        FormattableString.Invariant($"MULTIPOLYGON((({oeste} {sul},{leste} {sul},{leste} {norte},{oeste} {norte},{oeste} {sul})))");

    private async Task<Cenario> CriarFazendaAsync()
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
        var aberta = await Area("Área aberta", "pasto", Retangulo(-41.71, -12.51, -41.695, -12.49));
        var caatinga = await Area("Caatinga", "caatinga", Retangulo(-41.695, -12.51, -41.69, -12.49));
        return new Cenario(usuario, fazenda, aberta, caatinga);
    }

    private async Task<Guid> CriarLoteAsync(Cenario cenario, string nome, Guid areaId)
    {
        await using var conexao = await banco.Fabrica.AbrirAsync();
        var lote = await conexao.ExecuteScalarAsync<Guid>(
            "INSERT INTO lote (fazenda_id, nome, categoria, quantidade) VALUES (@FazendaId, @nome, 'garrote', 40) RETURNING id",
            new { cenario.FazendaId, nome });
        await conexao.ExecuteAsync("INSERT INTO lote_local (lote_id, area_id, desde) VALUES (@lote, @areaId, @desde)",
            new { lote, areaId, desde = Hoje.AddDays(-30) });
        return lote;
    }

    /// <summary>Linha de norte a sul na longitude dada, começando e terminando fora da fazenda.</summary>
    private static List<PontoDaLinha> NorteSul(double lon) => [new(lon, -12.485), new(lon, -12.515)];

    private static PedidoDivisao Pedido(Cenario c, Guid areaId, List<PontoDaLinha> linha, Dictionary<Guid, int>? lotes = null) =>
        new(c.FazendaId, areaId, linha, "Manga dos bezerros", "Manga dos garrotes", lotes ?? [], c.UsuarioId, Hoje);

    private async Task<T> ConsultarAsync<T>(string sql, object? parametros = null)
    {
        await using var conexao = await banco.Fabrica.AbrirAsync();
        return await conexao.ExecuteScalarAsync<T>(sql, parametros) ?? throw new InvalidOperationException("Consulta sem resultado.");
    }

    [FatoComBanco]
    public async Task Dividir_LinhaQueNaoCortaAArea_NaoGravaNada()
    {
        var c = await CriarFazendaAsync();
        // A linha passa só pela Caatinga: não atravessa a Área aberta
        var resultado = await Repositorio.DividirAsync(Pedido(c, c.AreaAbertaId, NorteSul(-41.692)), aprovarAgora: false);

        Assert.False(resultado.Gravou);
        Assert.Equal(ResultadoCorte.NaoAtravessou, resultado.Corte);
        Assert.Equal(Frases.Padrao.Divisao.NaoAtravessou, resultado.Erro);
        Assert.True(await ConsultarAsync<bool>("SELECT ativa FROM area WHERE id = @AreaAbertaId", c));
        Assert.Equal(0, await ConsultarAsync<int>("SELECT count(*)::int FROM divisao_area WHERE fazenda_id = @FazendaId", c));

        // Linha que entra na área e não sai do outro lado também não corta
        var (corte, _) = await Repositorio.CortarAsync(c.AreaAbertaId, [new(-41.70, -12.485), new(-41.70, -12.50)]);
        Assert.Equal(ResultadoCorte.NaoAtravessou, corte);
    }

    [FatoComBanco]
    public async Task Renomear_TrocaONomeEGuardaOOriginal()
    {
        var c = await CriarFazendaAsync();
        var areas = new RepositorioAreas(banco.Fabrica);

        Assert.Null(await areas.RenomearAsync(c.FazendaId, new Dictionary<Guid, string> { [c.AreaAbertaId] = "Manga do riacho" }, c.UsuarioId, Hoje));
        Assert.Equal("Manga do riacho", await ConsultarAsync<string>("SELECT nome FROM area WHERE id = @AreaAbertaId", c));
        Assert.Equal("Área aberta", await ConsultarAsync<string>("SELECT nome_original FROM area WHERE id = @AreaAbertaId", c));
        var troca = Assert.Single(await areas.TrocasDeNomeAsync(c.FazendaId));
        Assert.Equal(("Área aberta", "Manga do riacho", Hoje), (troca.NomeAntigo, troca.NomeNovo, troca.Data));
        var emUso = await areas.NomesEmUsoAsync(c.FazendaId);
        Assert.Contains(new NomeEmUso(c.AreaAbertaId, "Área aberta"), emUso);
        Assert.Contains(new NomeEmUso(c.CaatingaId, "Caatinga"), emUso);

        // Nome de outra área ativa: o banco recusa e nada muda
        Assert.NotNull(await areas.RenomearAsync(c.FazendaId, new Dictionary<Guid, string> { [c.AreaAbertaId] = "caatinga" }, c.UsuarioId, Hoje));
        Assert.Equal("Manga do riacho", await ConsultarAsync<string>("SELECT nome FROM area WHERE id = @AreaAbertaId", c));
    }

    [FatoComBanco]
    public async Task Cortar_LinhaComNo_DizQueCruzouNaoQueFaltamPontos()
    {
        var c = await CriarFazendaAsync();
        // Atravessa a área, mas no meio volta e passa por cima do próprio traço (os pontos amontoados do print)
        List<PontoDaLinha> comNo = [new(-41.705, -12.485), new(-41.705, -12.50), new(-41.700, -12.498), new(-41.700, -12.502),
            new(-41.707, -12.499), new(-41.705, -12.515)];
        var (corte, _) = await Repositorio.CortarAsync(c.AreaAbertaId, comNo);
        Assert.Equal(ResultadoCorte.LinhaCruzada, corte);
        Assert.Equal(Frases.Padrao.Divisao.LinhaCruzada, Regra.Mensagem(corte, []));
    }

    [FatoComBanco]
    public async Task Cortar_PontaColadaNaCerca_Atravessa()
    {
        var c = await CriarFazendaAsync();
        // As duas pontas exatamente em cima da cerca da área (o ímã do celular cola o ponto nela)
        var (corte, partes) = await Repositorio.CortarAsync(c.AreaAbertaId, [new(-41.70, -12.49), new(-41.70, -12.51)]);
        Assert.Equal(ResultadoCorte.Ok, corte);
        Assert.Equal(2, partes.Count);
    }

    [FatoComBanco]
    public async Task Dividir_ParteMenorQueOMinimo_NaoGravaNada()
    {
        var c = await CriarFazendaAsync();
        // Uns 4 m da cerca oeste: a faixa tem cerca de 2 tarefas
        var resultado = await Repositorio.DividirAsync(Pedido(c, c.AreaAbertaId, NorteSul(-41.70996)), aprovarAgora: false);

        Assert.False(resultado.Gravou);
        Assert.Equal(ResultadoCorte.PartePequena, resultado.Corte);
        Assert.Contains("pelo menos 3 tarefas", resultado.Erro);
        Assert.Equal(0, await ConsultarAsync<int>("SELECT count(*)::int FROM area WHERE fazenda_id = @FazendaId", c) - 2);
    }

    [FatoComBanco]
    public async Task Dividir_LinhaQueAtravessaDuasVezes_MaisDeDuasPartes()
    {
        var c = await CriarFazendaAsync();
        // Entra pelo norte, sai pelo sul, volta e sai de novo pelo norte: três partes
        List<PontoDaLinha> zigue = [new(-41.705, -12.485), new(-41.705, -12.515), new(-41.700, -12.515), new(-41.700, -12.485)];
        var (corte, partes) = await Repositorio.CortarAsync(c.AreaAbertaId, zigue);
        Assert.Equal(ResultadoCorte.MaisDeDuasPartes, corte);
        Assert.Equal(3, partes.Count);
    }

    [FatoComBanco]
    public async Task Dividir_Ok_DesativaAOriginalMoveOsLotesERegistra()
    {
        var c = await CriarFazendaAsync();
        var lote = await CriarLoteAsync(c, "Garrotes", c.AreaAbertaId);
        var naCaatinga = await CriarLoteAsync(c, "Vacas", c.CaatingaId);

        var resultado = await Repositorio.DividirAsync(Pedido(c, c.AreaAbertaId, NorteSul(-41.70), new() { [lote] = 2 }), aprovarAgora: false);

        Assert.True(resultado.Gravou, resultado.Erro);
        var divisao = await Repositorio.ObterAsync(resultado.DivisaoId!.Value);
        Assert.NotNull(divisao);
        Assert.False(divisao.Aprovada);
        Assert.Null(divisao.ProcessamentoId);
        // A parte 1 é a maior (a oeste, 0,01°), a parte 2 a menor (0,005°)
        Assert.True(divisao.TarefasA > divisao.TarefasB);
        Assert.Equal("Manga dos bezerros", divisao.NomeA);

        await using var conexao = await banco.Fabrica.AbrirAsync();
        Assert.False(await conexao.ExecuteScalarAsync<bool>("SELECT ativa FROM area WHERE id = @AreaAbertaId", c));
        Assert.Equal(2, await conexao.ExecuteScalarAsync<int>(
            "SELECT count(*)::int FROM area WHERE id IN (@AreaAId, @AreaBId) AND ativa AND NOT leitura_liberada AND tipo = 'pasto'", divisao));
        // O lote foi para a parte 2, com o lugar anterior fechado hoje (nada apagado); o da Caatinga ficou
        var locais = (await conexao.QueryAsync<(Guid? AreaId, DateOnly Desde, DateOnly? Ate)>(
            "SELECT area_id, desde, ate FROM lote_local WHERE lote_id = @lote ORDER BY desde, id", new { lote })).ToList();
        Assert.Equal(2, locais.Count);
        Assert.Equal((c.AreaAbertaId, Hoje), (locais[0].AreaId!.Value, locais[0].Ate!.Value));
        Assert.Equal((divisao.AreaBId, Hoje, (DateOnly?)null), (locais[1].AreaId!.Value, locais[1].Desde, locais[1].Ate));
        Assert.Equal(c.CaatingaId, await conexao.ExecuteScalarAsync<Guid>("SELECT area_id FROM lote_local WHERE lote_id = @naCaatinga AND ate IS NULL", new { naCaatinga }));
        // Sem aprovação, nenhum pedido de processamento
        Assert.Equal(0, await conexao.ExecuteScalarAsync<int>("SELECT count(*)::int FROM processamento WHERE fazenda_id = @FazendaId", c));
        // Parte nova sem foto: aparece como aguardando, ligada à original
        var aguardando = await Repositorio.PartesAguardandoAsync(c.FazendaId);
        Assert.Equal(2, aguardando.Count);
        Assert.All(aguardando, p => Assert.Equal(("Área aberta", false), (p.OriginalNome, p.Aprovada)));

        // A mesma área não se divide de novo
        var deNovo = await Repositorio.DividirAsync(Pedido(c, c.AreaAbertaId, NorteSul(-41.705)), aprovarAgora: false);
        Assert.False(deNovo.Gravou);
    }

    [FatoComBanco]
    public async Task Dividir_LoteSemParteEscolhida_NaoGrava()
    {
        var c = await CriarFazendaAsync();
        await CriarLoteAsync(c, "Garrotes", c.AreaAbertaId);
        var resultado = await Repositorio.DividirAsync(Pedido(c, c.AreaAbertaId, NorteSul(-41.70)), aprovarAgora: false);
        Assert.False(resultado.Gravou);
        Assert.True(await ConsultarAsync<bool>("SELECT ativa FROM area WHERE id = @AreaAbertaId", c));
    }

    [FatoComBanco]
    public async Task Banco_RecusaAreaPorCimaDeOutraOuForaDaFazenda()
    {
        var c = await CriarFazendaAsync();
        await using var conexao = await banco.Fabrica.AbrirAsync();
        Task Inserir(string nome, string tipo, string geom) => conexao.ExecuteAsync("""
            INSERT INTO area (fazenda_id, nome, nome_original, tipo, geom) VALUES (@FazendaId, @nome, @nome, @tipo, ST_GeomFromText(@geom, 4674))
            """, new { c.FazendaId, nome, tipo, geom });

        // Pasto por cima da Caatinga
        var sobreposta = await Assert.ThrowsAsync<PostgresException>(() => Inserir("Manga nova", "pasto", Retangulo(-41.697, -12.50, -41.693, -12.495)));
        Assert.Equal(PostgresErrorCodes.CheckViolation, sobreposta.SqlState);
        Assert.Contains("por cima", sobreposta.MessageText);
        // Fora do desenho da fazenda
        var fora = await Assert.ThrowsAsync<PostgresException>(() => Inserir("Vizinho", "piquete", Retangulo(-41.689, -12.50, -41.685, -12.495)));
        Assert.Contains("sai do desenho da fazenda", fora.MessageText);
        // Represa pode ficar por cima do pasto (e fora da fazenda: o gado bebe na aguada vizinha)
        await Inserir("Açude", "represa", Retangulo(-41.705, -12.50, -41.704, -12.499));
        // Piquete dentro do pasto também pode
        await Inserir("Piquete 1", "piquete", Retangulo(-41.709, -12.509, -41.708, -12.508));

        // Depois da divisão, reativar a original deixaria a área por cima das partes
        var resultado = await Repositorio.DividirAsync(Pedido(c, c.AreaAbertaId, NorteSul(-41.70)), aprovarAgora: false);
        Assert.True(resultado.Gravou, resultado.Erro);
        var reativar = await Assert.ThrowsAsync<PostgresException>(() =>
            conexao.ExecuteAsync("UPDATE area SET ativa = true WHERE id = @AreaAbertaId", c));
        Assert.Equal(PostgresErrorCodes.CheckViolation, reativar.SqlState);
    }

    [FatoComBanco]
    public async Task AreaDeOutraFazenda_NaoEncontrada()
    {
        var minha = await CriarFazendaAsync();
        var outra = await CriarFazendaAsync();

        // A página procura a área a partir da fazenda da rota: área de outra fazenda vira 404
        Assert.Null(await Repositorio.AreaParaDividirAsync(minha.FazendaId, outra.AreaAbertaId));
        Assert.NotNull(await Repositorio.AreaParaDividirAsync(outra.FazendaId, outra.AreaAbertaId));
        // E a gravação também confere: nada muda na outra fazenda
        var resultado = await Repositorio.DividirAsync(Pedido(minha, outra.AreaAbertaId, NorteSul(-41.70)), aprovarAgora: false);
        Assert.False(resultado.Gravou);
        Assert.True(await ConsultarAsync<bool>("SELECT ativa FROM area WHERE id = @AreaAbertaId", outra));
        // O produtor que não é dono não divide (a página responde 404)
        Assert.False(ServicoDivisao.PodeDividir(outra.UsuarioId, minha.UsuarioId, suporte: false));
    }

    [FatoComBanco]
    public async Task Aprovar_GravaUmUnicoPedidoDeProcessamento()
    {
        await LimparFilaAsync();
        var c = await CriarFazendaAsync();
        var divisaoId = (await Repositorio.DividirAsync(Pedido(c, c.AreaAbertaId, NorteSul(-41.70)), aprovarAgora: false)).DivisaoId!.Value;

        var primeira = await Repositorio.AprovarAsync(divisaoId, c.UsuarioId);
        var segunda = await Repositorio.AprovarAsync(divisaoId, c.UsuarioId);

        Assert.NotNull(primeira);
        Assert.True(primeira.PedidoNovo);
        Assert.NotNull(segunda);
        Assert.True(segunda.JaEstavaAprovada);
        Assert.Equal(primeira.ProcessamentoId, segunda.ProcessamentoId);
        await using var conexao = await banco.Fabrica.AbrirAsync();
        var pedidos = (await conexao.QueryAsync<(string Origem, string Status, DateOnly? Desde)>(
            "SELECT origem, status, historico_desde FROM processamento WHERE fazenda_id = @FazendaId", c)).ToList();
        Assert.Equal(("divisao", "pendente", (DateOnly?)new DateOnly(2018, 1, 1)), Assert.Single(pedidos));
        var divisao = await Repositorio.ObterAsync(divisaoId);
        Assert.Equal(primeira.ProcessamentoId, divisao!.ProcessamentoId);
        Assert.Equal(2, await conexao.ExecuteScalarAsync<int>(
            "SELECT count(*)::int FROM area WHERE id IN (@AreaAId, @AreaBId) AND leitura_liberada", divisao));
        // A parte continua "aguardando leitura" até a primeira foto, agora como aprovada
        Assert.All(await Repositorio.PartesAguardandoAsync(c.FazendaId), p => Assert.True(p.Aprovada));

        // Outra divisão aprovada com o pedido ainda na fila usa o mesmo pedido (o banco aceita um pendente por vez)
        var outra = await CriarFazendaAsync();
        var outraId = (await Repositorio.DividirAsync(Pedido(outra, outra.AreaAbertaId, NorteSul(-41.70)), aprovarAgora: false)).DivisaoId!.Value;
        var terceira = await Repositorio.AprovarAsync(outraId, outra.UsuarioId);
        Assert.False(terceira!.PedidoNovo);
        Assert.Equal(primeira.ProcessamentoId, terceira.ProcessamentoId);
        Assert.Equal(1, await conexao.ExecuteScalarAsync<int>("SELECT count(*)::int FROM processamento WHERE status = 'pendente'"));
    }

    [FatoComBanco]
    public async Task AprovacaoAutomatica_JaSaiAprovada()
    {
        await LimparFilaAsync();
        var c = await CriarFazendaAsync();
        var resultado = await Repositorio.DividirAsync(Pedido(c, c.AreaAbertaId, NorteSul(-41.70)), aprovarAgora: true);
        var divisao = await Repositorio.ObterAsync(resultado.DivisaoId!.Value);
        Assert.True(divisao!.Aprovada);
        Assert.True(divisao.AprovacaoAutomatica);
        Assert.Null(divisao.AprovadaPorNome);
        Assert.Equal(1, await ConsultarAsync<int>("SELECT count(*)::int FROM processamento WHERE status = 'pendente'"));
    }

    [FatoComBanco]
    public async Task RegistroDaDivisao_NaoSeApagaNemSeEdita()
    {
        var c = await CriarFazendaAsync();
        var divisaoId = (await Repositorio.DividirAsync(Pedido(c, c.AreaAbertaId, NorteSul(-41.70)), aprovarAgora: false)).DivisaoId!.Value;
        await using var conexao = await banco.Fabrica.AbrirAsync();
        await Assert.ThrowsAsync<PostgresException>(() => conexao.ExecuteAsync("DELETE FROM divisao_area WHERE id = @divisaoId", new { divisaoId }));
        await Assert.ThrowsAsync<PostgresException>(() => conexao.ExecuteAsync("UPDATE divisao_area SET data = data - 1 WHERE id = @divisaoId", new { divisaoId }));
    }

    [FatoComBanco]
    public async Task Desfazer_VoltaAAreaInteira_LotesVoltam_NomesFicamLivres()
    {
        var c = await CriarFazendaAsync();
        var lote = await CriarLoteAsync(c, "Garrotes", c.AreaAbertaId);
        var divisaoId = (await Repositorio.DividirAsync(Pedido(c, c.AreaAbertaId, NorteSul(-41.70), new() { [lote] = 2 }), aprovarAgora: false)).DivisaoId!.Value;
        var dividida = (await Repositorio.ObterAsync(divisaoId))!;
        Assert.True(dividida.Editavel);

        Assert.Null(await Repositorio.DesfazerAsync(c.FazendaId, divisaoId, c.UsuarioId, Hoje));

        var desfeita = (await Repositorio.ObterAsync(divisaoId))!;
        Assert.True(desfeita.Desfeita);
        Assert.Equal(Hoje, desfeita.DesfeitaData);
        Assert.False(desfeita.Editavel);
        await using var conexao = await banco.Fabrica.AbrirAsync();
        Assert.True(await conexao.ExecuteScalarAsync<bool>("SELECT ativa FROM area WHERE id = @AreaAbertaId", c));
        Assert.Equal(0, await conexao.ExecuteScalarAsync<int>("SELECT count(*)::int FROM area WHERE id IN (@AreaAId, @AreaBId) AND ativa", desfeita));
        // O lote voltou para a área inteira; o histórico tem as três passagens
        var locais = (await conexao.QueryAsync<Guid>("SELECT area_id FROM lote_local WHERE lote_id = @lote ORDER BY desde, id", new { lote })).ToList();
        Assert.Equal([c.AreaAbertaId, desfeita.AreaBId, c.AreaAbertaId], locais);
        Assert.Empty(await Repositorio.PartesAguardandoAsync(c.FazendaId));
        // Não se desfaz duas vezes, e a desfeita não se aprova
        Assert.NotNull(await Repositorio.DesfazerAsync(c.FazendaId, divisaoId, c.UsuarioId, Hoje));
        Assert.Null(await Repositorio.AprovarAsync(divisaoId, c.UsuarioId));

        // Divide de novo, com os mesmos nomes
        Assert.DoesNotContain("Manga dos bezerros", await Repositorio.NomesEmUsoAsync(c.FazendaId));
        var deNovo = await Repositorio.DividirAsync(Pedido(c, c.AreaAbertaId, NorteSul(-41.705), new() { [lote] = 1 }), aprovarAgora: false);
        Assert.True(deNovo.Gravou, deNovo.Erro);
    }

    [FatoComBanco]
    public async Task MudarALinha_TrocaADivisaoNumaTransacao_LoteVaiDiretoParaAParteNova()
    {
        var c = await CriarFazendaAsync();
        var lote = await CriarLoteAsync(c, "Garrotes", c.AreaAbertaId);
        var antigaId = (await Repositorio.DividirAsync(Pedido(c, c.AreaAbertaId, NorteSul(-41.70), new() { [lote] = 2 }), aprovarAgora: false)).DivisaoId!.Value;
        var antiga = (await Repositorio.ObterAsync(antigaId))!;
        // Os nomes das partes que vão sair ficam livres para a nova
        Assert.DoesNotContain("Manga dos bezerros", await Repositorio.NomesEmUsoAsync(c.FazendaId, [antiga.AreaAId, antiga.AreaBId]));

        // Linha que não serve: nada muda (a divisão antiga continua valendo)
        var ruim = await Repositorio.DividirAsync(Pedido(c, c.AreaAbertaId, NorteSul(-41.692), new() { [lote] = 1 }) with { Substitui = antigaId }, aprovarAgora: false);
        Assert.False(ruim.Gravou);
        Assert.True((await Repositorio.ObterAsync(antigaId))!.Editavel);

        var nova = await Repositorio.DividirAsync(Pedido(c, c.AreaAbertaId, NorteSul(-41.705), new() { [lote] = 1 }) with { Substitui = antigaId }, aprovarAgora: false);
        Assert.True(nova.Gravou, nova.Erro);
        Assert.True((await Repositorio.ObterAsync(antigaId))!.Desfeita);
        var divisao = (await Repositorio.ObterAsync(nova.DivisaoId!.Value))!;
        Assert.Equal("Manga dos bezerros", divisao.NomeA);

        await using var conexao = await banco.Fabrica.AbrirAsync();
        Assert.False(await conexao.ExecuteScalarAsync<bool>("SELECT ativa FROM area WHERE id = @AreaAbertaId", c));
        // Da parte antiga direto para a nova, sem passar pela área inteira
        var locais = (await conexao.QueryAsync<Guid>("SELECT area_id FROM lote_local WHERE lote_id = @lote ORDER BY desde, id", new { lote })).ToList();
        Assert.Equal([c.AreaAbertaId, antiga.AreaBId, divisao.AreaAId], locais);
        Assert.Equal(2, await conexao.ExecuteScalarAsync<int>(
            "SELECT count(*)::int FROM area WHERE fazenda_id = @FazendaId AND ativa AND tipo = 'pasto'", c));
    }

    [FatoComBanco]
    public async Task Desfazer_ParteDivididaDeNovo_Recusa()
    {
        var c = await CriarFazendaAsync();
        var primeiraId = (await Repositorio.DividirAsync(Pedido(c, c.AreaAbertaId, NorteSul(-41.70)), aprovarAgora: false)).DivisaoId!.Value;
        var primeira = (await Repositorio.ObterAsync(primeiraId))!;
        var segunda = await Repositorio.DividirAsync(Pedido(c, primeira.AreaAId, NorteSul(-41.705)) with { NomeA = "Oeste 1", NomeB = "Oeste 2" }, aprovarAgora: false);
        Assert.True(segunda.Gravou, segunda.Erro);

        Assert.Null(await Repositorio.EditavelAsync(c.FazendaId, primeiraId));
        Assert.Contains("dividida de novo", await Repositorio.DesfazerAsync(c.FazendaId, primeiraId, c.UsuarioId, Hoje));
        // De outra fazenda: não acha
        var outra = await CriarFazendaAsync();
        Assert.Null(await Repositorio.EditavelAsync(outra.FazendaId, segunda.DivisaoId!.Value));
        Assert.NotNull(await Repositorio.DesfazerAsync(outra.FazendaId, segunda.DivisaoId!.Value, outra.UsuarioId, Hoje));
        Assert.Null(await Repositorio.DesfazerAsync(c.FazendaId, segunda.DivisaoId!.Value, c.UsuarioId, Hoje));
    }

    // O pedido pendente é um só no banco inteiro: o teste que conta pedidos começa com a fila vazia
    private async Task LimparFilaAsync()
    {
        await using var conexao = await banco.Fabrica.AbrirAsync();
        await conexao.ExecuteAsync("UPDATE processamento SET status = 'concluido', inicio = now(), fim = now() WHERE status = 'pendente'");
    }
}
