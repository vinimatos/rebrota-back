using Dapper;
using Npgsql;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Tests;

/// <summary>
/// Represa que o satélite não vê (coberta de rufo, pequena): cadastrada pelo produtor ou marcada como coberta de plantas.
/// A água de hoje vem do nível que ele informa.
/// </summary>
public class RepresaInformadaTestes
{
    private static readonly DateOnly Hoje = new(2026, 11, 17);
    private static readonly ConfiguracaoRepresa Configuracao = new();
    private static readonly ServicoRepresa Servico = new(Frases.Padrao, Configuracao, new ConfiguracaoGado());
    private static readonly Guid Id = Guid.NewGuid();
    private static readonly LoteBebendo Vacas = new(Guid.NewGuid(), "Vacas paridas", 40, 450);

    private static InformacaoDoProdutor Informada(double? cheiaM2, int? pct, int diasAtras = 2) =>
        new(Informada: true, Coberta: false, cheiaM2, pct is { } p ? new NivelInformado(p, Hoje.AddDays(-diasAtras)) : null);

    /// <summary>Um ano de fotos cheia (5.000 m²) e, nas últimas, o tamanho de agora (como em RepresaTestes).</summary>
    private static List<LeituraAgua> Historico(double agoraM2)
    {
        var lista = Enumerable.Range(0, 12).Select(i => new LeituraAgua(new DateOnly(2025, 6, 1).AddDays(20 * i), 5000, 100)).ToList();
        lista.AddRange([new(Hoje.AddDays(-25), agoraM2, 95), new(Hoje.AddDays(-15), agoraM2, 90), new(Hoje.AddDays(-5), agoraM2, 100)]);
        return lista;
    }

    [Fact]
    public void Informada_SemNivel_PedeComoEstaAAgua()
    {
        var s = Servico.Avaliar(Id, "Represa do Curral", null, [], [Vacas], Hoje, produtor: Informada(5000, null));

        Assert.Equal(NivelAgua.SemDados, s.Nivel);
        Assert.True(s.PeloProdutor);
        Assert.Equal("Sem previsão", s.Selo());
        Assert.Equal("Diga como está a água hoje para a conta começar.", s.FrasePrincipal);
    }

    [Fact]
    public void Informada_SemTamanho_MostraONivelSemPrevisao()
    {
        var s = Servico.Avaliar(Id, "Represa do Curral", null, [], [Vacas], Hoje, produtor: Informada(null, 50));

        Assert.Equal(NivelAgua.SemDados, s.Nivel);
        Assert.Equal("Em 15 de novembro, você informou a água: pela metade.", s.FrasePrincipal);
        Assert.Contains("Para saber até quando a água dura, informe o tamanho aproximado da represa quando cheia.", s.Linhas);
        Assert.Null(s.AteDe);
        Assert.Equal(Hoje.AddDays(-2), s.DataFoto);
    }

    [Fact]
    public void Informada_ComTamanho_DizAteQuandoDura_EMaisCheiaDuraMais()
    {
        var metade = Servico.Avaliar(Id, "Represa do Curral", null, [], [Vacas], Hoje, produtor: Informada(5000, 50));
        var tresQuartos = Servico.Avaliar(Id, "Represa do Curral", null, [], [Vacas], Hoje, produtor: Informada(5000, 75));

        Assert.StartsWith("Se não chover, a água deve durar até ", metade.FrasePrincipal);
        Assert.Equal("Em 15 de novembro, você informou a água: pela metade.", metade.Linhas[0]);
        Assert.Contains("A conta considera 40 animais bebendo aqui (Vacas paridas).", metade.Linhas);
        Assert.StartsWith("Nível e tamanho da água informados por você.", metade.Fonte);
        Assert.Empty(metade.Espelho);
        Assert.True(tresQuartos.AteAte > metade.AteAte);
        Assert.True(tresQuartos.AteDe > metade.AteDe);
    }

