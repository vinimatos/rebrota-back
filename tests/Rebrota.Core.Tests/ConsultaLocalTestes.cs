using System.Globalization;
using System.Net;
using Dapper;
using Npgsql;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Tests;

/// <summary>
/// Consulta pela localização: o ponto marcado na fazenda (com sinal ou guardado sem sinal) acha o CAR. Usa a amostra do
/// SICAR de Camamu-BA com o CAR fictício (BA-2905800-0F3C9A71D2E84B6A9C05E1D7B4A28F63) e, para a sobreposição, um imóvel
/// montado aqui com outro código fictício.
/// </summary>
public sealed class ConsultaLocalTestes(BancoDeTeste banco) : IClassFixture<BancoDeTeste>
{
    private const string Codigo = "BA-2905800-0F3C9A71D2E84B6A9C05E1D7B4A28F63";
    private const string Vizinho = "BA-2905800-00000000000000000000000000000001";
    private static readonly ServicoConsultaLocal Regras = new(Frases.Padrao);
    private static readonly FrasesConsultaLocal T = Frases.Padrao.ConsultaCar.Local;
    private static readonly DateTimeOffset Agora = new(2026, 12, 3, 13, 0, 0, TimeSpan.Zero);

    private static string Amostra(string nome) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Dados", nome));

    // ------------------------------------------------------------------ regras

