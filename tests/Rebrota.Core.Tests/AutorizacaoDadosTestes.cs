using System.Text.RegularExpressions;
using Dapper;
using Npgsql;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Tests;

/// <summary>
/// Consulta por CAR, fase 3: a autorização do produtor para o agente de crédito ver os dados da fazenda (prazo no fuso
/// da Bahia, renovação), o retrato só com as partes autorizadas e o fluxo no banco, com cada recusa dos gatilhos.
/// </summary>
public sealed partial class AutorizacaoDadosTestes(BancoDeTeste banco) : IClassFixture<BancoDeTeste>
{
    private const string Codigo = "BA-2905800-0F3C9A71D2E84B6A9C05E1D7B4A28F63";
    private static readonly DateOnly Hoje = new(2026, 12, 3);
    private static readonly ServicoAutorizacaoDados Regra = new(Frases.Padrao);
    private static readonly ServicoRetratoCredito Retrato = new(new ServicoRelatorioSeca(Frases.Padrao), Frases.Padrao);
    private static readonly FrasesDadosDaFazenda TA = Frases.Padrao.ConsultaCar.Dados;
    private static readonly FrasesAutorizacaoDados TP = Frases.Padrao.AutorizacaoDados;

    private static AutorizacaoDados Aceita(DateOnly aceite, DateTimeOffset? revogado = null, long? substituida = null) => new()
    {
        Id = 1, ProfissionalId = Guid.NewGuid(), ProdutorId = Guid.NewGuid(), FazendaId = Guid.NewGuid(), PedidoPor = PedidoPor.Profissional,
        Partes = ServicoAutorizacaoDados.PartesPadrao, PedidoEm = new DateTimeOffset(aceite.ToDateTime(new TimeOnly(9, 0)), TimeSpan.FromHours(-3)),
        AceitoEm = new DateTimeOffset(aceite.ToDateTime(new TimeOnly(10, 0)), TimeSpan.FromHours(-3)),
        ValidaAte = ServicoAutorizacaoDados.ValidaAte(aceite), RevogadoEm = revogado, SubstituidaPor = substituida,
    };

    // ------------------------------------------------------------------ prazo

    [Fact]
    public void PelaFazenda_SoAntesDoAceite()
    {
        var fazenda = Guid.NewGuid();
        Assert.True(new AutorizacaoDados { PedidoPor = PedidoPor.Profissional, FazendaId = fazenda }.PelaFazenda);
        // Aceito, o pedido pelo celular também ganha a fazenda: não dá para dizer que veio por ela
        Assert.False(new AutorizacaoDados { PedidoPor = PedidoPor.Profissional, FazendaId = fazenda, AceitoEm = DateTimeOffset.UtcNow }.PelaFazenda);
        Assert.False(new AutorizacaoDados { PedidoPor = PedidoPor.Profissional }.PelaFazenda);
        Assert.False(new AutorizacaoDados { PedidoPor = PedidoPor.Produtor, FazendaId = fazenda }.PelaFazenda);
    }

    [Fact]
    public void Prazo_NoventaDiasDoAceite_ValendoAteOUltimoDiaInclusive()
    {
        var a = Aceita(new DateOnly(2026, 9, 4));
        Assert.Equal(new DateOnly(2026, 12, 3), a.ValidaAte);
        // No último dia ainda vale (até 23h59 na Bahia); no dia seguinte, venceu
        Assert.True(ServicoAutorizacaoDados.Valendo(a, Hoje));
        Assert.Equal(0, ServicoAutorizacaoDados.DiasRestantes(a, Hoje));
        Assert.Equal(TA.VenceHoje, Regra.AvisoDePrazo(a, Hoje));
        Assert.False(ServicoAutorizacaoDados.Valendo(a, Hoje.AddDays(1)));
        Assert.Equal(SituacaoAutorizacao.Vencida, ServicoAutorizacaoDados.Situacao(a, Hoje.AddDays(1)));
        Assert.Null(ServicoAutorizacaoDados.DiasRestantes(a, Hoje.AddDays(1)));
        Assert.Equal("Venceu em 4 de dezembro", Regra.AndamentoDoAgente(a, Hoje.AddDays(1)));
        Assert.Equal("Venceu em 4 de dezembro", Regra.AndamentoDoProdutor(a, Hoje.AddDays(1)));
    }

