namespace Rebrota.Api.Application.Dto;

/// <summary>
/// Quem entrou. <see cref="Papeis"/>: Produtor, Admin, Tecnico, Credito e Suporte (o front decide o menu por eles).
/// <see cref="PerguntarCria"/>: produtor com conta de antes da pergunta "O que você cria?", que ainda não respondeu; o
/// front pergunta logo depois de entrar (<c>GET/POST conta/criacao</c>), e "Responder depois" pergunta no próximo login.
/// <see cref="TermoPendente"/>: a versão do termo de uso que a pessoa ainda não aceitou (nula sem termo em vigor ou já
/// aceito); até aceitar, as outras rotas respondem 403 e o front leva para <c>conta/termo</c>.
/// </summary>
public sealed record UsuarioDto(
    Guid Id,
    string Nome,
    string Login,
    IReadOnlyList<string> Papeis,
    bool TrocarSenha,
    bool Notificacoes,
    bool PerguntarCria,
    string? TermoPendente);

/// <summary>
/// Resposta do login e da renovação. O <see cref="TokenAcesso"/> vai no cabeçalho <c>Authorization: Bearer</c>; o
/// <see cref="TokenRenovacao"/> fica guardado no aparelho (no app, no armazenamento seguro) e só vai para
/// <c>/auth/renovar</c> e <c>/auth/sair</c>. Cada renovação devolve um token de renovação novo: o antigo não vale mais.
/// </summary>
public sealed record SessaoDto(
    string TokenAcesso,
    DateTimeOffset AcessoExpiraEm,
    string TokenRenovacao,
    DateTimeOffset RenovacaoExpiraEm,
    UsuarioDto Usuario);

/// <summary>
/// A etapa do código, quando a entrada pede (quem tem e-mail, fora de um aparelho lembrado). <see cref="TokenVerificacao"/>
/// vai para <c>/auth/verificar</c> e <c>/auth/reenviar</c> (vale 10 minutos); <see cref="Email"/> já vem mascarado.
/// <see cref="PodeSeguirSemCodigo"/>: o e-mail ainda não foi confirmado (pode estar errado), então dá para entrar sem o
/// código e corrigir em Minha conta. <see cref="PodeLembrarAparelho"/>: falso para o suporte, que sempre recebe o código
/// (o front não oferece "não pedir neste aparelho").
/// </summary>
public sealed record VerificacaoDto(
    string TokenVerificacao,
    string Email,
    string Mensagem,
    int SegundosParaReenviar,
    bool PodeSeguirSemCodigo,
    int DiasAparelho,
    int MinutosCodigo,
    bool PodeLembrarAparelho = true);

/// <summary>
/// Resposta de <c>/auth/entrar</c> e <c>/auth/verificar</c>: a sessão, ou a etapa do código (<see cref="Verificacao"/>)
/// quando ainda falta o código. <see cref="TokenAparelho"/>: o aparelho foi lembrado; o front web não precisa dele (vai
/// num cookie HttpOnly), o app guarda no cofre e manda no próximo <c>/auth/entrar</c>.
/// </summary>
public sealed record EntradaDto(SessaoDto? Sessao, VerificacaoDto? Verificacao, string? TokenAparelho = null, DateTimeOffset? AparelhoExpiraEm = null);

/// <summary>Uma criação para marcar nas preferências (o código do banco e o nome).</summary>
public sealed record CriacaoParaMarcarDto(string Codigo, string Nome);

/// <summary>
/// Minha conta: as preferências gravadas no banco para valer em todos os aparelhos (avisos do app e o que cria: nada
/// marcado mostra todos os modelos de protocolo e orientações no Manejo), e o e-mail da conta (nulo: entra só com a
/// senha) com se já foi confirmado por um código. O tema escuro não passa pela API: fica no aparelho (front).
/// </summary>
public sealed record PreferenciasDto(string Nome, string Login, bool Notificacoes, IReadOnlyList<string> Cria,
    IReadOnlyList<CriacaoParaMarcarDto> Criacoes, string? Email = null, bool EmailConfirmado = false);

/// <summary>O termo de uso e privacidade em vigor: a versão, o link para o texto e se a pessoa já aceitou.</summary>
public sealed record TermoDto(string Versao, string? Link, bool Aceito);

/// <summary>
/// "O que você cria?" depois de entrar (o <c>Conta/Criacao</c> do protótipo): as frases da tela, as criações para marcar
/// e as já marcadas (vazio: ainda não respondeu).
/// </summary>
public sealed record PerguntaCriaDto(string Titulo, string Texto, string Salvar, string Depois, string Rotulo, string Ajuda,
    IReadOnlyList<CriacaoParaMarcarDto> Criacoes, IReadOnlyList<string> Cria);
