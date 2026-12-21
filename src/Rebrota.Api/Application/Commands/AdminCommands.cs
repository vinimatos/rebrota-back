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

/// <summary>Lançar uma cotação de outra fonte (os números como digitados). Com <see cref="Envio"/>, o reenvio não grava de novo.</summary>
public sealed record LancarCotacaoCommand(CategoriaCotacao? Categoria, UnidadeCotacao? Unidade, string? PesoReferenciaKg, string? Praca, string? Uf, DateOnly? Data,
    string? Preco, string? Fonte, string? Url, Guid? Envio) : IRequest<BaseResult<AvisoDto>>;

/// <summary>Gravar (ou corrigir) o ponto de uma praça, colado do mapa: "latitude, longitude". A praça pela chave "UF|praça".</summary>
public sealed record GravarPontoDaPracaCommand(string? Praca, string? Ponto) : IRequest<BaseResult<AvisoDto>>;

/// <summary>Excluir a cotação lançada por engano: sai das contas e fica no histórico.</summary>
public sealed record ExcluirCotacaoCommand(long Id) : IRequest<BaseResult<AvisoDto>>;

/// <summary>"Buscar agora" numa fonte automática (<c>seagri</c>, <c>bolsa</c> ou <c>agrodoc</c>).</summary>
public sealed record BuscarCotacoesAgoraCommand(string Fonte) : IRequest<BaseResult<AvisoDto>>;

/// <summary>
/// "Ler de prints" do "Lançar o dia": lê os prints de uma tabela de cotação e devolve o formulário preenchido para
/// conferir. Não grava nada.
/// </summary>
public sealed record LerPrintsDoDiaCommand(CategoriaCotacao? Categoria, IReadOnlyList<ArquivoEnviado> Arquivos) : IRequest<BaseResult<CotacoesDoDiaDto>>;

/// <summary>
/// "Mandar o arquivo" do "Lançar o dia": o JSON das cotações do dia, como o job gera. Grava na hora as praças com preço e
/// devolve só as que vieram repetidas com preços diferentes, para escolher. A fonte é a do formulário (vazia: Agrolink).
/// </summary>
public sealed record LancarArquivoDoDiaCommand(CategoriaCotacao? Categoria, string? Fonte, ArquivoEnviado? Arquivo) : IRequest<BaseResult<CotacoesDoDiaDto>>;

/// <summary>Uma praça do "Lançar o dia", como digitada.</summary>
public sealed record LinhaDoDiaDigitada(string? Praca, string? Uf, string? Preco, bool Lancar);

/// <summary>"Lançar o dia": as praças marcadas, com o mesmo dia e a mesma fonte, preço por arroba. Cada praça leva o seu envio, derivado de <see cref="Envio"/>.</summary>
public sealed record LancarDiaCommand(CategoriaCotacao? Categoria, DateOnly? Data, string? Fonte, string? Endereco, Guid? Envio, IReadOnlyList<LinhaDoDiaDigitada>? Linhas)
    : IRequest<BaseResult<AvisoDto>>;