    [Fact]
    public void Ufs_PeloPonto_NaDivisaVaiAsDuas_NoMarNenhuma()
    {
        Assert.Equal(["BA"], ServicoConsultaLocal.UfsDoPonto(new Ponto(-39.347, -14.021)));
        // Carinhanha-BA, na beira do São Francisco, perto de Minas
        Assert.Equal(["BA", "MG"], ServicoConsultaLocal.UfsDoPonto(new Ponto(-43.77, -14.30)));
        Assert.Empty(ServicoConsultaLocal.UfsDoPonto(new Ponto(-30.0, -14.0)));
        Assert.Empty(ServicoConsultaLocal.UfsDoPonto(new Ponto(-60.0, -30.0)));
        Assert.Equal(27, ServicoConsultaLocal.RetanguloDaUf.Count);
        Assert.Equal(ServicoConsultaCar.Ufs.Keys.Order(StringComparer.Ordinal), ServicoConsultaLocal.RetanguloDaUf.Keys.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Raio_PelaPrecisao_EntreDezEQuinhentosMetros()
    {
        Assert.Equal(10, ServicoConsultaLocal.Raio(3));
        Assert.Equal(35, ServicoConsultaLocal.Raio(35));
        Assert.Equal(500, ServicoConsultaLocal.Raio(2400));
        var r = ServicoConsultaLocal.RetanguloDeBusca(new Ponto(-39.347, -14.021), 100);
        Assert.Equal(-14.0219, Math.Round(r.MinLat, 4));
        Assert.Equal(-14.0201, Math.Round(r.MaxLat, 4));
        Assert.True(r.MinLon < -39.347 && r.MaxLon > -39.347);
    }

    [Fact]
    public void Ler_OPontoDoFormulario_ConfereEAcertaAHora()
    {
        var envio = Guid.NewGuid();
        var hora = Agora.AddHours(-5).ToUnixTimeMilliseconds().ToString(CultureInfo.InvariantCulture);
        var (ponto, erros) = Regras.Ler("-14.0210001234", "-39.347", "12.4", hora, "  Porteira da sede ", envio, Agora);
        Assert.Empty(erros);
        Assert.Equal(new PontoMarcado(-14.0210001, -39.347, 13, Agora.AddHours(-5), "Porteira da sede", envio), ponto);

        // Relógio do celular adiantado, ou sem a hora do GPS: vale a hora de chegada
        Assert.Equal(Agora, Regras.Ler("-14.021", "-39.347", "8", Agora.AddDays(2).ToUnixTimeMilliseconds().ToString(CultureInfo.InvariantCulture), null, envio, Agora).Ponto!.MarcadoEm);
        Assert.Equal(Agora, Regras.Ler("-14.021", "-39.347", "8", "", null, envio, Agora).Ponto!.MarcadoEm);

        Assert.Equal(T.ErroLocal, Regras.Ler("", "-39.347", "8", hora, null, envio, Agora).Erros["Local"]);
        Assert.Equal(T.ErroLocal, Regras.Ler("-14.021", "-39.347", "NaN", hora, null, envio, Agora).Erros["Local"]);
        Assert.Equal(T.ErroLocal, Regras.Ler("-14.021", "-39.347", "8", hora, null, Guid.Empty, Agora).Erros["Local"]);
        Assert.Equal(T.ErroForaDoBrasil, Regras.Ler("38.7", "-9.1", "8", hora, null, envio, Agora).Erros["Local"]);
        Assert.Contains("12.000\u00a0m", Regras.Ler("-14.021", "-39.347", "12000", hora, null, envio, Agora).Erros["Local"], StringComparison.Ordinal);
        Assert.Contains("120", Regras.Ler("-14.021", "-39.347", "8", hora, new string('a', 121), envio, Agora).Erros["Nota"], StringComparison.Ordinal);
    }

    private static CandidatoLocal C(string codigo, int distancia, string status = "AT") => new(codigo, "Camamu", 10m, status, distancia);

    [Fact]
    public void Decidir_UmComOPontoDentroConsulta_ORestoEscolhe()
    {
        Assert.Equal(SituacaoLocal.Nenhum, ServicoConsultaLocal.Decidir([], 20).Situacao);
        // Perto, mas além do raio da precisão: não conta
        Assert.Equal(SituacaoLocal.Nenhum, ServicoConsultaLocal.Decidir([C(Codigo, 80)], 20).Situacao);

        var (um, lista) = ServicoConsultaLocal.Decidir([C(Codigo, 0), C(Vizinho, 80)], 20);
        Assert.Equal((SituacaoLocal.Consultado, Codigo), (um, lista.Single().Codigo));

        // O ponto fora do desenho, mas dentro da precisão do GPS: o profissional confirma
        Assert.Equal(SituacaoLocal.Escolher, ServicoConsultaLocal.Decidir([C(Codigo, 15)], 20).Situacao);

        // Dois desenhos sobrepostos no ponto e um vizinho na divisa: o de dentro e ativo primeiro, o mesmo código uma vez
        var (escolher, ordem) = ServicoConsultaLocal.Decidir([C(Vizinho, 12), C(Codigo, 0, "CA"), C("BA-2905800-00000000000000000000000000000002", 0), C(Vizinho, 30)], 50);
        Assert.Equal(SituacaoLocal.Escolher, escolher);
        Assert.Equal(["BA-2905800-00000000000000000000000000000002", Codigo, Vizinho], ordem.Select(c => c.Codigo));
        Assert.Equal(12, ordem[2].DistanciaM);
        Assert.Equal(T.Dentro, Regras.Distancia(ordem[0]));
        Assert.Equal("a 12\u00a0m do ponto", Regras.Distancia(ordem[2]));
    }

    // ------------------------------------------------------------------ SICAR

    [Fact]
    public void Sicar_VariosImoveis_SoOsComCodigoEDesenho()
    {
        var lidos = LeitorSicar.LerVarios(Amostra("car_sicar_camamu.json"));
        Assert.Equal(SituacaoFonte.Ok, lidos.Situacao);
        Assert.Equal(Codigo, lidos.Valor!.Single().Codigo);
        Assert.Equal("Camamu", lidos.Valor![0].Municipio);

        var misturado = LeitorSicar.LerVarios($$$"""
            {"type":"FeatureCollection","features":[
              {"type":"Feature","geometry":null,"properties":{"cod_imovel":"{{{Vizinho}}}"}},
              {"type":"Feature","geometry":{"type":"Polygon","coordinates":[[[-39,-14],[-39.1,-14],[-39.1,-14.1],[-39,-14]]]},"properties":{"cod_imovel":"nao-e-codigo"}},
              {"type":"Feature","geometry":{"type":"Polygon","coordinates":[[[-39,-14],[-39.1,-14],[-39.1,-14.1],[-39,-14]]]},"properties":{"cod_imovel":"{{{Vizinho.ToLowerInvariant()}}}","area":3.5}}
            ]}
            """);
        Assert.Equal(Vizinho, misturado.Valor!.Single().Codigo);
        Assert.Equal(SituacaoFonte.ForaDoAr, LeitorSicar.LerVarios("<html>manutenção</html>").Situacao);
        Assert.Empty(LeitorSicar.LerVarios("""{"type":"FeatureCollection","features":[]}""").Valor!);
    }

    private sealed class Resposta(HttpStatusCode status, string corpo) : HttpMessageHandler
    {
        public List<Uri> Pedidos { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Pedidos.Add(request.RequestUri!);
            return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(corpo) });
        }
    }