    [Fact]
    public void Informada_Cheia_DaAMesmaContaQueAFotoDaRepresaCheia()
    {
        // Cheia informada = o espelho de cheia na foto: a mesma previsão, a partir do mesmo dia
        var foto = Servico.Avaliar(Id, "Represa 1", 2.5, Historico(5000), [Vacas], Hoje);
        var informada = Servico.Avaliar(Id, "Represa 1", 2.5, [], [Vacas], Hoje, produtor: Informada(5000, 100, diasAtras: 5));

        Assert.Equal(foto.AteDe, informada.AteDe);
        Assert.Equal(foto.AteAte, informada.AteAte);
        Assert.Equal(foto.Nivel, informada.Nivel);
    }

    [Fact]
    public void Informada_Vazia_FicaSemAgua_SemDuvidaDaFoto()
    {
        var s = Servico.Avaliar(Id, "Represa do Curral", null, [], [Vacas], Hoje, produtor: Informada(5000, 0));

        Assert.Equal(NivelAgua.Seca, s.Nivel);
        Assert.Equal("Sem água", s.Selo());
        Assert.Equal("Em 15 de novembro, você informou a represa vazia.", s.FrasePrincipal);
        Assert.Contains(s.Linhas, l => l.StartsWith("Os 40 animais marcados como bebendo aqui", StringComparison.Ordinal));
        Assert.DoesNotContain(s.Linhas, l => l.Contains("foto", StringComparison.Ordinal));
    }

    [Fact]
    public void Informada_NivelVelho_PedeDeNovo()
    {
        var s = Servico.Avaliar(Id, "Represa do Curral", null, [], [Vacas], Hoje,
            produtor: Informada(5000, 50, diasAtras: ServicoRepresa.DiasDeNivelRecente + 1));

        Assert.Equal(NivelAgua.SemDados, s.Nivel);
        Assert.StartsWith("Você informou o nível em ", s.FrasePrincipal);
        Assert.Null(s.AteDe);
    }

    [Fact]
    public void Coberta_ParaDeDizerQueSecou_EUsaOTamanhoDasFotosAntigas()
    {
        // Com rufo por cima, a foto não mostra água: sem a marca, a conta diria que secou
        var pelaFoto = Servico.Avaliar(Id, "Represa 1", null, Historico(0), [Vacas], Hoje);
        Assert.Equal(NivelAgua.Seca, pelaFoto.Nivel);

        var coberta = new InformacaoDoProdutor(Informada: false, Coberta: true, CheiaM2: null, new NivelInformado(75, Hoje.AddDays(-1)));
        var s = Servico.Avaliar(Id, "Represa 1", null, Historico(0), [Vacas], Hoje, produtor: coberta);

        Assert.NotEqual(NivelAgua.Seca, s.Nivel);
        Assert.StartsWith("Se não chover, a água deve durar até ", s.FrasePrincipal);
        Assert.Contains(Frases.Padrao.Represas.Coberta, s.Linhas);
        Assert.StartsWith("Nível da água informado por você; o tamanho de quando ela enche vem das fotos", s.Fonte);
        // O histórico das fotos continua no cartão
        Assert.NotEmpty(s.Espelho);
        // A mesma conta da represa informada com o tamanho de cheia das fotos (5.000 m²)
        var informada = Servico.Avaliar(Id, "Represa 1", null, [], [Vacas], Hoje, produtor: Informada(5000, 75, diasAtras: 1));
        Assert.Equal(informada.AteDe, s.AteDe);
    }

    [Fact]
    public void Coberta_SemNivel_PedeComoEstaAAgua()
    {
        var coberta = new InformacaoDoProdutor(Informada: false, Coberta: true, CheiaM2: null, Nivel: null);
        var s = Servico.Avaliar(Id, "Represa 1", null, Historico(0), [Vacas], Hoje, produtor: coberta);

        Assert.Equal(NivelAgua.SemDados, s.Nivel);
        Assert.Equal(Frases.Padrao.Represas.CobertaSemNivel, s.FrasePrincipal);
    }

    [Fact]
    public void Area_SoTemInformacaoDoProdutorNaRepresaInformadaOuCoberta()
    {
        Assert.Null(new Area { Tipo = TipoArea.Represa }.Produtor);
        Assert.Null(new Area { Tipo = TipoArea.Pasto }.Produtor);
        var area = new Area { Tipo = TipoArea.Represa, Informada = true, CheiaInformadaM2 = 4356, NivelPct = 25, NivelEm = Hoje };
        Assert.Equal(new InformacaoDoProdutor(true, false, 4356, new NivelInformado(25, Hoje)), area.Produtor);
    }
}

