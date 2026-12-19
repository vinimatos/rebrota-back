namespace Rebrota.Api.Application.Dto;

/// <summary>
/// A resposta de uma gravação: o aviso que o protótipo mostrava depois de gravar (título e o resto), se o envio já
/// tinha sido gravado (reenvio do celular sem sinal: não grava de novo) e, no cadastro novo, o título do bloco de
/// confirmação ("Represa cadastrada") e se o que vem a seguir é opcional ("Se quiser, complete:"). <see cref="Id"/>: o
/// que foi criado, quando cria. <see cref="Link"/>: o botão que o aviso trazia ("Ver a conta da água").
/// </summary>
public sealed record AvisoDto(string Titulo, string? Detalhe = null, bool JaRegistrado = false, string? Destaque = null,
    bool RestoOpcional = false, string? Id = null, LinkDoAvisoDto? Link = null)
{
    /// <summary>
    /// A cor do aviso, como o <c>TempData.Avisar</c> do monólito dava: <see cref="TipoDoAviso.Sucesso"/> (verde),
    /// <see cref="TipoDoAviso.Aviso"/> (amarelo) ou <see cref="TipoDoAviso.Info"/> (azul). Sem dizer: azul quando já
    /// estava registrado, verde no resto. O front pinta por aqui, sem reconhecer o título.
    /// </summary>
    public string Tipo { get; init; } = JaRegistrado ? TipoDoAviso.Info : TipoDoAviso.Sucesso;
}

/// <summary>Os valores de <see cref="AvisoDto.Tipo"/>.</summary>
public static class TipoDoAviso
{
    public const string Sucesso = "sucesso";
    public const string Aviso = "aviso";
    public const string Info = "info";
}

/// <summary>Um link no aviso: o texto do botão e o endereço da tela no front.</summary>
public sealed record LinkDoAvisoDto(string Texto, string Endereco);
