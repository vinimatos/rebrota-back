using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Dapper;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Api.Tests;

/// <summary>
/// Verificação em duas etapas: o código por e-mail depois da senha, o aparelho lembrado por 10 dias, o código errado no
/// mesmo bloqueio da senha, os limites de envio e os avisos por e-mail (cadastro, aprovação, bloqueio, troca do e-mail).
/// </summary>
[Collection(ColecaoApi.Nome)]
public sealed class VerificacaoApiTestes(ApiDeTeste api)
{
    private const string Chrome = "Mozilla/5.0 (X11; Linux x86_64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36";
    private const string ChromeNovo = "Mozilla/5.0 (X11; Linux x86_64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/132.0.1.0 Safari/537.36";
    private const string Firefox = "Mozilla/5.0 (X11; Linux x86_64; rv:133.0) Gecko/20100101 Firefox/133.0";

    private static FrasesVerificacao Textos => Frases.Padrao.Verificacao;

    private static async Task<JsonElement> CorpoAsync(HttpResponseMessage resposta) =>
        await resposta.Content.ReadFromJsonAsync<JsonElement>(ApiDeTeste.Json);

    /// <summary>Uma pessoa (login pelo celular) com e-mail na conta.</summary>
    private async Task<(Guid Id, string Login, string Email)> ComEmailAsync(Perfil perfil = Perfil.Produtor, bool suporte = false, bool confirmado = false)
    {
        var (id, login) = await api.PessoaAsync(perfil, suporte);
        var email = $"pessoa-{Guid.NewGuid():N}@teste.com";
        await using var conexao = await api.Fabrica.AbrirAsync();
        await conexao.ExecuteAsync("UPDATE usuario SET email = @email, email_confirmado_em = CASE WHEN @confirmado THEN now() END WHERE id = @id",
            new { id, email, confirmado });
        return (id, login, email);
    }

