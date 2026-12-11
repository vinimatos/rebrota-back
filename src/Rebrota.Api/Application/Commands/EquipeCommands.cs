using MediatR;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Shared;
using Rebrota.Core.Dominio;

namespace Rebrota.Api.Application.Commands;

/// <summary>Põe uma pessoa na equipe; sem acesso ao Rebrota, cria um com senha temporária.</summary>
public sealed record AdicionarNaEquipeCommand(string? Nome, string? Login, PapelEquipe? Papel) : IRequest<BaseResult<MembroNovoDto>>;

/// <summary>Tira a pessoa da equipe (o que ela lançou fica, com ela como autora).</summary>
public sealed record RemoverDaEquipeCommand(long MembroId) : IRequest<BaseResult<AvisoDto>>;

/// <summary>Confirma que os pastos do mapa estão certos (primeiro passo).</summary>
public sealed record ConfirmarPastosCommand : IRequest<BaseResult<AvisoDto>>;

/// <summary>"Não uso isso" (só nos passos que a regra deixa), "fazer depois" (só no que falta) ou volta a mostrar o passo.</summary>
public sealed record MarcarPassoCommand(string Passo, MarcaDoPasso Marca) : IRequest<BaseResult<AvisoDto>>;

public enum MarcaDoPasso { NaoUso, Depois, Voltar }