    [Fact]
    public void Prazo_DiaDaBahia_NaoODoServidor()
    {
        // 23h30 de 3 de dezembro na Bahia já é 4 de dezembro em UTC: o dia do aceite é o da Bahia
        var instante = new DateTimeOffset(2026, 12, 4, 2, 30, 0, TimeSpan.Zero);
        Assert.Equal(new DateOnly(2026, 12, 3), HorarioOficial.Dia(instante));
        Assert.Equal(new DateOnly(2027, 3, 3), ServicoAutorizacaoDados.ValidaAte(HorarioOficial.Dia(instante)));
    }

    [Fact]
    public void AvisoDe15Dias_EPedirDeNovo()
    {
        var a = Aceita(Hoje.AddDays(-70));
        Assert.Equal(20, ServicoAutorizacaoDados.DiasRestantes(a, Hoje));
        Assert.Null(Regra.AvisoDePrazo(a, Hoje));
        Assert.False(ServicoAutorizacaoDados.PodePedirDeNovo(a, Hoje));
        Assert.Equal("Pode ver até 23 de dezembro", Regra.AndamentoDoAgente(a, Hoje));

        var perto = Aceita(Hoje.AddDays(-75));
        Assert.Equal(Frases.Preencher(TA.Faltam, ("dias", 15)), Regra.AvisoDePrazo(perto, Hoje));
        Assert.True(ServicoAutorizacaoDados.PodePedirDeNovo(perto, Hoje));
        Assert.Equal(TA.FaltaUm, Regra.AvisoDePrazo(Aceita(Hoje.AddDays(-89)), Hoje));

        // Vencida e tirada: pede de novo pela fazenda. Renovada (trocada por outra): não
        Assert.True(ServicoAutorizacaoDados.PodePedirDeNovo(Aceita(Hoje.AddDays(-100)), Hoje));
        var tirada = Aceita(Hoje.AddDays(-10), revogado: DateTimeOffset.UtcNow);
        Assert.Equal(SituacaoAutorizacao.Tirada, ServicoAutorizacaoDados.Situacao(tirada, Hoje));
        Assert.False(ServicoAutorizacaoDados.Valendo(tirada, Hoje));
        Assert.True(ServicoAutorizacaoDados.PodePedirDeNovo(tirada, Hoje));
        var renovada = Aceita(Hoje.AddDays(-80), substituida: 2);
        Assert.Equal(SituacaoAutorizacao.Renovada, ServicoAutorizacaoDados.Situacao(renovada, Hoje));
        Assert.False(ServicoAutorizacaoDados.Valendo(renovada, Hoje));
        Assert.False(ServicoAutorizacaoDados.PodePedirDeNovo(renovada, Hoje));
        Assert.False(ServicoAutorizacaoDados.PodeTirar(renovada, Hoje));
    }

    [Fact]
    public void Partes_PadraoSemDinheiro_LidasDoFormulario()
    {
        Assert.DoesNotContain(ParteRetrato.Dinheiro, ServicoAutorizacaoDados.PartesPadrao);
        Assert.Equal([ParteRetrato.Chuva, ParteRetrato.Dinheiro], ServicoAutorizacaoDados.LerPartes(["dinheiro", "chuva", "chuva"]));
        Assert.Null(ServicoAutorizacaoDados.LerPartes([]));
        Assert.Null(ServicoAutorizacaoDados.LerPartes(null));
        Assert.Null(ServicoAutorizacaoDados.LerPartes(["chuva", "senha"]));
        Assert.Equal("a fazenda, chuva e seca, rebanho e pasto", Regra.NomeDasPartes(ServicoAutorizacaoDados.PartesPadrao));
        Assert.Equal("gastos", Regra.NomeDasPartes([ParteRetrato.Dinheiro]));
        Assert.All(Enum.GetValues<ParteRetrato>(), p => Assert.False(string.IsNullOrWhiteSpace(Regra.Parte(p).Nome)));
    }

    [Fact]
    public void Aberturas_AgrupadasPeloInstante()
    {
        var primeira = new DateTimeOffset(2026, 12, 1, 13, 0, 0, TimeSpan.Zero);
        var segunda = primeira.AddDays(1);
        var aberturas = ServicoAutorizacaoDados.Aberturas([new(segunda, ParteRetrato.Pasto), new(primeira, ParteRetrato.Chuva),
            new(segunda, ParteRetrato.Chuva), new(primeira, ParteRetrato.Identificacao)]);
        Assert.Equal([segunda, primeira], aberturas.Select(a => a.Quando));
        Assert.Equal([ParteRetrato.Chuva, ParteRetrato.Pasto], aberturas[0].Partes);
    }

    // ------------------------------------------------------------------ retrato