/// <summary>A represa informada no banco: cadastro sem duplicar, o nível mais recente, a marca de coberta e o pasto.</summary>
public sealed class RepresaInformadaNoBancoTestes(BancoDeTeste banco) : IClassFixture<BancoDeTeste>
{
    [FatoComBanco]
    public async Task Cadastro_NoPasto_SemDuplicar_ComNivelEPasto()
    {
        await using var c = await banco.Fabrica.AbrirAsync();
        var usuario = await c.ExecuteScalarAsync<Guid>(
            "INSERT INTO usuario (nome, login, senha_hash, perfil) VALUES ('Cássio', @login, 'x', 'produtor') RETURNING id", new { login = Guid.NewGuid().ToString("N") });
        var fazenda = await c.ExecuteScalarAsync<Guid>("""
            INSERT INTO fazenda (nome, municipio, uf, usuario_id, geom)
            VALUES ('Campo Formoso', 'Capela', 'BA', @usuario, ST_GeomFromText('MULTIPOLYGON(((-41.71 -12.51,-41.69 -12.51,-41.69 -12.49,-41.71 -12.49,-41.71 -12.51)))', 4674))
            RETURNING id
            """, new { usuario });
        var pasto = await c.ExecuteScalarAsync<Guid>("""
            INSERT INTO area (fazenda_id, nome, nome_original, tipo, geom)
            VALUES (@fazenda, 'Pasto do Curral', 'area_aberta', 'pasto', ST_GeomFromText('MULTIPOLYGON(((-41.71 -12.51,-41.70 -12.51,-41.70 -12.49,-41.71 -12.49,-41.71 -12.51)))', 4674))
            RETURNING id
            """, new { fazenda });
        var agua = new RepositorioAgua(banco.Fabrica);
        var areas = new RepositorioAreas(banco.Fabrica);
        var hoje = new DateOnly(2026, 11, 17);
        var id = Guid.NewGuid();

        Assert.True(await agua.CadastrarAsync(fazenda, id, " Represa do Curral ", pasto, 8712, 2.5m, 50, hoje, usuario));
        // O reenvio do celular (mesmo código) não cadastra outra
        Assert.False(await agua.CadastrarAsync(fazenda, id, "Represa do Curral", pasto, 8712, 2.5m, 50, hoje, usuario));

        var represa = Assert.Single(await areas.ListarDaFazendaAsync(fazenda, soAtivas: true), a => a.Tipo == TipoArea.Represa);
        Assert.Equal("Represa do Curral", represa.Nome);
        Assert.True(represa.Informada);
        Assert.False(represa.LeituraLiberada);
        Assert.Equal(pasto, represa.PastoId);
        Assert.Equal(2.5m, represa.ProfundidadeM);
        Assert.Equal(new InformacaoDoProdutor(true, false, 8712, new NivelInformado(50, hoje)), represa.Produtor);
        Assert.Equal("Pasto do Curral", (await agua.PastosDasRepresasAsync(fazenda))[id]);
        // A marca fica dentro do pasto
        Assert.True(await c.ExecuteScalarAsync<bool>("SELECT ST_Within(r.geom, p.geom) FROM area r, area p WHERE r.id = @id AND p.id = @pasto", new { id, pasto }));

        // O nível mais recente vale (o de um dia anterior, enviado depois sem sinal, não passa na frente)
        var envio = Guid.NewGuid();
        Assert.True(await agua.InformarNivelAsync(fazenda, id, 25, hoje.AddDays(1), usuario, envio));
        Assert.False(await agua.InformarNivelAsync(fazenda, id, 25, hoje.AddDays(1), usuario, envio));
        Assert.True(await agua.InformarNivelAsync(fazenda, id, 100, hoje.AddDays(-3), usuario, Guid.NewGuid()));
        Assert.Equal(new NivelInformado(25, hoje.AddDays(1)), (await areas.ObterAsync(id))!.Produtor!.Nivel);
        await Assert.ThrowsAsync<PostgresException>(() => c.ExecuteAsync("DELETE FROM nivel_represa WHERE area_id = @id", new { id }));

        // A informada não é marcada como coberta (já não usa a foto); o tamanho se corrige
        Assert.False(await agua.MarcarCobertaAsync(id, true));
        Assert.True(await agua.DefinirTamanhoAsync(id, null));
        Assert.Null((await areas.ObterAsync(id))!.CheiaInformadaM2);

        // Nível só em represa; pasto de represa só em represa
        await Assert.ThrowsAsync<PostgresException>(() => agua.InformarNivelAsync(fazenda, pasto, 50, hoje, usuario, null));
        await Assert.ThrowsAsync<PostgresException>(() => c.ExecuteAsync("UPDATE area SET informada = true WHERE id = @pasto", new { pasto }));
    }