    [Fact]
    public async Task ClienteSicar_NoRetangulo_LatitudePrimeiro()
    {
        var handler = new Resposta(HttpStatusCode.OK, Amostra("car_sicar_consulta_publica_camamu.json"));
        var achados = await new ClienteSicar(new HttpClient(handler), new ConfiguracaoConsultaCar())
            .BuscarNoRetanguloAsync("BA", new Retangulo(-39.348, -14.022, -39.346, -14.020));
        Assert.Single(achados.Valor!);
        var pedido = Uri.UnescapeDataString(handler.Pedidos.Single().Query);
        Assert.Contains("typeName=consulta_publica:mv_iru,consulta_publica:mv_ast,consulta_publica:mv_pct", pedido, StringComparison.Ordinal);
        const string filtro = "BBOX(geom,-14.022,-39.348,-14.02,-39.346) AND uf='BA'";
        Assert.Contains($"CQL_FILTER={filtro};{filtro};{filtro}", pedido, StringComparison.Ordinal);
        Assert.Contains("maxFeatures=50", pedido, StringComparison.Ordinal);
        Assert.Contains("srsName=EPSG:4674", pedido, StringComparison.Ordinal);

        var fora = await new ClienteSicar(new HttpClient(new Resposta(HttpStatusCode.BadGateway, "")), new ConfiguracaoConsultaCar())
            .BuscarNoRetanguloAsync("BA", new Retangulo(-39.348, -14.022, -39.346, -14.020));
        Assert.Equal(SituacaoFonte.ForaDoAr, fora.Situacao);
        Assert.Contains("502", fora.Motivo, StringComparison.Ordinal);
    }

    // ------------------------------------------------------------------ banco

    /// <summary>SICAR de teste: os imóveis dados, achados pelo código e pelo retângulo; pode estar fora do ar.</summary>
    private sealed class SicarDeTeste(params ImovelSicar[] imoveis) : IClienteSicar
    {
        public bool ForaDoAr { get; set; }
        public List<string> Ufs { get; } = [];
        public int PorCodigo { get; private set; }

        public Task<ResultadoFonte<ImovelSicar>> BuscarAsync(string codigo, CancellationToken cancelamento = default)
        {
            PorCodigo++;
            if (ForaDoAr) return Task.FromResult(Fonte.ForaDoAr<ImovelSicar>("respondeu com erro 503"));
            return Task.FromResult(imoveis.FirstOrDefault(i => i.Codigo == codigo) is { } achado ? Fonte.Certo(achado) : Fonte.SemDado<ImovelSicar>());
        }

        public Task<ResultadoFonte<IReadOnlyList<ImovelSicar>>> BuscarNoRetanguloAsync(string uf, Retangulo retangulo, CancellationToken cancelamento = default)
        {
            Ufs.Add(uf);
            return Task.FromResult(ForaDoAr ? Fonte.ForaDoAr<IReadOnlyList<ImovelSicar>>("não respondeu em 10 segundos")
                : Fonte.Certo<IReadOnlyList<ImovelSicar>>([.. imoveis.Where(i => i.Codigo[..2] == uf)]));
        }
    }

