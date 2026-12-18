using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Api.Tests;

/// <summary>
/// Convidar fazendeiros: quem convida (dono de fazenda, administrador, suporte; técnico e quem só é da equipe não), o
/// convite por e-mail preso ao endereço, o código que serve no cadastro mostrando quem convidou, o limite que o suporte
/// decide (padrão do perfil e exceção por pessoa), a vaga que volta ao cancelar e o reenviar com código novo.
/// </summary>
[Collection(ColecaoApi.Nome)]
public sealed partial class ConvitesApiTestes(ApiDeTeste api)
{
    private static readonly string[] Corte = ["corte"];

    private static FrasesConvites Textos => Frases.Padrao.Convites;

    private static async Task<JsonElement> CorpoAsync(HttpResponseMessage resposta) =>
        await resposta.Content.ReadFromJsonAsync<JsonElement>(ApiDeTeste.Json);

    private static string Email() => $"vizinho-{Guid.NewGuid():N}@teste.com";

    private async Task<(Guid Id, Guid Fazenda, HttpClient Cliente)> DonoAsync()
    {
        var (id, login) = await api.PessoaAsync();
        var (fazenda, _, _) = await api.FazendaAsync(id);
        return (id, fazenda, await api.EntrarAsync(login));
    }

    private static Task<HttpResponseMessage> Convidar(HttpClient cliente, string email, Guid? fazendaId = null, string? nome = null) =>
        cliente.PostAsJsonAsync("/api/v1/convites", new { email, nome, fazendaId });

    [FatoComApi]
    public async Task QuemConvida_TecnicoEQuemSoEDaEquipeNao_AdministradorSemFazendaSim()
    {
        var (_, loginTecnico) = await api.PessoaAsync(Perfil.Tecnico);
        var tecnico = await api.EntrarAsync(loginTecnico);
        var tela = (await CorpoAsync(await tecnico.GetAsync("/api/v1/convites"))).GetProperty("data");
        Assert.False(tela.GetProperty("convida").GetBoolean());
        Assert.Equal(Textos.NaoConvida, tela.GetProperty("porQueNao").GetString());
        Assert.Equal(HttpStatusCode.Conflict, (await Convidar(tecnico, Email())).StatusCode);

        // O vaqueiro (produtor, mas sem fazenda dele): a tela explica que precisa cadastrar a fazenda
        var (dono, fazenda, _) = await DonoAsync();
        var (vaqueiro, loginVaqueiro) = await api.PessoaAsync();
        await new RepositorioEquipe(api.Fabrica).AdicionarAsync(fazenda, vaqueiro, PapelEquipe.Vaqueiro, dono);
        var daEquipe = await api.EntrarAsync(loginVaqueiro);
        var semFazenda = (await CorpoAsync(await daEquipe.GetAsync("/api/v1/convites"))).GetProperty("data");
        Assert.False(semFazenda.GetProperty("convida").GetBoolean());
        Assert.Equal(Textos.SemFazenda, semFazenda.GetProperty("porQueNao").GetString());
        var recusado = await Convidar(daEquipe, Email(), fazenda);
        Assert.Equal(HttpStatusCode.Conflict, recusado.StatusCode);
        Assert.Equal(Textos.SemFazenda, (await CorpoAsync(recusado)).GetProperty("message").GetString());

        // O administrador sem fazenda convida em nome próprio
        var (_, loginAdmin) = await api.PessoaAsync(Perfil.Admin);
        var admin = await api.EntrarAsync(loginAdmin);
        var telaAdmin = (await CorpoAsync(await admin.GetAsync("/api/v1/convites"))).GetProperty("data");
        Assert.True(telaAdmin.GetProperty("podeConvidar").GetBoolean());
        Assert.False(telaAdmin.GetProperty("fazendaObrigatoria").GetBoolean());
        var email = Email();
        Assert.Equal(HttpStatusCode.OK, (await Convidar(admin, email)).StatusCode);
        Assert.Equal(Frases.Preencher(Frases.Padrao.Emails.ConviteAssunto, ("quem", "Pessoa de teste")), api.Email.Para(email).Single().Assunto);
    }

