using Rebrota.Api.Application.Queries;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Api.Application.Dto;

/// <summary>
/// Uma fonte do balanço (comida, complemento ou água), com o rótulo do tipo e a faixa "até quando dá" em palavras.
/// <see cref="JaAcabou"/>: pela conta, já acabou (a faixa diz isso; a tela não põe "Dá" na frente).
/// </summary>
public sealed record FonteNaTelaDto(FonteDaFazenda Fonte, string Rotulo, string Faixa, bool JaAcabou = false);

/// <summary>A fazenda contra uma seca longa (3 meses a 2 anos): se a comida e a água chegam ao fim dela, e o link para simular.</summary>
public sealed record SecaLongaDto(int Dias, string Rotulo, string Lembra, DateOnly Ate, string AteTexto, Chegada Comida, string ComidaTexto,
    Chegada Agua, string AguaTexto, string? LinkSimular);

/// <summary>Para onde os lotes de uma fonte que secar podem ir, e quanto daria lá ("daria até 10 de março" ou "sem dado (...)").</summary>
public sealed record AlternativaDeFonteDto(string Nome, string Texto, string Link);

/// <summary>Se uma fonte de água secar: os lotes que ficam sem água e as outras fontes.</summary>
public sealed record SeSecarDto(string Fonte, IReadOnlyList<string> Lotes, int Animais, IReadOnlyList<AlternativaDeFonteDto> Alternativas);

/// <summary>Uma conta guardada (uma por dia): quando a comida e a água acabariam, em palavras.</summary>
public sealed record MemoriaDaAutonomiaDto(DateOnly Data, string Dia, string Comida, string Agua);

/// <summary>
/// A tela Autonomia: a resposta (frases do cartão, a resposta curta da tela, um lado para a comida e outro para a água, e
/// os complementos que acabam antes), o que falta lançar, as secas longas,
/// "e se a chuva demorar", o balanço por fonte, "se uma fonte secar" e a memória da conta. <see cref="PodeSimular"/>: quem
/// grava e vê dinheiro (o botão do simulador e o "ver o que falta lançar"). <see cref="Guardadas"/>: a comida de volume
/// que nenhum lote come ainda (o silo fechado), com os dias que daria ao rebanho no pasto, uma linha por produto.
/// </summary>
public sealed record AutonomiaDto(DateOnly Hoje, AutonomiaDoCartaoDto Frases, IReadOnlyList<LadoDaResposta> Resposta, IReadOnlyList<FonteNaTelaDto> ComplementosAntes, IReadOnlyList<string> Falta,
    IReadOnlyList<SecaLongaDto> SecasLongas, IReadOnlyList<string> Chance, IReadOnlyList<FonteNaTelaDto> Fontes, string ResumoDoBalanco,
    IReadOnlyList<SeSecarDto> SeSecar, string? ResumoSeSecar, IReadOnlyList<MemoriaDaAutonomiaDto> Memoria, string? ResumoDaMemoria,
    bool PodeSimular, bool SoLeitura, string? EmNomeDe, IReadOnlyList<string> Guardadas);

/// <summary>Um lote que pode sair primeiro (os com descarte marcado na frente); o link vai à ficha do lote (nulo só lendo).</summary>
public sealed record SobraNaTelaDto(Guid LoteId, string Texto, string? Link);

/// <summary>O capim de um pasto: a medida (ou o satélite, ou "sem medida") em palavras e o id da medida, para tirar.</summary>
public sealed record PastoDaLotacaoDto(Guid Id, string Nome, string Medida, long? MedidaId);