    private sealed class InpeVazio : IClienteInpe
    {
        public Task<ResultadoFonte<Bioma?>> BiomaAsync(Ponto ponto, IReadOnlyList<Bioma> candidatos, CancellationToken cancelamento = default) =>
            Task.FromResult(Fonte.Certo<Bioma?>(Bioma.MataAtlantica));
        public Task<ResultadoFonte<IReadOnlyList<PoligonoFonte>>> DesmatamentoAsync(Bioma bioma, Retangulo retangulo, CancellationToken cancelamento = default) =>
            Task.FromResult(Fonte.Certo<IReadOnlyList<PoligonoFonte>>([]));
        public Task<ResultadoFonte<IReadOnlyList<PoligonoFonte>>> AreasProtegidasAsync(Bioma bioma, Retangulo retangulo, CancellationToken cancelamento = default) =>
            Task.FromResult(Fonte.Certo<IReadOnlyList<PoligonoFonte>>([]));
    }

    private sealed class IbamaVazio : IClienteIbama
    {
        public Task<ResultadoFonte<IReadOnlyList<PoligonoFonte>>> EmbargosAsync(Retangulo retangulo, CancellationToken cancelamento = default) =>
            Task.FromResult(Fonte.Certo<IReadOnlyList<PoligonoFonte>>([]));
        public Task<ResultadoFonte<IReadOnlyList<PontoFonte>>> AutosAsync(Retangulo retangulo, CancellationToken cancelamento = default) =>
            Task.FromResult(Fonte.Certo<IReadOnlyList<PontoFonte>>([]));
    }

    private sealed class QueimadasVazio : IClienteQueimadas
    {
        public Task<ResultadoFonte<IReadOnlyList<PontoFonte>>> FocosAsync(Retangulo retangulo, int desde, int anoAtual, CancellationToken cancelamento = default) =>
            Task.FromResult(Fonte.Certo<IReadOnlyList<PontoFonte>>([]));
    }

    private (ConsultaPorLocal Local, RepositorioConsultaLocal Repositorio) Montar(SicarDeTeste sicar, int limite = 30)
    {
        var configuracao = new ConfiguracaoConsultaCar { LimitePorHora = limite };
        var consulta = new ConsultaPorCar(new ServicoConsultaCar(Frases.Padrao), sicar, new InpeVazio(), new IbamaVazio(), new QueimadasVazio(),
            new RepositorioConsultaCar(banco.Fabrica), configuracao);
        var repositorio = new RepositorioConsultaLocal(banco.Fabrica);
        return (new ConsultaPorLocal(Regras, consulta, sicar, repositorio, configuracao), repositorio);
    }

    private static async Task<Guid> TecnicoAsync(NpgsqlConnection c) =>
        await c.ExecuteScalarAsync<Guid>("INSERT INTO usuario (nome, login, senha_hash, perfil) VALUES ('Técnica', @login, 'x', 'tecnico') RETURNING id",
            new { login = Guid.NewGuid().ToString("N") });

    private static ImovelSicar Camamu => LeitorSicar.Ler(Amostra("car_sicar_camamu.json"), Codigo).Valor!;

    /// <summary>Um ponto dentro do imóvel de Camamu (o mesmo que a consulta usa para o bioma).</summary>
    private async Task<Ponto> DentroAsync() => (await new RepositorioConsultaCar(banco.Fabrica).PontoERetanguloAsync(Camamu.GeometriaGeoJson)).Ponto;

    private static PontoMarcado Marcado(Ponto p, int precisao = 8, DateTimeOffset? quando = null) =>
        new(p.Lat, p.Lon, precisao, quando ?? Agora.AddMinutes(-2), "Porteira", Guid.NewGuid());

