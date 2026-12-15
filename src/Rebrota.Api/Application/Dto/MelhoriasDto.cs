using System.Text.Json.Nodes;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Api.Application.Dto;

/// <summary>Uma obra na lista: a linha ("Balança · para março · 3 peças no mapa"), o dinheiro em palavras (nulo para o vaqueiro) e a ficha.</summary>
public sealed record MelhoriaNaListaDto(long Id, string Nome, TipoMelhoria Tipo, string TipoNome, SituacaoMelhoria Situacao, string SituacaoNome, string Linha,
    string? Dinheiro, bool Arquivada, string Link);

/// <summary>Melhorias e obras: primeiro o que está em obra, depois o orçado, as ideias e as prontas; as arquivadas à parte.</summary>
public sealed record MelhoriasDto(DateOnly Hoje, bool SoLeitura, bool VeDinheiro, IReadOnlyList<MelhoriaNaListaDto> Ativas, IReadOnlyList<MelhoriaNaListaDto> Arquivadas,
    string LinkNova);

/// <summary>Um tipo de obra com o texto.</summary>
public sealed record TipoDeMelhoriaDto(TipoMelhoria Tipo, string Nome);

/// <summary>Planejar melhoria: os tipos, as represas (para a limpeza) e o que já vem escolhido.</summary>
public sealed record NovaMelhoriaDto(bool SoLeitura, IReadOnlyList<TipoDeMelhoriaDto> Tipos, IReadOnlyList<LoteNaEscolhaDto> Represas, TipoMelhoria? Tipo,
    Guid? Represa, string Voltar);

/// <summary>
/// A obra: o nome, o tipo, a situação, a previsão (mês), a descrição, quando ficou pronta, a estrutura da manutenção,
/// a versão do desenho, se está arquivada, quantas peças, o orçado e o gasto (nulos para o vaqueiro) e a represa.
/// </summary>
public sealed record MelhoriaDto(long Id, string Nome, TipoMelhoria Tipo, string TipoNome, SituacaoMelhoria Situacao, string SituacaoNome, string? Previsao,
    string? Descricao, DateOnly? ProntaEm, long? EstruturaId, DateTimeOffset VersaoDesenho, bool Arquivada, int Pecas, decimal? Orcado, decimal? Gasto,
    Guid? RepresaId, string? RepresaNome);

/// <summary>Uma área desenhada no mapa da obra; a represa da limpeza vem em destaque.</summary>
public sealed record AreaNoMapaDaObraDto(string Nome, bool Agua, bool Destaque, JsonNode? Geometria);

/// <summary>Uma peça do desenho, com os metros e a área calculados no banco.</summary>
public sealed record PecaDaObraDto(long Id, CamadaPeca Camada, string CamadaBanco, ModeloPeca Modelo, string ModeloBanco, JsonNode? Geometria, string? Rotulo,
    decimal? LarguraM, decimal? ComprimentoM, decimal? Rotacao, decimal? AlturaM, decimal? Metros, decimal? AreaM2);

/// <summary>
/// O mapa da obra, para o editor: o contorno, as áreas, as peças, os modelos de peça do tipo, a peça principal, a versão
/// do desenho (vai de volta ao salvar), as medidas do material e os modelos prontos.
/// </summary>
public sealed record MapaDaObraDto(JsonNode? Contorno, IReadOnlyList<AreaNoMapaDaObraDto> Areas, IReadOnlyList<PecaDaObraDto> Pecas, JsonNode? Modelos,
    string Principal, DateTimeOffset Versao, JsonNode? Material, JsonNode? ModelosProntos, bool LerPlanta = false, string? Planta = null,
    JsonNode? ModeloDaPlanta = null);

/// <summary>Um item do material contado do desenho, com o que o "Pôr no orçamento" preenche.</summary>
public sealed record MaterialDaObraDto(ItemMaterial Item, string Quantidade);

/// <summary>Um gasto lançado para a obra, com a tela dele.</summary>
public sealed record GastoDaObraDto(long Id, string Nome, decimal Valor, DateOnly Data, string Link);

/// <summary>Uma foto da obra, com o link da API.</summary>
public sealed record FotoDaObraDto(long Id, string? Legenda, DateTimeOffset CriadaEm, string Link);

/// <summary>O item que o orçamento abre preenchido (vindo do "Pôr no orçamento" do material): falta só o preço.</summary>
public sealed record ItemParaOrcamentoDto(string? Descricao, string? Quantidade, string? Unidade);

/// <summary>
/// A ficha da obra: a obra, o subtítulo ("Balança · para março"), se pode mudar (não só leitura e não arquivada), a
/// represa (limpeza), se vai para a manutenção quando pronta, as medidas do desenho (melhoria e como é hoje), o
/// material, o orçamento e os gastos (só para quem vê dinheiro), as fotos e o mapa.
/// </summary>
public sealed record FichaDaMelhoriaDto(DateOnly Hoje, bool SoLeitura, bool VeDinheiro, bool Edita, MelhoriaDto Obra, string Subtitulo, bool Limpeza,
    string? RepresaEmPalavras, IReadOnlyList<LoteNaEscolhaDto> Represas, bool VaiParaManutencao, IReadOnlyList<OpcaoDoFiltroDto> Situacoes,
    IReadOnlyList<string> MedidasPlano, IReadOnlyList<string> MedidasHoje, IReadOnlyList<MaterialDaObraDto> Material, IReadOnlyList<ItemOrcamento> Itens,
    ItemParaOrcamentoDto? ItemParaOrcamento, IReadOnlyList<GastoDaObraDto> Gastos, IReadOnlyList<FotoDaObraDto> Fotos, MapaDaObraDto Mapa, string Voltar,
    string? LinkGasto);

/// <summary>
/// A planta da obra de curral. <c>Situacao</c>: lendo, lida, falhou ou conferida (o código do banco); <c>Falha</c>: a frase
/// do porquê. Lida ou conferida: a <c>Leitura</c> (metros, x para a direita e y para baixo, como a folha), a
/// <c>Conferencia</c> feita no servidor (cotas, áreas, porteiras, tamanho e as dúvidas da leitura, do mais grave para o
/// menos grave) e o <c>ModeloPronto</c> (as peças no formato dos modelos prontos do editor).
/// </summary>
public sealed record PlantaDaObraDto(string Situacao, string? Falha, string Tipo, string? NomeArquivo, long Tamanho, DateTimeOffset CriadaEm,
    DateTimeOffset? LidaEm, DateTimeOffset? ConferidaEm, bool Edita, LeituraDaPlanta? Leitura, ResultadoDaConferencia? Conferencia,
    JsonNode? ModeloPronto, string LinkArquivo);
