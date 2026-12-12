using MediatR;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Shared;
using Rebrota.Core.Dominio;

namespace Rebrota.Api.Application.Commands;

/// <summary>
/// Cadastra (<paramref name="CurralId"/> nulo, com <c>envio</c>) ou corrige um curral (com a <c>versao</c>: 409 se outra
/// pessoa corrigiu). Medidas em metros como digitadas; a água é o valor da fonte ("r:{represa}" ou "e:{estrutura}"); o
/// ponto é opcional, em graus.
/// </summary>
public sealed record CurralCommand(Guid? CurralId, string? Nome, string? Comprimento, string? Largura, string? Cocho, bool CochoDoisLados,
    string? SombraComprimento, string? SombraLargura, string? Agua, string? Latitude, string? Longitude, Guid? Envio, DateTimeOffset? Versao)
    : IRequest<BaseResult<AvisoDto>>;

/// <summary>Exclui um curral (sai das telas, fica guardado); com gado dentro responde 409.</summary>
public sealed record ExcluirCurralCommand(Guid CurralId) : IRequest<BaseResult<AvisoDto>>;

/// <summary>Muda um número do confinamento só nesta fazenda, com o motivo (fica no histórico).</summary>
public sealed record MudarNumeroDoConfinamentoCommand(string Chave, string? Valor, string? Motivo) : IRequest<BaseResult<AvisoDto>>;

/// <summary>Solta a fazenda: o número volta a seguir o do sistema.</summary>
public sealed record VoltarNumeroDoConfinamentoCommand(string Chave) : IRequest<BaseResult<AvisoDto>>;

/// <summary>"Adicionar da lista": copia um alimento do catálogo, com a composição da tabela.</summary>
public sealed record AdicionarAlimentoCommand(string? Codigo, Guid? Envio) : IRequest<BaseResult<AvisoDto>>;

/// <summary>
/// Cadastra (<paramref name="AlimentoId"/> nulo, com <c>envio</c>) ou corrige um alimento (com a <c>versao</c>): a
/// composição em % como digitada, o laudo e o produto do estoque ("tipo|nome", de onde vem o preço da compra).
/// </summary>
public sealed record AlimentoCommand(long? AlimentoId, string? Nome, ClasseIngrediente? Classe, bool NaoUsual, string? Ms, string? Pb, string? Ndt,
    string? Fdn, string? Ee, string? Laudo, string? Produto, Guid? Envio, DateTimeOffset? Versao) : IRequest<BaseResult<AvisoDto>>;

/// <summary>Exclui um alimento (sai das contas, fica guardado); em uso numa engorda responde 409.</summary>
public sealed record ExcluirAlimentoCommand(long AlimentoId) : IRequest<BaseResult<AvisoDto>>;

/// <summary>Grava o preço do quilo do alimento (como chega) num dia (o preço não se corrige: grava-se outro).</summary>
public sealed record PrecoDoAlimentoCommand(long AlimentoId, string? PrecoKg, DateOnly? Data, Guid? Envio) : IRequest<BaseResult<AvisoDto>>;

/// <summary>Exclui um preço informado errado (sai da conta, fica guardado).</summary>
public sealed record ExcluirPrecoDoAlimentoCommand(long AlimentoId, long PrecoId) : IRequest<BaseResult<AvisoDto>>;