    private HttpClient Cliente(string navegador = Chrome)
    {
        var cliente = api.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });
        cliente.DefaultRequestHeaders.UserAgent.ParseAdd(navegador);
        return cliente;
    }

    private static async Task<JsonElement> EntrarAsync(HttpClient cliente, string login, string? cookieAparelho = null, string? tokenAparelho = null)
    {
        using var pedido = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/entrar")
        {
            Content = JsonContent.Create(new { login, senha = ApiDeTeste.Senha, tokenAparelho }),
        };
        if (cookieAparelho is not null) pedido.Headers.Add("Cookie", $"rebrota_aparelho={cookieAparelho}");
        var resposta = await cliente.SendAsync(pedido);
        Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);
        return (await CorpoAsync(resposta)).GetProperty("data");
    }

    private static string Token(JsonElement entrada) => entrada.GetProperty("verificacao").GetProperty("tokenVerificacao").GetString()!;

    private static Task<HttpResponseMessage> VerificarAsync(HttpClient cliente, string token, string? codigo, bool lembrarAparelho = false,
        bool semCodigo = false) =>
        cliente.PostAsJsonAsync("/api/v1/auth/verificar", new { tokenVerificacao = token, codigo, lembrarAparelho, semCodigo });

    /// <summary>Faz o último código parecer mais velho (o relógio da API é o de verdade).</summary>
    private async Task EnvelhecerCodigosAsync(Guid usuarioId, TimeSpan quanto)
    {
        await using var conexao = await api.Fabrica.AbrirAsync();
        await conexao.ExecuteAsync("""
            UPDATE codigo_verificacao SET criado_em = criado_em - @quanto, expira_em = expira_em - @quanto WHERE usuario_id = @usuarioId
            """, new { usuarioId, quanto });
    }

    [FatoComApi]
    public async Task ComEmail_PedeOCodigo_ErradoNaoEntra_CertoEntraEConfirmaOEmail()
    {
        var (id, login, email) = await ComEmailAsync();
        var cliente = Cliente();

        var entrada = await EntrarAsync(cliente, login);
        Assert.Equal(JsonValueKind.Null, entrada.GetProperty("sessao").ValueKind);
        var etapa = entrada.GetProperty("verificacao");
        Assert.Equal($"{email[..2]}***@teste.com", etapa.GetProperty("email").GetString());
        Assert.True(etapa.GetProperty("podeSeguirSemCodigo").GetBoolean());
        Assert.Equal(10, etapa.GetProperty("diasAparelho").GetInt32());
        Assert.True(etapa.GetProperty("podeLembrarAparelho").GetBoolean());
        Assert.True(etapa.GetProperty("segundosParaReenviar").GetInt32() > 0);
        Assert.DoesNotContain(email, etapa.GetProperty("mensagem").GetString(), StringComparison.Ordinal);
        var codigo = api.Email.UltimoCodigo(email);
        var mensagem = api.Email.Para(email)[^1];
        Assert.Contains(codigo, mensagem.Html, StringComparison.Ordinal);
        Assert.DoesNotContain(codigo, mensagem.Assunto, StringComparison.Ordinal);
        Assert.Contains("#3f772d", mensagem.Html, StringComparison.Ordinal);

        // Sem o código, o token da etapa não abre nada
        Assert.Equal(HttpStatusCode.Unauthorized, (await cliente.GetAsync("/api/v1/auth/eu")).StatusCode);
        var errado = await VerificarAsync(cliente, Token(entrada), codigo == "000000" ? "111111" : "000000");
        Assert.Equal(HttpStatusCode.BadRequest, errado.StatusCode);
        Assert.Equal(Textos.CodigoIncorreto, (await CorpoAsync(errado)).GetProperty("campos").GetProperty("codigo").GetString());
        Assert.Equal(Textos.CodigoErro, (await CorpoAsync(await VerificarAsync(cliente, Token(entrada), "12a"))).GetProperty("campos").GetProperty("codigo").GetString());
        Assert.Equal(HttpStatusCode.Unauthorized, (await VerificarAsync(cliente, Token(entrada) + "x", codigo)).StatusCode);

        var certo = await VerificarAsync(cliente, Token(entrada), $"{codigo[..3]} {codigo[3..]}");
        Assert.Equal(HttpStatusCode.OK, certo.StatusCode);
        var sessao = (await CorpoAsync(certo)).GetProperty("data").GetProperty("sessao");
        Assert.False(string.IsNullOrEmpty(sessao.GetProperty("tokenAcesso").GetString()));
        Assert.Contains(certo.Headers.GetValues("Set-Cookie"), c => c.StartsWith("rebrota_renovacao=", StringComparison.Ordinal));
        Assert.NotNull((await new RepositorioUsuarios(api.Fabrica).ObterAsync(id))!.EmailConfirmadoEm);

        // Uma vez só; e, com o e-mail confirmado, entrar sem o código não vale mais
        Assert.Equal(Textos.CodigoVencido, (await CorpoAsync(await VerificarAsync(cliente, Token(entrada), codigo))).GetProperty("campos").GetProperty("codigo").GetString());
        var outra = await EntrarAsync(cliente, login);
        Assert.False(outra.GetProperty("verificacao").GetProperty("podeSeguirSemCodigo").GetBoolean());
        Assert.NotEqual(codigo, api.Email.UltimoCodigo(email));
        Assert.Equal(HttpStatusCode.BadRequest, (await VerificarAsync(cliente, Token(outra), null, semCodigo: true)).StatusCode);
    }

    [FatoComApi]
    public async Task SemCodigo_SoComOEmailAindaNaoConfirmado()
    {
        var (id, login, _) = await ComEmailAsync();
        var cliente = Cliente();
        var entrada = await EntrarAsync(cliente, login);
        var sem = await VerificarAsync(cliente, Token(entrada), null, lembrarAparelho: true, semCodigo: true);
        Assert.Equal(HttpStatusCode.OK, sem.StatusCode);
        var dados = (await CorpoAsync(sem)).GetProperty("data");
        Assert.Equal(JsonValueKind.Object, dados.GetProperty("sessao").ValueKind);
        // Sem o código, o aparelho não fica lembrado nem o e-mail confirmado
        Assert.Equal(JsonValueKind.Null, dados.GetProperty("tokenAparelho").ValueKind);
        Assert.Null((await new RepositorioUsuarios(api.Fabrica).ObterAsync(id))!.EmailConfirmadoEm);
    }

    [FatoComApi]
    public async Task AparelhoLembrado_NaoPedeOCodigo_NoMesmoNavegador_AteASenhaMudar()
    {
        var (id, login, email) = await ComEmailAsync(confirmado: true);
        var cliente = Cliente();
        var entrada = await EntrarAsync(cliente, login);
        var certo = await VerificarAsync(cliente, Token(entrada), api.Email.UltimoCodigo(email), lembrarAparelho: true);
        var setCookie = Assert.Single(certo.Headers.GetValues("Set-Cookie"), c => c.StartsWith("rebrota_aparelho=", StringComparison.Ordinal));
        foreach (var parte in new[] { "httponly", "secure", "samesite=none", "path=/api/v1/auth", "expires=", "partitioned" })
            Assert.Contains(parte, setCookie, StringComparison.OrdinalIgnoreCase);
        var dados = (await CorpoAsync(certo)).GetProperty("data");
        var token = dados.GetProperty("tokenAparelho").GetString()!;
        Assert.Equal(token, Uri.UnescapeDataString(setCookie["rebrota_aparelho=".Length..setCookie.IndexOf(';', StringComparison.Ordinal)]));
        var expira = dados.GetProperty("aparelhoExpiraEm").GetDateTimeOffset();
        Assert.InRange(expira - DateTimeOffset.UtcNow, TimeSpan.FromDays(9.9), TimeSpan.FromDays(10.1));

        // Mesmo navegador (até numa versão nova), pelo cookie ou pelo corpo (app): entra direto
        Assert.Equal(JsonValueKind.Object, (await EntrarAsync(cliente, login, cookieAparelho: token)).GetProperty("sessao").ValueKind);
        Assert.Equal(JsonValueKind.Object, (await EntrarAsync(Cliente(ChromeNovo), login, tokenAparelho: token)).GetProperty("sessao").ValueKind);
        // Outro navegador com o mesmo cookie, ou outra pessoa: pede o código
        Assert.Equal(JsonValueKind.Object, (await EntrarAsync(Cliente(Firefox), login, cookieAparelho: token)).GetProperty("verificacao").ValueKind);
        var (_, outroLogin, _) = await ComEmailAsync();
        Assert.Equal(JsonValueKind.Object, (await EntrarAsync(cliente, outroLogin, cookieAparelho: token)).GetProperty("verificacao").ValueKind);

        // A senha mudou (ou "encerrar as sessões"): o aparelho deixa de valer
        await new RepositorioUsuarios(api.Fabrica).EncerrarSessoesAsync(id);
        Assert.Equal(JsonValueKind.Object, (await EntrarAsync(cliente, login, cookieAparelho: token)).GetProperty("verificacao").ValueKind);
    }

    [FatoComApi]
    public async Task Suporte_SempreRecebeOCodigo()
    {
        var (_, login, email) = await ComEmailAsync(Perfil.Admin, suporte: true, confirmado: true);
        var cliente = Cliente();
        var entrada = await EntrarAsync(cliente, login);
        // A tela nem oferece "não pedir neste aparelho"
        Assert.False(entrada.GetProperty("verificacao").GetProperty("podeLembrarAparelho").GetBoolean());
        var certo = await VerificarAsync(cliente, Token(entrada), api.Email.UltimoCodigo(email), lembrarAparelho: true);
        Assert.Equal(HttpStatusCode.OK, certo.StatusCode);
        Assert.Equal(JsonValueKind.Null, (await CorpoAsync(certo)).GetProperty("data").GetProperty("tokenAparelho").ValueKind);
        Assert.DoesNotContain(certo.Headers.GetValues("Set-Cookie"), c => c.StartsWith("rebrota_aparelho=", StringComparison.Ordinal));
    }

    [FatoComApi]
    public async Task CodigoErrado_ContaNoBloqueioDaSenha_EAvisaPorEmail()
    {
        var (_, login, email) = await ComEmailAsync(confirmado: true);
        var cliente = Cliente();
        var entrada = await EntrarAsync(cliente, login);
        var codigo = api.Email.UltimoCodigo(email);
        var errado = codigo == "000000" ? "111111" : "000000";

        // Uma senha errada antes conta junto: mais 4 códigos errados bloqueiam
        Assert.Equal(HttpStatusCode.Unauthorized, (await cliente.PostAsJsonAsync("/api/v1/auth/entrar", new { login, senha = "nao-e-essa" })).StatusCode);
        for (var i = 0; i < 3; i++) Assert.Equal(HttpStatusCode.BadRequest, (await VerificarAsync(cliente, Token(entrada), errado)).StatusCode);
        var bloqueou = await VerificarAsync(cliente, Token(entrada), errado);
        Assert.Equal(HttpStatusCode.Unauthorized, bloqueou.StatusCode);
        Assert.Equal(Frases.Padrao.Entrar.Bloqueado, (await CorpoAsync(bloqueou)).GetProperty("message").GetString());
        Assert.Contains(api.Email.Para(email), m => m.Assunto == Frases.Padrao.Emails.BloqueioAssunto);
        // Bloqueado: nem o código certo entra
        Assert.Equal(HttpStatusCode.Unauthorized, (await VerificarAsync(cliente, Token(entrada), codigo)).StatusCode);
    }

    [FatoComApi]
    public async Task SenhaErrada_CincoVezes_BloqueiaEAvisaPorEmail()
    {
        var (_, login, email) = await ComEmailAsync();
        var cliente = Cliente();
        for (var i = 0; i < RegrasUsuario.FalhasParaBloquear; i++)
            await cliente.PostAsJsonAsync("/api/v1/auth/entrar", new { login, senha = "nao-e-essa" });
        var aviso = Assert.Single(api.Email.Para(email));
        Assert.Equal(Frases.Padrao.Emails.BloqueioAssunto, aviso.Assunto);
        Assert.Contains("15 minutos", aviso.Texto, StringComparison.Ordinal);
    }

    [FatoComApi]
    public async Task CincoTentativasNoMesmoCodigo_PedeOutro()
    {
        var (id, login, email) = await ComEmailAsync(confirmado: true);
        var cliente = Cliente();
        var entrada = await EntrarAsync(cliente, login);
        var codigo = api.Email.UltimoCodigo(email);
        var errado = codigo == "000000" ? "111111" : "000000";
        // As falhas da conta zeram a cada quatro, para chegar às 5 tentativas do código sem bloquear a conta
        for (var i = 0; i < 4; i++) await VerificarAsync(cliente, Token(entrada), errado);
        await new RepositorioUsuarios(api.Fabrica).DesbloquearAsync(id);
        Assert.Equal(Textos.CodigoEsgotado, (await CorpoAsync(await VerificarAsync(cliente, Token(entrada), errado))).GetProperty("campos").GetProperty("codigo").GetString());
        Assert.Equal(Textos.CodigoVencido, (await CorpoAsync(await VerificarAsync(cliente, Token(entrada), codigo))).GetProperty("campos").GetProperty("codigo").GetString());
    }

    [FatoComApi]
    public async Task Reenviar_UmMinutoDepois_AteCincoEm15Minutos_EOVelhoParaDeValer()
    {
        var (id, login, email) = await ComEmailAsync(confirmado: true);
        var cliente = Cliente();
        var token = Token(await EntrarAsync(cliente, login));
        var primeiro = api.Email.UltimoCodigo(email);

        var cedo = await cliente.PostAsJsonAsync("/api/v1/auth/reenviar", new { tokenVerificacao = token });
        Assert.Equal(HttpStatusCode.BadRequest, cedo.StatusCode);
        Assert.StartsWith("Espere ", (await CorpoAsync(cedo)).GetProperty("message").GetString(), StringComparison.Ordinal);
        // Entrar de novo logo depois não manda outro: o código que saiu ainda vale
        await EntrarAsync(cliente, login);
        Assert.Single(api.Email.Para(email));

        for (var i = 2; i <= 5; i++)
        {
            await EnvelhecerCodigosAsync(id, TimeSpan.FromSeconds(61));
            var reenviado = await cliente.PostAsJsonAsync("/api/v1/auth/reenviar", new { tokenVerificacao = token });
            Assert.Equal(HttpStatusCode.OK, reenviado.StatusCode);
            Assert.Equal(60, (await CorpoAsync(reenviado)).GetProperty("data").GetProperty("segundosParaReenviar").GetInt32());
            Assert.Equal(i, api.Email.Para(email).Count);
        }
        await EnvelhecerCodigosAsync(id, TimeSpan.FromSeconds(61));
        var limite = await cliente.PostAsJsonAsync("/api/v1/auth/reenviar", new { tokenVerificacao = token });
        Assert.Equal(Textos.Limite, (await CorpoAsync(limite)).GetProperty("message").GetString());

        // Só o último código serve: o primeiro é conferido contra ele
        var ultimo = api.Email.UltimoCodigo(email);
        if (ultimo != primeiro)
            Assert.Equal(Textos.CodigoIncorreto, (await CorpoAsync(await VerificarAsync(cliente, token, primeiro))).GetProperty("campos").GetProperty("codigo").GetString());
        Assert.Equal(HttpStatusCode.OK, (await VerificarAsync(cliente, token, ultimo)).StatusCode);
    }

    [FatoComApi]
    public async Task EmailNaoSai_OCodigoNaoFicaValendo()
    {
        var (id, login, email) = await ComEmailAsync();
        api.Email.Falhar[email] = true;
        var entrada = await EntrarAsync(Cliente(), login);
        Assert.Equal(Textos.NaoSaiu, entrada.GetProperty("verificacao").GetProperty("mensagem").GetString());
        await using var conexao = await api.Fabrica.AbrirAsync();
        Assert.Equal(0, await conexao.ExecuteScalarAsync<int>("SELECT count(*) FROM codigo_verificacao WHERE usuario_id = @id", new { id }));
    }

    [FatoComApi]
    public async Task DoisFatoresDesligado_EntraSoComASenha()
    {
        var (_, login, _) = await ComEmailAsync();
        await using var desligada = api.WithWebHostBuilder(b => b.UseSetting("Seguranca:DoisFatores", "false"));
        var resposta = await desligada.CreateClient().PostAsJsonAsync("/api/v1/auth/entrar", new { login, senha = ApiDeTeste.Senha });
        var dados = (await CorpoAsync(resposta)).GetProperty("data");
        Assert.Equal(JsonValueKind.Object, dados.GetProperty("sessao").ValueKind);
        Assert.Equal(JsonValueKind.Null, dados.GetProperty("verificacao").ValueKind);
    }

    [FatoComApi]
    public async Task MinhaConta_TrocarOEmail_PedeASenha_AvisaOAntigo_ETirar()
    {
        var (_, login, antigo) = await ComEmailAsync(confirmado: true);
        var cliente = await api.EntrarAsync(login);
        var (_, _, deOutro) = await ComEmailAsync();

        var semSenha = await CorpoAsync(await cliente.PutAsJsonAsync("/api/v1/conta/email", new { email = "novo@teste.com", senha = "errada" }));
        Assert.Equal(Textos.EmailSenhaErro, semSenha.GetProperty("campos").GetProperty("senha").GetString());
        var invalido = await CorpoAsync(await cliente.PutAsJsonAsync("/api/v1/conta/email", new { email = "sem-arroba", senha = ApiDeTeste.Senha }));
        Assert.Equal(Textos.EmailErro, invalido.GetProperty("campos").GetProperty("email").GetString());
        var emUso = await CorpoAsync(await cliente.PutAsJsonAsync("/api/v1/conta/email", new { email = deOutro.ToUpperInvariant(), senha = ApiDeTeste.Senha }));
        Assert.Equal(Textos.EmailEmUso, emUso.GetProperty("campos").GetProperty("email").GetString());

        var novo = $"novo-{Guid.NewGuid():N}@teste.com";
        var salvo = await cliente.PutAsJsonAsync("/api/v1/conta/email", new { email = $" {novo.ToUpperInvariant()} ", senha = ApiDeTeste.Senha });
        Assert.Equal(HttpStatusCode.OK, salvo.StatusCode);
        Assert.Equal(Textos.EmailSalvo, (await CorpoAsync(salvo)).GetProperty("data").GetProperty("titulo").GetString());
        var conta = (await CorpoAsync(await cliente.GetAsync("/api/v1/conta"))).GetProperty("data");
        Assert.Equal(novo, conta.GetProperty("email").GetString());
        Assert.False(conta.GetProperty("emailConfirmado").GetBoolean());
        Assert.Contains(api.Email.Para(antigo), m => m.Assunto == Frases.Padrao.Emails.EmailTrocadoAssunto);

        // O próximo código vai para o novo
        var entrada = await EntrarAsync(Cliente(), login);
        Assert.Equal($"{novo[..2]}***@teste.com", entrada.GetProperty("verificacao").GetProperty("email").GetString());

        var tirado = await cliente.PutAsJsonAsync("/api/v1/conta/email", new { email = "", senha = ApiDeTeste.Senha });
        Assert.Equal(Textos.EmailRemovido, (await CorpoAsync(tirado)).GetProperty("data").GetProperty("titulo").GetString());
        Assert.Equal(JsonValueKind.Object, (await EntrarAsync(Cliente(), login)).GetProperty("sessao").ValueKind);
    }

    [FatoComApi]
    public async Task Cadastro_EAprovacao_AvisamPorEmail_EOLoginViraOEmailDaConta()
    {
        // Com convite, a conta já nasce aprovada: o e-mail é o de acesso aprovado
        var login = $"pedido-{Guid.NewGuid():N}@teste.com";
        var pedido = new
        {
            nome = "Maria do Sítio", login, senha = ApiDeTeste.Senha, confirmar = ApiDeTeste.Senha, cria = new[] { "corte" },
            convite = await api.ConviteAsync(),
        };
        Assert.Equal(HttpStatusCode.OK, (await api.ClienteDeFora().PostAsJsonAsync("/api/v1/cadastro", pedido)).StatusCode);
        var recebido = Assert.Single(api.Email.Para(login));
        Assert.Equal(Frases.Padrao.Emails.AprovadoAssunto, recebido.Assunto);
        Assert.Contains("Olá, Maria!", recebido.Texto, StringComparison.Ordinal);
        var pessoa = (await new RepositorioUsuarios(api.Fabrica).ObterPorLoginAsync(login))!;
        Assert.Equal(login, pessoa.Email);
        Assert.Equal(AcessoConta.Aprovado, pessoa.Acesso);

        // Um pedido em análise (de antes do convite): a aprovação também avisa por e-mail
        var antigo = $"pedido-{Guid.NewGuid():N}@teste.com";
        var antigoId = (await new RepositorioUsuarios(api.Fabrica).CriarPedidoAsync("João da Roça", antigo, null, "x", [Criacao.Corte]))!.Value;
        var (_, admin) = await api.PessoaAsync(Perfil.Admin);
        var tecnica = await api.EntrarAsync(admin);
        var decisao = await CorpoAsync(await tecnica.PostAsJsonAsync($"/api/v1/admin/usuarios/{antigoId}/decisao", new { aprovar = true }));
        Assert.Contains("Mandamos um e-mail", decisao.GetProperty("data").GetProperty("detalhe").GetString(), StringComparison.Ordinal);
        Assert.Contains(api.Email.Para(antigo), m => m.Assunto == Frases.Padrao.Emails.AprovadoAssunto);
    }
}
