using System.Net;
using System.Security.Cryptography;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Rebrota.Api.Configurations;
using Rebrota.Api.Handlers.CommandHandlers;
using Rebrota.Api.Infrastructure.Email;
using Rebrota.Api.Infrastructure.Push;
using Rebrota.Api.Jobs;
using Rebrota.Core.Dominio;

namespace Rebrota.Api.Tests;

/// <summary>O Web Push sem o serviço de push: o pedido que sai (cifrado, com VAPID e TTL), o que cada resposta quer dizer e a lista de serviços.</summary>
public sealed class PushPelaWebTestes
{
    private sealed class Servidor(HttpStatusCode status, bool cair = false) : HttpMessageHandler
    {
        public HttpRequestMessage? Pedido { get; private set; }
        public byte[]? Corpo { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (cair) throw new HttpRequestException("sem conexão");
            Pedido = request;
            Corpo = await request.Content!.ReadAsByteArrayAsync(cancellationToken);
            return new HttpResponseMessage(status);
        }
    }

    private static readonly (string Publica, string Privada) Chaves = ConfiguracaoWebPush.GerarChaves();

    private static ConfiguracaoWebPush Config(string? contato = null) =>
        new() { ChavePublica = Chaves.Publica, ChavePrivada = Chaves.Privada, Contato = contato };

    private static AssinaturaVapid Vapid(string? contato = null) =>
        new(Options.Create(Config(contato)), Options.Create(new ConfiguracaoEmail { EnderecoDoApp = "https://rebrota.app" }), TimeProvider.System);

    private static PushPelaWeb Push(Servidor servidor, string? contato = null) =>
        new(new HttpClient(servidor), Vapid(contato), Options.Create(Config(contato)), NullLogger<PushPelaWeb>.Instance);

    private static byte[] B64(string valor) => System.Buffers.Text.Base64Url.DecodeFromChars(valor);

