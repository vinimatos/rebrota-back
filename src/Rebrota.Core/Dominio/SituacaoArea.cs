namespace Rebrota.Core.Dominio;

/// <summary>Área como entra no cálculo da situação.</summary>
public sealed record AreaParaLeitura(Guid Id, string Nome, TipoArea Tipo, decimal Tarefas);

/// <summary>Leitura de uma foto do satélite para uma área (só os números que a regra usa).</summary>
public sealed record LeituraPonto(DateOnly Data, double Ndvi, double Ndti, bool Valida = true);

/// <summary>
/// Faixa normal de um índice num mês, calculada pelo job sobre as medianas mensais dos anos anteriores
/// ao atual. <see cref="ValoresAnuais"/> traz a mediana daquele mês em cada ano usado.
/// </summary>
public sealed record FaixaMes(
    Indice Indice,
    int Mes,
    double P25,
    double Mediana,
    double P75,
    double Menor,
    double Maior,
    IReadOnlyDictionary<int, double> ValoresAnuais)
{
    public int AnosUsados => ValoresAnuais.Count;

    public int? PrimeiroAno => ValoresAnuais.Count == 0 ? null : ValoresAnuais.Keys.Min();
}

/// <summary>Um ano anterior na régua: posição de 0 (mais seco) a 1 (mais verde).</summary>
public sealed record AnoNaRegua(int Ano, double Posicao);

/// <summary>
/// Régua "Comparado com os outros anos", sem número: a faixa do normal do mês (p25 a p75), um ponto
/// por ano anterior com dado no mês e o ano atual em destaque. Posições de 0 a 1 na escala que vai do
/// menor ao maior valor entre os anos e o atual.
/// </summary>
/// <param name="TextoAlternativo">O que a régua mostra, em uma frase, para leitores de tela.</param>
public sealed record ReguaDosAnos(
    int AnoAtual,
    double PosicaoAtual,
    double InicioNormal,
    double FimNormal,
    IReadOnlyList<AnoNaRegua> Anos,
    string RotuloNormal,
    string TextoAlternativo)
{
    /// <summary>
    /// Anos do histórico em que o mês não teve nenhuma foto boa (nuvem): aparecem na régua marcados,
    /// em vez de sumir, para não parecer erro.
    /// </summary>
    public IReadOnlyList<int> AnosSemFoto { get; init; } = [];

    /// <summary>Explica na tela por que os <see cref="AnosSemFoto"/> ficam sem ponto (nulo quando não há).</summary>
    public string? FraseSemFoto { get; init; }
}

/// <summary>
/// O que a tela do produtor mostra de uma área, já em frases e na ordem fixa do cartão. Sem número técnico.
/// </summary>
/// <param name="Tarefas">A área como o produtor vê (a da planta, ou a calculada arredondada).</param>
/// <param name="FrasePrincipal">1) Como está.</param>
/// <param name="DesdeQuando">2) Desde quando está abaixo do normal, quando faz mais de um mês.</param>
/// <param name="AnoPassado">Comparação com o mesmo mês do ano passado, quando há dado.</param>
/// <param name="Ritmo">Só quando foge do normal: secando mais rápido ou começou a verdejar.</param>
/// <param name="Significado">3) O que isso quer dizer no pasto (verde × capim seco em pé).</param>
/// <param name="Acao">4) O que fazer, no imperativo; termina com a frase de "uma foto boa só" quando o mês tem uma foto só.</param>
/// <param name="AcaoNoResumo">A mesma ação com o nome da área, para o resumo da fazenda ("confira em Manga de baixo se o pasto...").</param>
/// <param name="PosicaoEntreAnos">Quantos anos anteriores estavam mais secos no mesmo mês.</param>
/// <param name="Regua">Nula sem anos suficientes para comparar.</param>
public sealed record SituacaoArea(
    Guid AreaId,
    string Nome,
    TipoArea Tipo,
    decimal Tarefas,
    Selo Selo,
    Situacao? Situacao,
    string FrasePrincipal,
    string? DesdeQuando,
    string? AnoPassado,
    string? Ritmo,
    string? Significado,
    string? Acao,
    string? AcaoNoResumo,
    DateOnly? DataUltimaFoto,
    int PosicaoEntreAnos,
    int AnosComparados,
    ReguaDosAnos? Regua)
{
    /// <summary>As frases depois da principal, na ordem do cartão (detalhe da área e área técnica).</summary>
    public IEnumerable<string> Frases => new[] { DesdeQuando, AnoPassado, Ritmo, Significado, Acao }.OfType<string>();

    /// <summary>Ordem de gravidade para escolher a área mais crítica da fazenda.</summary>
    public int Gravidade => Selo switch
    {
        Selo.Critico => 4,
        Selo.Atencao => 3,
        Selo.Normal => 2,
        Selo.Bom => 1,
        _ => 0,
    };
}

/// <summary>
/// Resumo da fazenda inteira, no topo do painel: uma frase pela pior situação entre as áreas e uma ação
/// tirada da área mais crítica. Também decide a data da foto do topo e o aviso dos cartões cuja foto
/// boa é outra (tempo nublado).
/// </summary>
/// <param name="Frase">"A fazenda está mais seca que o normal para novembro." Nula sem nenhuma área com selo.</param>
/// <param name="Acao">"Esta semana: confira..." Nula quando nenhuma área pede ação.</param>
/// <param name="FraseFoto">"Foto do satélite de 8 de novembro (há 7 dias)".</param>
/// <param name="AvisoFoto">Por área: "Última foto boa desta área: ..." quando a foto dela é outra ou passou de 10 dias.</param>
/// <param name="AreaDaAcao">A área de onde saiu a ação (o botão do painel leva ao cartão dela). Nula sem ação.</param>
/// <param name="FraseNuvens">"O satélite passou em 10 e 13 de dezembro, mas as nuvens cobriram a fazenda. Vale a última
/// foto boa.": aparece ao tocar no chip. Nula quando não houve passagem depois da foto do topo.</param>
/// <param name="NuvensCurta">O chip ao lado da foto: "Nublado em 10 e 13 dez". Nula junto com a frase.</param>
/// <param name="Contagem">"3 de 6 pastos mais secos que nos outros anos, nesta época.": a frase do número do Início. Nula
/// sem nenhuma área mais seca.</param>
/// <param name="MaisSecas">As áreas mais secas que nos outros anos (Atenção e Crítico), da pior para a melhor.</param>
public sealed record ResumoFazenda(
    string? Frase,
    string? Acao,
    Selo Selo,
    DateOnly? UltimaFoto,
    string? FraseFoto,
    IReadOnlyDictionary<Guid, string> AvisoFoto,
    Guid? AreaDaAcao = null,
    string? FraseNuvens = null,
    string? NuvensCurta = null,
    string? Contagem = null,
    IReadOnlyList<Guid>? MaisSecas = null,
    DateOnly? ProximaPassagem = null,
    string? ProximaPassagemCurta = null);

/// <summary>As passagens com nuvem depois da foto do topo: o chip curto e a frase que explica.</summary>
public sealed record AvisoDasNuvens(string Curta, string Frase);
