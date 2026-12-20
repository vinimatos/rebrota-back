using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Api.Application.Dto;

/// <summary>Um tipo de custo fixo ou de despesa com o texto (no filtro e no formulário): o código do banco, o tipo e o nome.</summary>
public sealed record TipoDeGastoDto(string Valor, string Nome);

/// <summary>O custo fixo de um tipo no mês.</summary>
public sealed record CustoPorTipoDto(CategoriaCusto Categoria, string Nome, decimal Valor);

/// <summary>Um gasto na lista do mês: o custo fixo que vale no mês ou a despesa do mês, com o nome, o valor e a tela dele.</summary>
public sealed record GastoDoMesDto(string Nome, decimal Valor, CustoFixo? Fixo, Despesa? Despesa, string? Quando, string Link);

/// <summary>
/// "Gastos e manutenção", aba Gastos: o mês (dia 1) e os meses vizinhos, o custo fixo por tipo, a parte de cada lote
/// pelo peso (com as idas à fazenda), o lote destacado, as despesas, a ração comprada e as idas do mês (com os km), o
/// gasto total, os gastos do mês e quantos custos fixos e despesas valem (os links das listas completas).
/// </summary>
public sealed record GastosDto(DateOnly Hoje, bool SoLeitura, DateOnly Mes, DateOnly MesAtual, string? LinkMesAnterior, string? LinkMesSeguinte,
    decimal Fixos, IReadOnlyList<CustoPorTipoDto> PorTipo, IReadOnlyList<ParteDoCusto> Lotes, int LotesSemPeso, Guid? Lote, decimal Despesas, decimal Racao,
    decimal Deslocamento, decimal Km, decimal Total, IReadOnlyList<GastoDoMesDto> Gastos, int QuantosFixos, int QuantasDespesas);

/// <summary>Um custo fixo na lista: o custo, quando vale ("todo mês desde..."), se vale neste mês, o rastro e a tela dele.</summary>
public sealed record CustoNaListaDto(CustoFixo Custo, string Nome, string Quando, bool ValeEsteMes, Rastro Rastro, string Link);

/// <summary>Os gastos de todo mês (custos fixos): os tipos e o filtro (tipo; situação "valendo", "parados", "excluidos"), a página (20) e as 30 últimas correções.</summary>
public sealed record CustosFixosDto(bool SoLeitura, IReadOnlyList<TipoDeGastoDto> Categorias, string? Categoria, string? Situacao, bool ComFiltro, int Total,
    int Pagina, int TotalPaginas, IReadOnlyList<CustoNaListaDto> Custos, IReadOnlyList<AlteracaoDto> Alteracoes, DateOnly Hoje);

/// <summary>
/// Um custo fixo: o título, o que vem preenchido (novo: o mês de agora; correção: o custo e a versão), os tipos, se só
/// consulta (excluído ou sem gravar), o histórico, para onde voltar e a descrição da fila sem sinal.
/// </summary>
public sealed record CustoFixoFormDto(string Titulo, DateOnly Hoje, CategoriaCusto? Categoria, string? Descricao, string? Valor, string Mes, bool TodoMes,
    DateTimeOffset? Versao, CustoNaListaDto? Atual, bool SoConsulta, IReadOnlyList<TipoDeGastoDto> Categorias, IReadOnlyList<AlteracaoDto> Historico,
    string Voltar, string DescricaoSemSinal);

/// <summary>Um lote para ligar a despesa (o encerrado só aparece quando a despesa já é dele).</summary>
public sealed record LoteDaDespesaDto(Guid Id, string Nome, bool Ativo);

/// <summary>Uma despesa na lista: a despesa, o tipo em texto, o rastro e a tela dela (a ida à fazenda abre no formulário dela).</summary>
public sealed record DespesaNaListaDto(Despesa Despesa, string Nome, string Tipo, Rastro Rastro, string Link);

/// <summary>
/// As despesas: os tipos, os lotes e os meses com despesa (filtro), o filtro (tipo; lote ou "fazenda"; mês "2026-11";
/// excluídas), a soma do que está na tela, a página (20) e as 30 últimas correções.
/// </summary>
public sealed record DespesasDto(bool SoLeitura, IReadOnlyList<TipoDeGastoDto> Categorias, IReadOnlyList<LoteDaDespesaDto> Lotes, IReadOnlyList<string> Meses,
    string? Categoria, string? Lote, string? Mes, bool Excluidas, bool ComFiltro, decimal Soma, int Total, int Pagina, int TotalPaginas,
    IReadOnlyList<DespesaNaListaDto> Despesas, IReadOnlyList<AlteracaoDto> Alteracoes, DateOnly Hoje);

