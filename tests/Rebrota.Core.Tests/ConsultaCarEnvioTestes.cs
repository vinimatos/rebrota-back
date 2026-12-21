using System.Text.RegularExpressions;
using Dapper;
using Npgsql;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Tests;

/// <summary>
/// Consulta por CAR, fase 2: o relatório enviado ao produtor, em linguagem de campo (sem siglas, área em tarefas, datas por
/// extenso), o cartão da Visão geral e o envio no banco (aceitar, recusar, retirar; nada se apaga).
/// </summary>
public sealed partial class ConsultaCarEnvioTestes(BancoDeTeste banco) : IClassFixture<BancoDeTeste>
{
    private const string Codigo = "BA-2905800-0F3C9A71D2E84B6A9C05E1D7B4A28F63";
    private static readonly ServicoConsultaCar Regras = new(Frases.Padrao);
    private static readonly ServicoCarNaFazenda Campo = new(Frases.Padrao);
    private static readonly FrasesCarNaFazenda T = Frases.Padrao.CarNaFazenda;
    private static readonly DateOnly Hoje = new(2026, 12, 3);

    private static string Amostra(string nome) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Dados", nome));

    private static ConsultaCar Consulta(string status = "AT", SituacaoFonte? novas = SituacaoFonte.Ok, SituacaoFonte prodes = SituacaoFonte.Ok) => new()
    {
        Codigo = Codigo, Uf = "BA", Municipio = "Camamu", StatusImovel = status, Condicao = "Aguardando análise", TipoImovel = "IRU",
        AreaHa = 128.85m, Bioma = Bioma.MataAtlantica, SituacaoProdes = prodes, SituacaoAreasProtegidas = SituacaoFonte.Ok,
        SituacaoEmbargos = novas, SituacaoAutos = novas, SituacaoQueimadas = novas, QueimadasDesde = novas is null ? null : 2019,
        ConsultadoEm = new DateTimeOffset(2026, 12, 2, 15, 0, 0, TimeSpan.Zero),
    };

    private static OcorrenciaCar Desmate(int ano, DateOnly data, decimal area) =>
        new(FonteOcorrencia.Prodes, Bioma.MataAtlantica, Guid.NewGuid().ToString(), null, ano, data, "Landsat8", "OLI", area, area);

    private static OcorrenciaCar Embargo(decimal area, bool aproximado = false) =>
        new(FonteOcorrencia.EmbargoIbama, null, Guid.NewGuid().ToString(), null, null, null, null, null, area, area, "", "454357-C",
            new DateOnly(2021, 3, 10), "Fica embargada a área", aproximado);

    private static PontoCar Ponto(FontePonto fonte, decimal distancia, DateOnly data) =>
        new(fonte, Guid.NewGuid().ToString(), -39.35, -14.02, data, "1-D", "Teste", "Flora", "Lavrado", 1500m, "AQUA_M-T", distancia);

    /// <summary>Siglas e unidades técnicas que não vão para a tela do produtor (as fontes citadas ficam à parte).</summary>
    [GeneratedRegex(@"\b(PRODES|INPE|IBAMA|ICMBio|SICAR|UC|TI|ha|AT|CA|IRU|APA)\b")]
    private static partial Regex Sigla();

    private static IEnumerable<string> TextosDoProdutor(RelatorioCarNaFazenda r) =>
        new[] { r.Situacao, r.Tamanho, r.DadosDe, r.Faltou ?? "" }
            .Concat(r.Itens.SelectMany(i => new[] { i.Titulo, i.Texto, i.Nota ?? "" }.Concat(i.Detalhes)))
            .Concat(r.OQueFazer);

    // ------------------------------------------------------------------ linguagem de campo

