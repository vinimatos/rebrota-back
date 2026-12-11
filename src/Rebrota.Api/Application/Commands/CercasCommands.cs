using MediatR;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Shared;

namespace Rebrota.Api.Application.Commands;

/// <summary>"Terminar cerca" em "Separar pastos": corta sem gravar e devolve as duas partes para conferir.</summary>
public sealed record PreverDivisaoCommand(Guid AreaId, Guid? Refazer, string? Linha) : IRequest<BaseResult<PreviaDivisaoDto>>;

/// <summary>"Salvar": confere tudo de novo e grava a divisão (lote → parte 1 ou 2).</summary>
public sealed record DividirAreaCommand(Guid AreaId, Guid? Refazer, string? Linha, string? NomeA, string? NomeB,
    IReadOnlyDictionary<Guid, int> ParteDoLote) : IRequest<BaseResult<AvisoDto>>;

/// <summary>A cerca começada, guardada enquanto se marca (sem pontos: apaga, "Recomeçar").</summary>
public sealed record GuardarRascunhoCommand(Guid AreaId, string? Linha) : IRequest<BaseResult<AvisoDto>>;

/// <summary>"Terminar cerca" que o celular barrou (e por quê). <c>Tela</c>: dividir ou mudar.</summary>
public sealed record RegistrarTentativaCommand(string Tela, Guid? AreaId, string? Motivo) : IRequest<BaseResult<AvisoDto>>;

/// <summary>"Desfazer divisão": a área volta a ser uma só e os lotes das partes voltam para ela.</summary>
public sealed record DesfazerDivisaoCommand(Guid DivisaoId) : IRequest<BaseResult<AvisoDto>>;

/// <summary>"Ver como fica" em "Tirar cerca": junta sem gravar.</summary>
public sealed record PreverJuncaoCommand(IReadOnlyList<Guid> Areas, string? Cerca) : IRequest<BaseResult<PreviaJuncaoDto>>;

/// <summary>"Tirar a cerca": confere de novo e grava o pasto junto.</summary>
public sealed record JuntarPastosCommand(IReadOnlyList<Guid> Areas, string? Cerca, string? Nome) : IRequest<BaseResult<AvisoDto>>;

/// <summary>"Mudar esta cerca": a cerca de hoje entre os dois, pronta para arrastar (<c>Linha</c>: a que já estava sendo marcada).</summary>
public sealed record MarcarMudancaCommand(IReadOnlyList<Guid> Areas, string? Cerca, string? Linha) : IRequest<BaseResult<MarcarMudancaDto>>;

/// <summary>"Terminar cerca" em "Mudar cerca de lugar": corta sem gravar e devolve os dois pastos com o tamanho novo.</summary>
public sealed record PreverMudancaCommand(IReadOnlyList<Guid> Areas, string? Cerca, string? Linha) : IRequest<BaseResult<PreviaMudancaDto>>;

/// <summary>"Salvar a cerca nova".</summary>
public sealed record MudarCercaCommand(IReadOnlyList<Guid> Areas, string? Cerca, string? Linha, string? NomeA, string? NomeB)
    : IRequest<BaseResult<AvisoDto>>;