    /// <summary>Um imóvel quadrado em volta do ponto, com outro código fictício (desenho sobreposto ao de Camamu).</summary>
    private static ImovelSicar Quadrado(string codigo, Ponto p, double meio) => Camamu with
    {
        Codigo = codigo, AreaHa = 4m,
        GeometriaGeoJson = FormattableString.Invariant(
            $$"""{"type":"Polygon","coordinates":[[[{{p.Lon - meio}},{{p.Lat - meio}}],[{{p.Lon + meio}},{{p.Lat - meio}}],[{{p.Lon + meio}},{{p.Lat + meio}}],[{{p.Lon - meio}},{{p.Lat + meio}}],[{{p.Lon - meio}},{{p.Lat - meio}}]]]}"""),
    };

    [FatoComBanco]
    public async Task Ponto_DentroDeUmCar_ViraAConsulta_EOReenvioNaoRepete()
    {
        await using var c = await banco.Fabrica.AbrirAsync();
        var tecnico = await TecnicoAsync(c);
        var dentro = await DentroAsync();
        var sicar = new SicarDeTeste(Camamu);
        var (local, repositorio) = Montar(sicar);

        // Marcado sem sinal de manhã e chegou à tarde
        var ponto = Marcado(dentro, quando: Agora.AddHours(-4));
        var r = await local.MarcarAsync(tecnico, ponto, Agora);
        Assert.Equal(SituacaoLocal.Consultado, r.Situacao);
        Assert.NotNull(r.ConsultaId);
        Assert.Equal(["BA"], sicar.Ufs);

        var gravado = (await repositorio.ObterAsync(r.LocalId))!;
        Assert.Equal((Agora.AddHours(-4), Agora, 8, "Porteira", 1), (gravado.MarcadoEm, gravado.RecebidoEm, gravado.PrecisaoM, gravado.Nota, gravado.Tentativas));
        Assert.Equal(Codigo, gravado.Candidatos.Single().Codigo);
        Assert.True(gravado.Candidatos[0].Dentro);
        var noRelatorio = Assert.Single(await repositorio.DaConsultaAsync(r.ConsultaId!.Value));
        Assert.True(noRelatorio.Dentro);
        Assert.Equal(Math.Round(dentro.Lat, 7), noRelatorio.Lat, 6);
        Assert.Contains(r.ConsultaId.Value, await repositorio.ConsultasNoLocalAsync(tecnico));

        // O celular reenviou o mesmo ponto (resposta perdida no caminho): nada novo, nada buscado
        var de = await local.MarcarAsync(tecnico, ponto, Agora.AddMinutes(1));
        Assert.Equal((r.LocalId, SituacaoLocal.Consultado, r.ConsultaId, false), (de.LocalId, de.Situacao, de.ConsultaId, de.Novo));
        Assert.Single(sicar.Ufs);
        Assert.Equal(1, await c.ExecuteScalarAsync<int>("SELECT count(*) FROM consulta_local WHERE usuario_id = @tecnico", new { tecnico }));

        // Outro ponto no mesmo imóvel, logo depois: reaproveita a consulta e fica ligado a ela também
        var segundo = await local.MarcarAsync(tecnico, Marcado(dentro), Agora.AddMinutes(5));
        Assert.Equal(r.ConsultaId, segundo.ConsultaId);
        Assert.Equal(2, (await repositorio.DaConsultaAsync(r.ConsultaId.Value)).Count);
        Assert.Equal(1, sicar.PorCodigo);

        // O ponto não muda nem se apaga, e o consultado não volta atrás
        await Assert.ThrowsAsync<PostgresException>(() => c.ExecuteAsync(
            "UPDATE consulta_local SET geom = ST_SetSRID(ST_MakePoint(-39, -14), 4674) WHERE id = @id", new { id = r.LocalId }));
        await Assert.ThrowsAsync<PostgresException>(() => c.ExecuteAsync("UPDATE consulta_local SET marcado_em = now() WHERE id = @id", new { id = r.LocalId }));
        await Assert.ThrowsAsync<PostgresException>(() => c.ExecuteAsync("DELETE FROM consulta_local WHERE id = @id", new { id = r.LocalId }));
        Assert.False(await repositorio.RegistrarAsync(r.LocalId, SituacaoLocal.Nenhum, null, null, null, true, Agora));
        await Assert.ThrowsAsync<PostgresException>(() => c.ExecuteAsync(
            "UPDATE consulta_local SET situacao = 'nenhum', consulta_id = NULL WHERE id = @id", new { id = r.LocalId }));
    }

