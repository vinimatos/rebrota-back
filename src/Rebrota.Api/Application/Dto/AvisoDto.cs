namespace Rebrota.Api.Application.Dto;

/// <summary>
/// A resposta de uma gravação: o aviso que o protótipo mostrava depois de gravar (título e o resto), se o envio já
/// tinha sido gravado (reenvio do celular sem sinal: não grava de novo) e, no cadastro novo, o título do bloco de
/// confirmação ("Represa cadastrada") e se o que vem a seguir é opcional ("Se quiser, complete:"). <see cref="Id"/>: o
/// que foi criado, quando cria. <see cref="Link"/>: o botão que o aviso trazia ("Ver a conta da água").
/// </summary>
public sealed record AvisoDto(string Titulo, string? Detalhe = null, bool JaRegistrado = false, string? Destaque = null,
    bool RestoOpcional = false, string? Id = null, LinkDoAvisoDto? Link = null);

/// <summary>Um link no aviso: o texto do botão e o endereço da tela no front.</summary>
public sealed record LinkDoAvisoDto(string Texto, string Endereco);
