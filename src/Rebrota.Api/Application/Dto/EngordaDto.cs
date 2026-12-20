using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Api.Application.Dto;

/// <summary>Um lote para a engorda: as cabeças, o peso mais recente como a tela mostra (nulo: sem peso) e onde está.</summary>
public sealed record LoteDaEngordaDto(Guid Id, string Nome, int Cabecas, string? Peso, string? Lugar);

/// <summary>Um curral para escolher na engorda.</summary>
public sealed record CurralDaEngordaDto(Guid Id, string Nome);

/// <summary>
/// O formulário de uma engorda: a aberta (nula: nova), os campos como a tela mostra, a parte de cada alimento na dieta
/// final (<c>p{id}</c>), os lotes de corte, os currais, a <see cref="Versao"/> para corrigir ou o <see cref="Envio"/>
/// para cadastrar. <see cref="Objetivo"/>: "peso" (sai quando chegar ao peso) ou "data" (sai num dia marcado).
/// </summary>
public sealed record EngordaFormDto(CicloConfinamento? Atual, string? Nome, ModalidadeCiclo? Modalidade, CategoriaCotacao? Categoria, Guid? Lote,
    Guid? Curral, string? Cabecas, string? PesoEntrada, DateOnly? DataEntrada, string? Gmd, string Objetivo, string? PesoAlvo, DateOnly? DataSaida,
    string? Praca, string? Consumo, string? Reposicao, string? Diaria, IReadOnlyList<AlimentoDaDietaDto> Alimentos, IReadOnlyList<LoteDaEngordaDto> Lotes,
    IReadOnlyList<CurralDaEngordaDto> Currais, DateTimeOffset? Versao, Guid? Envio, string Voltar, string? EmNomeDe, decimal ParcelaAlimentacaoPct,
    decimal CmsPctPv);

/// <summary>Um item da entrada do lote (checklist do protocolo), com o nome e se já foi feito.</summary>
public sealed record ItemDaEntradaDto(ItemEntrada Item, string Nome, bool Feito);

/// <summary>Os links do plano: corrigir e comparar (planejada), começar (planejada), o trato do dia (em andamento); nulos quando não cabem.</summary>
public sealed record LinksDoPlanoDto(string Voltar, string? Corrigir, string? Comecar, string? Comparar, string? Trato);

/// <summary>
/// O plano de uma engorda: o resumo para o produtor, o que vai no cocho, a conta inteira para o técnico (projeção e
/// fases), os saltos de concentrado, o peso do lote e a carência (em andamento), como foi (encerrada), os alertas, a
/// entrada do lote e o formulário do preço da arroba oferecido (<see cref="DataPreco"/> e <see cref="EnvioPreco"/>).
/// <see cref="HoraDePesar"/>: chegou o dia de pesar o lote (a frase vem em <see cref="Peso"/>).
/// </summary>
public sealed record PlanoDaEngordaDto(CicloConfinamento Ciclo, ProjecaoCiclo Projecao, IReadOnlyList<FasePlanejada> Fases, ParametrosConfinamento Numeros,
    IReadOnlyList<string> Resumo, IReadOnlyList<string> NoCocho, IReadOnlyList<string> Saltos, IReadOnlyList<string> Peso, bool HoraDePesar,
    IReadOnlyList<string> AvisosDoGanho, string? CarenciaNaSaida, ResultadoEngorda? Resultado, IReadOnlyList<string> FrasesResultado,
    AlertasDaEngorda Alertas, IReadOnlyList<ItemDaEntradaDto> Entrada, string? EntradaFalta, DateOnly DataPreco, Guid EnvioPreco, LinksDoPlanoDto Links,
    DateOnly Hoje, bool SoLeitura, string? EmNomeDe);

/// <summary>Começar a engorda: o lote, o curral, o dia e o peso de entrada sugeridos, o que já foi feito na entrada, os lotes e os currais.</summary>
public sealed record ComecarEngordaDto(CicloConfinamento Ciclo, Guid? Lote, Guid? Curral, DateOnly Data, string PesoEntrada,
    IReadOnlyList<ItemDaEntradaDto> Entrada, IReadOnlyList<LoteDaEngordaDto> Lotes, IReadOnlyList<CurralDaEngordaDto> Currais, string Voltar,
    string? EmNomeDe, DateOnly Hoje);

/// <summary>Um alimento da dieta no trato: o campo (<c>kg</c> do id) e o quilo digitado no trato já lançado (nulo: foi o que o app falou).</summary>
public sealed record AlimentoDoTratoDto(long Id, string Nome, string? Kg);

/// <summary>Um dos últimos tratos (os 10 mais novos): o dia, "etapa · cocho: …" e o link para abrir o dia.</summary>
public sealed record TratoNaListaDto(DateOnly Data, string Dia, string Texto, string Link);

/// <summary>
/// O dia do trato de uma engorda em andamento: o dia, as cabeças, o trato já lançado (abre para corrigir, com a
/// <see cref="Versao"/>) ou o <see cref="Envio"/> para lançar; o trato antes da leitura e as frases de cada leitura
/// (<c>c{cocho}f{0 normal, 1 mole}</c>, para funcionar sem sinal); os alertas, a água e a comida até a saída, a hora de
/// pesar e os últimos tratos. <see cref="DiaDoCiclo"/> e <see cref="Etapa"/>: o dia da engorda (1 = entrada) e o nome da
/// etapa da dieta sugerida antes da leitura ("Dia 12 da engorda, etapa ...").
/// </summary>
public sealed record DiaDoTratoDto(DateOnly Dia, int Cabecas, int DiaDoCiclo, string Etapa, Trato? Existente, IReadOnlyList<string> FrasesBase,
    IReadOnlyList<string> FrasesSalvo,
    IReadOnlyDictionary<string, IReadOnlyList<string>> Sugestoes, int FezesNotaMole, IReadOnlyList<string> Alertas, AlertasDaEngorda FiqueDeOlho,
    string? HoraDePesar, IReadOnlyList<AlimentoDoTratoDto> Alimentos, IReadOnlyList<TratoNaListaDto> Tratos, int? Cocho, int? Fezes, string Doentes,
    bool? Bebedouro, string? Sobra, DateTimeOffset? Versao, Guid? Envio, string DescricaoSemSinal);

/// <summary>
/// O trato do dia (o vaqueiro também abre). A engorda que não está em andamento não tem trato: vem <see cref="SemTrato"/>
/// (a frase) e <see cref="Trato"/> nulo; o protótipo voltava para o confinamento com esse aviso.
/// </summary>
public sealed record TratoDoDiaDto(CicloConfinamento Ciclo, DateOnly Hoje, string? SemTrato, DiaDoTratoDto? Trato, string Voltar, bool SoLeitura,
    string? EmNomeDe);

/// <summary>
/// "Vender, segurar ou confinar?" de uma engorda planejada: os lotes no pasto para escolher, o escolhido (nulo: um lote
/// como o do plano), o aviso do lote sem peso e a comparação (nula: sem preço nas cotações, com <see cref="SemPreco"/>).
/// </summary>
public sealed record CompararEngordaDto(CicloConfinamento Ciclo, IReadOnlyList<LoteDaEngordaDto> Lotes, Guid? Escolhido, string? AvisoSemPeso,
    ComparacaoDto? Comparacao, string? SemPreco, string Voltar, string? EmNomeDe);