    /// <summary>Siglas e números do satélite que não vão para o texto do produtor nem para o retrato.</summary>
    [GeneratedRegex(@"\b(NDVI|NDTI|PRODES|INPE|IBAMA|ICMBio|SICAR|Sentinel|Landsat|ha)\b|\b0,\d{2,}\b")]
    private static partial Regex Sigla();

    private static DadosDoRetrato Dados(params ParteRetrato[] partes)
    {
        var lote = new LoteResumo { Id = Guid.NewGuid(), Nome = "Vacas paridas", Categoria = CategoriaLote.Vaca, Finalidade = FinalidadeLote.Leite, Quantidade = 18 };
        var garrotes = new LoteResumo { Id = Guid.NewGuid(), Nome = "Garrotes", Categoria = CategoriaLote.Garrote, Finalidade = FinalidadeLote.Corte, Quantidade = 40 };
        return new(new FazendaDoRetrato("Campo Formoso", "Camamu", "BA", 296m, 128.85m, "Cássio"), partes)
        {
            Car = [new CarDoRetrato(Codigo, new DateOnly(2026, 12, 2), "Ana", 4.356m, 1)],
            Chuva = [.. Enumerable.Range(0, 365 * 5).Select(i => new ChuvaDia(Hoje.AddDays(-i), i % 7 == 0 ? 8 : 0))],
            AreasDaSeca = [new AreaDoRelatorio("Manga de baixo", [new LeituraPonto(Hoje.AddMonths(-2), 0.41, 0.1)])],
            Lotes = [lote, garrotes],
            Pesagens = new Dictionary<Guid, IReadOnlyList<Pesagem>>
            {
                [garrotes.Id] = [new Pesagem(Hoje.AddDays(-20), 312.5m, 40), new Pesagem(Hoje.AddMonths(-8), 250m, 40)],
            },
            Vendas = [new Venda(1, garrotes.Id, "Garrotes", Hoje.AddMonths(-3), 10, 420m, null, 32_000m, null, false),
                      new Venda(2, garrotes.Id, "Garrotes", Hoje.AddMonths(-13), 5, 400m, null, 15_000m, null, false)],
            Pastos = [new SituacaoArea(Guid.NewGuid(), "Manga de baixo", TipoArea.Pasto, 38.5m, Selo.Atencao, Situacao.Abaixo,
                "Mais seco que o normal para dezembro.", null, null, null, null, null, null, Hoje.AddDays(-5), 2, 6, null)],
            Fixos = [new CustoFixo(1, CategoriaCusto.MaoDeObra, "Vaqueiro", 1_800m, new DateOnly(Hoje.Year - 1, 1, 1), true, null)],
            Gastos = [new Despesa(1, CategoriaDespesa.Medicamentos, null, 450m, Hoje.AddDays(-30), null, null)],
        };
    }

    [Fact]
    public void Retrato_SoAsPartesAutorizadas_SemDinheiroPorPadrao()
    {
        var r = Retrato.Montar(Dados([.. ServicoAutorizacaoDados.PartesPadrao]), Hoje);
        Assert.NotNull(r.Identificacao);
        Assert.NotNull(r.Chuva);
        Assert.NotNull(r.Rebanho);
        Assert.NotNull(r.Pasto);
        Assert.Null(r.Dinheiro);

        var soChuva = Retrato.Montar(Dados(ParteRetrato.Chuva), Hoje);
        Assert.Equal([ParteRetrato.Chuva], soChuva.Partes);
        Assert.Null(soChuva.Identificacao);
        Assert.Null(soChuva.Rebanho);
        Assert.Null(soChuva.Pasto);
        Assert.Null(soChuva.Dinheiro);
        Assert.Equal(12, soChuva.Chuva!.Meses.Count);

        var soDinheiro = Retrato.Montar(Dados(ParteRetrato.Dinheiro), Hoje);
        Assert.Null(soDinheiro.Chuva);
        Assert.Equal(12 * 1_800m + 450m, soDinheiro.Dinheiro!.Ano.Total);
        Assert.Equal(12 * 1_800m, soDinheiro.Dinheiro.AnoPassado.Total);
    }

