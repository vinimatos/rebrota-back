using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Dapper;
using Microsoft.Extensions.DependencyInjection;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Api.Tests;

/// <summary>
/// Cadastro: criar o acesso sem login, só com código de convite (a conta nasce aprovada), e o produtor cadastrar a fazenda pelo CAR,
/// pelo número ou pelo GPS, com o SICAR dos testes (<see cref="SicarDeTeste"/>).
/// </summary>
[Collection(ColecaoApi.Nome)]
public sealed class CadastroApiTestes(ApiDeTeste api)
{
    private static int _imoveis;
    private static readonly string[] CorteELeite = ["corte", "leite"];

    private static async Task<JsonElement> CorpoAsync(HttpResponseMessage resposta) =>
        await resposta.Content.ReadFromJsonAsync<JsonElement>(ApiDeTeste.Json);

    private FrasesCadastro Textos => api.Services.GetRequiredService<Frases>().Cadastro;

    /// <summary>Um imóvel novo no SICAR dos testes, num quadrado de 1 km longe das fazendas do <see cref="ApiDeTeste"/>.</summary>
    private (string Codigo, double Lon, double Lat) Imovel(string status = "AT")
    {
        var n = Interlocked.Increment(ref _imoveis);
        var codigo = "BA-2917706-" + Guid.NewGuid().ToString("N").ToUpperInvariant();
        double x = -41.5 + n * 0.05, y = -13.5;
        var geo = string.Create(CultureInfo.InvariantCulture,
            $$"""{"type":"Polygon","coordinates":[[[{{x}},{{y}}],[{{x + 0.01}},{{y}}],[{{x + 0.01}},{{y + 0.01}}],[{{x}},{{y + 0.01}}],[{{x}},{{y}}]]]}""");
        api.Sicar.Guardar(new ImovelSicar(codigo, status, null, 100, "Jacobina", 2917706, 1.5m, "IRU", null, null, geo, "{}"));
        return (codigo, x + 0.005, y + 0.005);
    }

    private static object Pedido(string login, string? convite, string nome = "Maria do Sítio") =>
        new { nome, login, senha = ApiDeTeste.Senha, confirmar = ApiDeTeste.Senha, cria = new[] { "corte", "leite", "nada" }, convite };

    private static string Email() => $"pedido-{Guid.NewGuid():N}@teste.com";

    private static string? Campo(JsonElement corpo, string campo) =>
        corpo.TryGetProperty("campos", out var campos) && campos.ValueKind == JsonValueKind.Object && campos.TryGetProperty(campo, out var m)
            ? m.GetString() : null;

