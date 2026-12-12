using MediatR;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Shared;
using Rebrota.Core.Dominio;

namespace Rebrota.Api.Application.Queries;

/// <summary>Até quando a fazenda aguenta sem chuva: a resposta, as secas longas, o balanço de cada fonte e a memória da conta.</summary>
public sealed record AutonomiaQuery : IRequest<BaseResult<AutonomiaDto>>;

/// <summary>Quanto gado a comida aguenta até a data <paramref name="Ate"/> (nula: sem data, só o que dá hoje).</summary>
public sealed record LotacaoQuery(DateOnly? Ate) : IRequest<BaseResult<LotacaoDto>>;

/// <summary>
/// As premissas do simulador, com os mesmos nomes do endereço da tela no protótipo (e no front): <c>h</c> (dias de seca),
/// vender (<c>vLote</c>, <c>vAnimais</c>, <c>vArroba</c>, <c>vCabeca</c>), comprar (<c>cTipo</c>, <c>cNome</c>,
/// <c>cKg</c>, <c>cPreco</c>), mudar o trato (<c>tItem</c> = "lote|tipo|nome", <c>tKg</c>), segurar (<c>sLote</c>,
/// <c>sDias</c> 30 ou 60, <c>sArroba</c>), a data em que a chuva volta (<c>chuva</c>, no lugar de <c>h</c>), o carro-pipa
/// (<c>pFonte</c>, <c>pLitros</c>, <c>pViagens</c>, <c>pPreco</c>) e a porta de entrada (<c>foco</c> = "venda"). Os
/// números chegam como texto digitado.
/// </summary>
public sealed record PremissasDoSimulador(int? H = null, Guid? VLote = null, string? VAnimais = null, string? VArroba = null, string? VCabeca = null,
    TipoSuplemento? CTipo = null, string? CNome = null, string? CKg = null, string? CPreco = null, string? TItem = null, string? TKg = null,
    Guid? SLote = null, int? SDias = null, string? SArroba = null, DateOnly? Chuva = null, long? PFonte = null, string? PLitros = null,
    int? PViagens = null, string? PPreco = null, string? Foco = null);

/// <summary>O simulador "E se...": simular não grava nada.</summary>
public sealed record SimuladorQuery(PremissasDoSimulador Premissas) : IRequest<BaseResult<SimuladorDto>>;

/// <summary>O mercado do boi da fazenda: a arroba, a bolsa, os lotes de corte pelo preço de hoje e os avisos da pessoa.</summary>
public sealed record MercadoQuery : IRequest<BaseResult<MercadoDto>>;
