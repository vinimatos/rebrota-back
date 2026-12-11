using Dapper;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Tests;

/// <summary>Regras do cadastro do próprio produtor: a conta e a prévia da fazenda pelo CAR.</summary>
public sealed class CadastroTestes
{
    private const string Codigo = "BA-2905800-0F3C9A71D2E84B6A9C05E1D7B4A28F63";
    private static readonly ServicoCadastro Servico = new(Frases.Padrao, new ServicoConsultaCar(Frases.Padrao));
    private static FrasesCadastro T => Frases.Padrao.Cadastro;

    private static ImovelSicar Imovel(string? status = "AT", string? municipio = "Jacobina", decimal? areaHa = 100m) =>
        new(Codigo, status, null, areaHa, municipio, 2917300, null, "IRU", null, null,
            """{"type":"MultiPolygon","coordinates":[[[[-40.5,-11.2],[-40.49,-11.2],[-40.49,-11.19],[-40.5,-11.19],[-40.5,-11.2]]]]}""", "{}");

    [Fact]
    public void Conta_Certa_SemErroEComLoginNormalizado()
    {
        var (erros, login) = Servico.ValidarConta("Cássio", " Cassio@Exemplo.com ", "senha123", "senha123");
        Assert.Empty(erros);
        Assert.Equal("cassio@exemplo.com", login);
    }

    [Fact]
    public void Conta_PeloCelular_NaoEntra_SoEmail()
    {
        // O celular (WhatsApp) entra depois; a conta nova é pelo e-mail
        var (erros, login) = Servico.ValidarConta("Cássio", "77 99988-7766", "senha123", "senha123");
        Assert.Null(login);
        Assert.Equal(T.LoginErro, erros["Login"]);
    }

    [Fact]
    public void Conta_ErroPorCampo()
    {
        var (erros, login) = Servico.ValidarConta(" ", "abc", "123", "123");
        Assert.Null(login);
        Assert.Equal(T.NomeErro, erros["Nome"]);
        Assert.Equal(T.LoginErro, erros["Login"]);
        Assert.True(erros.ContainsKey("Senha"));
        Assert.False(erros.ContainsKey("Confirmar"));
    }

    [Fact]
    public void Conta_SenhasDiferentes_ErroNaConfirmacao()
    {
        var (erros, _) = Servico.ValidarConta("Cássio", "cassio@exemplo.com", "senha123", "senha124");
        Assert.Equal(T.ConfirmarErro, Assert.Single(erros).Value);
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData("A", false)]
    [InlineData("Boa Vista", true)]
    public void NomeDaFazenda(string? nome, bool valido) => Assert.Equal(valido, Servico.ValidarNomeFazenda(nome) is null);

    [Fact]
    public void Previa_ImovelAtivo_ComMunicipioUfETarefas()
    {
        var (previa, erro) = Servico.Previa(new ResultadoFonte<ImovelSicar>(SituacaoFonte.Ok, Imovel()));
        Assert.Null(erro);
        Assert.NotNull(previa);
        Assert.Equal("Jacobina", previa.Municipio);
        Assert.Equal("BA", previa.Uf);
        Assert.Equal(ServicoConsultaCar.EmTarefas(100m), previa.Tarefas);
        Assert.False(previa.Cancelado);
        Assert.Equal("Ativo", previa.Situacao);
        Assert.StartsWith("Jacobina/BA · ", Servico.LinhaDaPrevia(previa));
        Assert.DoesNotContain("{", Servico.LinhaDaPrevia(previa));
    }

    [Fact]
    public void Previa_Cancelado_NaoEntra()
    {
        var (previa, erro) = Servico.Previa(new ResultadoFonte<ImovelSicar>(SituacaoFonte.Ok, Imovel("CA")));
        Assert.True(previa!.Cancelado);
        Assert.Equal(T.Cancelado, erro);
    }