    /// <summary>
    /// O ponto no mapa: no cadastro a marca vai para ele (e só se ele cai no pasto escolhido); depois, "Marcar no mapa" leva a
    /// marca e troca o pasto para o pasto onde o ponto cai. Fora dos pastos, ou na represa do satélite, nada muda.
    /// </summary>
    [FatoComBanco]
    public async Task PontoNoMapa_NoCadastroEDepois_TrocaOPasto()
    {
        await using var c = await banco.Fabrica.AbrirAsync();
        var usuario = await c.ExecuteScalarAsync<Guid>(
            "INSERT INTO usuario (nome, login, senha_hash, perfil) VALUES ('Cássio', @login, 'x', 'produtor') RETURNING id", new { login = Guid.NewGuid().ToString("N") });
        var fazenda = await c.ExecuteScalarAsync<Guid>("""
            INSERT INTO fazenda (nome, municipio, uf, usuario_id, geom)
            VALUES ('Campo Formoso', 'Capela', 'BA', @usuario, ST_GeomFromText('MULTIPOLYGON(((-41.71 -12.51,-41.69 -12.51,-41.69 -12.49,-41.71 -12.49,-41.71 -12.51)))', 4674))
            RETURNING id
            """, new { usuario });
        async Task<Guid> Area(string nome, string tipo, string wkt) => await c.ExecuteScalarAsync<Guid>("""
            INSERT INTO area (fazenda_id, nome, nome_original, tipo, geom) VALUES (@fazenda, @nome, @nome, @tipo, ST_GeomFromText(@wkt, 4674)) RETURNING id
            """, new { fazenda, nome, tipo, wkt });
        var pasto1 = await Area("Pasto 1", "pasto", "MULTIPOLYGON(((-41.71 -12.51,-41.70 -12.51,-41.70 -12.49,-41.71 -12.49,-41.71 -12.51)))");
        var pasto4 = await Area("Pasto 4", "pasto", "MULTIPOLYGON(((-41.70 -12.51,-41.69 -12.51,-41.69 -12.49,-41.70 -12.49,-41.70 -12.51)))");
        var doSatelite = await Area("Represa 1", "represa", "MULTIPOLYGON(((-41.708 -12.508,-41.707 -12.508,-41.707 -12.507,-41.708 -12.507,-41.708 -12.508)))");
        var agua = new RepositorioAgua(banco.Fabrica);
        var areas = new RepositorioAreas(banco.Fabrica);
        var hoje = new DateOnly(2026, 12, 2);
        var noPasto1 = new PontoNoMapa(-12.503, -41.706);
        var noPasto4 = new PontoNoMapa(-12.497, -41.693);
        var foraDosPastos = new PontoNoMapa(-12.40, -41.60);
        async Task<PontoNoMapa> Centro(Guid id) => (await agua.RepresaInformadaAsync(fazenda, id))!.Value.Ponto;
        static void Perto(PontoNoMapa esperado, PontoNoMapa ponto)
        {
            Assert.Equal(esperado.Latitude, ponto.Latitude, 4);
            Assert.Equal(esperado.Longitude, ponto.Longitude, 4);
        }

        Assert.Equal((pasto4, "Pasto 4"), await agua.PastoDoPontoAsync(fazenda, noPasto4));
        Assert.Null(await agua.PastoDoPontoAsync(fazenda, foraDosPastos));

        // Cadastro com o ponto: a marca fica nele
        var barreiro = Guid.NewGuid();
        Assert.True(await agua.CadastrarAsync(fazenda, barreiro, "Barreiro", pasto1, null, null, null, hoje, usuario, noPasto1));
        Perto(noPasto1, await Centro(barreiro));
        // Ponto que não cai no pasto escolhido: não cadastra
        Assert.False(await agua.CadastrarAsync(fazenda, Guid.NewGuid(), "Outro", pasto1, null, null, null, hoje, usuario, noPasto4));

        // Sem ponto, a marca fica no meio do pasto; "Marcar no mapa" leva a marca e troca o pasto
        var semPonto = Guid.NewGuid();
        Assert.True(await agua.CadastrarAsync(fazenda, semPonto, "Barreiro do 4", pasto1, null, null, null, hoje, usuario));
        Assert.Equal("Pasto 4", await agua.MarcarPontoAsync(fazenda, semPonto, noPasto4));
        Perto(noPasto4, await Centro(semPonto));
        Assert.Equal(pasto4, (await areas.ObterAsync(semPonto))!.PastoId);

        // Fora dos pastos e represa do satélite: nada muda
        Assert.Null(await agua.MarcarPontoAsync(fazenda, semPonto, foraDosPastos));
        Perto(noPasto4, await Centro(semPonto));
        Assert.Null(await agua.MarcarPontoAsync(fazenda, doSatelite, noPasto1));
        Assert.Null(await agua.RepresaInformadaAsync(fazenda, doSatelite));
    }

