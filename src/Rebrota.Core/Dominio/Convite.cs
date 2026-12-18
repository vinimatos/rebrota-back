using System.Security.Cryptography;
using System.Text;

namespace Rebrota.Core.Dominio;

/// <summary>Como está um convite: ainda vale, já foi usado todas as vezes, venceu ou foi revogado pelo suporte.</summary>
public enum SituacaoConvite { Valendo, Usado, Vencido, Revogado }

/// <summary>Por que um código de convite não serve para criar a conta.</summary>
public enum RecusaConvite { NaoExiste, Usado, Vencido, Revogado, OutroEmail }

/// <summary>Um convite como o suporte vê na lista (o código não: só os 4 últimos caracteres).</summary>
public sealed class Convite
{
    public long Id { get; init; }
    public string Final { get; init; } = "";
    public string? Para { get; init; }
    public string? Email { get; init; }
    public int UsosMaximos { get; init; }
    public int Usos { get; init; }
    public DateTimeOffset ExpiraEm { get; init; }
    public DateTimeOffset CriadoEm { get; init; }
    public string CriadoPorNome { get; init; } = "";
    public DateTimeOffset? RevogadoEm { get; init; }
    /// <summary>Quem criou a conta com o convite, como vem do banco: "nome;nome" (nulo sem uso).</summary>
    public string? UsadoPor { get; init; }

    public SituacaoConvite Situacao(DateTimeOffset agora) => RegrasConvite.Situacao(RevogadoEm, ExpiraEm, Usos, UsosMaximos, agora);
}

/// <summary>
/// O código de convite do "Criar meu acesso": gerado pelo suporte, 12 caracteres sem os que se confundem (0/O, 1/I),
/// mostrado em três grupos ("K7QM-4XTR-9PNC"). O banco guarda só o SHA-256 do código normalizado; a pessoa pode digitar
/// com ou sem hífen, em maiúsculas ou minúsculas.
/// </summary>
public static class RegrasConvite
{
    public const string Alfabeto = "23456789ABCDEFGHJKLMNPQRSTUVWXYZ";
    public const int Tamanho = 12;
    public const int DiasPadrao = 30;
    public const int DiasMaximo = 365;
    public const int UsosMaximo = 100;

    /// <summary>Um código novo, aleatório (60 bits), já no formato de mostrar: "K7QM-4XTR-9PNC".</summary>
    public static string Gerar()
    {
        Span<char> codigo = stackalloc char[Tamanho];
        for (var i = 0; i < Tamanho; i++) codigo[i] = Alfabeto[RandomNumberGenerator.GetInt32(Alfabeto.Length)];
        return Formatar(new string(codigo));
    }

    /// <summary>O código só com os 12 caracteres, em maiúsculas; nulo se não tem o formato de um convite.</summary>
    public static string? Normalizar(string? digitado)
    {
        if (string.IsNullOrWhiteSpace(digitado)) return null;
        var limpo = new string([.. digitado.Where(c => !char.IsWhiteSpace(c) && c is not ('-' or '.' or '_')).Select(char.ToUpperInvariant)]);
        return limpo.Length == Tamanho && limpo.All(c => Alfabeto.Contains(c, StringComparison.Ordinal)) ? limpo : null;
    }

    /// <summary>"K7QM4XTR9PNC" → "K7QM-4XTR-9PNC".</summary>
    public static string Formatar(string normalizado) =>
        normalizado.Length == Tamanho ? $"{normalizado[..4]}-{normalizado[4..8]}-{normalizado[8..]}" : normalizado;

    /// <summary>O SHA-256 (hex minúsculo) do código normalizado: é o que vai para o banco.</summary>
    public static string Hash(string normalizado) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(normalizado)));

    /// <summary>Os 4 últimos caracteres, para o suporte reconhecer o convite na lista.</summary>
    public static string Final(string normalizado) => normalizado[^4..];

    public static SituacaoConvite Situacao(DateTimeOffset? revogadoEm, DateTimeOffset expiraEm, int usos, int usosMaximos, DateTimeOffset agora) =>
        revogadoEm is not null ? SituacaoConvite.Revogado
        : usos >= usosMaximos ? SituacaoConvite.Usado
        : expiraEm <= agora ? SituacaoConvite.Vencido
        : SituacaoConvite.Valendo;

    public static string Nome(this SituacaoConvite situacao) => situacao switch
    {
        SituacaoConvite.Valendo => "Valendo",
        SituacaoConvite.Usado => "Usado",
        SituacaoConvite.Vencido => "Vencido",
        _ => "Revogado",
    };
}