    [Fact]
    public void Previa_ForaDoAr_ComOMotivo_NuncaNaoAchou()
    {
        var (previa, erro) = Servico.Previa(new ResultadoFonte<ImovelSicar>(SituacaoFonte.ForaDoAr, null, "demorou demais"));
        Assert.Null(previa);
        Assert.Contains("demorou demais", erro);
        Assert.NotEqual(T.NaoAchou, erro);
    }

    [Fact]
    public void Previa_SemDado_NaoAchou()
    {
        var (previa, erro) = Servico.Previa(new ResultadoFonte<ImovelSicar>(SituacaoFonte.SemDado, null));
        Assert.Null(previa);
        Assert.Equal(T.NaoAchou, erro);
    }

    [Fact]
    public void Busca_SoForaDoAr_FicaSemResposta()
    {
        // O número mandado sem sinal fica no celular até ter resposta: fora do ar, busca de novo; achou ou não achou, sai
        Assert.True(ServicoCadastro.SemResposta(new ResultadoFonte<ImovelSicar>(SituacaoFonte.ForaDoAr, null, "demorou demais")));
        Assert.False(ServicoCadastro.SemResposta(new ResultadoFonte<ImovelSicar>(SituacaoFonte.SemDado, null)));
        Assert.False(ServicoCadastro.SemResposta(new ResultadoFonte<ImovelSicar>(SituacaoFonte.Ok, Imovel())));
        Assert.False(ServicoCadastro.SemResposta(new ResultadoFonte<ImovelSicar>(SituacaoFonte.Ok, Imovel("CA"))));
    }

    // ------------------------------------------------------------------ pela localização do celular

    [Fact]
    public void Gps_PontoCerto_ArredondadoEComAPrecisaoInteira()
    {
        var (ponto, precisao, erro) = Servico.LerPonto("-11.19512345678", "-40.4951234567", "12.3");
        Assert.Null(erro);
        Assert.Equal(new Ponto(-40.4951235, -11.1951235), ponto);
        Assert.Equal(13, precisao);
    }

    [Theory]
    [InlineData(null, "-40.5", "10")]
    [InlineData("-11,2", "-40,5", "10")]
    [InlineData("-11.2", "-40.5", "")]
    [InlineData("-11.2", "-40.5", "-3")]
    [InlineData("NaN", "-40.5", "10")]
    [InlineData("-95", "-40.5", "10")]
    public void Gps_LocalizacaoQueNaoVeio_Erro(string? lat, string? lon, string? precisao)
    {
        var (ponto, _, erro) = Servico.LerPonto(lat, lon, precisao);
        Assert.Null(ponto);
        Assert.Equal(T.GpsErro, erro);
    }

    [Fact]
    public void Gps_ImprecisoOuForaDoBrasil_ErroProprio()
    {
        var (_, _, impreciso) = Servico.LerPonto("-11.2", "-40.5", "6000");
        Assert.Contains("6.000", impreciso);
        Assert.DoesNotContain("{", impreciso);
        Assert.Equal(T.GpsForaDoBrasil, Servico.LerPonto("38.72", "-9.14", "10").Erro);
    }

    private static CandidatoLocal Candidato(string codigo = Codigo, int distancia = 0, string? status = "AT", string? municipio = "Jacobina") =>
        new(codigo, municipio, 100m, status, distancia);

    [Fact]
    public void Gps_UmSoComOProdutorDentro_VaiDiretoParaAPrevia()
    {
        var r = Servico.PeloGps(new CarsNoPonto(SituacaoLocal.Consultado, [Candidato()], null), 8);
        Assert.Equal((Codigo, 0, (string?)null), (r.Codigo, r.Escolher.Count, r.Erro));
    }

