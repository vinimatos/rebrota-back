using Rebrota.Core.Dominio;

namespace Rebrota.Api.Controllers.v1.Requests;

/// <summary>Um curral (ver <see cref="Application.Commands.CurralCommand"/>): medidas em metros como digitadas, a fonte de água e o ponto opcional.</summary>
public sealed record CurralRequest(string? Nome, string? Comprimento, string? Largura, string? Cocho, bool CochoDoisLados, string? SombraComprimento,
    string? SombraLargura, string? Agua, string? Latitude, string? Longitude, Guid? Envio, DateTimeOffset? Versao);

/// <summary>O valor novo de um número do confinamento (como digitado) e o motivo.</summary>
public sealed record NumeroDoConfinamentoRequest(string? Valor, string? Motivo);

/// <summary>"Adicionar da lista": o código do alimento no catálogo.</summary>
public sealed record AdicionarAlimentoRequest(string? Codigo, Guid? Envio);

/// <summary>Um alimento (ver <see cref="Application.Commands.AlimentoCommand"/>).</summary>
public sealed record AlimentoRequest(string? Nome, ClasseIngrediente? Classe, bool NaoUsual, string? Ms, string? Pb, string? Ndt, string? Fdn, string? Ee,
    string? Laudo, string? Produto, Guid? Envio, DateTimeOffset? Versao);

/// <summary>O preço do quilo de um alimento (como digitado) e o dia.</summary>
public sealed record PrecoDoAlimentoRequest(string? PrecoKg, DateOnly? Data, Guid? Envio);
