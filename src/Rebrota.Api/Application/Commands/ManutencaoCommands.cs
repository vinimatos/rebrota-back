using MediatR;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Shared;
using Rebrota.Core.Dominio;

namespace Rebrota.Api.Application.Commands;

/// <summary>
/// Cadastra uma estrutura: o que é, o nome, o pasto e o ponto (opcionais), quantos são e as medidas do tipo e, para quem
/// vê dinheiro, quanto custou a compra (vira a despesa ligada a ela; a despesa parecida pergunta "ligar" ou "nova").
/// </summary>
public sealed record NovaEstruturaCommand(TipoEstrutura? Tipo, string? Nome, Guid? Area, double? Latitude, double? Longitude, string? Quantidade,
    string? Comprimento, string? Litros, string? Extensao, string? Compra, DateOnly? CompraDia, long? Parecida, string? EscolhaCompra, Guid? Envio)
    : IRequest<BaseResult<AvisoDto>>;

/// <summary>Registra um problema, reparo ou revisão, com foto e custo opcionais (o custo já lançado nas despesas pede <see cref="OutroGasto"/>).</summary>
public sealed record OcorrenciaCommand(long Estrutura, TipoOcorrencia? Tipo, string? Descricao, string? Custo, DateOnly? Data, DateOnly? ProximaRevisao,
    string? Afetados, bool OutroGasto, Guid? Envio, FotoEnviada? Foto) : IRequest<BaseResult<AvisoDto>>;

/// <summary>A água da fonte: quanto cabe, o nível de hoje (com o <see cref="Envio"/>), o fundo e os lotes que bebem nela.</summary>
public sealed record AguaDaFonteCommand(long Estrutura, string? Capacidade, int? Nivel, int? Fundo, DateOnly? DataNivel, MetodoMedicao? Metodo,
    IReadOnlyList<Guid>? Lotes, Guid? Envio) : IRequest<BaseResult<AvisoDto>>;

/// <summary>
/// O carro-pipa que encheu a cisterna ou a caixa d'água: o dia, os litros (como a pessoa digitou), o valor (só quem vê
/// dinheiro; o já lançado nas despesas pede <see cref="OutroGasto"/>) e como ela ficou depois (opcional, vira medição).
/// </summary>
public sealed record CarroPipaCommand(long Estrutura, DateOnly? Data, string? Litros, string? Valor, int? Nivel, bool OutroGasto, Guid? Envio)
    : IRequest<BaseResult<AvisoDto>>;

/// <summary>Exclui o carro-pipa lançado por engano (sai das contas e fica guardado).</summary>
public sealed record ExcluirCarroPipaCommand(long Estrutura, long CarroPipa) : IRequest<BaseResult<AvisoDto>>;

/// <summary>Corrige quantos são e as medidas.</summary>
public sealed record MedidasDaEstruturaCommand(long Estrutura, string? Quantidade, string? Comprimento, string? Litros, string? Extensao)
    : IRequest<BaseResult<AvisoDto>>;

/// <summary>Leva parte (ou todo) o grupo para outro pasto: <see cref="Destino"/> "g{número}" (juntar) ou "p{pasto}" (começar um grupo).</summary>
public sealed record LevarEstruturaCommand(long Estrutura, string? Quantos, string? Destino, string? NomeNovo, DateOnly? Dia, Guid? Envio)
    : IRequest<BaseResult<AvisoDto>>;

/// <summary>Exclui um registro da estrutura (sai das contas e fica guardado).</summary>
public sealed record ExcluirOcorrenciaCommand(long Estrutura, long Ocorrencia) : IRequest<BaseResult<AvisoDto>>;

/// <summary>Tira a estrutura da lista (o histórico fica guardado).</summary>
public sealed record TirarEstruturaCommand(long Estrutura) : IRequest<BaseResult<AvisoDto>>;

/// <summary>Cadastra (<see cref="Equipamento"/> nulo) ou corrige um equipamento da fazenda.</summary>
public sealed record EquipamentoCommand(long? Equipamento, string? Nome, TipoEquipamento? Tipo, Combustivel? Combustivel, string? Consumo)
    : IRequest<BaseResult<AvisoDto>>;

/// <summary>Tira o equipamento da lista ou o põe de volta.</summary>
public sealed record EquipamentoNaListaCommand(long Equipamento, bool Ativo) : IRequest<BaseResult<AvisoDto>>;