    [Fact]
    public void Gps_MaisDeUm_OProdutorEscolhe()
    {
        IReadOnlyList<CandidatoLocal> lista = [Candidato(), Candidato("BA-2905800-00000000000000000000000000000001", 30)];
        var r = Servico.PeloGps(new CarsNoPonto(SituacaoLocal.Escolher, lista, null), 40);
        Assert.Null(r.Codigo);
        Assert.Null(r.Erro);
        Assert.Equal(lista, r.Escolher);
    }

    [Fact]
    public void Gps_Nenhum_DizORaio_ForaDoAr_NuncaNenhum()
    {
        var nenhum = Servico.PeloGps(new CarsNoPonto(SituacaoLocal.Nenhum, [], null), 8);
        Assert.Equal((null, 0), (nenhum.Codigo, nenhum.Escolher.Count));
        Assert.Contains($"{ServicoConsultaLocal.RaioMinimoM} m", nenhum.Erro);

        var fora = Servico.PeloGps(new CarsNoPonto(SituacaoLocal.Esperando, [], "não respondeu em 10 segundos"), 8);
        Assert.Null(fora.Codigo);
        Assert.Contains("não respondeu em 10 segundos", fora.Erro);
        Assert.DoesNotContain(T.GpsNenhum[..20], fora.Erro);
    }

    [Fact]
    public void Gps_SoForaDoAr_GuardaOPontoParaTentarDeNovo()
    {
        // O ponto marcado sem sinal fica no celular até ter resposta: fora do ar, busca de novo; achado, lista ou nenhum, sai
        Assert.True(Servico.PeloGps(new CarsNoPonto(SituacaoLocal.Esperando, [], "não respondeu"), 8).TentarDeNovo);
        Assert.False(Servico.PeloGps(new CarsNoPonto(SituacaoLocal.Consultado, [Candidato()], null), 8).TentarDeNovo);
        Assert.False(Servico.PeloGps(new CarsNoPonto(SituacaoLocal.Escolher, [Candidato(), Candidato(distancia: 30)], null), 40).TentarDeNovo);
        Assert.False(Servico.PeloGps(new CarsNoPonto(SituacaoLocal.Nenhum, [], null), 8).TentarDeNovo);
    }

    [Fact]
    public void Gps_LinhaDoCandidato_EmTarefasEComADistancia()
    {
        var dentro = Servico.LinhaDoCandidato(Candidato());
        Assert.StartsWith("Jacobina/BA · ", dentro);
        Assert.EndsWith(T.GpsDentro, dentro);
        Assert.Contains("tarefas", dentro);
        Assert.EndsWith("a 1.200 m de você", Servico.LinhaDoCandidato(Candidato(distancia: 1200)));
        // Sem o nome do município, o código do IBGE que vem no número
        Assert.StartsWith("2905800/BA · ", Servico.LinhaDoCandidato(Candidato(municipio: null)));

        Assert.Null(Servico.SituacaoDoCandidato(Candidato()));
        Assert.Equal("Situação no CAR: Cancelado.", Servico.SituacaoDoCandidato(Candidato(status: "CA")));
    }

    [Fact]
    public void Frases_DoCadastro_TodasPreenchidas()
    {
        foreach (var p in typeof(FrasesCadastro).GetProperties())
            Assert.False(string.IsNullOrWhiteSpace((string?)p.GetValue(T)), p.Name);
    }

    [Fact]
    public void Frases_DoCadastro_SemSigla_SoONomeDoCar()
    {
        // O produtor conhece o CAR pelo nome (o recibo dele diz CAR); fora isso, nenhuma sigla (nem KML nem DDD).
        // A UF do exemplo do número do CAR é parte do número.
        foreach (var p in typeof(FrasesCadastro).GetProperties().Where(p => p.Name != nameof(FrasesCadastro.CarAjuda)))
        {
            var texto = ((string)p.GetValue(T)!).Replace("CAR", "", StringComparison.Ordinal);
            Assert.DoesNotMatch(@"\b\p{Lu}{2,}\b", texto);
        }
    }
}

