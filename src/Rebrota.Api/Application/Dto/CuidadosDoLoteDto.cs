using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Api.Application.Dto;

/// <summary>
/// Um produto do estoque daquele tipo, para ligar o que o lote come à compra (o mesmo tipo e o mesmo nome): o nome (nulo:
/// o produto sem nome, que vale o tipo), o nome na tela, o preço do kg da compra mais recente (nulo: sem compra com valor)
/// e o que deve ter hoje ("1.200 kg").
/// </summary>
/// <param name="KgSaco">O peso do saco da compra mais recente em sacos (nulo: comprado em kg), para já preencher.</param>
public sealed record ProdutoDoEstoqueNaRacaoDto(string? Nome, string NomeNaTela, decimal? Preco, string Saldo, decimal? KgSaco);

/// <summary>
/// Um tipo de "O que ele come" (sal mineral, proteinado, silagem...): se o lote já come (não entra de novo; para mudar,
/// é trocar), a referência de campo (não é recomendação do app) e os produtos do estoque. No "Outro", cada insumo é um
/// item: <c>JaEmUso</c> é sempre falso e <c>EmUso</c> traz os nomes que o lote já come (esses não entram de novo).
/// </summary>
public sealed record TipoDeRacaoDto(TipoSuplemento Tipo, string Nome, bool JaEmUso, string? Referencia, IReadOnlyList<ProdutoDoEstoqueNaRacaoDto> DoEstoque,
    IReadOnlyList<string> EmUso);

/// <summary>
/// Um item como vem preenchido na correção (os números como o produtor digita: "1,5"), do jeito que foi informado: por
/// animal (<c>Kg</c>) ou pelo lote todo (<c>Quantidade</c>, em sacos quando há <c>KgSaco</c>), e a resposta de "Tem ureia na
/// mistura?" (nula: "não sei").
/// </summary>
public sealed record ItemDaRacaoDto(TipoSuplemento Tipo, string? Nome, string Kg, string? Preco, long? ProtocoloId, bool PeloLote, string? Quantidade,
    string? KgSaco, bool? TemUreia);

/// <summary>Um protocolo de adaptação da fazenda, para escolher em cada item (opcional).</summary>
public sealed record ProtocoloNaEscolhaDto(long Id, string Nome, FaseProtocolo Fase, string FaseNome);

/// <summary>
/// "O que ele come": os tipos (um por tipo, na ordem de sempre; ao corrigir, só o do registro), desde quando (hoje, ou o
/// início do registro corrigido), o registro em troca ou em correção e os protocolos. <c>Animais</c> e <c>Categoria</c>:
/// o tamanho do lote, para a tela mostrar quanto dá por animal quando a pessoa informa pelo lote todo. <c>Insumos</c>: os
/// nomes para sugerir no "Outro" (os da fazenda primeiro). <c>Ureia</c>: o cuidado e o limite, para quando o insumo é ureia.
/// </summary>
public sealed record RacaoDto(string Lote, DateOnly Hoje, DateOnly Desde, Suplemento? Trocando, Suplemento? Corrigindo, ItemDaRacaoDto? Preenchido,
    IReadOnlyList<TipoDeRacaoDto> Tipos, IReadOnlyList<ProtocoloNaEscolhaDto> Protocolos, string NotaReferencia, int Animais, CategoriaLote Categoria,
    IReadOnlyList<string> Insumos, CuidadoUreia Ureia);

/// <summary>A nota do corpo: as notas (1 a 5, de meia em meia, com o que cada uma quer dizer), quantos o lote tem e hoje.</summary>
public sealed record EscoreDto(string Lote, int Quantidade, DateOnly Hoje, IReadOnlyList<OpcaoEscore> Opcoes);

/// <summary>Uma água da fazenda para escolher: o valor (<c>r:{id}</c> represa, <c>e:{id}</c> fonte da manutenção), o nome e o tipo.</summary>
public sealed record FonteNaEscolhaDto(string Valor, string Nome, string Tipo);

/// <summary>
/// A água do lote: as águas da fazenda, onde ele bebe hoje (uma ou mais) e a reserva (<c>nenhuma</c> quando não tem). O
/// cadastro de represa por esta tela volta com <c>nova</c>: a represa nova já vem marcada se o lote não tinha água.
/// </summary>
public sealed record AguaDoLoteDto(string Lote, IReadOnlyList<FonteNaEscolhaDto> Opcoes, IReadOnlyList<string> Fontes, string Reserva,
    string LinkNovaRepresa, bool SoLeitura, string? EmNomeDe);

/// <summary>Uma conferência da cor do olho no histórico, com a frase pronta ("8 de novembro: 12 animais, 2 com o olho claro").</summary>
public sealed record ConferenciaFamachaDto(long Id, DateOnly Data, IReadOnlyList<int> Notas, int Animais, int Claros, string? Observacao, string Usuario,
    string Linha);

/// <summary>
/// A cor do olho (Famacha): só para cabras e ovelhas (<see cref="TemFamacha"/> falso: o lote é de outra espécie, a tela
/// não se aplica e não grava). O histórico e o que vem preenchido.
/// </summary>
public sealed record FamachaDto(string Lote, int Quantidade, bool Ativo, bool TemFamacha, DateOnly Hoje, IReadOnlyList<ConferenciaFamachaDto> Historico,
    bool SoLeitura, string? EmNomeDe);

/// <summary>"Dados para a guia de trânsito": a folha com o que a guia pede e o app já sabe (não emite nem envia nada).</summary>
public sealed record GuiaDto(string Fazenda, string Lote, int Quantidade, int Animais, FinalidadeGuia Finalidade, FolhaDaGuia Folha, bool SoLeitura, string? EmNomeDe);

/// <summary>
/// Raça, fase das fêmeas e descarte do lote (tudo opcional; os números como o produtor digita). <see cref="Passou"/>:
/// o aviso quando o lote diminuiu e as fases ou o descarte passaram da quantidade.
/// </summary>
public sealed record DetalheDoLoteDto(string Lote, int Quantidade, bool Ativo, bool TemFemeas, IReadOnlyList<string> Racas, string? Raca, string? Prenhes,
    string? Paridas, string? Vazias, string? Improdutivos, string? PesoAbate, string? Passou, DateTimeOffset? AtualizadoEm, string? AtualizadoPor,
    bool SoLeitura, string? EmNomeDe);

/// <summary>Um dia com animais pesados (balança ou fita) que pode virar a pesagem do lote: a média e quantos.</summary>
public sealed record MediaDoDiaDto(DateOnly Dia, decimal Peso, int Animais, string Frase);

/// <summary>Os animais do lote pelo brinco, com a última pesagem de cada um, e as médias que podem virar pesagem do lote.</summary>
public sealed record AnimaisDoLoteDto(string Lote, int Quantidade, DateOnly Hoje, IReadOnlyList<AnimalNaLista> Lista, IReadOnlyList<MediaDoDiaDto> Medias,
    bool SoLeitura, string? EmNomeDe);