    [Fact]
    public void NaFazenda_ComoODeCamamu_EmTarefasSemSiglas()
    {
        var r = Campo.Montar(Regras.Montar(Consulta(), [Desmate(2004, new(2004, 9, 3), 2.58m), Desmate(2004, new(2004, 9, 3), 3.35m),
            Desmate(2016, new(2016, 6, 16), 0.10m)]), Hoje);

        Assert.Equal("Ativo · Aguardando análise", r.Situacao);
        Assert.Equal("296 tarefas", r.Tamanho);
        Assert.Equal("2 de dezembro", r.DadosDe);
        var depois = r.Itens.Single(i => i.Titulo == T.MataDepoisTitulo);
        Assert.Equal((T.MataDepoisNada, NivelSumario.Ok), (depois.Texto, depois.Nivel));
        var antes = r.Itens.Single(i => i.Titulo == T.MataAntesTitulo);
        // 6,03 ha = 13,8 tarefas, arredondado como se fala
        Assert.Equal("3 trechos, 14 tarefas.", antes.Texto);
        Assert.Equal(["2004: 2 trechos, 14 tarefas", "2016: 1 trecho, 0,2 tarefas"], antes.Detalhes);
        Assert.Equal(NivelSumario.Ok, r.Itens.Single(i => i.Titulo == T.EmbargoTitulo).Nivel);
        Assert.Equal(T.MultaNada, r.Itens.Single(i => i.Titulo == T.MultaTitulo).Texto);
        Assert.Equal(T.ProtegidaNada, r.Itens.Single(i => i.Titulo == T.ProtegidaTitulo).Texto);
        Assert.Null(r.Faltou);
        Assert.DoesNotContain(T.FazerMataDepois, r.OQueFazer);
        Assert.Contains(Frases.Preencher(T.FazerNaoECertidao, ("data", "2 de dezembro")), r.OQueFazer);
        Assert.All(TextosDoProdutor(r), texto => Assert.DoesNotMatch(Sigla(), texto));
        // A citação das fontes continua (licença do INPE)
        Assert.Contains(Frases.Padrao.ConsultaCar.FonteProdes, r.Fontes);
    }

    [Fact]
    public void NaFazenda_MataDepoisEmbargoMultaEFogo_ComDatasPorExtenso()
    {
        var relatorio = Regras.Montar(Consulta("CA"), [Desmate(2021, new(2021, 7, 1), 4.356m), Embargo(8.712m, aproximado: true)],
            [Ponto(FontePonto.AutoInfracao, 0, new(2025, 5, 20)), Ponto(FontePonto.AutoInfracao, 430, new(2026, 1, 8)),
             Ponto(FontePonto.FocoQueimada, 0, new(2024, 9, 5)), Ponto(FontePonto.FocoQueimada, 800, new(2024, 9, 6))]);
        var r = Campo.Montar(relatorio, Hoje);

        var depois = r.Itens.Single(i => i.Titulo == T.MataDepoisTitulo);
        Assert.Equal(NivelSumario.Alerta, depois.Nivel);
        Assert.StartsWith("1 trecho, 10 tarefas.", depois.Texto, StringComparison.Ordinal);
        var embargo = r.Itens.Single(i => i.Titulo == T.EmbargoTitulo);
        Assert.Equal(NivelSumario.Alerta, embargo.Nivel);
        Assert.StartsWith("1 embargo com 20 tarefas dentro do CAR.", embargo.Texto, StringComparison.Ordinal);
        Assert.Equal($"Embargo de 10 de março de 2021. {T.LocalAproximado}", Assert.Single(embargo.Detalhes));
        var multa = r.Itens.Single(i => i.Titulo == T.MultaTitulo);
        Assert.Equal(("1 multa dentro do CAR e 1 multa a até 1 km.", NivelSumario.Alerta), (multa.Texto, multa.Nivel));
        Assert.Equal(["20 de maio de 2025, dentro do CAR", "8 de janeiro, a 430 metros do CAR"], multa.Detalhes);
        var fogo = r.Itens.Single(i => i.Titulo == "Fogo visto pelo satélite desde 2019");
        Assert.Equal(("1 vez dentro do CAR e 1 vez a até 1 km.", NivelSumario.Atencao), (fogo.Texto, fogo.Nivel));
        Assert.Equal(["2024: 1 vez dentro do CAR e 1 vez a até 1 km"], fogo.Detalhes);
        // Fogo só por perto: atenção, sem "0 vezes"
        var perto = Campo.Montar(Regras.Montar(Consulta(), [], [Ponto(FontePonto.FocoQueimada, 300, new(2020, 8, 1))]), Hoje)
            .Itens.Single(i => i.Titulo == "Fogo visto pelo satélite desde 2019");
        Assert.Equal(("1 vez a até 1 km.", NivelSumario.Atencao, "2020: 1 vez a até 1 km"), (perto.Texto, perto.Nivel, perto.Detalhes[0]));
        Assert.Equal("Cancelado · Aguardando análise", r.Situacao);
        Assert.Equal(Frases.Preencher(T.FazerCarParado, ("situacao", "cancelado")), r.OQueFazer[0]);
        Assert.Contains(T.FazerMataDepois, r.OQueFazer);
        Assert.Contains(T.FazerEmbargo, r.OQueFazer);
        Assert.Contains(T.FazerMulta, r.OQueFazer);
        Assert.All(TextosDoProdutor(r), texto => Assert.DoesNotMatch(Sigla(), texto));

        // O cartão da Visão geral fala só da mata tirada depois do marco (o embargo fica no relatório)
        var alerta = Campo.Alerta(relatorio)!;
        Assert.Equal(T.AlertaMataTitulo, alerta.Titulo);
        Assert.Equal("1 trecho, 10 tarefas. Isso pode travar o crédito rural.", alerta.Texto);
    }

