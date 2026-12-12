namespace Rebrota.Api.Application.Dto;

/// <summary>
/// Quem entrou. <see cref="Papeis"/>: Produtor, Admin, Tecnico, Credito e Suporte (o front decide o menu por eles).
/// <see cref="PerguntarCria"/>: produtor com conta de antes da pergunta "O que você cria?", que ainda não respondeu; o
/// front pergunta logo depois de entrar (<c>GET/POST conta/criacao</c>), e "Responder depois" pergunta no próximo login.
/// </summary>
public sealed record UsuarioDto(
    Guid Id,
    string Nome,
    string Login,
    IReadOnlyList<string> Papeis,
    bool TrocarSenha,
    bool TemaEscuro,
    bool Notificacoes,
    bool PerguntarCria);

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

/// <summary>Uma criação para marcar nas preferências (o código do banco e o nome).</summary>
public sealed record CriacaoParaMarcarDto(string Codigo, string Nome);

/// <summary>
/// Minha conta: as preferências gravadas no banco para valer em todos os aparelhos (tema escuro, avisos do app e o que
/// cria: nada marcado mostra todos os modelos de protocolo e orientações no Manejo).
/// </summary>
public sealed record PreferenciasDto(string Nome, string Login, bool TemaEscuro, bool Notificacoes, IReadOnlyList<string> Cria,
    IReadOnlyList<CriacaoParaMarcarDto> Criacoes);

/// <summary>O termo de uso e privacidade em vigor: a versão, o link para o texto e se a pessoa já aceitou.</summary>
public sealed record TermoDto(string Versao, string? Link, bool Aceito);

/// <summary>
/// "O que você cria?" depois de entrar (o <c>Conta/Criacao</c> do protótipo): as frases da tela, as criações para marcar
/// e as já marcadas (vazio: ainda não respondeu).
/// </summary>
public sealed record PerguntaCriaDto(string Titulo, string Texto, string Salvar, string Depois, string Rotulo, string Ajuda,
    IReadOnlyList<CriacaoParaMarcarDto> Criacoes, IReadOnlyList<string> Cria);
