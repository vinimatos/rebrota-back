using Dapper;
using Npgsql;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Tests;

/// <summary>
/// Anotações da visita no relatório da consulta por CAR e a busca de "Minhas consultas". As consultas são gravadas aqui
/// direto no banco, com códigos fictícios.
/// </summary>
public sealed class NotaVisitaTestes(BancoDeTeste banco) : IClassFixture<BancoDeTeste>
{
    private static readonly ServicoNotaVisita Regras = new(Frases.Padrao);
    private static readonly FrasesNotaVisita T = Frases.Padrao.ConsultaCar.Notas;

    // ------------------------------------------------------------------ regras

    [Fact]
    public void Nota_PedeTextoOuFoto_ELimpaOTexto()
    {
        Assert.Equal(T.ErroVazia, Regras.Ler("   ", temFoto: false).Erros["Texto"]);
        var (soFoto, semErro) = Regras.Ler("  ", temFoto: true);
        Assert.Null(soFoto);
        Assert.Empty(semErro);
        Assert.Equal("Cerca caída no fundo", Regras.Ler("  Cerca caída no fundo \n", temFoto: false).Texto);
        Assert.Contains("2000", Regras.Ler(new string('a', ServicoNotaVisita.TextoMaximo + 1), temFoto: false).Erros["Texto"], StringComparison.Ordinal);
    }

    [Fact]
    public void Nota_NaLista_UmaOuVarias()
    {
        Assert.Equal("", Regras.NaLista(0));
        Assert.Equal("1 anotação", Regras.NaLista(1));
        Assert.Equal("3 anotações", Regras.NaLista(3));
    }

    [Fact]
    public void Busca_TiraCuringaEPontos_MunicipioSemAcento_CodigoMaiusculo()
    {
        var b = BuscaConsultas.Ler("  Ituberá%_ ", "anotacao");
        Assert.Equal("Ituberá", b.Texto);
        Assert.Equal("itubera", b.Municipio);
        Assert.Equal(FiltroConsultas.ComAnotacao, b.Filtro);
        Assert.True(b.Ativa);

        var codigo = BuscaConsultas.Ler("ba-2905800-0f3c.9a71 d2e8", null);
        Assert.Equal("BA-2905800-0F3C9A71D2E8", codigo.Codigo);
        Assert.Equal(FiltroConsultas.Todas, codigo.Filtro);

        Assert.Equal(FiltroConsultas.Todas, BuscaConsultas.Ler(null, "qualquer").Filtro);
        Assert.False(BuscaConsultas.Ler("  ", "").Ativa);
    }

    // ------------------------------------------------------------------ banco

    private static async Task<Guid> UsuarioAsync(NpgsqlConnection c) =>
        await c.ExecuteScalarAsync<Guid>("INSERT INTO usuario (nome, login, senha_hash, perfil) VALUES ('Técnica', @login, 'x', 'tecnico') RETURNING id",
            new { login = Guid.NewGuid().ToString("N") });

    /// <summary>Uma consulta com um quadrado de 0,02° no ponto dado e o PRODES como veio.</summary>
    private static async Task<Guid> ConsultaAsync(NpgsqlConnection c, Guid usuario, string codigo, string municipio, int ibge, double lon,
        string prodes = "ok", int horasAtras = 1) =>
        await c.ExecuteScalarAsync<Guid>(FormattableString.Invariant($$"""
            INSERT INTO consulta_car (usuario_id, consultado_em, codigo, municipio, cod_municipio_ibge, sicar_campos, geom, situacao_prodes, situacao_areas_protegidas)
            VALUES (@usuario, now() - make_interval(hours => @horasAtras), @codigo, @municipio, @ibge, '{}',
                    ST_Multi(ST_MakeEnvelope({{lon}}, -13.92, {{lon + 0.02}}, -13.90, 4674)), @prodes, 'ok')
            RETURNING id
            """), new { usuario, codigo, municipio, ibge, prodes, horasAtras });

    private static async Task OcorrenciaAsync(NpgsqlConnection c, Guid consulta, string fonte, double lon) =>
        await c.ExecuteAsync(FormattableString.Invariant($"""
            INSERT INTO consulta_car_ocorrencia (consulta_id, fonte, id_externo, ano, geom, area_dentro_ha)
            VALUES (@consulta, @fonte, @id, 2022, ST_Multi(ST_MakeEnvelope({lon}, -13.915, {lon + 0.005}, -13.91, 4674)), 3)
            """), new { consulta, fonte, id = Guid.NewGuid().ToString("N") });

