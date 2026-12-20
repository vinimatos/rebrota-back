using MediatR;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Shared;
using Rebrota.Core.Dominio;

namespace Rebrota.Api.Application.Commands;

/// <summary>Um tipo de "O que ele come" como veio da tela (os números como digitados): por animal ou pelo lote todo.</summary>
public sealed record ItemRacao(TipoSuplemento Tipo, bool Marcado, string? Nome, string? Kg, string? Preco, long? ProtocoloId, bool PeloLote = false,
    string? Quantidade = null, string? KgSaco = null, bool? TemUreia = null);

/// <summary>
/// Começa o que o lote come (vários tipos de uma vez), troca um registro em uso (<c>Trocar</c>: o antigo encerra na mesma
/// data) ou corrige o que foi digitado errado (<c>Corrigir</c>: mesmo tipo; sem <c>Desde</c>, a mesma data de início).
/// <c>Envio</c>: o reenvio não grava de novo.
/// </summary>
public sealed record RacaoCommand(Guid LoteId, IReadOnlyList<ItemRacao> Itens, DateOnly? Desde, Guid? Envio, long? Trocar, long? Corrigir)
    : IRequest<BaseResult<AvisoDto>>;

/// <summary>Dá a nota do corpo do lote (a nota como o botão manda, "2.5"; os animais como digitados).</summary>
public sealed record EscoreCommand(Guid LoteId, string? Nota, DateOnly? Data, string? Animais, string? Observacao, Guid? Envio)
    : IRequest<BaseResult<AvisoDto>>;

/// <summary>Onde o lote bebe hoje (uma ou mais águas) e a reserva, nos valores de <see cref="FonteDoLote.Valor"/>.</summary>
public sealed record AguaDoLoteCommand(Guid LoteId, IReadOnlyList<string> Fontes, string? Reserva) : IRequest<BaseResult<AvisoDto>>;

/// <summary>Quantos animais em cada nota da cor do olho (1 a 5, como digitados), o dia e uma observação.</summary>
public sealed record FamachaCommand(Guid LoteId, IReadOnlyList<string?> Notas, DateOnly? Data, string? Observacao, Guid? Envio)
    : IRequest<BaseResult<AvisoDto>>;

/// <summary>Tira do histórico a conferência da cor do olho lançada por engano (fica guardada).</summary>
public sealed record TirarFamachaCommand(Guid LoteId, long ConferenciaId) : IRequest<BaseResult<AvisoDto>>;

/// <summary>Grava a raça, a fase das fêmeas e o descarte do lote (números como digitados; em branco, não informado).</summary>
public sealed record DetalheDoLoteCommand(Guid LoteId, string? Raca, string? Prenhes, string? Paridas, string? Vazias, string? Improdutivos,
    string? PesoAbate) : IRequest<BaseResult<AvisoDto>>;

/// <summary>Cadastra um animal do lote pelo brinco (funciona sem sinal: <c>Envio</c>).</summary>
public sealed record CadastrarAnimalCommand(Guid LoteId, string? Brinco, SexoAnimal? Sexo, string? Raca, DateOnly? Nascimento, Guid? Envio)
    : IRequest<BaseResult<AvisoDto>>;

/// <summary>A média dos animais pesados no dia vira a pesagem do lote.</summary>
public sealed record MediaDosAnimaisCommand(Guid LoteId, DateOnly Dia) : IRequest<BaseResult<AvisoDto>>;

/// <summary>
/// A resposta de um toque sobre a comida do lote (<see cref="Rebrota.Core.Servicos.ServicoComidaDoLote.Respostas"/>):
/// <c>igual</c> (come o mesmo <c>SuplementoId</c> de outro lote, desde hoje), <c>soPasto</c>, <c>trocar</c> (quando a
/// comida <c>DepoisDe</c> acabar, passa para o <c>SuplementoId</c> de outro lote), <c>naoTrocar</c>, <c>acabou</c> (a troca
/// <c>TrocaId</c> foi feita hoje) ou <c>aindaNao</c> (perguntar de novo em alguns dias).
/// </summary>
public sealed record RespostaDaComidaCommand(Guid LoteId, string? Resposta, long? SuplementoId, long? DepoisDe, long? TrocaId)
    : IRequest<BaseResult<AvisoDto>>;