    [Fact]
    public void Retrato_RebanhoEIdentificacao()
    {
        var r = Retrato.Montar(Dados([.. Enum.GetValues<ParteRetrato>()]), Hoje);
        var rebanho = r.Rebanho!;
        Assert.Equal((58, 40, 18), (rebanho.Cabecas, rebanho.Corte, rebanho.Leite));
        Assert.Equal([("Garrotes", 40), ("Vacas", 18)], rebanho.PorTipo);
        // Só a pesagem dos últimos 6 meses e a venda dos últimos 12
        Assert.Equal("Garrotes: 312,5 kg em média, 40 animais", Assert.Single(rebanho.Pesagens).Texto);
        Assert.Equal("Garrotes: 10 animais, R$ 32.000,00", Assert.Single(rebanho.Vendas).Texto);
        Assert.Equal("10 cabeças, R$ 32.000,00 no total", rebanho.TotalVendas);

        var id = r.Identificacao!;
        Assert.Equal("296 tarefas (128,85 ha)", id.Area);
        var car = Assert.Single(id.Car);
        Assert.True(car.Alerta);
        Assert.Equal($"CAR {Codigo}, consultado em 2 de dezembro por Ana", car.Titulo);
        Assert.Equal([Frases.Preencher(TA.CarMataDepois, ("area", "4,36 ha (10 tarefas)")), Frases.Preencher(TA.CarEmbargos, ("quantos", 1))], car.Linhas);

        var pasto = Assert.Single(r.Pasto!);
        Assert.Equal(("Manga de baixo", "38,5 tarefas", Selo.Atencao), (pasto.Nome, pasto.Tamanho, pasto.Selo));
    }

    [Fact]
    public void Retrato_SemNumeroDoSatelite_EProdutorSemSiglas()
    {
        var r = Retrato.Montar(Dados([.. Enum.GetValues<ParteRetrato>()]), Hoje);
        var textos = r.Chuva!.Resumo.Concat(r.Pasto!.Select(p => p.Frase)).Concat(r.Rebanho!.Pesagens.Select(p => p.Texto))
            .Concat(r.Rebanho.Vendas.Select(v => v.Texto));
        Assert.All(textos, t => Assert.DoesNotMatch(Sigla(), t));

        // O texto do produtor (aviso, aceite, seção da fazenda) não tem sigla nem número do satélite
        var doProdutor = typeof(FrasesAutorizacaoDados).GetProperties().Where(p => p.PropertyType == typeof(string))
            .Select(p => (string)p.GetValue(TP)!)
            .Concat(TP.Partes.Values.SelectMany(p => new[] { p.Nome, p.Texto }));
        Assert.All(doProdutor, t =>
        {
            Assert.False(string.IsNullOrWhiteSpace(t));
            Assert.DoesNotMatch(Sigla(), t);
        });
        Assert.Equal(Enum.GetValues<ParteRetrato>().Select(p => p.Banco()).Order(), TP.Partes.Keys.Order());
    }

    // ------------------------------------------------------------------ banco

    private static async Task<Guid> UsuarioAsync(NpgsqlConnection c, string perfil, string? login = null, bool suporte = false, bool ativo = true) =>
        await LiberacaoDoSuporte.ComAsync(c, suporte, t => c.ExecuteScalarAsync<Guid>("""
            INSERT INTO usuario (nome, login, senha_hash, perfil, suporte, ativo) VALUES ('Pessoa ' || @perfil, @login, 'x', @perfil, @suporte, @ativo)
            RETURNING id
            """, new { login = login ?? Guid.NewGuid().ToString("N"), perfil, suporte, ativo }, t));

    private static async Task<Guid> FazendaAsync(NpgsqlConnection c, Guid dono, string nome) =>
        await c.ExecuteScalarAsync<Guid>("INSERT INTO fazenda (nome, municipio, uf, usuario_id) VALUES (@nome, 'Camamu', 'BA', @dono) RETURNING id",
            new { nome, dono });

    /// <summary>O banco recusa pela regra (gatilho, CHECK ou índice único), não por erro de SQL.</summary>
    private static async Task RecusadoAsync(Func<Task> acao)
    {
        var erro = await Assert.ThrowsAsync<PostgresException>(acao);
        Assert.Contains(erro.SqlState, new[] { PostgresErrorCodes.CheckViolation, PostgresErrorCodes.UniqueViolation });
    }

    private static readonly IReadOnlyList<ParteRetrato> Padrao = ServicoAutorizacaoDados.PartesPadrao;

    private static DateOnly HojeNaBahia => HorarioOficial.Dia(DateTimeOffset.UtcNow);