    [FatoComBanco]
    public async Task Nota_SoDeQuemConsultou_NaoMudaNemApaga_EOReenvioNaoRepete()
    {
        await using var c = await banco.Fabrica.AbrirAsync();
        var (tecnico, outro) = (await UsuarioAsync(c), await UsuarioAsync(c));
        var consulta = await ConsultaAsync(c, tecnico, "BA-2905800-00000000000000000000000000000A01", "Camamu", 2905800, -39.10);
        var repositorio = new RepositorioNotasVisita(banco.Fabrica);
        var envio = Guid.NewGuid();
        var foto = new FotoRetorno("image/jpeg", [1, 2, 3]);

        var id = await repositorio.GravarAsync(consulta, tecnico, envio, "Cerca da reserva caída", foto);
        Assert.NotNull(id);
        // O celular reenviou: grava uma vez só
        Assert.Null(await repositorio.GravarAsync(consulta, tecnico, envio, "Cerca da reserva caída", foto));
        await repositorio.GravarAsync(consulta, tecnico, Guid.NewGuid(), "Produtor vai pedir a autorização", null);

        var notas = await repositorio.DaConsultaAsync(consulta);
        Assert.Equal(2, notas.Count);
        Assert.Equal("Produtor vai pedir a autorização", notas[0].Texto);
        Assert.True(notas[1].TemFoto);
        Assert.Equal(foto.Conteudo, (await repositorio.FotoAsync(consulta, id!.Value))!.Conteudo);
        Assert.Null(await repositorio.FotoAsync(Guid.NewGuid(), id.Value));

        // Só quem fez a consulta anota; sem texto e sem foto, não grava; nada se altera nem se apaga
        var erro = await Assert.ThrowsAsync<PostgresException>(() => repositorio.GravarAsync(consulta, outro, Guid.NewGuid(), "Não é minha", null));
        Assert.Equal(PostgresErrorCodes.CheckViolation, erro.SqlState);
        await Assert.ThrowsAsync<PostgresException>(() => repositorio.GravarAsync(consulta, tecnico, Guid.NewGuid(), null, null));
        await Assert.ThrowsAsync<PostgresException>(() => c.ExecuteAsync("UPDATE consulta_car_nota SET texto = 'outro' WHERE id = @id", new { id }));
        await Assert.ThrowsAsync<PostgresException>(() => c.ExecuteAsync("DELETE FROM consulta_car_nota WHERE id = @id", new { id }));
    }

    [FatoComBanco]
    public async Task Busca_PorMunicipioECodigo_EFiltros_SoAsProprias()
    {
        await using var c = await banco.Fabrica.AbrirAsync();
        var (tecnico, outro) = (await UsuarioAsync(c), await UsuarioAsync(c));
        var camamu = await ConsultaAsync(c, tecnico, "BA-2905800-0F3C9A71000000000000000000000B01", "Camamu", 2905800, -39.10, horasAtras: 1);
        var itubera = await ConsultaAsync(c, tecnico, "BA-2919207-00000000000000000000000000000B02", "Ituberá", 2919207, -39.20, horasAtras: 2);
        var itacare = await ConsultaAsync(c, tecnico, "BA-2927408-00000000000000000000000000000B03", "Itacaré", 2927408, -39.00, prodes: "fora_do_ar", horasAtras: 3);
        await ConsultaAsync(c, outro, "BA-2919207-00000000000000000000000000000B04", "Ituberá", 2919207, -39.20);
        await OcorrenciaAsync(c, itubera, "embargo_ibama", -39.19);
        await new RepositorioNotasVisita(banco.Fabrica).GravarAsync(camamu, tecnico, Guid.NewGuid(), "Visita com o produtor", null);
        await c.ExecuteAsync("""
            INSERT INTO consulta_local (usuario_id, envio, marcado_em, geom, precisao_m, situacao, consulta_id)
            VALUES (@tecnico, gen_random_uuid(), now(), ST_SetSRID(ST_MakePoint(-38.99, -13.91), 4674), 8, 'consultado', @itacare)
            """, new { tecnico, itacare });
        var repositorio = new RepositorioConsultaCar(banco.Fabrica);

        async Task<Guid[]> Achar(string? texto, string? filtro = null) =>
            [.. (await repositorio.ListarAsync(tecnico, 50, BuscaConsultas.Ler(texto, filtro))).Consultas.Select(r => r.Id)];

        Assert.Equal([camamu, itubera, itacare], await Achar(null));
        Assert.Equal([itubera], await Achar("itubera"));
        Assert.Equal([camamu], await Achar("0f3c.9a71"));
        Assert.Equal([itubera], await Achar(null, "ocorrencia"));
        // Sem ocorrência só quando o PRODES veio: Itacaré, que ficou sem o PRODES, não entra
        Assert.Equal([camamu], await Achar(null, "limpas"));
        Assert.Equal([itacare], await Achar(null, "local"));
        Assert.Equal([camamu], await Achar(null, "anotacao"));
        Assert.Empty(await Achar("itubera", "anotacao"));

        var (lista, _, total) = await repositorio.ListarAsync(tecnico, 2);
        Assert.Equal(2, lista.Count);
        Assert.Equal(3, total);
        Assert.Equal(1, lista.Single(r => r.Id == camamu).Notas);
    }
}