    [FatoComBanco]
    public async Task Achar_SemGravarOPonto_UmDentro_DoisSobrepostos_ForaDoAr()
    {
        // A busca do cadastro da fazenda pela localização do celular: o ponto não se grava
        await using var c = await banco.Fabrica.AbrirAsync();
        var antes = await c.ExecuteScalarAsync<int>("SELECT count(*) FROM consulta_local");
        var dentro = await DentroAsync();
        var sicar = new SicarDeTeste(Camamu);
        var (local, _) = Montar(sicar);

        var um = await local.AcharAsync(dentro, 8);
        Assert.Equal((SituacaoLocal.Consultado, (string?)null), (um.Situacao, um.ForaDoAr));
        Assert.Equal(Codigo, Assert.Single(um.Candidatos).Codigo);
        Assert.True(um.Candidatos[0].Dentro);

        var (dois, _) = Montar(new SicarDeTeste(Camamu, Quadrado(Vizinho, dentro, 0.0005)));
        var sobrepostos = await dois.AcharAsync(dentro, 8);
        Assert.Equal(SituacaoLocal.Escolher, sobrepostos.Situacao);
        Assert.Equal([Vizinho, Codigo], sobrepostos.Candidatos.Select(x => x.Codigo).Order(StringComparer.Ordinal));

        sicar.ForaDoAr = true;
        var fora = await local.AcharAsync(dentro, 8);
        Assert.Equal(SituacaoLocal.Esperando, fora.Situacao);
        Assert.Contains("10 segundos", fora.ForaDoAr);
        Assert.Empty(fora.Candidatos);

        Assert.Equal(antes, await c.ExecuteScalarAsync<int>("SELECT count(*) FROM consulta_local"));
        Assert.Equal(0, sicar.PorCodigo);
    }

    [FatoComBanco]
    public async Task Ponto_EmDoisCars_OProfissionalEscolhe_SoDaLista()
    {
        await using var c = await banco.Fabrica.AbrirAsync();
        var tecnico = await TecnicoAsync(c);
        var dentro = await DentroAsync();
        // Um quadrado de ~110 m em volta do ponto, sobreposto ao imóvel de Camamu, e outro a ~1 km (fora do raio)
        var sobreposto = Quadrado(Vizinho, dentro, 0.0005);
        var longe = Quadrado("BA-2905800-00000000000000000000000000000002", new Ponto(dentro.Lon + 0.01, dentro.Lat), 0.0005);
        var sicar = new SicarDeTeste(Camamu, sobreposto, longe);
        var (local, repositorio) = Montar(sicar);

        var r = await local.MarcarAsync(tecnico, Marcado(dentro, precisao: 25), Agora);
        Assert.Equal(SituacaoLocal.Escolher, r.Situacao);
        Assert.Null(r.ConsultaId);
        var ponto = (await repositorio.ObterAsync(r.LocalId))!;
        Assert.Equal([Vizinho, Codigo], ponto.Candidatos.Select(x => x.Codigo).Order(StringComparer.Ordinal));
        Assert.All(ponto.Candidatos, x => Assert.True(x.Dentro));
        Assert.Equal(0, sicar.PorCodigo);

        // Código que não é da lista não consulta
        Assert.Null(await local.EscolherAsync(ponto, "BA-2905800-00000000000000000000000000000002", Agora));
        Assert.Null(await local.EscolherAsync(ponto, null, Agora));

        var escolhido = (await local.EscolherAsync(ponto, Vizinho, Agora.AddMinutes(3)))!;
        Assert.Equal(SituacaoLocal.Consultado, escolhido.Situacao);
        var consulta = (await new RepositorioConsultaCar(banco.Fabrica).ObterAsync(escolhido.ConsultaId!.Value))!;
        Assert.Equal(Vizinho, consulta.Codigo);
        Assert.True(Assert.Single(await repositorio.DaConsultaAsync(consulta.Id)).Dentro);
        // Já consultado, não escolhe de novo
        Assert.Null(await local.EscolherAsync((await repositorio.ObterAsync(r.LocalId))!, Codigo, Agora));
    }