    [Fact]
    public void PerfilTecnicoECredito_RecebeOsDoisPapeis()
    {
        Assert.Equal("tecnico_credito", Perfil.TecnicoCredito.Banco());
        Assert.Equal(Perfil.TecnicoCredito, ValoresBanco.DoBanco<Perfil>("tecnico_credito"));
        Assert.Equal([PapelNoSistema.Tecnico, PapelNoSistema.Credito], Perfil.TecnicoCredito.PapeisDoLogin(suporte: false));
        Assert.Equal([PapelNoSistema.Credito], Perfil.Credito.PapeisDoLogin(suporte: false));
        Assert.Equal([PapelNoSistema.Admin], Perfil.Admin.PapeisDoLogin(suporte: false));
        Assert.True(Perfil.TecnicoCredito.AgenteDeCredito());
        Assert.True(Perfil.Credito.AgenteDeCredito());
        Assert.False(Perfil.Tecnico.AgenteDeCredito());
        Assert.True(Perfil.TecnicoCredito.Profissional());
        Assert.False(Perfil.Produtor.Profissional());
        Assert.False(Perfil.Admin.Profissional());
    }

    [FatoComBanco]
    public async Task PerfilTecnicoECredito_PedeParaVerOsDados_OTecnicoSozinhoNao()
    {
        await using var c = await banco.Fabrica.AbrirAsync();
        var usuarios = new RepositorioUsuarios(banco.Fabrica);
        var ambos = await usuarios.CriarAsync("Técnico e agente", "71999994444", Perfil.TecnicoCredito, "x", trocarSenha: false);
        Assert.Equal(Perfil.TecnicoCredito, (await usuarios.ObterAsync(ambos!.Value))!.Perfil);
        var tecnico = await UsuarioAsync(c, "tecnico", "71999995555");
        var produtor = await UsuarioAsync(c, "produtor");
        var repo = new RepositorioAutorizacaoDados(banco.Fabrica);

        Assert.Equal(ambos, (await repo.AgentePeloLoginAsync("71999994444"))?.Id);
        Assert.Null(await repo.AgentePeloLoginAsync("71999995555"));
        Assert.Equal(ResultadoPedidoDados.Pedido, await repo.PedirAsync(ambos.Value, produtor, null, null, Guid.NewGuid(), Padrao));
        await RecusadoAsync(() => repo.PedirAsync(tecnico, produtor, null, null, Guid.NewGuid(), Padrao));

        // Mudar o perfil para os dois (o administrador em Usuários) também vale
        await usuarios.AlterarPerfilAsync(tecnico, Perfil.TecnicoCredito);
        Assert.Equal(ResultadoPedidoDados.Pedido, await repo.PedirAsync(tecnico, produtor, null, null, Guid.NewGuid(), Padrao));
    }