    [FatoComApi]
    public async Task Convite_VaiPorEmail_OCodigoServeNoCadastroComQuemConvidou_EALIstaMostraQuemEntrou()
    {
        var (_, fazenda, dono) = await DonoAsync();
        var tela = (await CorpoAsync(await dono.GetAsync("/api/v1/convites"))).GetProperty("data");
        Assert.True(tela.GetProperty("podeConvidar").GetBoolean());
        Assert.True(tela.GetProperty("fazendaObrigatoria").GetBoolean());
        Assert.Equal(JsonValueKind.Null, tela.GetProperty("limite").ValueKind);
        Assert.Equal(fazenda, tela.GetProperty("fazendas")[0].GetProperty("id").GetGuid());
        Assert.Equal(30, tela.GetProperty("diasValidade").GetInt32());

        // Campos: e-mail inválido, nome curto, fazenda de outra pessoa
        var (_, deOutro, _) = await DonoAsync();
        var invalido = await CorpoAsync(await Convidar(dono, "nao-e-email", deOutro, "x"));
        foreach (var campo in new[] { "email", "nome", "fazendaId" })
            Assert.True(invalido.GetProperty("campos").TryGetProperty(campo, out _), campo);

        var email = Email();
        var enviado = (await CorpoAsync(await Convidar(dono, email.ToUpperInvariant(), fazenda, "Pedro Vizinho"))).GetProperty("data");
        var codigo = enviado.GetProperty("codigo").GetString()!;
        Assert.Equal($"/cadastro?convite={codigo}", enviado.GetProperty("endereco").GetString());
        Assert.True(enviado.GetProperty("emailEnviado").GetBoolean());
        Assert.Equal(Frases.Preencher(Textos.EnviadoTitulo, ("email", email)), enviado.GetProperty("aviso").GetProperty("titulo").GetString());
        var convite = enviado.GetProperty("convite");
        Assert.Equal("Valendo", convite.GetProperty("situacao").GetString());
        Assert.Equal(Textos.SituacaoValendo, convite.GetProperty("situacaoNome").GetString());
        Assert.StartsWith("Enviado em ", convite.GetProperty("linha").GetString(), StringComparison.Ordinal);
        Assert.Equal("Fazenda Boa Vista", convite.GetProperty("fazenda").GetString());

        // O e-mail: em nome da fazenda, com o código no corpo (não no assunto) e a saudação pelo nome
        var mensagem = api.Email.Para(email).Single();
        Assert.Equal("Fazenda Boa Vista convidou você para o Rebrota", mensagem.Assunto);
        Assert.Contains("Olá, Pedro!", mensagem.Texto, StringComparison.Ordinal);
        Assert.Contains($": {codigo}", mensagem.Texto, StringComparison.Ordinal);
        Assert.Matches(CodigoDoConvite(), codigo);

        // O mesmo e-mail de novo: erro no campo
        var repetido = await CorpoAsync(await Convidar(dono, email, fazenda));
        Assert.Equal(Textos.EmailJaConvidadoPorVoce, repetido.GetProperty("campos").GetProperty("email").GetString());

        // No cadastro: a conferência diz quem convidou; só o e-mail do convite cria a conta
        var conferido = (await CorpoAsync(await api.ClienteDeFora().PostAsJsonAsync("/api/v1/cadastro/convite", new { codigo }))).GetProperty("data");
        Assert.Equal(email, conferido.GetProperty("email").GetString());
        Assert.Contains("Convite de Pessoa de teste (Fazenda Boa Vista)", conferido.GetProperty("mensagem").GetString(), StringComparison.Ordinal);
        var cadastro = await api.ClienteDeFora().PostAsJsonAsync("/api/v1/cadastro",
            new { nome = "Pedro Vizinho", login = email, senha = ApiDeTeste.Senha, confirmar = ApiDeTeste.Senha, cria = Corte, convite = codigo });
        Assert.Equal(HttpStatusCode.OK, cadastro.StatusCode);

        var lista = (await CorpoAsync(await dono.GetAsync("/api/v1/convites"))).GetProperty("data").GetProperty("convites");
        var aceito = lista.EnumerateArray().Single(c => c.GetProperty("email").GetString() == email);
        Assert.Equal("Usado", aceito.GetProperty("situacao").GetString());
        Assert.StartsWith("Pedro Vizinho entrou em ", aceito.GetProperty("linha").GetString(), StringComparison.Ordinal);
        Assert.False(aceito.GetProperty("podeCancelar").GetBoolean());
        Assert.False(aceito.GetProperty("podeReenviar").GetBoolean());
        var id = aceito.GetProperty("id").GetInt64();
        Assert.Equal(HttpStatusCode.Conflict, (await dono.PostAsync($"/api/v1/convites/{id}/cancelar", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await dono.PostAsync($"/api/v1/convites/{id}/reenviar", null)).StatusCode);

        // Quem já tem conta não recebe convite; o convite de outra pessoa não se mexe
        var comConta = await CorpoAsync(await Convidar(dono, email, fazenda));
        Assert.Equal(Textos.EmailComConta, comConta.GetProperty("campos").GetProperty("email").GetString());
        var (_, _, outro) = await DonoAsync();
        Assert.Equal(HttpStatusCode.NotFound, (await outro.PostAsync($"/api/v1/convites/{id}/cancelar", null)).StatusCode);
    }

    [FatoComApi]
    public async Task Limite_OSuporteDecide_PadraoDoPerfilEExcecaoPorPessoa_ECancelarDevolveAVaga()
    {
        var (_, loginSuporte) = await api.PessoaAsync(Perfil.Admin, suporte: true);
        var suporte = await api.EntrarAsync(loginSuporte);
        var (donoId, fazenda, dono) = await DonoAsync();
        var antes = (await CorpoAsync(await suporte.GetAsync("/api/v1/suporte/convites"))).GetProperty("data");
        Assert.Equal(1000, antes.GetProperty("limiteMaximo").GetInt32());
        try
        {
            var errado = await CorpoAsync(await suporte.PutAsJsonAsync("/api/v1/suporte/convites/limites", new { produtor = "abc", admin = "1001" }));
            Assert.True(errado.GetProperty("campos").TryGetProperty("produtor", out _));
            Assert.True(errado.GetProperty("campos").TryGetProperty("admin", out _));
            var salvo = await suporte.PutAsJsonAsync("/api/v1/suporte/convites/limites", new { produtor = "1", admin = "" });
            Assert.Equal(Textos.SuporteLimites, (await CorpoAsync(salvo)).GetProperty("data").GetProperty("titulo").GetString());
            var padroes = (await CorpoAsync(await suporte.GetAsync("/api/v1/suporte/convites"))).GetProperty("data");
            Assert.Equal(1, padroes.GetProperty("limiteProdutor").GetInt32());
            Assert.Equal(JsonValueKind.Null, padroes.GetProperty("limiteAdmin").ValueKind);
            var trilha = (await CorpoAsync(await suporte.GetAsync("/api/v1/suporte/historico"))).GetProperty("data").GetProperty("eventos");
            Assert.Contains(trilha.EnumerateArray(), e => e.GetProperty("descricao").GetString() == "Mudou os limites de convite: produtor 1, administrador sem limite.");

            var primeiro = (await CorpoAsync(await Convidar(dono, Email(), fazenda))).GetProperty("data");
            var tela = (await CorpoAsync(await dono.GetAsync("/api/v1/convites"))).GetProperty("data");
            Assert.Equal(1, tela.GetProperty("limite").GetInt32());
            Assert.Equal(0, tela.GetProperty("restantes").GetInt32());
            Assert.False(tela.GetProperty("podeConvidar").GetBoolean());
            Assert.True(tela.GetProperty("convida").GetBoolean());
            Assert.Equal(Frases.Preencher(Textos.LimiteAtingido, ("limite", 1)), tela.GetProperty("porQueNao").GetString());
            Assert.Equal(HttpStatusCode.Conflict, (await Convidar(dono, Email(), fazenda)).StatusCode);

            // Cancelar devolve a vaga
            var id = primeiro.GetProperty("convite").GetProperty("id").GetInt64();
            var cancelado = (await CorpoAsync(await dono.PostAsync($"/api/v1/convites/{id}/cancelar", null))).GetProperty("data");
            Assert.Equal(Textos.CanceladoVaga, cancelado.GetProperty("detalhe").GetString());
            Assert.True((await CorpoAsync(await dono.PostAsync($"/api/v1/convites/{id}/cancelar", null))).GetProperty("data").GetProperty("jaRegistrado").GetBoolean());
            Assert.Equal(HttpStatusCode.OK, (await Convidar(dono, Email(), fazenda)).StatusCode);

            // A exceção da pessoa vence o padrão; o técnico não tem regra de convite
            var regraErrada = await CorpoAsync(await suporte.PutAsJsonAsync($"/api/v1/suporte/usuarios/{donoId}/convites", new { regra = "Limite", limite = "x" }));
            Assert.Equal(Frases.Preencher(Textos.SuporteRegraLimiteErro, ("limite", LimiteDeConvites.Maximo)),
                regraErrada.GetProperty("campos").GetProperty("limite").GetString());
            var regra = await CorpoAsync(await suporte.PutAsJsonAsync($"/api/v1/suporte/usuarios/{donoId}/convites", new { regra = "Limite", limite = "3" }));
            Assert.Equal("Convites de Pessoa de teste: até 3.", regra.GetProperty("data").GetProperty("titulo").GetString());
            Assert.True((await CorpoAsync(await suporte.PutAsJsonAsync($"/api/v1/suporte/usuarios/{donoId}/convites", new { regra = "Limite", limite = "3" })))
                .GetProperty("data").GetProperty("jaRegistrado").GetBoolean());
            var acesso = (await CorpoAsync(await suporte.GetAsync($"/api/v1/suporte/usuarios/{donoId}"))).GetProperty("data").GetProperty("convites");
            Assert.Equal("Limite", acesso.GetProperty("regra").GetString());
            Assert.Equal(3, acesso.GetProperty("efetivo").GetInt32());
            Assert.Equal(1, acesso.GetProperty("padrao").GetInt32());
            Assert.Equal(1, acesso.GetProperty("ocupados").GetInt32());
            Assert.Equal(2, (await CorpoAsync(await dono.GetAsync("/api/v1/convites"))).GetProperty("data").GetProperty("restantes").GetInt32());

            Assert.Equal(HttpStatusCode.OK, (await suporte.PutAsJsonAsync($"/api/v1/suporte/usuarios/{donoId}/convites", new { regra = "SemLimite" })).StatusCode);
            Assert.Equal(JsonValueKind.Null, (await CorpoAsync(await dono.GetAsync("/api/v1/convites"))).GetProperty("data").GetProperty("limite").ValueKind);

            var (tecnico, _) = await api.PessoaAsync(Perfil.Tecnico);
            Assert.Equal(HttpStatusCode.Conflict, (await suporte.PutAsJsonAsync($"/api/v1/suporte/usuarios/{tecnico}/convites", new { regra = "SemLimite" })).StatusCode);
            Assert.Equal(JsonValueKind.Null, (await CorpoAsync(await suporte.GetAsync($"/api/v1/suporte/usuarios/{tecnico}"))).GetProperty("data").GetProperty("convites").ValueKind);

            // Só o suporte mexe nos limites
            Assert.Equal(HttpStatusCode.Forbidden, (await dono.PutAsJsonAsync("/api/v1/suporte/convites/limites", new { produtor = "" })).StatusCode);
        }
        finally
        {
            await new RepositorioConvites(api.Fabrica).GravarPadroesAsync(new LimitesPadrao(null, null), donoId, DateTimeOffset.UtcNow);
        }
    }

    [FatoComApi]
    public async Task Reenviar_CodigoNovo_OAntigoParaDeServir_EOEmailQueNaoSaiNaoDesfaz()
    {
        var (_, fazenda, dono) = await DonoAsync();
        var email = Email();
        api.Email.Falhar[email] = true;
        var criado = (await CorpoAsync(await Convidar(dono, email, fazenda))).GetProperty("data");
        api.Email.Falhar.TryRemove(email, out _);
        Assert.False(criado.GetProperty("emailEnviado").GetBoolean());
        Assert.Equal(Frases.Preencher(Textos.NaoSaiuTitulo, ("email", email)), criado.GetProperty("aviso").GetProperty("titulo").GetString());
        Assert.Contains("o e-mail não saiu", criado.GetProperty("convite").GetProperty("linha").GetString(), StringComparison.Ordinal);
        var antigo = criado.GetProperty("codigo").GetString()!;
        var id = criado.GetProperty("convite").GetProperty("id").GetInt64();

        var reenviado = (await CorpoAsync(await dono.PostAsync($"/api/v1/convites/{id}/reenviar", null))).GetProperty("data");
        var novo = reenviado.GetProperty("codigo").GetString()!;
        Assert.NotEqual(antigo, novo);
        Assert.True(reenviado.GetProperty("emailEnviado").GetBoolean());
        Assert.Equal(Frases.Preencher(Textos.ReenviadoTitulo, ("email", email)), reenviado.GetProperty("aviso").GetProperty("titulo").GetString());
        Assert.Contains($": {novo}", api.Email.Para(email).Single().Texto, StringComparison.Ordinal);

        Assert.Equal(HttpStatusCode.BadRequest, (await api.ClienteDeFora().PostAsJsonAsync("/api/v1/cadastro/convite", new { codigo = antigo })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await api.ClienteDeFora().PostAsJsonAsync("/api/v1/cadastro/convite", new { codigo = novo })).StatusCode);

        // Na lista, só o mais novo para aquele e-mail; o cancelado não reenvia
        var lista = (await CorpoAsync(await dono.GetAsync("/api/v1/convites"))).GetProperty("data").GetProperty("convites");
        var doEmail = lista.EnumerateArray().Where(c => c.GetProperty("email").GetString() == email).ToList();
        Assert.Single(doEmail);
        Assert.True(doEmail[0].GetProperty("podeReenviar").GetBoolean());
        Assert.Equal(HttpStatusCode.Conflict, (await dono.PostAsync($"/api/v1/convites/{id}/reenviar", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await dono.PostAsync("/api/v1/convites/999999999/reenviar", null)).StatusCode);

        // Reenviar com o e-mail fora do ar: o link novo vale, e o aviso não diz que saiu
        var outroEmail = Email();
        var outro = (await CorpoAsync(await Convidar(dono, outroEmail, fazenda))).GetProperty("data").GetProperty("convite").GetProperty("id").GetInt64();
        api.Email.Falhar[outroEmail] = true;
        var semEmail = (await CorpoAsync(await dono.PostAsync($"/api/v1/convites/{outro}/reenviar", null))).GetProperty("data");
        api.Email.Falhar.TryRemove(outroEmail, out _);
        Assert.False(semEmail.GetProperty("emailEnviado").GetBoolean());
        Assert.Equal(Frases.Preencher(Textos.ReenviadoNaoSaiuTitulo, ("email", outroEmail)), semEmail.GetProperty("aviso").GetProperty("titulo").GetString());
    }

    [GeneratedRegex("^[2-9A-HJ-NP-Z]{4}-[2-9A-HJ-NP-Z]{4}-[2-9A-HJ-NP-Z]{4}$")]
    private static partial Regex CodigoDoConvite();
}