/// <summary>A fazenda pelo CAR no banco de verdade: o desenho, o CAR único, a vizinha, a conferência e a trilha da conta.</summary>
public sealed class CadastroPeloCarNoBancoTestes(BancoDeTeste banco) : IClassFixture<BancoDeTeste>
{
    private RepositorioFazendas Fazendas => new(banco.Fabrica);

    /// <summary>Um código de CAR diferente a cada chamada (hexadecimal maiúsculo).</summary>
    private static string NovoCodigo() => "BA-2905800-" + Guid.NewGuid().ToString("N").ToUpperInvariant();

    private static string Quadrado(double oeste, double sul, double lado) => FormattableString.Invariant(
        $$"""{"type":"MultiPolygon","coordinates":[[[[{{oeste}},{{sul}}],[{{oeste + lado}},{{sul}}],[{{oeste + lado}},{{sul + lado}}],[{{oeste}},{{sul + lado}}],[{{oeste}},{{sul}}]]]]}""");

    private async Task<Guid> UsuarioAsync(string perfil = "produtor")
    {
        await using var conexao = await banco.Fabrica.AbrirAsync();
        return await conexao.ExecuteScalarAsync<Guid>(
            "INSERT INTO usuario (nome, login, senha_hash, perfil) VALUES ('Cássio', @login, 'x', @perfil::text) RETURNING id",
            new { login = Guid.NewGuid().ToString("N"), perfil });
    }

    [FatoComBanco]
    public async Task PeloProdutor_CriaAFazendaComAAreaAbertaEFicaAConferir()
    {
        var dono = await UsuarioAsync();
        var codigo = NovoCodigo();
        var r = await Fazendas.CriarPeloCarAsync("Boa Vista", "Jacobina", "ba", dono, codigo, Quadrado(-38.0, -10.0, 0.01), peloProdutor: true);

        Assert.Equal(DesfechoFazendaCar.Criada, r.Desfecho);
        var fazenda = await Fazendas.ObterAsync(r.FazendaId!.Value);
        Assert.NotNull(fazenda);
        Assert.Equal(codigo, fazenda.CarCodigo);
        Assert.Equal("BA", fazenda.Uf);
        Assert.True(fazenda.AConferir);
        Assert.True(fazenda.TemDesenho);
        Assert.Equal(1, await Fazendas.AConferirDoProdutorAsync(dono));
        Assert.Contains(await Fazendas.AConferirAsync(), f => f.Id == fazenda.Id);

        await using var conexao = await banco.Fabrica.AbrirAsync();
        var (nome, tipo, igual) = await conexao.QuerySingleAsync<(string, string, bool)>(
            "SELECT a.nome, a.tipo, ST_Equals(a.geom, f.geom) FROM area a JOIN fazenda f ON f.id = a.fazenda_id WHERE a.fazenda_id = @id",
            new { id = fazenda.Id });
        Assert.Equal(("Área aberta", "pasto", true), (nome, tipo, igual));
    }

    [FatoComBanco]
    public async Task Conferir_LiberaUmaVezSo()
    {
        var dono = await UsuarioAsync();
        var admin = await UsuarioAsync("admin");
        var r = await Fazendas.CriarPeloCarAsync("Boa Vista", "Jacobina", "BA", dono, NovoCodigo(), Quadrado(-38.1, -10.0, 0.01), peloProdutor: true);

        Assert.True(await Fazendas.ConferirAsync(r.FazendaId!.Value, admin));
        Assert.False(await Fazendas.ConferirAsync(r.FazendaId.Value, admin));
        Assert.False((await Fazendas.ObterAsync(r.FazendaId.Value))!.AConferir);
        Assert.Equal(0, await Fazendas.AConferirDoProdutorAsync(dono));
    }