    [FatoComBanco]
    public async Task Fluxo_PedirPeloCelularEPelaFazenda_AceitarRecusarTirarRenovar_SemApagar()
    {
        await using var c = await banco.Fabrica.AbrirAsync();
        var agente = await UsuarioAsync(c, "credito", "71999990000");
        var outroAgente = await UsuarioAsync(c, "credito");
        var produtor = await UsuarioAsync(c, "produtor", "75999991234");
        var vizinho = await UsuarioAsync(c, "produtor");
        var suporte = await UsuarioAsync(c, "admin", suporte: true);
        var sede = await FazendaAsync(c, produtor, "Sede");
        var retiro = await FazendaAsync(c, produtor, "Retiro");
        var doVizinho = await FazendaAsync(c, vizinho, "Do vizinho");
        await c.ExecuteAsync("INSERT INTO fazenda_acesso (fazenda_id, usuario_id, papel, criado_por) VALUES (@doVizinho, @agente, 'gerente', @vizinho)",
            new { doVizinho, agente, vizinho });
        var repo = new RepositorioAutorizacaoDados(banco.Fabrica);
        var notificacoes = new RepositorioNotificacoes(banco.Fabrica);
        var validaAte = ServicoAutorizacaoDados.ValidaAte(HojeNaBahia);

        Assert.Equal(agente, (await repo.AgentePeloLoginAsync("71999990000"))?.Id);
        Assert.Null(await repo.AgentePeloLoginAsync("75999991234"));

        // Pelo celular: o mesmo formulário duas vezes grava um pedido só; outro formulário com um esperando, não
        var formulario = Guid.NewGuid();
        Assert.Equal(ResultadoPedidoDados.Pedido, await repo.PedirAsync(agente, produtor, null, null, formulario, Padrao));
        Assert.Equal(ResultadoPedidoDados.Pedido, await repo.PedirAsync(agente, produtor, null, null, formulario, Padrao));
        Assert.Equal(ResultadoPedidoDados.JaPediu, await repo.PedirAsync(agente, produtor, null, null, Guid.NewGuid(), Padrao));
        var pedido = Assert.Single(await repo.AguardandoAsync(produtor));
        Assert.Equal((PedidoPor.Profissional, (Guid?)null, "75999991234"), (pedido.PedidoPor, pedido.FazendaId, pedido.ProdutorLogin));
        Assert.Equal(1, await notificacoes.NaoLidasAsync(produtor));
        Assert.Equal(1, await repo.EnviosDesdeAsync(agente, DateTimeOffset.UtcNow.AddHours(-1)));

        // Só o produtor aceita, numa fazenda dele; no aceite ele escolhe as partes (aqui, com os gastos)
        Assert.False(await repo.AceitarAsync(pedido.Id, vizinho, doVizinho, Padrao, validaAte));
        Assert.False(await repo.AceitarAsync(pedido.Id, produtor, doVizinho, Padrao, validaAte));
        Assert.True(await repo.AceitarAsync(pedido.Id, produtor, sede, [ParteRetrato.Chuva, ParteRetrato.Dinheiro], validaAte));
        Assert.False(await repo.RecusarAsync(pedido.Id, produtor));
        Assert.Equal(0, await notificacoes.NaoLidasAsync(produtor));
        var aceita = (await repo.ObterAsync(pedido.Id))!;
        Assert.Equal([ParteRetrato.Chuva, ParteRetrato.Dinheiro], aceita.Partes);
        Assert.Equal((sede, validaAte), (aceita.FazendaId!.Value, aceita.ValidaAte!.Value));
        Assert.True(ServicoAutorizacaoDados.Valendo(aceita, HojeNaBahia));
        Assert.True(await c.ExecuteScalarAsync<bool>("SELECT autorizacao_dados_valendo(a) FROM autorizacao_dados a WHERE id = @id", new { id = pedido.Id }));
        Assert.Equal(pedido.Id, Assert.Single(await repo.DaFazendaAsync(sede)).Id);
        Assert.Contains(await repo.RespostasAsync(agente, DateTimeOffset.UtcNow.AddDays(-7)), r => r.PedidoDeDados && r.Aceito && r.FazendaNome == "Sede");

        // Leitura: só das partes autorizadas, com a autorização valendo; não muda nem se apaga
        await repo.RegistrarLeituraAsync(pedido.Id, [ParteRetrato.Chuva, ParteRetrato.Dinheiro]);
        var leituras = await repo.LeiturasAsync(pedido.Id);
        Assert.Equal(2, leituras.Count);
        Assert.Single(ServicoAutorizacaoDados.Aberturas(leituras));
        await RecusadoAsync(() => repo.RegistrarLeituraAsync(pedido.Id, [ParteRetrato.Rebanho]));
        await RecusadoAsync(() => c.ExecuteAsync("UPDATE autorizacao_dados_leitura SET parte = 'pasto' WHERE autorizacao_id = @id",
            new { id = pedido.Id }));
        await RecusadoAsync(() => c.ExecuteAsync("DELETE FROM autorizacao_dados_leitura WHERE autorizacao_id = @id", new { id = pedido.Id }));
        Assert.NotNull((await repo.ObterAsync(pedido.Id))!.UltimaLeitura);

        // Renovação: pedido novo pela mesma fazenda (o agente não é da equipe dela, mas já foi autorizado); o aceite troca a anterior
        Assert.Equal(ResultadoPedidoDados.Pedido, await repo.PedirAsync(agente, produtor, sede, null, Guid.NewGuid(), Padrao));
        var renovacao = Assert.Single(await repo.AguardandoAsync(produtor));
        Assert.True(renovacao.PelaFazenda);
        Assert.False(await repo.AceitarAsync(renovacao.Id, produtor, retiro, Padrao, validaAte));
        Assert.True(await repo.AceitarAsync(renovacao.Id, produtor, sede, Padrao, validaAte));
        var antiga = (await repo.ObterAsync(pedido.Id))!;
        Assert.Equal(renovacao.Id, antiga.SubstituidaPor);
        Assert.Equal(SituacaoAutorizacao.Renovada, ServicoAutorizacaoDados.Situacao(antiga, HojeNaBahia));
        await RecusadoAsync(() => repo.RegistrarLeituraAsync(pedido.Id, [ParteRetrato.Chuva]));
        Assert.False(await repo.TirarDaFazendaAsync(pedido.Id, sede, produtor));
        // Uma viva por agente e fazenda: a anterior saiu da conta
        Assert.Equal([renovacao.Id, pedido.Id], (await repo.DaFazendaAsync(sede)).Select(a => a.Id));

        // O dono (ou o suporte por ele) tira; a data fica e a leitura passa a ser recusada
        Assert.False(await repo.TirarDaFazendaAsync(renovacao.Id, retiro, produtor));
        Assert.True(await repo.TirarDaFazendaAsync(renovacao.Id, sede, suporte));
        Assert.False(await repo.TirarDaFazendaAsync(renovacao.Id, sede, produtor));
        var tirada = (await repo.ObterAsync(renovacao.Id))!;
        Assert.Equal((SituacaoAutorizacao.Tirada, suporte), (ServicoAutorizacaoDados.Situacao(tirada, HojeNaBahia), tirada.RevogadoPor));
        await RecusadoAsync(() => repo.RegistrarLeituraAsync(renovacao.Id, [ParteRetrato.Chuva]));

        // O produtor autoriza direto pela fazenda, com o celular do agente: já nasce aceita; o mesmo formulário não grava duas
        var direta = Guid.NewGuid();
        var id = await repo.AutorizarAsync(produtor, retiro, agente, [ParteRetrato.Pasto], validaAte, direta);
        Assert.Equal(id, await repo.AutorizarAsync(produtor, retiro, agente, [ParteRetrato.Pasto], validaAte, direta));
        var autorizada = (await repo.ObterAsync(id))!;
        Assert.Equal((PedidoPor.Produtor, SituacaoAutorizacao.Valendo), (autorizada.PedidoPor, ServicoAutorizacaoDados.Situacao(autorizada, HojeNaBahia)));
        // Autorizar de novo o mesmo agente na mesma fazenda troca a anterior
        var nova = await repo.AutorizarAsync(produtor, retiro, agente, [ParteRetrato.Pasto, ParteRetrato.Rebanho], validaAte, Guid.NewGuid());
        Assert.Equal(nova, (await repo.ObterAsync(id))!.SubstituidaPor);

        // O agente desiste; outro agente não
        Assert.False(await repo.DesistirAsync(nova, outroAgente));
        Assert.True(await repo.DesistirAsync(nova, agente));
        Assert.Equal(agente, (await repo.ObterAsync(nova))!.RevogadoPor);

        // Pela fazenda da equipe: vai para o dono; ele recusa e nada mais muda
        Assert.Equal(ResultadoPedidoDados.Pedido, await repo.PedirAsync(agente, vizinho, doVizinho, null, Guid.NewGuid(), Padrao));
        var daEquipe = Assert.Single(await repo.AguardandoAsync(vizinho));
        Assert.True(await repo.RecusarAsync(daEquipe.Id, vizinho));
        Assert.False(await repo.AceitarAsync(daEquipe.Id, vizinho, doVizinho, Padrao, validaAte));
        Assert.False(await repo.DesistirAsync(daEquipe.Id, agente));
        Assert.Contains(await repo.RespostasAsync(agente, DateTimeOffset.UtcNow.AddDays(-7)), r => r.PedidoDeDados && !r.Aceito);
        Assert.Equal(5, (await repo.DoProfissionalAsync(agente)).Count);

        // ---------------------------------------------------------- recusas do banco, mesmo que a aplicação tente
        // Nada se apaga e o que mudou não volta
        await RecusadoAsync(() => c.ExecuteAsync("DELETE FROM autorizacao_dados WHERE id = @id", new { id = pedido.Id }));
        await RecusadoAsync(() => c.ExecuteAsync(
            "UPDATE autorizacao_dados SET revogado_em = NULL, revogado_por = NULL WHERE id = @id", new { id = renovacao.Id }));
        await RecusadoAsync(() => c.ExecuteAsync("UPDATE autorizacao_dados SET produtor_id = @produtor WHERE id = @id",
            new { id = daEquipe.Id, produtor }));
        // Partes e prazo só mudam no aceite; prazo de mais de 90 dias é recusado
        await RecusadoAsync(() => c.ExecuteAsync("UPDATE autorizacao_dados SET partes = '{dinheiro}' WHERE id = @id",
            new { id = pedido.Id }));
        await RecusadoAsync(() => c.ExecuteAsync("UPDATE autorizacao_dados SET valida_ate = valida_ate + 30 WHERE id = @id",
            new { id = pedido.Id }));
        await RecusadoAsync(() => repo.AutorizarAsync(produtor, sede, outroAgente, Padrao, validaAte.AddDays(1), Guid.NewGuid()));
        // Perfil errado: o técnico de campo não pede (fase 3: só o agente de crédito), nem o produtor recebe de outro produtor
        var tecnico = await UsuarioAsync(c, "tecnico");
        await RecusadoAsync(() => repo.PedirAsync(tecnico, produtor, null, null, Guid.NewGuid(), Padrao));
        await RecusadoAsync(() => repo.PedirAsync(vizinho, produtor, null, null, Guid.NewGuid(), Padrao));
        await RecusadoAsync(() => repo.PedirAsync(outroAgente, tecnico, null, null, Guid.NewGuid(), Padrao));
        // Agente e produtor inativos
        var agenteInativo = await UsuarioAsync(c, "credito", ativo: false);
        var produtorInativo = await UsuarioAsync(c, "produtor", ativo: false);
        await RecusadoAsync(() => repo.PedirAsync(agenteInativo, produtor, null, null, Guid.NewGuid(), Padrao));
        await RecusadoAsync(() => repo.PedirAsync(outroAgente, produtorInativo, null, null, Guid.NewGuid(), Padrao));
        // Fazenda de outro dono: nem no pedido, nem na autorização direta, nem no aceite
        await RecusadoAsync(() => repo.PedirAsync(agente, produtor, doVizinho, null, Guid.NewGuid(), Padrao));
        await RecusadoAsync(() => repo.AutorizarAsync(produtor, doVizinho, outroAgente, Padrao, validaAte, Guid.NewGuid()));
        // Pela fazenda sem estar na equipe nem ter sido autorizado nela
        await RecusadoAsync(() => repo.PedirAsync(outroAgente, produtor, sede, null, Guid.NewGuid(), Padrao));
        Assert.Equal(ResultadoPedidoDados.Pedido, await repo.PedirAsync(outroAgente, produtor, null, null, Guid.NewGuid(), Padrao));
        var doOutro = (await repo.AguardandoAsync(produtor)).Single(a => a.ProfissionalId == outroAgente);
        await RecusadoAsync(() => c.ExecuteAsync("""
            UPDATE autorizacao_dados SET aceito_em = now(), fazenda_id = @doVizinho, valida_ate = @validaAte WHERE id = @id
            """, new { id = doOutro.Id, doVizinho, validaAte }));
        // Partes desconhecidas ou vazias
        await RecusadoAsync(() => c.ExecuteAsync("""
            UPDATE autorizacao_dados SET aceito_em = now(), fazenda_id = @sede, valida_ate = @validaAte, partes = '{senha}' WHERE id = @id
            """, new { id = doOutro.Id, sede, validaAte }));
        await RecusadoAsync(() => c.ExecuteAsync("""
            UPDATE autorizacao_dados SET aceito_em = now(), fazenda_id = @sede, valida_ate = @validaAte, partes = '{}' WHERE id = @id
            """, new { id = doOutro.Id, sede, validaAte }));
        // Quem tira: o agente, o produtor ou o suporte; outra pessoa, não
        await RecusadoAsync(() => c.ExecuteAsync(
            "UPDATE autorizacao_dados SET revogado_em = now(), revogado_por = @vizinho WHERE id = @id", new { id = doOutro.Id, vizinho }));
        // Duas vivas para o mesmo agente e fazenda: o índice recusa (a troca só pelo aceite)
        Assert.True(await repo.AceitarAsync(doOutro.Id, produtor, sede, Padrao, validaAte));
        // Encerrar à mão como "renovada", sem aceitar outra, é recusado
        await RecusadoAsync(() => c.ExecuteAsync("UPDATE autorizacao_dados SET substituida_por = @pedido WHERE id = @id",
            new { id = doOutro.Id, pedido = pedido.Id }));
        await using (var tx = await c.BeginTransactionAsync())
        {
            await c.ExecuteAsync("SET LOCAL session_replication_role = replica", transaction: tx);
            await RecusadoAsync(() => c.ExecuteAsync("""
                INSERT INTO autorizacao_dados (profissional_id, produtor_id, fazenda_id, pedido_por, envio, partes, aceito_em, valida_ate)
                VALUES (@outroAgente, @produtor, @sede, 'produtor', gen_random_uuid(), '{chuva}', now(), @validaAte)
                """, new { outroAgente, produtor, sede, validaAte }, tx));
        }
        // O pedido do agente começa esperando; não nasce aceito
        await RecusadoAsync(() => c.ExecuteAsync("""
            INSERT INTO autorizacao_dados (profissional_id, produtor_id, fazenda_id, pedido_por, envio, partes, aceito_em, valida_ate)
            VALUES (@outroAgente, @produtor, @retiro, 'profissional', gen_random_uuid(), '{chuva}', now(), @validaAte)
            """, new { outroAgente, produtor, retiro, validaAte }));
    }
}
