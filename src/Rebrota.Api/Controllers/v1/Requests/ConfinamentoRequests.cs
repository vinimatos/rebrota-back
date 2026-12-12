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

/// <summary>Uma engorda (ver <see cref="Application.Commands.EngordaCommand"/>); <c>partes</c>: id do alimento → parte na matéria seca.</summary>
public sealed record EngordaRequest(string? Nome, ModalidadeCiclo? Modalidade, CategoriaCotacao? Categoria, Guid? Lote, Guid? Curral, string? Cabecas,
    string? PesoEntrada, DateOnly? DataEntrada, string? Gmd, string? Objetivo, string? PesoAlvo, DateOnly? DataSaida, string? Praca, string? Consumo,
    string? Reposicao, string? Diaria, Dictionary<long, string?>? Partes, Guid? Envio, DateTimeOffset? Versao);

/// <summary>O preço da arroba oferecido ao produtor (como digitado) e o dia.</summary>
public sealed record PrecoOferecidoRequest(string? PrecoArroba, DateOnly? Data, Guid? Envio);

/// <summary>O que já foi feito na entrada do lote.</summary>
public sealed record EntradaDaEngordaRequest(List<ItemEntrada>? Feito);

/// <summary>Começar a engorda: o lote, o curral, o dia, o peso de entrada (como digitado) e o que já foi feito na entrada.</summary>
public sealed record ComecarEngordaRequest(Guid? Lote, Guid? Curral, DateOnly? Data, string? PesoEntrada, List<ItemEntrada>? Entrada);

/// <summary>O trato do dia (ver <see cref="Application.Commands.TratoCommand"/>); <c>kg</c>: id do alimento → quilos para o lote.</summary>
public sealed record TratoRequest(DateOnly? Data, int? Cocho, int? Fezes, string? Doentes, bool? Bebedouro, string? Sobra, Dictionary<long, string?>? Kg,
    Guid? Envio, DateTimeOffset? Versao);