/// <summary>
/// "Quanto gado a comida aguenta": a conta (<see cref="Conta"/>) e as frases da tela (a resposta com o selo, quanto falta,
/// só com o pasto, os dias), quem sair primeiro, o que ficou de fora, a comida guardada, o capim de cada pasto (sem medida
/// primeiro) e o "como funciona". <see cref="Envio"/>: o id novo para a medida do capim.
/// </summary>
public sealed record LotacaoDto(DateOnly Hoje, DateOnly? Ate, AjusteDeLotacao Conta, RespostaLotacao Resposta, string? Falta, string? SoPasto,
    IReadOnlyList<string> Dias, string? SobraIntro, IReadOnlyList<SobraNaTelaDto> Sobras, IReadOnlyList<string> Avisos, IReadOnlyList<string> Reservas,
    IReadOnlyList<PastoDaLotacaoDto> Pastos, string? SemCalibracao, IReadOnlyList<string> ComoFunciona, Guid Envio, bool SoLeitura, string? EmNomeDe);

/// <summary>Um lote para vender ou segurar no simulador (segurar pede o peso).</summary>
public sealed record LoteDoSimuladorDto(Guid Id, string Nome, int Quantidade, decimal? PesoKg);

/// <summary>O que um lote come hoje, para "mudar o trato": o valor (lote|tipo|nome), o texto e o kg por animal.</summary>
public sealed record ItemDoTratoDto(string Valor, string Texto, decimal Kg);

/// <summary>Uma cisterna ou caixa d'água que o carro-pipa pode encher.</summary>
public sealed record TanqueDto(long Id, string Nome);

/// <summary>A comida ou a água num lado do cenário (como está ou com a mudança): se chega ao fim da seca e até quando dá.</summary>
public sealed record LadoDoCenarioDto(Chegada Comida, string ComidaTexto, string ComidaFaixa, Chegada Agua, string AguaTexto, string AguaFaixa);

/// <summary>Uma mudança simulada no resultado: o título, as frases e o "Fiz isso" (o lançamento de verdade, já preenchido; nulo só lendo).</summary>
public sealed record MudancaSimuladaDto(string Titulo, IReadOnlyList<string> Linhas, LinkDoAvisoDto? FizIsso);

/// <summary>
/// O resultado do cenário: os números (<see cref="Conta"/>) e as frases: antes e depois, o dinheiro para atravessar (nulo
/// "sem conta" quando falta o que o gado come), o que falta comprar e as mudanças (vender, comprar, trato, segurar).
/// </summary>
public sealed record ResultadoDoSimuladorDto(ResultadoCenario Conta, string Titulo, string SemChuvaAte, LadoDoCenarioDto Antes, LadoDoCenarioDto? Depois,
    bool SemConta, bool SecaLonga, string? Dinheiro, string DinheiroExplica, IReadOnlyList<string> Falta, MudancaSimuladaDto? Venda,
    MudancaSimuladaDto? Compra, MudancaSimuladaDto? Trato, MudancaSimuladaDto? Segurar);

/// <summary>Um cenário guardado: o dia, o resumo e o link que refaz a simulação com os números do dia.</summary>
public sealed record CenarioGuardadoDto(long Id, DateOnly Dia, string DiaTexto, string Resumo, string Link);

/// <summary>
/// O simulador "E se...": a seca escolhida, as premissas (com o preço da praça mais perto quando o campo veio vazio,
/// <see cref="SugeridoVenda"/>), as opções dos campos, o resultado, a <see cref="Consulta"/> (as premissas como endereço)
/// e os cenários guardados.
/// </summary>
public sealed record SimuladorDto(DateOnly Hoje, int Horizonte, DateOnly? ChuvaValida, int DiasMaximosChuva, string NomeDaSeca,
    IReadOnlyList<DuracaoDeSeca> Duracoes, bool FocoVenda, bool TemMudanca, bool OutraMudanca, PremissasDoSimulador Premissas,
    string? SugeridoVenda, string? SugeridoSegurar, PrecosNasPracas? Pracas, IReadOnlyList<LoteDoSimuladorDto> Lotes,
    IReadOnlyList<ItemDoTratoDto> ItensDoTrato, IReadOnlyList<TanqueDto> Tanques, ResultadoDoSimuladorDto Resultado, string Consulta,
    string Resumo, IReadOnlyList<CenarioGuardadoDto> Guardados, bool SoLeitura, string? EmNomeDe);