    [FatoComBanco]
    public async Task Ponto_SemCar_ESicarForaDoAr_FicaGuardadoParaBuscarDeNovo()
    {
        await using var c = await banco.Fabrica.AbrirAsync();
        var tecnico = await TecnicoAsync(c);
        var dentro = await DentroAsync();
        var sicar = new SicarDeTeste(Camamu);
        var (local, repositorio) = Montar(sicar, limite: 3);

        // ~2 km a leste do imóvel: nenhum CAR no ponto nem no raio
        var longe = await local.MarcarAsync(tecnico, Marcado(new Ponto(dentro.Lon + 0.02, dentro.Lat)), Agora);
        Assert.Equal(SituacaoLocal.Nenhum, longe.Situacao);

        sicar.ForaDoAr = true;
        var esperando = await local.MarcarAsync(tecnico, Marcado(dentro), Agora);
        Assert.Equal(SituacaoLocal.Esperando, esperando.Situacao);
        Assert.Equal(Frases.Preencher(T.MotivoSicar, ("motivo", "não respondeu em 10 segundos")), esperando.Motivo);
        Assert.Single(await repositorio.PendentesAsync(tecnico, 20), p => p.Situacao == SituacaoLocal.Esperando);

        sicar.ForaDoAr = false;
        var depois = await local.BuscarAsync((await repositorio.ObterAsync(esperando.LocalId))!, Agora.AddMinutes(30));
        Assert.Equal(SituacaoLocal.Consultado, depois.Situacao);
        Assert.Null((await repositorio.ObterAsync(esperando.LocalId))!.Motivo);
        Assert.Equal(2, (await repositorio.ObterAsync(esperando.LocalId))!.Tentativas);
        Assert.DoesNotContain(await repositorio.PendentesAsync(tecnico, 20), p => p.Id == esperando.LocalId);

        // Três buscas na última hora (limite 3): o ponto novo fica guardado, sem ir ao SICAR
        var antes = sicar.Ufs.Count;
        var limite = await local.MarcarAsync(tecnico, Marcado(dentro), Agora.AddMinutes(31));
        Assert.Equal(SituacaoLocal.Esperando, limite.Situacao);
        Assert.Contains("3", limite.Motivo, StringComparison.Ordinal);
        Assert.Equal(antes, sicar.Ufs.Count);

        // O banco recusa ponto fora do Brasil, precisão impossível e hora do GPS depois da chegada
        await Assert.ThrowsAsync<PostgresException>(() => repositorio.CriarAsync(tecnico, Marcado(new Ponto(-9.1, 38.7)), Agora));
        await Assert.ThrowsAsync<PostgresException>(() => repositorio.CriarAsync(tecnico, Marcado(dentro, precisao: 9000), Agora));
        await Assert.ThrowsAsync<PostgresException>(() => repositorio.CriarAsync(tecnico, Marcado(dentro, quando: Agora.AddHours(1)), Agora));
    }

    [FatoComBanco]
    public async Task Ponto_SoLigaAConsultaDeQuemMarcou()
    {
        await using var c = await banco.Fabrica.AbrirAsync();
        var (tecnico, outro) = (await TecnicoAsync(c), await TecnicoAsync(c));
        var dentro = await DentroAsync();
        var (local, repositorio) = Montar(new SicarDeTeste(Camamu));
        var deOutro = (await local.MarcarAsync(outro, Marcado(dentro), Agora)).ConsultaId!.Value;

        var (id, _) = await repositorio.CriarAsync(tecnico, Marcado(dentro), Agora);
        var erro = await Assert.ThrowsAsync<PostgresException>(() => repositorio.RegistrarAsync(id, SituacaoLocal.Consultado, null, null, deOutro, true, Agora));
        Assert.Equal(PostgresErrorCodes.CheckViolation, erro.SqlState);
    }
}