    [FatoComApi]
    public async Task Criacoes_AbremSemLogin_NaOrdemDoPrototipo()
    {
        var resposta = await api.ClienteDeFora().GetAsync("/api/v1/cadastro/criacoes");
        Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);
        var criacoes = (await CorpoAsync(resposta)).GetProperty("data").EnumerateArray()
            .Select(c => $"{c.GetProperty("codigo").GetString()}: {c.GetProperty("nome").GetString()}");
        Assert.Equal("corte: Gado de corte | leite: Gado de leite | ovinos: Ovelhas | caprinos: Cabras", string.Join(" | ", criacoes));
    }

    [FatoComApi]
    public async Task PedirAcesso_ComConvite_NasceAprovado_Entra_EOConviteNaoServeDeNovo()
    {
        var anonimo = api.ClienteDeFora();
        var vazio = await CorpoAsync(await anonimo.PostAsJsonAsync("/api/v1/cadastro", new { }));
        Assert.Equal(Textos.ConviteErro, Campo(vazio, "convite"));
        Assert.NotNull(Campo(vazio, "cria"));
        Assert.NotNull(Campo(vazio, "login"));

        var convite = await api.ConviteAsync();
        var login = Email();
        // Digitado em minúsculas e sem os tracinhos também serve
        var resposta = await anonimo.PostAsJsonAsync("/api/v1/cadastro", Pedido(login, convite.Replace("-", "", StringComparison.Ordinal).ToLowerInvariant()));
        var corpo = await CorpoAsync(resposta);
        Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);
        Assert.Equal(Textos.Criado, corpo.GetProperty("data").GetProperty("titulo").GetString());
        Assert.Contains(login, corpo.GetProperty("data").GetProperty("detalhe").GetString(), StringComparison.Ordinal);
        Assert.Equal("/entrar", corpo.GetProperty("data").GetProperty("link").GetProperty("endereco").GetString());

        // Já aprovada, presa ao convite, com a decisão em nome de quem gerou o convite
        var pessoa = (await new RepositorioUsuarios(api.Fabrica).ObterPorLoginAsync(login))!;
        Assert.Equal(AcessoConta.Aprovado, pessoa.Acesso);
        Assert.Equal(Perfil.Produtor, pessoa.Perfil);
        Assert.Equal(CorteELeite, pessoa.Cria);
        await using (var conexao = await api.Fabrica.AbrirAsync())
        {
            var gravado = await conexao.QuerySingleAsync<(int Usos, bool Preso, bool DecididoPeloSuporte)>("""
                SELECT c.usos, u.convite_id = c.id, u.acesso_decidido_por = c.criado_por
                FROM usuario u JOIN convite c ON c.id = u.convite_id WHERE u.id = @id
                """, new { id = pessoa.Id });
            Assert.Equal((1, true, true), gravado);
        }
        Assert.Equal(HttpStatusCode.OK, (await api.CreateClient().PostAsJsonAsync("/api/v1/auth/entrar", new { login, senha = ApiDeTeste.Senha })).StatusCode);

        // O convite de um uso já foi gasto
        var deNovo = await CorpoAsync(await anonimo.PostAsJsonAsync("/api/v1/cadastro", Pedido(Email(), convite)));
        Assert.Equal(Textos.ConviteUsado, Campo(deNovo, "convite"));
    }

    [FatoComApi]
    public async Task PedirAcesso_SemConviteValido_NaoCriaNada()
    {
        var anonimo = api.ClienteDeFora();
        var repositorio = new RepositorioUsuarios(api.Fabrica);

        async Task Recusado(string? convite, string campo, string mensagem, string? login = null)
        {
            login ??= Email();
            var resposta = await anonimo.PostAsJsonAsync("/api/v1/cadastro", Pedido(login, convite));
            Assert.Equal(HttpStatusCode.BadRequest, resposta.StatusCode);
            Assert.Equal(mensagem, Campo(await CorpoAsync(resposta), campo));
            Assert.Null(await repositorio.ObterPorLoginAsync(login));
        }

        await Recusado(null, "convite", Textos.ConviteErro);
        await Recusado("ABC", "convite", Textos.ConviteErro);
        // Formato certo, mas ninguém gerou
        await Recusado(RegrasConvite.Gerar(), "convite", Textos.ConviteNaoExiste);
        await Recusado(await api.ConviteAsync(vence: TimeSpan.FromMinutes(-1)), "convite", Textos.ConviteVencido);

        var revogado = await api.ConviteAsync();
        await using (var conexao = await api.Fabrica.AbrirAsync())
            await conexao.ExecuteAsync("UPDATE convite SET revogado_em = now(), revogado_por = criado_por WHERE codigo_hash = @hash",
                new { hash = RegrasConvite.Hash(RegrasConvite.Normalizar(revogado)!) });
        await Recusado(revogado, "convite", Textos.ConviteRevogado);

        // Preso a um e-mail: outro e-mail não usa (e o convite continua valendo para o certo)
        var dela = Email();
        var soDela = await api.ConviteAsync(email: dela);
        await Recusado(soDela, "login", Textos.ConviteOutroEmail);
        Assert.Equal(HttpStatusCode.OK, (await anonimo.PostAsJsonAsync("/api/v1/cadastro", Pedido(dela.ToUpperInvariant(), soDela))).StatusCode);

        // Login já usado não cria e não gasta o convite
        var convite = await api.ConviteAsync();
        var emUso = await CorpoAsync(await anonimo.PostAsJsonAsync("/api/v1/cadastro", Pedido(dela, convite)));
        Assert.Equal(Textos.LoginEmUso, Campo(emUso, "login"));
        Assert.Equal(HttpStatusCode.OK, (await anonimo.PostAsJsonAsync("/api/v1/cadastro", Pedido(Email(), convite))).StatusCode);
    }

    [FatoComApi]
    public async Task ConferirConvite_DizSeServe_SemGastar_EOEmailDoConvite()
    {
        var anonimo = api.ClienteDeFora();
        var invalido = await anonimo.PostAsJsonAsync("/api/v1/cadastro/convite", new { codigo = "123" });
        Assert.Equal(HttpStatusCode.BadRequest, invalido.StatusCode);
        Assert.Equal(Textos.ConviteErro, Campo(await CorpoAsync(invalido), "codigo"));
        var naoExiste = await CorpoAsync(await anonimo.PostAsJsonAsync("/api/v1/cadastro/convite", new { codigo = RegrasConvite.Gerar() }));
        Assert.Equal(Textos.ConviteNaoExiste, Campo(naoExiste, "codigo"));

        var convite = await api.ConviteAsync();
        for (var i = 0; i < 2; i++)
        {
            var conferido = (await CorpoAsync(await anonimo.PostAsJsonAsync("/api/v1/cadastro/convite", new { codigo = $" {convite.ToLowerInvariant()} " })))
                .GetProperty("data");
            Assert.Equal(convite, conferido.GetProperty("codigo").GetString());
            Assert.Equal(JsonValueKind.Null, conferido.GetProperty("email").ValueKind);
            Assert.Equal(Textos.ConviteAceito, conferido.GetProperty("mensagem").GetString());
        }

        var email = Email();
        var preso = (await CorpoAsync(await anonimo.PostAsJsonAsync("/api/v1/cadastro/convite", new { codigo = await api.ConviteAsync(email: email) })))
            .GetProperty("data");
        Assert.Equal(email, preso.GetProperty("email").GetString());
        Assert.Contains(email, preso.GetProperty("mensagem").GetString(), StringComparison.Ordinal);
    }

    [FatoComApi]
    public async Task Convite_DeVariosUsos_ContaCadaConta_EOUltimoUsoSoServeAUma()
    {
        var convite = await api.ConviteAsync(usos: 2);
        Assert.Equal(HttpStatusCode.OK, (await api.ClienteDeFora().PostAsJsonAsync("/api/v1/cadastro", Pedido(Email(), convite))).StatusCode);

        // Duas pessoas ao mesmo tempo com o último uso: só uma entra
        var respostas = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ => api.ClienteDeFora().PostAsJsonAsync("/api/v1/cadastro", Pedido(Email(), convite))));
        Assert.Single(respostas, r => r.StatusCode == HttpStatusCode.OK);
        var recusada = Assert.Single(respostas, r => r.StatusCode == HttpStatusCode.BadRequest);
        Assert.Equal(Textos.ConviteUsado, Campo(await CorpoAsync(recusada), "convite"));
        await using var conexao = await api.Fabrica.AbrirAsync();
        Assert.Equal(2, await conexao.ExecuteScalarAsync<int>(
            "SELECT count(*) FROM usuario u JOIN convite c ON c.id = u.convite_id WHERE c.codigo_hash = @hash",
            new { hash = RegrasConvite.Hash(RegrasConvite.Normalizar(convite)!) }));
    }

    [FatoComApi]
    public async Task Convite_QuemTentaAdivinharEsbarraNoFreioDoIp()
    {
        var anonimo = api.ClienteDeFora();
        for (var i = 0; i < Infrastructure.LimiteCadastro.ConvitesPorHora; i++)
            Assert.Equal(HttpStatusCode.BadRequest, (await anonimo.PostAsJsonAsync("/api/v1/cadastro/convite", new { codigo = RegrasConvite.Gerar() })).StatusCode);
        // Nem o código certo passa mais deste IP nesta hora
        var convite = await api.ConviteAsync();
        var conferir = await anonimo.PostAsJsonAsync("/api/v1/cadastro/convite", new { codigo = convite });
        Assert.Equal(HttpStatusCode.Conflict, conferir.StatusCode);
        Assert.Equal(Textos.ConviteMuitos, (await CorpoAsync(conferir)).GetProperty("message").GetString());
        Assert.Equal(HttpStatusCode.Conflict, (await anonimo.PostAsJsonAsync("/api/v1/cadastro", Pedido(Email(), convite))).StatusCode);
        // De outro aparelho, serve
        Assert.Equal(HttpStatusCode.OK, (await api.ClienteDeFora().PostAsJsonAsync("/api/v1/cadastro", Pedido(Email(), convite))).StatusCode);
    }

    [FatoComApi]
    public async Task FazendaPeloNumero_BuscaPrevia_Cadastra_EOMesmoCarNaoEntraDeNovo()
    {
        var (_, loginTecnico) = await api.PessoaAsync(Perfil.Tecnico);
        var tecnico = await api.EntrarAsync(loginTecnico);
        Assert.Equal(HttpStatusCode.NotFound, (await tecnico.GetAsync("/api/v1/cadastro/fazenda")).StatusCode);

        var (_, login) = await api.PessoaAsync();
        var cliente = await api.EntrarAsync(login);
        var tela = (await CorpoAsync(await cliente.GetAsync("/api/v1/cadastro/fazenda"))).GetProperty("data");
        Assert.Equal(0, tela.GetProperty("aConferir").GetInt32());
        Assert.False(tela.GetProperty("noLimite").GetBoolean());
        Assert.False(tela.GetProperty("temFazenda").GetBoolean());

        var invalido = await cliente.PostAsJsonAsync("/api/v1/cadastro/fazenda/busca", new { numero = "123" });
        Assert.Equal(HttpStatusCode.BadRequest, invalido.StatusCode);
        Assert.True((await CorpoAsync(invalido)).GetProperty("campos").TryGetProperty("numero", out _));

        var naoExiste = (await CorpoAsync(await cliente.PostAsJsonAsync("/api/v1/cadastro/fazenda/busca",
            new { numero = "BA-2917706-" + Guid.NewGuid().ToString("N") }))).GetProperty("data");
        Assert.Equal(Textos.NaoAchou, naoExiste.GetProperty("recusa").GetString());
        Assert.False(naoExiste.GetProperty("guardar").GetBoolean());

        var semResposta = "BA-2917706-" + Guid.NewGuid().ToString("N").ToUpperInvariant();
        api.Sicar.ForaDoAr(semResposta);
        var foraDoAr = (await CorpoAsync(await cliente.PostAsJsonAsync("/api/v1/cadastro/fazenda/busca", new { numero = semResposta }))).GetProperty("data");
        Assert.True(foraDoAr.GetProperty("guardar").GetBoolean());

        var (codigo, _, _) = Imovel();
        var busca = (await CorpoAsync(await cliente.PostAsJsonAsync("/api/v1/cadastro/fazenda/busca", new { numero = codigo.ToLowerInvariant() })))
            .GetProperty("data");
        Assert.Equal(codigo, busca.GetProperty("numero").GetString());
        Assert.Equal(JsonValueKind.Null, busca.GetProperty("recusa").ValueKind);
        Assert.Equal("Jacobina", busca.GetProperty("previa").GetProperty("municipio").GetString());
        Assert.Equal("Polygon", busca.GetProperty("mapa").GetProperty("imovel").GetProperty("type").GetString());

        var semNome = await cliente.PostAsJsonAsync("/api/v1/cadastro/fazenda", new { numero = codigo, nome = "" });
        Assert.True((await CorpoAsync(semNome)).GetProperty("campos").TryGetProperty("nome", out _));

        var cadastro = await cliente.PostAsJsonAsync("/api/v1/cadastro/fazenda", new { numero = codigo, nome = "Fazenda Pelo CAR" });
        var aviso = (await CorpoAsync(cadastro)).GetProperty("data");
        Assert.Equal(HttpStatusCode.OK, cadastro.StatusCode);
        Assert.Equal(Textos.Criada, aviso.GetProperty("titulo").GetString());
        Assert.Equal($"/fazenda/{aviso.GetProperty("id").GetString()}", aviso.GetProperty("link").GetProperty("endereco").GetString());

        tela = (await CorpoAsync(await cliente.GetAsync("/api/v1/cadastro/fazenda"))).GetProperty("data");
        Assert.Equal(1, tela.GetProperty("aConferir").GetInt32());
        Assert.True(tela.GetProperty("temFazenda").GetBoolean());

        var deNovo = (await CorpoAsync(await cliente.PostAsJsonAsync("/api/v1/cadastro/fazenda/busca", new { numero = codigo }))).GetProperty("data");
        Assert.Equal(Textos.JaCadastrado, deNovo.GetProperty("recusa").GetString());
        var outraVez = await cliente.PostAsJsonAsync("/api/v1/cadastro/fazenda", new { numero = codigo, nome = "De novo" });
        Assert.Equal(HttpStatusCode.Conflict, outraVez.StatusCode);
    }

    [FatoComApi]
    public async Task FazendaPeloGps_DentroDeUmSoCarVaiParaAPrevia_ECanceladoNaoEntra()
    {
        var (_, login) = await api.PessoaAsync();
        var cliente = await api.EntrarAsync(login);

        var semPonto = await cliente.PostAsJsonAsync("/api/v1/cadastro/fazenda/gps", new { });
        Assert.Equal(HttpStatusCode.BadRequest, semPonto.StatusCode);
        Assert.True((await CorpoAsync(semPonto)).GetProperty("campos").TryGetProperty("gps", out _));

        var (codigo, lon, lat) = Imovel();
        var gps = await cliente.PostAsJsonAsync("/api/v1/cadastro/fazenda/gps", new
        {
            lat = lat.ToString(CultureInfo.InvariantCulture), lon = lon.ToString(CultureInfo.InvariantCulture), precisao = "20",
        });
        var achado = (await CorpoAsync(gps)).GetProperty("data");
        Assert.Equal(codigo, achado.GetProperty("numero").GetString());
        Assert.Equal("local", achado.GetProperty("mapa").GetProperty("pontos")[0].GetProperty("tipo").GetString());

        var (cancelado, _, _) = Imovel(status: "CA");
        var busca = (await CorpoAsync(await cliente.PostAsJsonAsync("/api/v1/cadastro/fazenda/busca", new { numero = cancelado }))).GetProperty("data");
        Assert.Equal(Textos.Cancelado, busca.GetProperty("recusa").GetString());
        var cadastro = await cliente.PostAsJsonAsync("/api/v1/cadastro/fazenda", new { numero = cancelado, nome = "Cancelada" });
        Assert.Equal(HttpStatusCode.Conflict, cadastro.StatusCode);
    }
}