/// <summary>Uma engorda para ligar a despesa: o nome e a situação em texto.</summary>
public sealed record EngordaNaEscolhaDto(Guid Id, string Nome, StatusCiclo Status, string Situacao, Guid? LoteId);

/// <summary>Uma obra de "Melhorias e obras" para ligar o gasto: o nome e a situação em texto.</summary>
public sealed record ObraNaEscolhaDto(long Id, string Nome, string Situacao, bool Arquivada);

/// <summary>A estrutura da manutenção que a despesa compra ("Lançar a compra" da ficha).</summary>
public sealed record EstruturaDaCompraDto(long Id, string Nome);

/// <summary>
/// Uma despesa: o título, o que vem preenchido (nova: hoje e o que veio no pedido; correção: a despesa e a versão), os
/// tipos (sem a ida à fazenda, que tem formulário próprio), os lotes, as engordas, as obras, a estrutura da compra, se só
/// consulta, o histórico, para onde voltar e a descrição da fila sem sinal. Nova de diárias: dias e valor da diária.
/// </summary>
public sealed record DespesaFormDto(string Titulo, DateOnly Hoje, CategoriaDespesa? Categoria, string? Descricao, string? Valor, DateOnly Data, Guid? Lote,
    Guid? Engorda, long? Obra, DateTimeOffset? Versao, DespesaNaListaDto? Atual, bool SoConsulta, bool EngordaExcluida, IReadOnlyList<TipoDeGastoDto> Categorias,
    IReadOnlyList<LoteDaDespesaDto> Lotes, IReadOnlyList<EngordaNaEscolhaDto> Engordas, IReadOnlyList<ObraNaEscolhaDto> Obras, EstruturaDaCompraDto? Estrutura,
    IReadOnlyList<AlteracaoDto> Historico, string Voltar, string DescricaoSemSinal);

/// <summary>A sugestão de como foi a viagem para um jeito ("carro", "moto", "outro" ou "veiculo_{id}").</summary>
public sealed record SugestaoDaViagemDto(string Chave, SugestaoViagem Sugestao);

/// <summary>Um jeito de ir à fazenda, com o texto.</summary>
public sealed record MeioDaViagemDto(MeioDaViagem Meio, string Nome);

/// <summary>
/// A ida à fazenda: o título, o que vem preenchido (nova: hoje, o caminho mais usado e como foi a última ida; correção: a
/// viagem como foi, "Outro caminho" = 0, com o valor da conta em branco), os caminhos, os veículos da fazenda, os jeitos,
/// as sugestões de consumo e preço do litro de cada jeito, os municípios do estado, se só consulta e o histórico.
/// </summary>
public sealed record DeslocamentoFormDto(string Titulo, DateOnly Hoje, DateOnly Data, string? Valor, long Caminho, string? Origem, string? KmIda,
    bool SalvarCaminho, MeioDaViagem? Meio, long? Veiculo, bool SoIda, string? Consumo, Combustivel? Combustivel, string? PrecoLitro, bool PrecoDaUltima,
    string? Desgaste, string? Pedagio, string? Alimentacao, string? Descricao, DateTimeOffset? Versao, DespesaNaListaDto? Atual, bool SoConsulta,
    IReadOnlyList<Trajeto> Caminhos, IReadOnlyList<Equipamento> Veiculos, IReadOnlyList<MeioDaViagemDto> Meios, IReadOnlyList<SugestaoDaViagemDto> Sugestoes,
    IReadOnlyList<Municipio> Municipios, IReadOnlyList<AlteracaoDto> Historico, string Voltar, string LinkCaminhos);

/// <summary>Os caminhos salvos da ida à fazenda (de onde sai e os km de ida), os da lista e os tirados.</summary>
public sealed record CaminhosDto(bool SoLeitura, IReadOnlyList<Trajeto> Caminhos, string Voltar);

/// <summary>Um mês do relatório, com o nome.</summary>
public sealed record MesDoRelatorioFinanceiroDto(string Nome, MesFinanceiro Numeros, decimal Total);

/// <summary>
/// O relatório financeiro do ano: os anos com gasto, o ano, mês a mês, os totais, por tipo, as despesas de cada lote, o
/// que se destaca (frases prontas, com a comparação com o mesmo período do ano anterior), o link do relatório em PDF e o
/// da planilha.
/// </summary>
public sealed record RelatorioFinanceiroDto(IReadOnlyList<int> Anos, int Ano, IReadOnlyList<MesDoRelatorioFinanceiroDto> Meses, decimal Fixos, decimal Despesas,
    decimal Racao, decimal Deslocamento, decimal Km, decimal Total, IReadOnlyList<GastoPorTipo> PorTipo, IReadOnlyList<GastoDoLote> PorLote, string LinkPlanilha,
    IReadOnlyList<string> Destaques, string LinkPdf, DateOnly Hoje);