    [Fact]
    public void NaFazenda_FonteQueNaoRespondeu_EConsultaAntiga_DizemOQueFaltou()
    {
        var foraDoAr = Campo.Montar(Regras.Montar(Consulta(prodes: SituacaoFonte.ForaDoAr, novas: SituacaoFonte.ForaDoAr), []), Hoje);
        Assert.DoesNotContain(foraDoAr.Itens, i => i.Titulo == T.MataDepoisTitulo || i.Titulo == T.EmbargoTitulo || i.Titulo == T.MultaTitulo);
        Assert.Equal("Não deu para conferir a mata tirada, os embargos, as multas e o fogo: o serviço não respondeu na hora da consulta.", foraDoAr.Faltou);

        var antiga = Campo.Montar(Regras.Montar(Consulta(novas: null), []), Hoje);
        Assert.Equal(T.FaltouAntiga, antiga.Faltou);
        Assert.DoesNotContain(antiga.Itens, i => i.Titulo == T.EmbargoTitulo);
        Assert.DoesNotContain(Frases.Padrao.ConsultaCar.FonteIbama, antiga.Fontes);
    }

    [Fact]
    public void Alerta_SoComMataDepoisDoMarco()
    {
        Assert.Null(Campo.Alerta(Regras.Montar(Consulta(), [Desmate(2004, new(2004, 9, 3), 10)],
            [Ponto(FontePonto.AutoInfracao, 0, new(2025, 1, 1))])));
        Assert.Equal(T.AlertaMataTitulo, Campo.Alerta(Regras.Montar(Consulta(), [Desmate(2020, new(2020, 5, 1), 1)]))!.Titulo);
        // Embargo sem mata tirada depois do marco: sem cartão (o embargo continua no relatório)
        Assert.Null(Campo.Alerta(Regras.Montar(Consulta(), [Embargo(4.356m)])));
    }

    // ------------------------------------------------------------------ envio no banco

    private static async Task<Guid> UsuarioAsync(NpgsqlConnection c, string perfil, string? login = null, bool suporte = false) =>
        await LiberacaoDoSuporte.ComAsync(c, suporte, t => c.ExecuteScalarAsync<Guid>("""
            INSERT INTO usuario (nome, login, senha_hash, perfil, suporte) VALUES ('Pessoa ' || @perfil, @login, 'x', @perfil, @suporte) RETURNING id
            """, new { login = login ?? Guid.NewGuid().ToString("N"), perfil, suporte }, t));

    private static async Task<Guid> FazendaAsync(NpgsqlConnection c, Guid dono, string nome, string? geojson = null) =>
        await c.ExecuteScalarAsync<Guid>("""
            INSERT INTO fazenda (nome, municipio, uf, usuario_id, geom)
            VALUES (@nome, 'Camamu', 'BA', @dono, CASE WHEN @geojson::text IS NULL THEN NULL
                                                       ELSE ST_Multi(ST_SetSRID(ST_GeomFromGeoJSON(@geojson), 4674)) END)
            RETURNING id
            """, new { nome, dono, geojson });

    private static async Task<long> EnvioAsync(NpgsqlConnection c, Guid consulta, Guid destinatario) =>
        await c.ExecuteScalarAsync<long>("SELECT max(id) FROM consulta_car_envio WHERE consulta_id = @consulta AND destinatario_id = @destinatario",
            new { consulta, destinatario });