    [FatoComBanco]
    public async Task Coberta_ValeSoParaARepresaDoSatelite()
    {
        await using var c = await banco.Fabrica.AbrirAsync();
        var usuario = await c.ExecuteScalarAsync<Guid>(
            "INSERT INTO usuario (nome, login, senha_hash, perfil) VALUES ('Cássio', @login, 'x', 'produtor') RETURNING id", new { login = Guid.NewGuid().ToString("N") });
        var fazenda = await c.ExecuteScalarAsync<Guid>(
            "INSERT INTO fazenda (nome, municipio, uf, usuario_id) VALUES ('Riachão', 'Capela', 'BA', @usuario) RETURNING id", new { usuario });
        var represa = await c.ExecuteScalarAsync<Guid>("""
            INSERT INTO area (fazenda_id, nome, nome_original, tipo, geom)
            VALUES (@fazenda, 'Represa 1', 'represa_1', 'represa', ST_GeomFromText('MULTIPOLYGON(((-41.71 -12.51,-41.709 -12.51,-41.709 -12.509,-41.71 -12.509,-41.71 -12.51)))', 4674))
            RETURNING id
            """, new { fazenda });
        var agua = new RepositorioAgua(banco.Fabrica);
        var areas = new RepositorioAreas(banco.Fabrica);

        Assert.Null((await areas.ObterAsync(represa))!.Produtor);
        Assert.True(await agua.MarcarCobertaAsync(represa, true));
        Assert.Equal(new InformacaoDoProdutor(false, true, null, null), (await areas.ObterAsync(represa))!.Produtor);
        Assert.True(await agua.InformarNivelAsync(fazenda, represa, 75, new DateOnly(2026, 11, 17), usuario, null));
        Assert.Equal(75, (await areas.ObterAsync(represa))!.Produtor!.Nivel!.Pct);
        Assert.True(await agua.MarcarCobertaAsync(represa, false));
        Assert.Null((await areas.ObterAsync(represa))!.Produtor);
        // O tamanho informado é só da represa cadastrada pelo produtor
        Assert.False(await agua.DefinirTamanhoAsync(represa, 5000));
    }
}

public class CadastroDeRepresaTestes
{
    private static readonly Guid Pasto = Guid.NewGuid();

    [Fact]
    public void Ponto_OsDoisVaziosValem_UmSoOuEstranhoNao()
    {
        Assert.Equal((null, null), CadastroDeRepresa.LerPonto(null, " "));
        Assert.Equal(new PontoNoMapa(-12.503, -41.706), CadastroDeRepresa.LerPonto("-12.503", "-41.706").Ponto);
        Assert.NotNull(CadastroDeRepresa.LerPonto("-12.503", null).Erro);
        Assert.NotNull(CadastroDeRepresa.LerPonto("abc", "-41.7").Erro);
        Assert.NotNull(CadastroDeRepresa.LerPonto("-120", "-41.7").Erro);
        Assert.NotNull(CadastroDeRepresa.LerPonto("NaN", "-41.7").Erro);

        var (represa, erros) = CadastroDeRepresa.Conferir("Barreiro", Pasto, [Pasto], null, null, null, false, "-12.503", "-41.706");
        Assert.Empty(erros);
        Assert.Equal(new PontoNoMapa(-12.503, -41.706), represa!.Ponto);
        Assert.True(CadastroDeRepresa.Conferir("Barreiro", Pasto, [Pasto], null, null, null, false, "-12.503", "").Erros.ContainsKey("Ponto"));
    }

