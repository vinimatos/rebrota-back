using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Infrastructure.Email;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Api.Infrastructure.Seguranca;

/// <summary>
/// Seção "Seguranca": a verificação em duas etapas. Liga sozinha quando o e-mail está configurado; só
/// <c>Seguranca__DoisFatores=false</c> desliga.
/// </summary>
public sealed class ConfiguracaoVerificacao
{
    public const string Secao = "Seguranca";

    public bool DoisFatores { get; init; } = true;
    /// <summary>"Não pedir o código neste aparelho": por quantos dias.</summary>
    public int AparelhoConfiavelDias { get; init; } = 10;
    public int MinutosCodigo { get; init; } = 5;
    public int TentativasPorCodigo { get; init; } = 5;
    public int SegundosEntreEnvios { get; init; } = 60;
    public int EnviosPorJanela { get; init; } = 5;
    public int MinutosJanela { get; init; } = 15;
    /// <summary>Quanto tempo a pessoa tem, depois da senha certa, para digitar o código.</summary>
    public int MinutosVerificacao { get; init; } = 10;
}

/// <summary>Como foi o pedido de um código novo.</summary>
public enum EnvioDoCodigo { Enviado, Aguarde, Limite, NaoSaiu }

/// <summary>
/// A verificação em duas etapas (como no eHub Fiscal): depois da senha certa, quem tem e-mail recebe um código de 6
/// números (vale 5 minutos, 5 tentativas, uma vez só; outro só depois de 60 segundos e no máximo 5 a cada 15 minutos).
/// "Não pedir neste aparelho" dispensa o código por 10 dias no mesmo navegador, para a mesma pessoa, enquanto a senha
/// não muda. O suporte sempre recebe o código.
/// <para>
/// Entre a senha e o código, a pessoa leva um token da etapa (id, carimbo e validade assinados com a chave da API): só
/// ele, sem o código, não abre sessão.
/// </para>
/// </summary>
public sealed partial class VerificacaoEmDuasEtapas(IOptions<ConfiguracaoVerificacao> opcoes, IOptions<ConfiguracaoTokens> tokens,
    IEnvioDeEmail email, ModelosDeEmail modelos, RepositorioVerificacao repositorio, Relogio relogio, Frases frases)
{
    private readonly ConfiguracaoVerificacao _config = opcoes.Value;
    private byte[] Chave => Encoding.UTF8.GetBytes(tokens.Value.Chave);

    public ConfiguracaoVerificacao Configuracao => _config;

    /// <summary>Ligada: configuração e e-mail. Sem e-mail, ninguém receberia o código.</summary>
    public bool Ligada => _config.DoisFatores && email.Ligado;

    public bool PedeCodigo(Usuario usuario) => Ligada && !string.IsNullOrEmpty(usuario.Email);

    /// <summary>O aparelho já foi lembrado por esta pessoa (nunca para o suporte).</summary>
    public async Task<bool> AparelhoConfiavelAsync(Usuario usuario, string? tokenAparelho, string? navegador, CancellationToken cancelamento)
    {
        if (usuario.Suporte || string.IsNullOrWhiteSpace(tokenAparelho) || tokenAparelho.Length > 100) return false;
        return await repositorio.AparelhoConfiavelAsync(usuario.Id, ServicoTokens.Hash(tokenAparelho), Assinatura(navegador), relogio.Agora, cancelamento);
    }

    /// <summary>Lembra o aparelho e devolve o token (vai no cookie e, para o app, na resposta). Nulo para o suporte.</summary>
    public async Task<(string Token, DateTimeOffset ExpiraEm)?> LembrarAparelhoAsync(Usuario usuario, string? ip, string? navegador,
        CancellationToken cancelamento)
    {
        if (usuario.Suporte) return null;
        var token = Base64UrlEncoder.Encode(RandomNumberGenerator.GetBytes(32));
        var agora = relogio.Agora;
        var expira = agora.AddDays(_config.AparelhoConfiavelDias);
        await repositorio.LembrarAparelhoAsync(usuario.Id, usuario.Carimbo, ServicoTokens.Hash(token), Assinatura(navegador), agora, expira, ip,
            navegador, cancelamento);
        return (token, expira);
    }

    /// <summary>
    /// O navegador sem os números de versão: atualizar o Chrome não pede o código de novo, mas o cookie levado para outro
    /// navegador ou sistema não passa.
    /// </summary>
    public static byte[] Assinatura(string? navegador) =>
        SHA256.HashData(Encoding.UTF8.GetBytes(Versoes().Replace(navegador ?? "", "")));

    [GeneratedRegex(@"[\d._]+")]
    private static partial Regex Versoes();

    /// <summary>
    /// A primeira etapa deu certo: manda o código (ou aproveita o que acabou de sair) e monta a etapa do código para a
    /// tela.
    /// </summary>
    public async Task<VerificacaoDto> IniciarAsync(Usuario usuario, string? ip, CancellationToken cancelamento)
    {
        var (envio, segundos) = await EnviarCodigoAsync(usuario, ip, cancelamento);
        var t = frases.Verificacao;
        var mensagem = envio switch
        {
            EnvioDoCodigo.Limite => t.Limite,
            EnvioDoCodigo.NaoSaiu => t.NaoSaiu,
            _ => Frases.Preencher(t.Texto, ("email", ModelosDeEmail.Mascarar(usuario.Email!)), ("minutos", _config.MinutosCodigo)),
        };
        return Montar(usuario, mensagem, segundos);
    }

    public VerificacaoDto Montar(Usuario usuario, string mensagem, int segundosParaReenviar) =>
        new(EmitirToken(usuario), ModelosDeEmail.Mascarar(usuario.Email!), mensagem, segundosParaReenviar,
            PodeSeguirSemCodigo: usuario.EmailConfirmadoEm is null, _config.AparelhoConfiavelDias, _config.MinutosCodigo,
            PodeLembrarAparelho: !usuario.Suporte);

    /// <summary>
    /// Manda um código novo, respeitando o intervalo e o limite. Devolve também em quantos segundos dá para pedir outro.
    /// Se o e-mail não sai, o código é apagado (não fica valendo nem conta no limite).
    /// </summary>
    public async Task<(EnvioDoCodigo Envio, int Segundos)> EnviarCodigoAsync(Usuario usuario, string? ip, CancellationToken cancelamento)
    {
        var agora = relogio.Agora;
        var envios = await repositorio.EnviosDesdeAsync(usuario.Id, RepositorioVerificacao.FinalidadeLogin, agora.AddMinutes(-_config.MinutosJanela),
            agora, cancelamento);
        // O intervalo só segura enquanto o último código ainda serve (quem entrou, saiu e voltou recebe outro)
        if (envios is { Ultimo: { } ultimo, UltimoValendo: true } && agora - ultimo < TimeSpan.FromSeconds(_config.SegundosEntreEnvios))
            return (EnvioDoCodigo.Aguarde, (int)Math.Ceiling((ultimo.AddSeconds(_config.SegundosEntreEnvios) - agora).TotalSeconds));
        if (envios.Quantos >= _config.EnviosPorJanela)
            return (EnvioDoCodigo.Limite, _config.SegundosEntreEnvios);

        var codigo = RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6", CultureInfo.InvariantCulture);
        var destino = usuario.Email!;
        var id = await repositorio.CriarCodigoAsync(usuario.Id, RepositorioVerificacao.FinalidadeLogin, destino, HashDoCodigo(usuario.Id, codigo),
            agora, agora.AddMinutes(_config.MinutosCodigo), ip, cancelamento);
        if (await email.EnviarAsync(modelos.Codigo(destino, usuario.Nome, codigo, _config.MinutosCodigo), cancelamento))
            return (EnvioDoCodigo.Enviado, _config.SegundosEntreEnvios);
        await repositorio.ApagarCodigoAsync(id, CancellationToken.None);
        return (EnvioDoCodigo.NaoSaiu, 0);
    }

    /// <summary>Confere o código (só os 6 números contam: espaços e traços que vieram junto saem).</summary>
    public Task<(DesfechoCodigo Desfecho, string? Destino)> ConferirAsync(Usuario usuario, string codigo, CancellationToken cancelamento) =>
        repositorio.ConferirCodigoAsync(usuario.Id, RepositorioVerificacao.FinalidadeLogin, HashDoCodigo(usuario.Id, codigo), relogio.Agora,
            _config.TentativasPorCodigo, cancelamento);

    /// <summary>Os 6 números do que a pessoa digitou; nulo se não são 6.</summary>
    public static string? NormalizarCodigo(string? codigo)
    {
        if (codigo is null) return null;
        var digitos = new string([.. codigo.Where(char.IsAsciiDigit)]);
        return digitos.Length == 6 && codigo.Length <= 20 ? digitos : null;
    }

    private byte[] HashDoCodigo(Guid usuarioId, string codigo) =>
        HMACSHA256.HashData(Chave, Encoding.UTF8.GetBytes($"codigo|{usuarioId:N}|{codigo}"));

    /// <summary>O token da etapa do código: <c>id.carimbo.validade</c> e a assinatura.</summary>
    public string EmitirToken(Usuario usuario)
    {
        var expira = relogio.Agora.AddMinutes(_config.MinutosVerificacao).ToUnixTimeSeconds();
        var conteudo = $"{usuario.Id:N}.{usuario.Carimbo:N}.{expira.ToString(CultureInfo.InvariantCulture)}";
        return $"{Base64UrlEncoder.Encode(conteudo)}.{Base64UrlEncoder.Encode(AssinarToken(conteudo))}";
    }

    /// <summary>Quem está na etapa do código e o carimbo de quando digitou a senha; nulo se o token não vale ou venceu.</summary>
    public (Guid UsuarioId, Guid Carimbo)? LerToken(string? token)
    {
        if (string.IsNullOrWhiteSpace(token) || token.Length > 300) return null;
        var partes = token.Split('.');
        if (partes.Length != 2) return null;
        try
        {
            var conteudo = Base64UrlEncoder.Decode(partes[0]);
            if (!CryptographicOperations.FixedTimeEquals(Base64UrlEncoder.DecodeBytes(partes[1]), AssinarToken(conteudo))) return null;
            var campos = conteudo.Split('.');
            if (campos.Length != 3 || !Guid.TryParseExact(campos[0], "N", out var id) || !Guid.TryParseExact(campos[1], "N", out var carimbo)
                || !long.TryParse(campos[2], NumberStyles.None, CultureInfo.InvariantCulture, out var expira)
                || DateTimeOffset.FromUnixTimeSeconds(expira) <= relogio.Agora)
                return null;
            return (id, carimbo);
        }
        catch (FormatException)
        {
            return null;
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    private byte[] AssinarToken(string conteudo) => HMACSHA256.HashData(Chave, Encoding.UTF8.GetBytes($"verificacao|{conteudo}"));
}