    [FatoComBanco]
    public async Task PeloAdministrador_JaNasceConferida()
    {
        var dono = await UsuarioAsync();
        var admin = await UsuarioAsync("admin");
        var r = await Fazendas.CriarPeloCarAsync("Boa Vista", "Jacobina", "BA", dono, NovoCodigo(), Quadrado(-38.2, -10.0, 0.01), peloProdutor: false);

        Assert.False((await Fazendas.ObterAsync(r.FazendaId!.Value))!.AConferir);
        // Só a do produtor tem conferência
        Assert.False(await Fazendas.ConferirAsync(r.FazendaId.Value, admin));
    }

    [FatoComBanco]
    public async Task MesmoCar_NaoEntraDuasVezes()
    {
        var codigo = NovoCodigo();
        await Fazendas.CriarPeloCarAsync("Boa Vista", "Jacobina", "BA", await UsuarioAsync(), codigo, Quadrado(-38.3, -10.0, 0.01), peloProdutor: true);
        var outro = await UsuarioAsync();
        var r = await Fazendas.CriarPeloCarAsync("Minha", "Jacobina", "BA", outro, codigo, Quadrado(-38.4, -10.0, 0.01), peloProdutor: true);

        Assert.Equal(DesfechoFazendaCar.CarJaCadastrado, r.Desfecho);
        Assert.Null(r.FazendaId);
        Assert.Equal(0, await Fazendas.AConferirDoProdutorAsync(outro));
        Assert.NotNull(await Fazendas.ComOCarAsync(codigo));
    }

    [FatoComBanco]
    public async Task CarQueEntraNumaVizinha_NaoEntraENaoDeixaArea()
    {
        // Banco próprio da classe: a trava ligada aqui não atrapalha os outros testes desta classe (desenhos afastados)
        await banco.LigarTravaDasVizinhasAsync();
        await Fazendas.CriarPeloCarAsync("Vizinha", "Jacobina", "BA", await UsuarioAsync(), NovoCodigo(), Quadrado(-39.0, -10.0, 0.02), peloProdutor: false);
        var dono = await UsuarioAsync();
        var r = await Fazendas.CriarPeloCarAsync("Encavalada", "Jacobina", "BA", dono, NovoCodigo(), Quadrado(-38.99, -10.0, 0.02), peloProdutor: true);

        Assert.Equal(DesfechoFazendaCar.EntraEmOutra, r.Desfecho);
        Assert.Contains("Vizinha", r.Mensagem);
        await using var conexao = await banco.Fabrica.AbrirAsync();
        Assert.Equal(0, await conexao.ExecuteScalarAsync<int>("SELECT count(*)::int FROM fazenda WHERE usuario_id = @dono", new { dono }));
    }

    [FatoComBanco]
    public async Task Banco_RecusaCarMalFormadoEProdutorSemCar()
    {
        var dono = await UsuarioAsync();
        await using var conexao = await banco.Fabrica.AbrirAsync();
        await Assert.ThrowsAsync<Npgsql.PostgresException>(() => conexao.ExecuteAsync(
            "INSERT INTO fazenda (nome, municipio, uf, usuario_id, car_codigo) VALUES ('X', 'Y', 'BA', @dono, 'ba-123')", new { dono }));
        await Assert.ThrowsAsync<Npgsql.PostgresException>(() => conexao.ExecuteAsync(
            "INSERT INTO fazenda (nome, municipio, uf, usuario_id, cadastro) VALUES ('X', 'Y', 'BA', @dono, 'produtor_car')", new { dono }));
    }

    [FatoComBanco]
    public async Task Trilha_AceitaCriouConta()
    {
        var dono = await UsuarioAsync();
        await new RepositorioUsuarios(banco.Fabrica).RegistrarHistoricoAsync(ResultadoAcesso.CriouConta, dono, "75999991234", "10.0.0.1", "teste");
        await using var conexao = await banco.Fabrica.AbrirAsync();
        Assert.Equal("criou_conta", await conexao.ExecuteScalarAsync<string>("SELECT resultado FROM acesso WHERE usuario_id = @dono", new { dono }));
    }
}