/// <summary>Quantos convites a pessoa pode ter ao mesmo tempo: o do perfil, sem limite ou um número só dela (o suporte decide).</summary>
public enum RegraDeConvites { Padrao, SemLimite, Limite }

/// <summary>Por que a pessoa não pode mandar mais um convite agora.</summary>
public enum RecusaNovoConvite { NaoConvida, SemFazenda, LimiteAtingido, MuitosHoje, EmailComConta, EmailJaConvidadoPorVoce, EmailJaConvidado }

/// <summary>Um convite como quem mandou vê na tela "Convidar fazendeiros" (o código não: só existe na hora de mandar).</summary>
public sealed class ConviteDaPessoa
{
    public long Id { get; init; }
    public string Email { get; init; } = "";
    public string? Para { get; init; }
    public Guid? FazendaId { get; init; }
    public string? FazendaNome { get; init; }
    public int Usos { get; init; }
    public int UsosMaximos { get; init; }
    public DateTimeOffset ExpiraEm { get; init; }
    public DateTimeOffset CriadoEm { get; init; }
    public DateTimeOffset? RevogadoEm { get; init; }
    public DateTimeOffset? EmailEnviadoEm { get; init; }
    /// <summary>Quem criou a conta com o convite e quando (nulos antes de alguém entrar).</summary>
    public string? EntrouNome { get; init; }
    public DateTimeOffset? EntrouEm { get; init; }

    public SituacaoConvite Situacao(DateTimeOffset agora) => RegrasConvite.Situacao(RevogadoEm, ExpiraEm, Usos, UsosMaximos, agora);
}

/// <summary>
/// Os convites que o produtor e o administrador mandam (migration 0112). Quem convida: o suporte (sem limite), o
/// administrador e o produtor dono de fazenda; o técnico, o agente de crédito e quem só é da equipe de outra fazenda não.
/// O limite conta os convites que ainda valem e os já aceitos: cancelar ou deixar vencer devolve a vaga. Mesmo sem
/// limite, um freio de <see cref="PorDia"/> convites em 24 horas segura o abuso.
/// </summary>
public static class LimiteDeConvites
{
    public const int Maximo = 1000;
    public const int PorDia = 20;

    /// <summary>O perfil do padrão (só o produtor e o administrador convidam); nulo para quem não convida.</summary>
    public static string? PerfilDoPadrao(Perfil perfil) => perfil switch
    {
        Perfil.Produtor => "produtor",
        Perfil.Admin => "admin",
        _ => null,
    };

    /// <summary>O limite que vale para a pessoa (nulo = sem limite): a regra dela, ou o padrão do perfil.</summary>
    public static int? Efetivo(RegraDeConvites regra, int? limiteDaPessoa, int? padraoDoPerfil) => regra switch
    {
        RegraDeConvites.SemLimite => null,
        RegraDeConvites.Limite => limiteDaPessoa,
        _ => padraoDoPerfil,
    };

    /// <summary>Quantos ainda cabem (nulo = sem limite).</summary>
    public static int? Restantes(int? limite, int ocupados) => limite is { } l ? Math.Max(0, l - ocupados) : null;

    /// <summary>
    /// O convite ocupa a vaga enquanto vale e depois de aceito; cancelado e vencido (sem ninguém ter entrado) devolvem.
    /// </summary>
    public static bool OcupaVaga(SituacaoConvite situacao) => situacao is SituacaoConvite.Valendo or SituacaoConvite.Usado;

    /// <summary>Reenviar: o que ainda vale (código novo, o antigo cancelado) e o que venceu sem ninguém entrar.</summary>
    public static bool PodeReenviar(SituacaoConvite situacao) => situacao is SituacaoConvite.Valendo or SituacaoConvite.Vencido;
}
