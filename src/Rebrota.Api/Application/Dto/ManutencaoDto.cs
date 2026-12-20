using System.Text.Json.Nodes;
using Rebrota.Core.Dominio;

namespace Rebrota.Api.Application.Dto;

/// <summary>Uma área desenhada no mapa (pasto ou represa), para o produtor se achar pelas próprias cercas.</summary>
public sealed record DesenhoNoMapaDto(Guid Id, string Nome, bool Agua, JsonNode? Geometria);

/// <summary>Uma estrutura com ponto no mapa: o nome, onde fica, a situação ("problema", "revisao", "ok") e a ficha.</summary>
public sealed record EstruturaNoMapaDto(string Nome, double Lat, double Lon, string Situacao, string Link);

/// <summary>O mapa da manutenção: o contorno da fazenda, os desenhos das áreas e as estruturas com ponto.</summary>
public sealed record MapaDaManutencaoDto(JsonNode? Contorno, IReadOnlyList<DesenhoNoMapaDto> Areas, IReadOnlyList<EstruturaNoMapaDto> Estruturas);

/// <summary>Um problema, reparo ou revisão: o custo só para quem vê dinheiro; a foto, quando tem, pelo link da API.</summary>
public sealed record OcorrenciaDto(long Id, TipoOcorrencia Tipo, string TipoNome, DateOnly Data, string Descricao, decimal? Custo, DateOnly? ProximaRevisao,
    int? Quantidade, string? LinkFoto);

/// <summary>
/// Como a estrutura está: o cadastro, o que é em palavras ("34 cochos de 0,85 m"), os problemas em aberto, a próxima
/// revisão e se passou, se está em ordem, quantos do grupo estão com problema e quantos estão em uso, e a ficha.
/// <see cref="TipoNome"/>: o nome do tipo ("Cerca", "Poço", "Caixa d'água").
/// </summary>
public sealed record SituacaoDaEstruturaDto(Estrutura Estrutura, string OQueE, string? Medida, IReadOnlyList<OcorrenciaDto> ProblemasAbertos,
    DateOnly? ProximaRevisao, bool RevisaoVencida, bool EmOrdem, int Afetados, int EmUso, OcorrenciaDto? Ultima, string Link, string TipoNome);

/// <summary>
/// Manutenção da fazenda: as estruturas (primeiro as que pedem atenção), o total de cada tipo, os pastos com cocho que
/// não dá para todos, quantos equipamentos estão na lista e o mapa.
/// </summary>
public sealed record ManutencaoDto(DateOnly Hoje, bool SoLeitura, IReadOnlyList<SituacaoDaEstruturaDto> Estruturas, IReadOnlyList<string> Totais,
    IReadOnlyList<string> CochosCurtos, int Equipamentos, bool TemPonto, MapaDaManutencaoDto Mapa, string LinkNova, string LinkEquipamentos);

/// <summary>Um tipo de estrutura com o texto e o que o formulário pede dele (medidas, água).</summary>
public sealed record TipoDeEstruturaDto(TipoEstrutura Tipo, string Nome, bool TemMedidas, bool FonteDeAgua);

/// <summary>
/// Cadastrar estrutura: os tipos, os pastos, o mapa, se quem abre vê dinheiro (a compra), hoje e a descrição da fila sem
/// sinal ("Estrutura nova · {nome}": o celular troca o nome).
/// </summary>
public sealed record EstruturaFormDto(DateOnly Hoje, bool SoLeitura, bool VeDinheiro, IReadOnlyList<TipoDeEstruturaDto> Tipos, IReadOnlyList<LoteNaEscolhaDto> Pastos,
    MapaDaManutencaoDto Mapa, string Voltar, string DescricaoSemSinal);

/// <summary>Um nível da cisterna ou um fundo, com o texto.</summary>
public sealed record NivelDto(int Pct, string Texto);

/// <summary>Um lote ativo na água da fonte: se bebe aqui agora e se também bebe em outra água.</summary>
public sealed record LoteDaFonteDto(Guid Id, string Nome, bool AquiAgora, bool EmOutraFonte);

/// <summary>
/// A água da fonte (cisterna, caixa d'água, poço, água encanada): se acaba (poço e água encanada não), se tem nível,
/// quanto cabe, o fundo, os níveis e os fundos para escolher, os lotes, as últimas medições e os carros-pipa (com o resumo dos últimos 30 dias).
/// </summary>
public sealed record AguaDaFonteDto(bool NaoAcaba, bool TemNivel, string? Capacidade, int? Fundo, IReadOnlyList<NivelDto> Niveis, IReadOnlyList<NivelDto> Fundos,
    IReadOnlyList<LoteDaFonteDto> Lotes, IReadOnlyList<MedicaoAgua> Medicoes, IReadOnlyList<CarroPipaDto> CarrosPipa, string? ResumoDosCarrosPipa);

/// <summary>Um carro-pipa da cisterna ou caixa d'água; o valor só para quem vê dinheiro (nulo para o vaqueiro).</summary>
public sealed record CarroPipaDto(long Id, DateOnly Data, int Litros, decimal? Valor, string? Quem);

/// <summary>Uma mudança de pasto já feita, em palavras.</summary>
public sealed record MudancaDaEstruturaDto(long Id, string Texto, DateOnly Data, string? Quem);

/// <summary>Levar para outro pasto: os grupos onde juntar ("g{número}") e os pastos onde começar um grupo ("p{pasto}"), o que vem preenchido e as mudanças feitas.</summary>
public sealed record LevarEstruturaDto(IReadOnlyList<OpcaoDoFiltroDto> Grupos, IReadOnlyList<OpcaoDoFiltroDto> Pastos, string Quantos, string NomeNovo, DateOnly Dia,
    IReadOnlyList<MudancaDaEstruturaDto> Mudancas);

/// <summary>Uma compra desta estrutura nas despesas, com a tela dela.</summary>
public sealed record CompraDaEstruturaDto(long Id, string Nome, decimal Valor, DateOnly Data, string Link);

/// <summary>
/// A ficha da estrutura: como está, o histórico, as medidas (como abrem no formulário), a compra (link para lançar e as
/// lançadas: só para quem vê dinheiro), o cocho do pasto contra o gado de lá, a água da fonte, levar para outro pasto,
/// se acabou de ser cadastrada e a descrição da fila sem sinal.
/// </summary>
public sealed record FichaDaEstruturaDto(DateOnly Hoje, bool SoLeitura, bool VeDinheiro, bool Nova, SituacaoDaEstruturaDto Situacao,
    IReadOnlyList<OcorrenciaDto> Historico, bool TemMedidas, string Quantidade, string? Comprimento, string? Litros, string? Extensao, string? LinkCompra,
    IReadOnlyList<CompraDaEstruturaDto> Compras, CochoDoPasto? Cocho, string? TextoDoCocho, bool CochoComProblema, AguaDaFonteDto? Agua,
    LevarEstruturaDto? Levar, string Voltar, string DescricaoSemSinal);

/// <summary>Um equipamento da fazenda com o detalhe ("Trator · diesel · 8 km com 1 litro").</summary>
public sealed record EquipamentoDto(Equipamento Equipamento, string Detalhe);

/// <summary>Os equipamentos da fazenda (os da lista e os tirados), os tipos e os combustíveis.</summary>
public sealed record EquipamentosDto(bool SoLeitura, IReadOnlyList<EquipamentoDto> Equipamentos, IReadOnlyList<OpcaoDoFiltroDto> Tipos,
    IReadOnlyList<OpcaoDoFiltroDto> Combustiveis, string Voltar);
