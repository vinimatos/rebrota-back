using MediatR;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Shared;

namespace Rebrota.Api.Application.Commands;

/// <summary>
/// Criar meu acesso (sem login): o código do convite, o nome, o login (o e-mail), a senha e o que a pessoa cria
/// (<c>corte</c>, <c>leite</c>, <c>ovinos</c>, <c>caprinos</c>). Só com convite válido; a conta já nasce aprovada.
/// </summary>
public sealed record PedirAcessoCommand(string? Nome, string? Login, string? Senha, string? Confirmar, IReadOnlyList<string>? Cria, string? Convite)
    : IRequest<BaseResult<AvisoDto>>;

/// <summary>Conferir o código do convite (sem login e sem gastar o uso), para a tela liberar o resto do cadastro.</summary>
public sealed record ConferirConviteCommand(string? Codigo) : IRequest<BaseResult<ConviteDoCadastroDto>>;

/// <summary>
/// Buscar o imóvel no SICAR pelo número do CAR (<paramref name="Numero"/>) ou pela localização do celular (latitude e
/// longitude com ponto decimal, precisão em metros); com os dois, o GPS só aparece no mapa. Não grava nada.
/// </summary>
public sealed record BuscarCarCommand(string? Numero, string? Lat, string? Lon, string? Precisao, bool PeloGps) : IRequest<BaseResult<BuscaDoCarDto>>;

/// <summary>Cadastra a fazenda pelo CAR: busca de novo no SICAR (o desenho nunca vem do navegador) e cria a fazenda "a conferir".</summary>
public sealed record CadastrarFazendaPeloCarCommand(string? Numero, string? Nome) : IRequest<BaseResult<AvisoDto>>;
