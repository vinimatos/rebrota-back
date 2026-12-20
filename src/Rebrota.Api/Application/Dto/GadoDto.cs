using System.Text.Json.Nodes;
using Rebrota.Api.Application.Servicos;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Api.Application.Dto;

/// <summary>Um lote na lista do rebanho: o resumo, o leite da última semana (lote de leite) e a linha da conta (quem vê dinheiro).</summary>
public sealed record LoteNoRebanhoDto(LoteResumo Lote, ResumoLeite? Leite, LinhaDaConta? Conta);

/// <summary>
/// "Rebanho": os lotes com onde estão e o peso, todos juntos (animais e UA), os encerrados, o gráfico do peso e, para
/// quem vê dinheiro, quanto o gado vai dar pela arroba de hoje.
/// </summary>
public sealed record RebanhoDto(DateOnly Hoje, IReadOnlyList<LoteNoRebanhoDto> Lotes, IReadOnlyList<Lote> Encerrados, LotacaoDaArea Total,
    JsonObject? Grafico, bool VeDinheiro, GadoQueDa? Ganhos, bool SoLeitura, string? EmNomeDe);

/// <summary>Uma linha de custo da conta do lote ("Compra" → "R$ 120.000").</summary>
public sealed record RotuloValorDto(string Rotulo, string Valor);

/// <summary>
/// "Quanto o lote vai dar" pronta para a tela (o que o protótipo montava no <c>_ContaDoLote</c>): o selo, a manchete com
/// a arroba de hoje, a arroba que empata, quando vende, o ganho abaixo da meta, as fases, a faixa, os custos, de onde
/// veio cada número e o "Como funciona". <see cref="FaltaCompra"/>: falta informar a compra (dado pendente);
/// <see cref="FaltaGanho"/>: falta o ganho por dia.
/// </summary>
public sealed record ContaDoLoteDto(
    bool FaltaCompra,
    bool FaltaGanho,
    SeloDto? Selo,
    string? Situacao,
    string? Manchete,
    string? ComAArroba,
    string? Equilibrio,
    string? Venda,
    IReadOnlyList<string> GanhoAbaixo,
    string? Fase,
    IReadOnlyList<string> Fases,
    string? Faixa,
    IReadOnlyList<RotuloValorDto> Custos,
    IReadOnlyList<string> DeOndeVeio,
    string ComoFunciona,
    string Link);

/// <summary>
/// Uma ração em uso no lote, com a adaptação de hoje (protocolo), se o suplemento se paga (quem vê dinheiro) e, quando
/// o estoque não a desconta, o aviso com o que fazer (<c>SemEstoque</c>). <c>Quantidade</c>: do jeito que o produtor
/// informou ("1 saco de 30 kg por dia para o lote todo (0,47 kg por animal)").
/// </summary>
public sealed record ComidaDoLoteDto(Suplemento Comida, string Quantidade, string? Adaptacao, string? SePaga, AvisoSemEstoqueDto? SemEstoque);

/// <summary>
/// A ficha do lote: onde está, o peso e o ganho, o leite (lote de leite), o que come, a água, a nota do corpo, a saúde,
/// o gráfico do peso e o histórico. O que é dinheiro (conta, custo da arroba, despesas, comida até a chuva) só vem para
/// quem vê dinheiro.
/// </summary>
public sealed record LoteDetalheDto(
    Lote Lote,
    LoteResumo Resumo,
    DateOnly Hoje,
    bool SoLeitura,
    string? EmNomeDe,
    bool VeDinheiro,
    AguaDoLote? Agua,
    ResumoLeite? Leite,
    IReadOnlyList<string> FrasesLeite,
    IReadOnlyList<string> FrasesDinheiroLeite,
    bool NotaCustoLeite,
    ContaDoLoteDto? Conta,
    IReadOnlyList<ComidaDoLoteDto> EmUso,
    string? AvisoPalma,
    IReadOnlyList<EscoreCorporal> Escores,
    IReadOnlyList<string> FrasesEscore,
    IReadOnlyList<Pesagem> Pesagens,
    DateOnly? PerdendoPeso,
    string FraseGanho,
    decimal? GanhoPorDia,
    ProjecaoDePeso? Projecao,
    IReadOnlyList<string> FrasesProjecao,
    string? FraseCusto,
    string? FraseCustoFixo,
    bool PedirPreco,
    IReadOnlyList<string> ComidaAteAChuva,
    string? Comparacao,
    IReadOnlyList<EventoSaude> Saude,
    IReadOnlyList<DoseMarcada> Doses,
    IReadOnlyList<Despesa> Despesas,
    JsonObject? Grafico,
    IReadOnlyList<EventoLote> Historico);

/// <summary>
/// "Cadastrar lote", uma pergunta por vez: o passo em que está (1 nome, 2 categoria, 3 quantos, 4 onde e peso), o erro
/// da resposta que voltou e, no último passo, as áreas, o exemplo de peso e se pergunta o leite.
/// </summary>
public sealed record NovoLoteDto(int Passo, IReadOnlyDictionary<string, string> Campos, IReadOnlyList<PastoDaCercaDto> Areas, string? ExemploPeso,
    bool PerguntaLeite);

/// <summary>
/// Editar o lote: o que está gravado, o dia de hoje e desde quando está onde está (o encerramento não pode ser antes).
/// <see cref="QuantidadeMudaDesde"/>: o primeiro dia que "Quando o gado entrou ou saiu?" aceita (a chegada do lote; nulo:
/// sem limite).
/// </summary>
public sealed record EditarLoteDto(string Nome, string Categoria, int Quantidade, string Finalidade, bool PerguntaLeite, DateOnly Hoje,
    DateOnly? ChegouOndeEsta, DateOnly? QuantidadeMudaDesde = null);

/// <summary>Um curral do confinamento na escolha de "Mudar de área": quantas cabeças cabem e quantas estão dentro.</summary>
public sealed record CurralNaEscolhaDto(Guid Id, string Nome, CapacidadeDoCurral Capacidade, int Dentro);

/// <summary>
/// "Mudar de área": onde o lote está, as áreas (com a marca da reserva legal) e os currais. O valor do curral na escolha
/// é <c>curral:{id}</c>; "Não sei" é <c>nao-sei</c>.
/// </summary>
public sealed record MudarLoteDto(string Lote, LoteLocal? Atual, IReadOnlyList<Area> Areas, IReadOnlyList<CurralNaEscolhaDto> Currais, DateOnly Hoje);

/// <summary>A pesagem: o que vem preenchido (nova: hoje e o lote todo; correção: a pesagem que está sendo corrigida).</summary>
public sealed record PesagemDto(string Lote, DateOnly Data, string? Peso, int Animais, int Quantidade, string ExemploPeso, long? Corrigindo, DateOnly Hoje,
    CategoriaLote Categoria);

/// <summary>As perguntas de um toque sobre a comida dos lotes, uma por lote no máximo (<see cref="ServicoComidaDoLote"/>).</summary>
public sealed record PerguntasDaComidaDto(IReadOnlyList<PerguntaDaComida> Perguntas);