    [FatoComBanco]
    public async Task Envio_PeloCelularEPelaFazenda_AceitarRecusarRetirar_SemApagar()
    {
        await using var c = await banco.Fabrica.AbrirAsync();
        var tecnico = await UsuarioAsync(c, "tecnico");
        var outroTecnico = await UsuarioAsync(c, "tecnico");
        var produtor = await UsuarioAsync(c, "produtor", "75999991234");
        var vizinho = await UsuarioAsync(c, "produtor", "75988887777");
        var suporte = await UsuarioAsync(c, "admin", suporte: true);
        var imovel = LeitorSicar.Ler(Amostra("car_sicar_camamu.json"), Codigo).Valor!;
        // A fazenda desenhada em cima do CAR é reconhecida; a sem desenho, não
        var sede = await FazendaAsync(c, produtor, "Sede", imovel.GeometriaGeoJson);
        var retiro = await FazendaAsync(c, produtor, "Retiro");
        var doVizinho = await FazendaAsync(c, vizinho, "Do vizinho");
        await c.ExecuteAsync("INSERT INTO fazenda_acesso (fazenda_id, usuario_id, papel, criado_por) VALUES (@doVizinho, @tecnico, 'gerente', @vizinho)",
            new { doVizinho, tecnico, vizinho });

        var consultas = new RepositorioConsultaCar(banco.Fabrica);
        var consulta = await consultas.GravarAsync(tecnico, imovel, Bioma.MataAtlantica,
            new SituacoesConsulta(SituacaoFonte.Ok, SituacaoFonte.Ok, SituacaoFonte.Ok, SituacaoFonte.Ok, SituacaoFonte.Ok, 2019), [], []);
        var envios = new RepositorioEnvioCar(banco.Fabrica);
        var notificacoes = new RepositorioNotificacoes(banco.Fabrica);

        Assert.Equal(produtor, await envios.ProdutorPeloLoginAsync(RegrasUsuario.NormalizarLogin("(75) 99999-1234")!));
        Assert.Null(await envios.ProdutorPeloLoginAsync(RegrasUsuario.NormalizarLogin("(75) 91111-1111")!));
        // Pela fazenda: só as fazendas em que o técnico está na equipe
        Assert.Equal([doVizinho], (await envios.FazendasDaEquipeAsync(tecnico, consulta)).Select(f => f.Id));

        // Pelo celular: o mesmo formulário duas vezes grava um envio só; outro formulário para o mesmo produtor, não
        var formulario = Guid.NewGuid();
        Assert.Equal(ResultadoEnvioCar.Enviado, await envios.EnviarAsync(consulta, tecnico, formulario, produtor, null));
        Assert.Equal(ResultadoEnvioCar.Enviado, await envios.EnviarAsync(consulta, tecnico, formulario, produtor, null));
        Assert.Equal(ResultadoEnvioCar.JaEstaComEle, await envios.EnviarAsync(consulta, tecnico, Guid.NewGuid(), produtor, null));
        var envio = Assert.Single(await envios.AguardandoAsync(produtor));
        Assert.Equal((SituacaoEnvio.Aguardando, "Camamu", Perfil.Tecnico, "75999991234"),
            (envio.Situacao, envio.Municipio, envio.EnviadoPorPerfil, envio.DestinatarioLogin));
        // O relatório esperando a resposta entra no número do sino
        Assert.Equal(1, await notificacoes.NaoLidasAsync(produtor));

        // As fazendas do produtor, a reconhecida primeiro (o desenho cruza o do CAR)
        var dele = await envios.FazendasDoProdutorAsync(produtor, consulta);
        Assert.Equal([sede, retiro], dele.Select(f => f.Id));
        Assert.True(dele[0].Reconhecida && !dele[0].MesmoCar);
        Assert.InRange(dele[0].AreaEmComumHa, 128m, 130m);
        Assert.False(dele[1].Reconhecida);

        // Só o destinatário aceita, e numa fazenda dele
        Assert.False(await envios.AceitarAsync(envio.Id, vizinho, doVizinho));
        Assert.False(await envios.AceitarAsync(envio.Id, produtor, doVizinho));
        Assert.True(await envios.AceitarAsync(envio.Id, produtor, sede));
        Assert.False(await envios.RecusarAsync(envio.Id, produtor));
        Assert.Equal(0, await notificacoes.NaoLidasAsync(produtor));
        Assert.Equal(envio.Id, Assert.Single(await envios.DaFazendaAsync(sede)).Id);
        // Aceito, o mesmo CAR passa a ser reconhecido na fazenda (para a próxima consulta)
        Assert.True((await envios.FazendasDoProdutorAsync(produtor, consulta)).Single(f => f.Id == sede).MesmoCar);

        // Outro técnico não retira; quem mandou retira, e a data fica (nada se apaga)
        Assert.False(await envios.RetirarAsync(envio.Id, outroTecnico));
        Assert.True(await envios.RetirarAsync(envio.Id, tecnico));
        Assert.False(await envios.RetirarAsync(envio.Id, tecnico));
        Assert.Empty(await envios.DaFazendaAsync(sede));
        var retirado = (await envios.ObterAsync(envio.Id))!;
        Assert.Equal((SituacaoEnvio.Retirado, tecnico), (retirado.Situacao, retirado.RetiradoPor));
        Assert.NotNull(retirado.AceitoEm);

        // Retirado, pode mandar de novo; o produtor recusa
        Assert.Equal(ResultadoEnvioCar.Enviado, await envios.EnviarAsync(consulta, tecnico, Guid.NewGuid(), produtor, null));
        var segundo = await EnvioAsync(c, consulta, produtor);
        Assert.True(await envios.RecusarAsync(segundo, produtor));
        Assert.False(await envios.AceitarAsync(segundo, produtor, sede));
        Assert.False(await envios.RetirarAsync(segundo, tecnico));
        Assert.Equal(SituacaoEnvio.Recusado, (await envios.ObterAsync(segundo))!.Situacao);

        // Pela fazenda da equipe: vai para o dono, com a fazenda já escolhida; o dono (ou o suporte) tira da fazenda
        Assert.Equal(ResultadoEnvioCar.Enviado, await envios.EnviarAsync(consulta, tecnico, Guid.NewGuid(), vizinho, doVizinho));
        var pelaFazenda = Assert.Single(await envios.AguardandoAsync(vizinho));
        Assert.True(pelaFazenda.PelaFazenda);
        Assert.Equal("Do vizinho", pelaFazenda.FazendaNome);
        Assert.False(await envios.AceitarAsync(pelaFazenda.Id, vizinho, await FazendaAsync(c, vizinho, "Outra do vizinho")));
        Assert.True(await envios.AceitarAsync(pelaFazenda.Id, vizinho, doVizinho));
        Assert.True(await envios.TirarDaFazendaAsync(pelaFazenda.Id, doVizinho, suporte));
        Assert.Equal(suporte, (await envios.ObterAsync(pelaFazenda.Id))!.RetiradoPor);

        Assert.Equal(3, (await envios.DaConsultaAsync(consulta)).Count);

        // Regras no banco, mesmo que a aplicação tente: não se apaga, não muda de novo, só quem consultou envia,
        // só para produtor, pela fazenda só da equipe, e a fazenda escolhida é do destinatário
        await Assert.ThrowsAsync<PostgresException>(() => c.ExecuteAsync("DELETE FROM consulta_car_envio WHERE id = @id", new { id = envio.Id }));
        await Assert.ThrowsAsync<PostgresException>(() => c.ExecuteAsync("UPDATE consulta_car_envio SET retirado_em = NULL, retirado_por = NULL WHERE id = @id",
            new { id = envio.Id }));
        await Assert.ThrowsAsync<PostgresException>(() => c.ExecuteAsync("UPDATE consulta_car_envio SET destinatario_id = @vizinho WHERE id = @id",
            new { id = segundo, vizinho }));
        await Assert.ThrowsAsync<PostgresException>(() => envios.EnviarAsync(consulta, outroTecnico, Guid.NewGuid(), produtor, null));
        await Assert.ThrowsAsync<PostgresException>(() => envios.EnviarAsync(consulta, tecnico, Guid.NewGuid(), outroTecnico, null));
        await Assert.ThrowsAsync<PostgresException>(() => envios.EnviarAsync(consulta, tecnico, Guid.NewGuid(), produtor, sede));
        await Assert.ThrowsAsync<PostgresException>(() => c.ExecuteAsync("""
            INSERT INTO consulta_car_envio (consulta_id, enviado_por, envio, destinatario_id, fazenda_id, pela_fazenda, aceito_em)
            VALUES (@consulta, @tecnico, gen_random_uuid(), @produtor, @sede, true, now())
            """, new { consulta, tecnico, produtor, sede }));
        Assert.Equal(ResultadoEnvioCar.Enviado, await envios.EnviarAsync(consulta, tecnico, Guid.NewGuid(), produtor, null));
        var terceiro = await EnvioAsync(c, consulta, produtor);
        await Assert.ThrowsAsync<PostgresException>(() => c.ExecuteAsync("""
            UPDATE consulta_car_envio SET aceito_em = now(), fazenda_id = @doVizinho WHERE id = @id
            """, new { id = terceiro, doVizinho }));
        await Assert.ThrowsAsync<PostgresException>(() => c.ExecuteAsync("""
            UPDATE consulta_car_envio SET retirado_em = now(), retirado_por = @vizinho WHERE id = @id
            """, new { id = terceiro, vizinho }));
    }
}
