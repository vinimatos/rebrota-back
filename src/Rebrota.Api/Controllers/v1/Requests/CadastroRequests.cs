namespace Rebrota.Api.Controllers.v1.Requests;

/// <summary>Criar meu acesso: o código do convite, nome, login (o e-mail), senha, a confirmação e o que a pessoa cria.</summary>
public sealed record PedirAcessoRequest(string? Nome, string? Login, string? Senha, string? Confirmar, List<string>? Cria, string? Convite);

/// <summary>Conferir o código do convite antes de preencher o resto.</summary>
public sealed record ConferirConviteRequest(string? Codigo);

/// <summary>Buscar pelo número do CAR; o ponto do GPS (opcional) só aparece no mapa da prévia.</summary>
public sealed record BuscarCarRequest(string? Numero, string? Lat, string? Lon, string? Precisao);

/// <summary>Achar o CAR pelo lugar onde o produtor está: latitude e longitude com ponto decimal e a precisão em metros.</summary>
public sealed record GpsRequest(string? Lat, string? Lon, string? Precisao);

/// <summary>Cadastrar a fazenda: o número do CAR e o nome que ela vai ter no Rebrota.</summary>
public sealed record CadastrarFazendaRequest(string? Numero, string? Nome);
