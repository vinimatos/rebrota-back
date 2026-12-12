using MediatR;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Shared;

namespace Rebrota.Api.Application.Commands;

/// <summary>
/// Criar meu acesso (sem login): o nome, o login (celular ou e-mail), a senha e o que a pessoa cria (<c>corte</c>,
/// <c>leite</c>, <c>ovinos</c>, <c>caprinos</c>). A conta nasce em análise e só entra depois que a área técnica aprovar.
/// </summary>
public sealed record PedirAcessoCommand(string? Nome, string? Login, string? Senha, string? Confirmar, IReadOnlyList<string>? Cria)
    : IRequest<BaseResult<AvisoDto>>;

/// <summary>
/// Buscar o imóvel no SICAR pelo número do CAR (<paramref name="Numero"/>) ou pela localização do celular (latitude e
/// longitude com ponto decimal, precisão em metros); com os dois, o GPS só aparece no mapa. Não grava nada.
/// </summary>
public sealed record BuscarCarCommand(string? Numero, string? Lat, string? Lon, string? Precisao, bool PeloGps) : IRequest<BaseResult<BuscaDoCarDto>>;

/// <summary>Cadastra a fazenda pelo CAR: busca de novo no SICAR (o desenho nunca vem do navegador) e cria a fazenda "a conferir".</summary>
public sealed record CadastrarFazendaPeloCarCommand(string? Numero, string? Nome) : IRequest<BaseResult<AvisoDto>>;
