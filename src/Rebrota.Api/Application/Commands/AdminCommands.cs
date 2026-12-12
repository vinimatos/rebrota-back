using MediatR;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Shared;
using Rebrota.Core.Dominio;

namespace Rebrota.Api.Application.Commands;

/// <summary>Nova fazenda (o KML vem depois): nome, município, UF, o dono e a área da planta do técnico em tarefas (vazia usa a do desenho).</summary>
public sealed record CriarFazendaNaAdminCommand(string? Nome, string? Municipio, string? Uf, Guid? DonoId, string? Tarefas) : IRequest<BaseResult<AvisoDto>>;

/// <summary>Nova fazenda pelo número do CAR, para o produtor escolhido: já conferida (é o administrador quem cria).</summary>
public sealed record CriarFazendaPeloCarNaAdminCommand(string? Numero, string? Nome, Guid? DonoId) : IRequest<BaseResult<AvisoDto>>;

/// <summary>Novo acesso com senha temporária (troca no primeiro acesso).</summary>
public sealed record CriarAcessoCommand(string? Nome, string? Login, Perfil? Perfil, string? Senha) : IRequest<BaseResult<AvisoDto>>;

/// <summary>Redefinir a senha de um acesso (troca no próximo acesso; as sessões abertas se encerram).</summary>
public sealed record RedefinirSenhaCommand(Guid UsuarioId, string? Senha) : IRequest<BaseResult<AvisoDto>>;

/// <summary>Trocar o perfil de um acesso (as sessões abertas se encerram).</summary>
public sealed record TrocarPerfilCommand(Guid UsuarioId, Perfil? Perfil) : IRequest<BaseResult<AvisoDto>>;

/// <summary>Aprovar ou recusar um pedido de acesso.</summary>
public sealed record DecidirAcessoCommand(Guid UsuarioId, bool Aprovar) : IRequest<BaseResult<AvisoDto>>;

/// <summary>Desativar ou reativar um acesso.</summary>
public sealed record AtivarAcessoCommand(Guid UsuarioId, bool Ativo) : IRequest<BaseResult<AvisoDto>>;

/// <summary>"Processar agora": grava um pedido na fila do job.</summary>
public sealed record PedirProcessamentoCommand : IRequest<BaseResult<AvisoDto>>;

/// <summary>Os dados da fazenda: nome, município, UF, dono e a área da planta em tarefas.</summary>
public sealed record AlterarFazendaNaAdminCommand(Guid Id, string? Nome, string? Municipio, string? Uf, Guid? DonoId, string? Tarefas)
    : IRequest<BaseResult<AvisoDto>>;

/// <summary>O KML com o desenho da fazenda e das áreas (o conteúdo do arquivo; nulo sem arquivo).</summary>
public sealed record ImportarKmlCommand(Guid Id, byte[]? Kml) : IRequest<BaseResult<AvisoDto>>;

/// <summary>Uma área: nome, tipo, ativa, reserva legal e a área da planta em tarefas (vazia usa a do desenho).</summary>
public sealed record AlterarAreaNaAdminCommand(Guid Id, Guid AreaId, string? Nome, TipoArea? Tipo, bool Ativa, bool ReservaLegal, string? Tarefas)
    : IRequest<BaseResult<AvisoDto>>;

/// <summary>Conferir a fazenda que o produtor cadastrou pelo CAR.</summary>
public sealed record ConferirFazendaCommand(Guid Id) : IRequest<BaseResult<AvisoDto>>;

/// <summary>Aprovar a divisão de área feita pelo produtor.</summary>
public sealed record AprovarDivisaoCommand(Guid Id, Guid DivisaoId) : IRequest<BaseResult<AvisoDto>>;

/// <summary>Pôr um acesso já criado na equipe da fazenda, como gerente ou vaqueiro.</summary>
public sealed record PorNaEquipeCommand(Guid Id, Guid? UsuarioId, PapelEquipe? Papel) : IRequest<BaseResult<AvisoDto>>;

/// <summary>Tirar alguém da equipe.</summary>
public sealed record TirarDaEquipeNaAdminCommand(Guid Id, long MembroId) : IRequest<BaseResult<AvisoDto>>;

/// <summary>Um arquivo enviado: o nome (só para as mensagens e o reconhecimento das cenas brutas) e o conteúdo.</summary>
public sealed record ArquivoEnviado(string Nome, byte[] Conteudo);

/// <summary>
/// O resultado do script rodado localmente: o <c>serie_cenas.csv</c> e, juntos ou sozinhos, o <c>serie_mensal.csv</c>,
/// a chuva, a água das represas e os modelos. Cada arquivo é reconhecido pelo cabeçalho.
/// </summary>
public sealed record ImportarResultadoCommand(Guid Id, IReadOnlyList<ArquivoEnviado> Arquivos) : IRequest<BaseResult<AvisoDto>>;

/// <summary>Corrigir um alimento do catálogo: nome, classe, composição (como digitada), a fonte e se ainda está a validar.</summary>
public sealed record CorrigirAlimentoCommand(string Codigo, string? Nome, ClasseIngrediente? Classe, bool NaoUsual, string? Ms, string? Pb, string? Ndt,
    string? Fdn, string? Ee, string? Fonte, bool AValidar) : IRequest<BaseResult<AvisoDto>>;

/// <summary>Mudar um parâmetro do confinamento para todas as fazendas sem número próprio, com o motivo.</summary>
public sealed record MudarParametroConfinamentoCommand(string Chave, string? Valor, string? Motivo) : IRequest<BaseResult<AvisoDto>>;

/// <summary>Mudar um parâmetro do pasto e do rebanho para todas as fazendas, com o motivo, a fonte e a marca de provisório.</summary>
public sealed record MudarParametroPastoCommand(string Chave, string? Valor, string? Motivo, string? Fonte, bool Provisorio) : IRequest<BaseResult<AvisoDto>>;

/// <summary>Uma semana do formulário do modelo, como digitada.</summary>
public sealed record SemanaDigitada(string? Min, string? Max);

/// <summary>Cadastrar (<see cref="Id"/> nulo) ou corrigir um modelo do catálogo de protocolos.</summary>
public sealed record GravarModeloProtocoloCommand(long? Id, string? Nome, string? Fase, IReadOnlyList<string>? Para, string? ComoDar, string? Cuidados,
    string? AvisoRegiao, string? Fonte, string? FonteLink, bool AValidar, string? Nota, bool Publicado, string? Ordem, IReadOnlyList<SemanaDigitada>? Semanas)
    : IRequest<BaseResult<AvisoDto>>;

/// <summary>Criar (<see cref="Id"/> nulo) ou alterar uma nota do clima. As UFs como digitadas ("BA, PE"); vazio: todas.</summary>
public sealed record GravarNotaClimaCommand(long? Id, FenomenoClima? Fenomeno, string? Texto, string? Fonte, DateOnly? Inicio, DateOnly? Fim, string? Ufs)
    : IRequest<BaseResult<AvisoDto>>;

/// <summary>Encerrar hoje uma nota do clima: sai do painel e fica no histórico do período em que valeu.</summary>
public sealed record EncerrarNotaClimaCommand(long Id) : IRequest<BaseResult<AvisoDto>>;

/// <summary>Apagar uma nota do clima.</summary>
public sealed record ApagarNotaClimaCommand(long Id) : IRequest<BaseResult<AvisoDto>>;