    [Fact]
    public void Conferir_SoNomeEPastoBastam()
    {
        var (represa, erros) = CadastroDeRepresa.Conferir(" Represa do Curral ", Pasto, [Pasto], "", null, null, nomeEmUso: false, semPonto: true);

        Assert.Empty(erros);
        Assert.Equal(new RepresaNova("Represa do Curral", Pasto, null, null, null), represa);
    }

    [Fact]
    public void Conferir_TamanhoEmTarefasViraM2_EProfundidadeComUmaCasa()
    {
        var (represa, _) = CadastroDeRepresa.Conferir("Açude", Pasto, [Pasto], "1,5", "2,46", 50, nomeEmUso: false, semPonto: true);

        Assert.Equal(6534m, represa!.CheiaM2);
        Assert.Equal(2.5m, represa.ProfundidadeM);
        Assert.Equal(50, represa.NivelPct);
    }

    [Fact]
    public void Conferir_ErroPorCampo()
    {
        var (represa, erros) = CadastroDeRepresa.Conferir("A", Guid.NewGuid(), [Pasto], "dois", "50", 33, nomeEmUso: false, semPonto: true);

        Assert.Null(represa);
        Assert.Equal(["Nivel", "Nome", "Pasto", "Profundidade", "Tamanho"], erros.Keys.Order());
        Assert.Contains("ex.: 1,5", erros["Tamanho"], StringComparison.Ordinal);
        Assert.Contains("Use outro nome", CadastroDeRepresa.Conferir("Represa 1", Pasto, [Pasto], null, null, null, nomeEmUso: true).Erros["Nome"],
            StringComparison.Ordinal);
        Assert.True(CadastroDeRepresa.Conferir("Açude", Pasto, [Pasto], "0,05", null, null, false).Erros.ContainsKey("Tamanho"));
        Assert.True(CadastroDeRepresa.Conferir("Açude", Pasto, [Pasto], "2000", null, null, false).Erros.ContainsKey("Tamanho"));
    }

    /// <summary>Ponto obrigatório: sem ponto e sem a escolha "Cadastrar sem marcar", erro em Ponto; com a escolha, vale.</summary>
    [Fact]
    public void Conferir_SemPontoESemConfirmacao_DaErroNoPonto()
    {
        var (represa, erros) = CadastroDeRepresa.Conferir("Barreiro", Pasto, [Pasto], null, null, null, nomeEmUso: false);

        Assert.Null(represa);
        Assert.Equal(["Ponto"], erros.Keys);
        Assert.Equal(CadastroDeRepresa.SemPonto, erros["Ponto"]);
    }

    [Fact]
    public void Conferir_SemPontoComConfirmacao_EAceito_ComPontoNaoPrecisa()
    {
        var (semMarcar, erros) = CadastroDeRepresa.Conferir("Barreiro", Pasto, [Pasto], null, null, null, nomeEmUso: false, semPonto: true);
        Assert.Empty(erros);
        Assert.Null(semMarcar!.Ponto);

        // Com o ponto marcado, a escolha não muda nada
        var (marcada, errosMarcada) = CadastroDeRepresa.Conferir("Barreiro", Pasto, [Pasto], null, null, null, false, "-12.503", "-41.706", semPonto: true);
        Assert.Empty(errosMarcada);
        Assert.Equal(new PontoNoMapa(-12.503, -41.706), marcada!.Ponto);
        // Ponto que não chegou inteiro continua erro, mesmo com a escolha
        Assert.True(CadastroDeRepresa.Conferir("Barreiro", Pasto, [Pasto], null, null, null, false, "-12.503", "", semPonto: true).Erros.ContainsKey("Ponto"));
    }
}