    private static AparelhoPush Aparelho(string endpoint = "https://fcm.googleapis.com/fcm/send/abc123")
    {
        using var chave = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
        var q = chave.ExportParameters(false).Q;
        byte[] publica = [0x04, .. q.X!, .. q.Y!];
        return new AparelhoPush(1, Guid.NewGuid(), endpoint, System.Buffers.Text.Base64Url.EncodeToString(publica),
            System.Buffers.Text.Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(16)));
    }

    /// <summary>Os valores do Apêndice A do RFC 8291: a mesma chave e o mesmo sal dão exatamente o mesmo aviso cifrado.</summary>
    [Fact]
    public void Cifra_igual_ao_exemplo_do_RFC_8291()
    {
        var publicaDoServidor = B64("BP4z9KsN6nGRTbVYI_c7VJSPQTBtkgcy27mlmlMoZIIgDll6e3vCYLocInmYWAmS6TlzAC8wEqKK6PBru3jl7A8");
        using var efemera = ECDiffieHellman.Create(new ECParameters
        {
            Curve = ECCurve.NamedCurves.nistP256,
            D = B64("yfWPiYE-n46HLnH0KqZOF1fJJU3MYrct3AELtAQ-oRw"),
            Q = new ECPoint { X = publicaDoServidor[1..33], Y = publicaDoServidor[33..] },
        });

        var cifrado = CifraWebPush.Cifrar(
            B64("BCVxsr7N_eNgVRqvHtD0zTZsEc6-VV-JvLexhqUzORcxaOzi6-AYWXvTBHm4bjyPjs7Vd8pZGH6SRpkNtoIAiw4"),
            B64("BTBZMqHH6r4Tts7J_aSIgg"),
            "When I grow up, I want to be a watermelon"u8.ToArray(),
            efemera,
            B64("DGv6ra1nlYgDCS1FRnbzlw"));

        byte[] esperado = [.. B64("DGv6ra1nlYgDCS1FRnbzlwAAEABBBP4z9KsN6nGRTbVYI_c7VJSPQTBtkgcy27mlmlMoZIIgDll6e3vCYLocInmYWAmS6TlzAC8wEqKK6PBru3jl7A8"),
            .. B64("8pfeW0KbunFT06SuDKoJH9Ql87S1QUrdirN6GcG7sFz1y1sqLgVi1VhjVkHsUoEsbI_0LpXMuGvnzQ")];
        Assert.Equal(esperado, cifrado);
    }

    /// <summary>O navegador consegue abrir: decifra com a chave privada dele, como o RFC manda.</summary>
    [Fact]
    public void O_navegador_decifra_o_aviso()
    {
        using var navegador = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
        var publica = CifraWebPush.Ponto(navegador.ExportParameters(false).Q);
        var segredo = RandomNumberGenerator.GetBytes(16);
        var conteudo = """{"titulo":"Dose atrasada no lote Vacas","texto":"Ação"}"""u8.ToArray();

        var cifrado = CifraWebPush.Cifrar(publica, segredo, conteudo);

        var sal = cifrado[..16];
        Assert.Equal(4096u, System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(cifrado.AsSpan(16)));
        Assert.Equal(65, cifrado[20]);
        var doServidor = cifrado[21..86];
        using var servidor = ECDiffieHellman.Create(new ECParameters
        {
            Curve = ECCurve.NamedCurves.nistP256,
            Q = new ECPoint { X = doServidor[1..33], Y = doServidor[33..] },
        });
        var acordo = navegador.DeriveRawSecretAgreement(servidor.PublicKey);
        var ikm = HKDF.DeriveKey(HashAlgorithmName.SHA256, acordo, 32, segredo, [.. "WebPush: info"u8, 0, .. publica, .. doServidor]);
        var cek = HKDF.DeriveKey(HashAlgorithmName.SHA256, ikm, 16, sal, [.. "Content-Encoding: aes128gcm"u8, 0]);
        var nonce = HKDF.DeriveKey(HashAlgorithmName.SHA256, ikm, 12, sal, [.. "Content-Encoding: nonce"u8, 0]);
        var registro = cifrado[86..];
        var claro = new byte[registro.Length - 16];
        using var aes = new AesGcm(cek, 16);
        aes.Decrypt(nonce, registro[..^16], registro[^16..], claro);
        Assert.Equal([.. conteudo, 0x02], claro);
    }

    [Fact]
    public async Task Entrega_cifrado_com_VAPID_e_tempo_guardado()
    {
        var servidor = new Servidor(HttpStatusCode.Created);
        var push = Push(servidor, "mailto:suporte@rebrota.app");
        Assert.Equal(Chaves.Publica, push.ChavePublica);

        Assert.Equal(ResultadoDoPush.Entregue, await push.MandarAsync(Aparelho(), """{"titulo":"Dose atrasada"}"""));

        Assert.Equal("https://fcm.googleapis.com/fcm/send/abc123", servidor.Pedido!.RequestUri!.ToString());
        Assert.Equal(HttpMethod.Post, servidor.Pedido.Method);
        Assert.Equal((48 * 3600).ToString(System.Globalization.CultureInfo.InvariantCulture), Assert.Single(servidor.Pedido.Headers.GetValues("TTL")));
        Assert.Equal("aes128gcm", Assert.Single(servidor.Pedido.Content!.Headers.ContentEncoding));
        Assert.Equal("application/octet-stream", servidor.Pedido.Content.Headers.ContentType!.MediaType);
        // Cifrado: o texto não vai aberto, nem a chave privada em lugar nenhum
        Assert.DoesNotContain("Dose atrasada", System.Text.Encoding.UTF8.GetString(servidor.Corpo!), StringComparison.Ordinal);
        Assert.DoesNotContain(Chaves.Privada, servidor.Pedido.ToString(), StringComparison.Ordinal);

        // VAPID (RFC 8292): "vapid t=<JWT>, k=<chave pública>", JWT ES256 assinado com a privada
        var autorizacao = Assert.Single(servidor.Pedido.Headers.GetValues("Authorization"));
        var partes = System.Text.RegularExpressions.Regex.Match(autorizacao, "^vapid t=([^,]+), k=(.+)$");
        Assert.True(partes.Success, autorizacao);
        Assert.Equal(Chaves.Publica, partes.Groups[2].Value);
        var jwt = partes.Groups[1].Value.Split('.');
        Assert.Equal("""{"typ":"JWT","alg":"ES256"}""", System.Text.Encoding.UTF8.GetString(B64(jwt[0])));
        var corpo = System.Text.Json.JsonDocument.Parse(B64(jwt[1])).RootElement;
        Assert.Equal("https://fcm.googleapis.com", corpo.GetProperty("aud").GetString());
        Assert.Equal("mailto:suporte@rebrota.app", corpo.GetProperty("sub").GetString());
        var vence = DateTimeOffset.FromUnixTimeSeconds(corpo.GetProperty("exp").GetInt64());
        Assert.InRange(vence, DateTimeOffset.UtcNow.AddHours(11), DateTimeOffset.UtcNow.AddHours(24));
        var publica = B64(Chaves.Publica);
        using var conferir = ECDsa.Create(new ECParameters
        {
            Curve = ECCurve.NamedCurves.nistP256,
            Q = new ECPoint { X = publica[1..33], Y = publica[33..] },
        });
        Assert.True(conferir.VerifyData(System.Text.Encoding.ASCII.GetBytes($"{jwt[0]}.{jwt[1]}"), B64(jwt[2]), HashAlgorithmName.SHA256,
            DSASignatureFormat.IeeeP1363FixedFieldConcatenation));
    }

    [Fact]
    public void Sem_contato_usa_o_endereco_do_app_e_o_mesmo_JWT_vale_por_uma_hora()
    {
        var vapid = Vapid();
        Assert.Equal("https://rebrota.app", vapid.Contato);
        var fcm = new Uri("https://fcm.googleapis.com/fcm/send/a");
        Assert.Equal(vapid.Autorizacao(fcm), vapid.Autorizacao(new Uri("https://fcm.googleapis.com/fcm/send/b")));
        Assert.NotEqual(vapid.Autorizacao(fcm), vapid.Autorizacao(new Uri("https://web.push.apple.com/x")));
    }

    [Theory]
    [InlineData(HttpStatusCode.Gone, ResultadoDoPush.Sumiu)]
    [InlineData(HttpStatusCode.NotFound, ResultadoDoPush.Sumiu)]
    [InlineData(HttpStatusCode.TooManyRequests, ResultadoDoPush.Falhou)]
    [InlineData(HttpStatusCode.InternalServerError, ResultadoDoPush.Falhou)]
    public async Task Resposta_do_servico_de_push(HttpStatusCode status, ResultadoDoPush esperado) =>
        Assert.Equal(esperado, await Push(new Servidor(status)).MandarAsync(Aparelho(), "{}"));

    [Fact]
    public async Task Sem_conexao_ou_endereco_fora_da_lista_nao_lanca_e_nao_chama()
    {
        Assert.Equal(ResultadoDoPush.Falhou, await Push(new Servidor(HttpStatusCode.Created, cair: true)).MandarAsync(Aparelho(), "{}"));
        var servidor = new Servidor(HttpStatusCode.Created);
        Assert.Equal(ResultadoDoPush.Falhou, await Push(servidor).MandarAsync(Aparelho("https://exemplo.com.br/push"), "{}"));
        Assert.Null(servidor.Pedido);
        // Chaves do navegador que não servem para cifrar
        Assert.Equal(ResultadoDoPush.Falhou, await Push(servidor).MandarAsync(Aparelho() with { P256dh = "AAAA" }, "{}"));
    }

    [Theory]
    [InlineData("https://fcm.googleapis.com/fcm/send/x", true)]
    [InlineData("https://updates.push.services.mozilla.com/wpush/v2/x", true)]
    [InlineData("https://web.push.apple.com/QGx", true)]
    [InlineData("https://wns2-par02p.notify.windows.com/w/?token=x", true)]
    [InlineData("http://fcm.googleapis.com/fcm/send/x", false)]
    [InlineData("https://fcm.googleapis.com:8443/fcm/send/x", false)]
    [InlineData("https://fcm.googleapis.com.exemplo.com/x", false)]
    [InlineData("https://exemplofcm.googleapis.com/x", false)]
    [InlineData("https://usuario@fcm.googleapis.com/x", false)]
    [InlineData("https://localhost/x", false)]
    [InlineData("https://127.0.0.1/x", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void So_servicos_de_push_conhecidos(string? endpoint, bool permitido) => Assert.Equal(permitido, ServicosDePush.Permitido(endpoint));

    [Fact]
    public void Chaves_do_navegador_no_tamanho_do_padrao()
    {
        var aparelho = Aparelho();
        Assert.Equal(65, AparelhosCommandHandlers.Chave(aparelho.P256dh, 65)!.Length);
        Assert.Equal(16, AparelhosCommandHandlers.Chave(aparelho.Auth, 16)!.Length);
        // Base64 comum com preenchimento também serve
        Assert.NotNull(AparelhosCommandHandlers.Chave(Convert.ToBase64String(RandomNumberGenerator.GetBytes(16)), 16));
        Assert.Null(AparelhosCommandHandlers.Chave(aparelho.Auth, 65));
        Assert.Null(AparelhosCommandHandlers.Chave("não é base64!", 16));
        Assert.Null(AparelhosCommandHandlers.Chave(null, 16));
        Assert.True(CifraWebPush.ChaveDoNavegadorValida(AparelhosCommandHandlers.Chave(aparelho.P256dh, 65)));
        // 65 bytes que não são um ponto da curva
        Assert.False(CifraWebPush.ChaveDoNavegadorValida([0x04, .. new byte[64]]));
        Assert.False(CifraWebPush.ChaveDoNavegadorValida(null));
    }

    [Fact]
    public void Sem_as_chaves_fica_desligado_e_chaves_erradas_param_ao_subir()
    {
        static IEnvioDePush Registrado(Dictionary<string, string?> config)
        {
            var servicos = new ServiceCollection().AddLogging()
                .AddWebPush(new ConfigurationBuilder().AddInMemoryCollection(config).Build());
            servicos.Configure<ConfiguracaoEmail>(_ => { });
            return servicos.BuildServiceProvider().GetRequiredService<IEnvioDePush>();
        }

        var desligado = Registrado([]);
        Assert.False(desligado.Ligado);
        Assert.Null(desligado.ChavePublica);
        // Só a pública (a privada esquecida nos segredos): desligado
        Assert.False(Registrado(new() { ["WebPush:ChavePublica"] = Chaves.Publica }).Ligado);
        var ligado = Registrado(new() { ["WebPush:ChavePublica"] = Chaves.Publica, ["WebPush:ChavePrivada"] = Chaves.Privada });
        Assert.True(ligado.Ligado);
        Assert.Equal(Chaves.Publica, ligado.ChavePublica);
        var erro = Assert.Throws<InvalidOperationException>(() =>
            Registrado(new() { ["WebPush:ChavePublica"] = Chaves.Publica, ["WebPush:ChavePrivada"] = "curta" }));
        Assert.DoesNotContain(Chaves.Publica, erro.Message, StringComparison.Ordinal);
        // A privada de outro par: todo aviso seria recusado
        Assert.Throws<InvalidOperationException>(() =>
            Registrado(new() { ["WebPush:ChavePublica"] = Chaves.Publica, ["WebPush:ChavePrivada"] = ConfiguracaoWebPush.GerarChaves().Privada }));
        Assert.Throws<InvalidOperationException>(() => Registrado(new()
        {
            ["WebPush:ChavePublica"] = Chaves.Publica, ["WebPush:ChavePrivada"] = Chaves.Privada, ["WebPush:Contato"] = "suporte@rebrota.app",
        }));
    }

    [Fact]
    public void Conteudo_com_o_texto_cortado()
    {
        var aviso = new AvisoParaMandar(7, Guid.NewGuid(), "Fazenda Boa Vista", "Represa baixa: Grande", new string('a', 2000), "/agua", null);
        var json = System.Text.Json.JsonDocument.Parse(EnvioDePush.Conteudo(aviso)).RootElement;
        Assert.Equal(7, json.GetProperty("id").GetInt64());
        Assert.Equal("Represa baixa: Grande", json.GetProperty("titulo").GetString());
        Assert.Equal(EnvioDePush.MaximoDoTexto, json.GetProperty("texto").GetString()!.Length);
        Assert.EndsWith("…", json.GetProperty("texto").GetString(), StringComparison.Ordinal);
        Assert.Equal("Fazenda Boa Vista", json.GetProperty("fazenda").GetString());
    }
}
