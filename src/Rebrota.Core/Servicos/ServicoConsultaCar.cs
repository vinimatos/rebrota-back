using Rebrota.Core.Dominio;

namespace Rebrota.Core.Servicos;

/// <summary>Nível de cada linha do sumário do relatório (a cor nunca vai sozinha: a linha tem texto).</summary>
public enum NivelSumario { Ok, Atencao, Alerta, Faltou }

/// <summary>Uma linha do sumário: a fonte, o que ela disse e o detalhe.</summary>
public sealed record LinhaSumario(string Fonte, string Resultado, string Detalhe, NivelSumario Nivel);

/// <summary>Desmatamento de um ano do PRODES dentro do imóvel.</summary>
public sealed record AnoDesmatamento(int Ano, int Poligonos, decimal AreaHa, bool DepoisDoMarco);

/// <summary>Focos de queimada de um ano: no imóvel e a até 1 km dele.</summary>
public sealed record AnoFocos(int Ano, int NoImovel, int AoRedor);

/// <summary>Uma classe de um mapa dentro do imóvel, com a área, a parte do imóvel (%) e a cor da legenda.</summary>
public sealed record ClasseArea(string Classe, string Nome, decimal AreaHa, decimal Percentual, string Cor);

/// <summary>
/// O que o CAR declara, em hectares (camadas temáticas recortadas pelo imóvel e medidas no banco), e as contas da reserva
/// legal: a mínima pela regra geral do Código Florestal (art. 12) e o saldo da declarada.
/// </summary>
public sealed record DeclaradoCar(
    decimal AreaImovelHa,
    decimal AreaLiquidaHa,
    decimal ServidaoHa,
    decimal UsoConsolidadoHa,
    decimal PousioHa,
    decimal AppHa,
    decimal UsoRestritoHa,
    decimal VegetacaoNativaHa,
    decimal RegeneracaoHa,
    decimal AreaAbertaHa,
    string SituacaoReservaLegal,
    decimal ReservaLegalHa,
    decimal PercentualExigido,
    decimal ReservaLegalMinimaHa,
    decimal SaldoReservaLegalHa,
    decimal ReservaLegalARecomporHa,
    string Retificacao,
    IReadOnlyList<ClasseArea> Camadas);

/// <summary>Uso e cobertura do solo (MapBiomas) e a comparação da reserva legal.</summary>
public sealed record CoberturaImovel(
    string Referencia,
    int? Ano,
    IReadOnlyList<ClasseArea> Classes,
    string Predominante,
    decimal VegetacaoNativaHa,
    decimal PercentualExigido,
    decimal ReservaLegalMinimaHa,
    decimal? ReservaLegalDeclaradaHa);

/// <summary>
/// Pastagem (MapBiomas): área, idade (média e metade da área), faixas de idade e vigor. O vigor pode faltar (o mapa só
/// sai pelo Earth Engine): sem ele, o relatório avisa que não está disponível, nunca que não há pasto ruim.
/// </summary>
public sealed record PastagemImovel(
    string Referencia,
    int? Ano,
    decimal AreaHa,
    decimal PercentualImovel,
    decimal IdadeMedia,
    int IdadeMetade,
    int IdadeMaxima,
    IReadOnlyList<ClasseArea> Idades,
    IReadOnlyList<ClasseArea> Vigor)
{
    public bool VigorDisponivel => Vigor.Count > 0;
}

/// <summary>Relevo: altitude, declividade média e as classes da Embrapa (todas, com zero também).</summary>
public sealed record RelevoRelatorio(
    string Referencia,
    decimal AltitudeMinimaM,
    decimal AltitudeMaximaM,
    decimal AltitudeMediaM,
    decimal DeclividadeMediaPct,
    IReadOnlyList<ClasseArea> Classes,
    string Predominante);

/// <summary>O relatório pronto para a tela e para a impressão.</summary>
public sealed record RelatorioCar(
    ConsultaCar Consulta,
    decimal Tarefas,
    string Status,
    string Tipo,
    IReadOnlyList<OcorrenciaCar> Desmatamento,
    IReadOnlyList<AnoDesmatamento> PorAno,
    int PoligonosAntes,
    decimal AreaAntesHa,
    int PoligonosDepois,
    decimal AreaDepoisHa,
    IReadOnlyList<OcorrenciaCar> Unidades,
    IReadOnlyList<OcorrenciaCar> TerrasIndigenas,
    IReadOnlyList<OcorrenciaCar> Embargos,
    IReadOnlyList<PontoCar> Autos,
    IReadOnlyList<PontoCar> Focos,
    IReadOnlyList<AnoFocos> FocosPorAno,
    IReadOnlyList<LinhaSumario> Sumario,
    IReadOnlyList<string> Faltou,
    IReadOnlyList<string> Avisos)
{
    public int PoligonosDesmatamento => PoligonosAntes + PoligonosDepois;
    public decimal AreaDesmatamentoHa => AreaAntesHa + AreaDepoisHa;

    /// <summary>Alertas do MapBiomas Alerta dentro do imóvel, do mais novo para o mais velho.</summary>
    public IReadOnlyList<OcorrenciaCar> Alertas { get; init; } = [];
    public int AlertasDepois => Alertas.Count(ServicoConsultaCar.DepoisDoMarco);
    public decimal AreaAlertasDepoisHa => Alertas.Where(ServicoConsultaCar.DepoisDoMarco).Sum(a => a.AreaDentroHa);

    /// <summary>Trechos de desmatamento depois do marco, do PRODES e dos alertas (o mesmo lugar pode estar nos dois).</summary>
    public int TrechosDepoisDoMarco => PoligonosDepois + AlertasDepois;

    /// <summary>
    /// Área desmatada depois do marco, do PRODES e dos alertas juntos, sem contar duas vezes onde se cruzam (calculada no
    /// banco); nas consultas de antes dos alertas, a do PRODES.
    /// </summary>
    public decimal AreaDepoisDoMarcoHa { get; init; }

    /// <summary>Processos minerários da ANM que tocam o imóvel, do que mais cobre para o que menos.</summary>
    public IReadOnlyList<OcorrenciaCar> Mineracao { get; init; } = [];
    /// <summary>Parte do imóvel coberta por processo minerário (juntos, sem contar duas vezes).</summary>
    public decimal AreaMineracaoHa { get; init; }

    /// <summary>Parcelas certificadas pelo INCRA (SIGEF e SNCI) que tocam o imóvel.</summary>
    public IReadOnlyList<OcorrenciaCar> Certificadas { get; init; } = [];
    /// <summary>Alguma parcela certificada cobre parte relevante do imóvel (não só encosta na divisa).</summary>
    public bool Certificado { get; init; }

    public DeclaradoCar? Declarado { get; init; }
    public CoberturaImovel? Cobertura { get; init; }
    public PastagemImovel? Pastagem { get; init; }
    public RelevoRelatorio? Relevo { get; init; }

    /// <summary>Consulta feita antes de o relatório trazer as fontes novas (a tela avisa que "Consultar de novo" traz).</summary>
    public bool AntesDasFontesNovas { get; init; }
}

/// <summary>
/// Regras da consulta por CAR: o código (normalizar e validar), o marco de 31 de julho de 2019 que separa o desmatamento
/// de antes e de depois (o aviso de crédito) e a montagem do relatório. Função pura: recebe a consulta gravada e as
/// ocorrências; devolve o relatório.
/// </summary>
public sealed class ServicoConsultaCar(Frases frases)
{
    /// <summary>Marco do crédito: desmatamento depois deste dia pesa na análise do financiamento.</summary>
    public static readonly DateOnly Marco = new(2019, 7, 31);

    /// <summary>Autos de infração e focos de queimada a até esta distância do imóvel entram no relatório (o banco confere).</summary>
    public const int MetrosAoRedor = 1000;

    /// <summary>Código IBGE de cada UF (os dois primeiros dígitos do código do município).</summary>
    public static readonly IReadOnlyDictionary<string, int> Ufs = new Dictionary<string, int>(StringComparer.Ordinal)
    {
        ["RO"] = 11, ["AC"] = 12, ["AM"] = 13, ["RR"] = 14, ["PA"] = 15, ["AP"] = 16, ["TO"] = 17,
        ["MA"] = 21, ["PI"] = 22, ["CE"] = 23, ["RN"] = 24, ["PB"] = 25, ["PE"] = 26, ["AL"] = 27, ["SE"] = 28, ["BA"] = 29,
        ["MG"] = 31, ["ES"] = 32, ["RJ"] = 33, ["SP"] = 35, ["PR"] = 41, ["SC"] = 42, ["RS"] = 43,
        ["MS"] = 50, ["MT"] = 51, ["GO"] = 52, ["DF"] = 53,
    };

    /// <summary>
    /// Biomas que cruzam cada UF (IBGE, Biomas e Sistema Costeiro-Marinho do Brasil, 2019). Primeiro se procura o bioma do
    /// imóvel entre estes; se nenhum tiver o ponto (divisa), procura nos outros.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, Bioma[]> BiomasDaUf = new Dictionary<string, Bioma[]>(StringComparer.Ordinal)
    {
        ["AC"] = [Bioma.Amazonia], ["AM"] = [Bioma.Amazonia], ["AP"] = [Bioma.Amazonia], ["PA"] = [Bioma.Amazonia], ["RR"] = [Bioma.Amazonia],
        ["RO"] = [Bioma.Amazonia, Bioma.Cerrado], ["TO"] = [Bioma.Cerrado, Bioma.Amazonia], ["MA"] = [Bioma.Cerrado, Bioma.Amazonia],
        ["MT"] = [Bioma.Amazonia, Bioma.Cerrado, Bioma.Pantanal], ["MS"] = [Bioma.Cerrado, Bioma.MataAtlantica, Bioma.Pantanal],
        ["PI"] = [Bioma.Caatinga, Bioma.Cerrado], ["CE"] = [Bioma.Caatinga], ["RN"] = [Bioma.Caatinga, Bioma.MataAtlantica],
        ["PB"] = [Bioma.Caatinga, Bioma.MataAtlantica], ["PE"] = [Bioma.Caatinga, Bioma.MataAtlantica],
        ["AL"] = [Bioma.MataAtlantica, Bioma.Caatinga], ["SE"] = [Bioma.MataAtlantica, Bioma.Caatinga],
        ["BA"] = [Bioma.MataAtlantica, Bioma.Caatinga, Bioma.Cerrado], ["MG"] = [Bioma.Cerrado, Bioma.MataAtlantica, Bioma.Caatinga],
        ["ES"] = [Bioma.MataAtlantica], ["RJ"] = [Bioma.MataAtlantica], ["SP"] = [Bioma.MataAtlantica, Bioma.Cerrado],
        ["PR"] = [Bioma.MataAtlantica, Bioma.Cerrado], ["SC"] = [Bioma.MataAtlantica], ["RS"] = [Bioma.MataAtlantica, Bioma.Pampa],
        ["GO"] = [Bioma.Cerrado, Bioma.MataAtlantica], ["DF"] = [Bioma.Cerrado],
    };

    private readonly FrasesConsultaCar _t = frases.ConsultaCar;

    public FrasesConsultaCar Textos => _t;

    /// <summary>
    /// Lê o número do CAR como a pessoa digitou ou copiou do recibo: com ou sem pontos, espaços e hífens, em maiúsculas
    /// ou minúsculas ("BA-2905800-0F3C.9A71.D2E8.4B6A.9C05.E1D7.B4A2.8F63"). Devolve o código no formato do SICAR
    /// (UF-IBGE-32 hexadecimais) ou a mensagem do erro para o campo.
    /// </summary>
    public (string? Codigo, string? Erro) Normalizar(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto)) return (null, _t.ErroVazio);
        var limpo = new string([.. texto.ToUpperInvariant().Where(c => char.IsAsciiLetterOrDigit(c))]);
        if (limpo.Length != 41 || !char.IsAsciiLetterUpper(limpo[0]) || !char.IsAsciiLetterUpper(limpo[1])
            || !limpo[2..9].All(char.IsAsciiDigit) || !limpo[9..].All(char.IsAsciiHexDigitUpper))
            return (null, _t.ErroFormato);
        var uf = limpo[..2];
        if (!Ufs.TryGetValue(uf, out var codigoUf)) return (null, Frases.Preencher(_t.ErroUf, ("uf", uf)));
        var municipio = limpo[2..9];
        if (int.Parse(municipio[..2], System.Globalization.CultureInfo.InvariantCulture) != codigoUf)
            return (null, Frases.Preencher(_t.ErroMunicipio, ("municipio", municipio), ("uf", uf)));
        return ($"{uf}-{municipio}-{limpo[9..]}", null);
    }

    /// <summary>
    /// Desmatamento depois do marco: pela data da imagem que o mostrou; sem ela, pelo ano do PRODES (o ano 2019 vai de
    /// agosto de 2018 a julho de 2019, então só de 2020 em diante fica depois). Alerta do MapBiomas: pela data da detecção.
    /// A mesma regra está no banco (<c>RepositorioConsultaCar.DepoisDoMarco</c>), para a área juntada.
    /// </summary>
    public static bool DepoisDoMarco(OcorrenciaCar ocorrencia) =>
        ocorrencia.Fonte == FonteOcorrencia.AlertaMapbiomas ? ocorrencia.DataEvento > Marco
        : ocorrencia.DataImagem is { } data ? data > Marco : ocorrencia.Ano > Marco.Year;

    /// <summary>Separa o desmatamento em antes e depois do marco.</summary>
    public static (IReadOnlyList<OcorrenciaCar> Antes, IReadOnlyList<OcorrenciaCar> Depois) Separar(IEnumerable<OcorrenciaCar> ocorrencias)
    {
        var desmatamento = ocorrencias.Where(o => o.Fonte == FonteOcorrencia.Prodes).ToList();
        return ([.. desmatamento.Where(o => !DepoisDoMarco(o))], [.. desmatamento.Where(DepoisDoMarco)]);
    }

    public static decimal EmTarefas(decimal hectares) => Math.Round(hectares * 10_000m / Tarefas.MetrosQuadrados, 1);

    public string NomeStatus(string? status) => status is null ? "—"
        : _t.Status.TryGetValue(status, out var nome) ? $"{nome} ({status})" : status;

    public string NomeTipo(string? tipo) => tipo is null ? "—"
        : _t.Tipos.TryGetValue(tipo, out var nome) ? $"{nome} ({tipo})" : tipo;

    public string NomeBioma(Bioma? bioma) => bioma is { } b && _t.Biomas.TryGetValue(b.Banco(), out var nome) ? nome : "—";

    /// <summary>Embargo do IBAMA ou do ICMBio.</summary>
    public static bool Embargo(FonteOcorrencia fonte) => fonte is FonteOcorrencia.EmbargoIbama or FonteOcorrencia.EmbargoIcmbio;

    public RelatorioCar Montar(ConsultaCar consulta, IReadOnlyList<OcorrenciaCar> ocorrencias, IReadOnlyList<PontoCar>? pontos = null,
        IReadOnlyList<CamadaCar>? camadas = null)
    {
        pontos ??= [];
        camadas ??= [];
        var (antes, depois) = Separar(ocorrencias);
        var desmatamento = ocorrencias.Where(o => o.Fonte == FonteOcorrencia.Prodes)
            .OrderBy(o => o.Ano).ThenBy(o => o.DataImagem).ThenByDescending(o => o.AreaDentroHa).ToList();
        var porAno = desmatamento
            .GroupBy(o => (o.Ano ?? 0, DepoisDoMarco(o)))
            .Select(g => new AnoDesmatamento(g.Key.Item1, g.Count(), g.Sum(o => o.AreaDentroHa), g.Key.Item2))
            .OrderBy(a => a.Ano).ThenBy(a => a.DepoisDoMarco).ToList();
        var unidades = ocorrencias.Where(o => o.Fonte == FonteOcorrencia.UnidadeConservacao).OrderByDescending(o => o.AreaDentroHa).ToList();
        var terras = ocorrencias.Where(o => o.Fonte == FonteOcorrencia.TerraIndigena).OrderByDescending(o => o.AreaDentroHa).ToList();
        var areaAntes = antes.Sum(o => o.AreaDentroHa);
        var areaDepois = depois.Sum(o => o.AreaDentroHa);

        var sumario = new List<LinhaSumario>
        {
            new(_t.SumarioCar, NomeStatus(consulta.StatusImovel), consulta.Condicao ?? "—", consulta.StatusImovel switch
            {
                "AT" => NivelSumario.Ok,
                "CA" => NivelSumario.Alerta,
                _ => NivelSumario.Atencao,
            }),
        };
        var faltou = new List<string>();
        if (consulta.SituacaoProdes == SituacaoFonte.Ok)
        {
            sumario.Add(new(_t.SumarioProdes, Ocorrencias(desmatamento.Count), desmatamento.Count == 0 ? _t.SemDesmatamento : Hectares(areaAntes + areaDepois),
                desmatamento.Count == 0 ? NivelSumario.Ok : NivelSumario.Atencao));
            if (consulta.SituacaoAlertas is null)
                sumario.Add(new(_t.SumarioMarco, Ocorrencias(depois.Count),
                    depois.Count == 0 ? _t.NadaDepoisDoMarco : Hectares(areaDepois), depois.Count == 0 ? NivelSumario.Ok : NivelSumario.Alerta));
        }
        else
        {
            sumario.Add(new(_t.SumarioProdes, Situacao(consulta.SituacaoProdes), "", NivelSumario.Faltou));
            if (consulta.SituacaoAlertas is null) sumario.Add(new(_t.SumarioMarco, Situacao(consulta.SituacaoProdes), "", NivelSumario.Faltou));
            faltou.Add(consulta.SituacaoProdes == SituacaoFonte.ForaDoAr ? _t.FaltouProdesForaDoAr : _t.FaltouProdesSemDado);
        }
        // Com os alertas, o marco olha as duas fontes: o que uma achou vale mesmo com a outra fora do ar
        var alertas = ocorrencias.Where(o => o.Fonte == FonteOcorrencia.AlertaMapbiomas)
            .OrderByDescending(o => o.DataEvento).ThenByDescending(o => o.AreaDentroHa).ToList();
        var alertasDepois = alertas.Where(DepoisDoMarco).ToList();
        if (consulta.SituacaoAlertas is { } situacaoAlertas)
        {
            sumario.Insert(sumario.FindIndex(l => l.Fonte == _t.SumarioProdes) + 1,
                LinhaMarco(consulta, depois, alertasDepois, areaDepois));
            sumario.Insert(sumario.FindIndex(l => l.Fonte == _t.SumarioMarco) + 1,
                situacaoAlertas != SituacaoFonte.Ok && alertas.Count == 0
                    ? new(_t.SumarioAlertas, NaoFoiPossivel(_t.NomeAlerta), "", NivelSumario.Faltou)
                    : new(_t.SumarioAlertas, Contar(alertas.Count, _t.NenhumAlerta, _t.UmAlerta, _t.AlertasQuantos),
                        alertas.Count == 0 ? "" : Hectares(alertas.Sum(a => a.AreaDentroHa)),
                        alertasDepois.Count > 0 ? NivelSumario.Alerta : alertas.Count > 0 ? NivelSumario.Atencao : NivelSumario.Ok));
            if (situacaoAlertas != SituacaoFonte.Ok) faltou.Add(FaltouFonte(_t.NomeAlerta));
        }
        if (consulta.SituacaoAreasProtegidas == SituacaoFonte.Ok || unidades.Count + terras.Count > 0)
        {
            sumario.Add(new(_t.SumarioUnidades, unidades.Count == 0 ? _t.SemSobreposicao : Ocorrencias(unidades.Count),
                unidades.Count == 0 ? "" : string.Join(" · ", unidades.Select(u => u.Nome)), unidades.Count == 0 ? NivelSumario.Ok : NivelSumario.Atencao));
            sumario.Add(new(_t.SumarioTerras, terras.Count == 0 ? _t.SemSobreposicao : Ocorrencias(terras.Count),
                terras.Count == 0 ? "" : string.Join(" · ", terras.Select(u => u.Nome)), terras.Count == 0 ? NivelSumario.Ok : NivelSumario.Alerta));
        }
        if (consulta.SituacaoAreasProtegidas != SituacaoFonte.Ok)
        {
            if (unidades.Count + terras.Count == 0)
            {
                sumario.Add(new(_t.SumarioUnidades, Situacao(consulta.SituacaoAreasProtegidas), "", NivelSumario.Faltou));
                sumario.Add(new(_t.SumarioTerras, Situacao(consulta.SituacaoAreasProtegidas), "", NivelSumario.Faltou));
            }
            faltou.Add(consulta.SituacaoAreasProtegidas == SituacaoFonte.ForaDoAr ? _t.FaltouAreasForaDoAr : _t.FaltouAreasSemDado);
        }

        // Embargos, autos e focos: nulos nas consultas de antes de o relatório trazer essas fontes
        var embargos = ocorrencias.Where(o => Embargo(o.Fonte)).OrderByDescending(o => o.DataEvento).ThenBy(o => o.IdExterno).ToList();
        var autos = pontos.Where(p => p.Fonte == FontePonto.AutoInfracao).OrderBy(p => p.DistanciaM).ThenByDescending(p => p.Data).ToList();
        var focos = pontos.Where(p => p.Fonte == FontePonto.FocoQueimada).OrderByDescending(p => p.Data).ThenBy(p => p.DistanciaM).ToList();
        var focosPorAno = new List<AnoFocos>();
        if (consulta.SituacaoEmbargos is null && consulta.SituacaoAutos is null && consulta.SituacaoQueimadas is null)
            faltou.Add(_t.FaltouAntiga);
        else
        {
            if (consulta.SituacaoEmbargos is { } situacaoEmbargos)
            {
                var quantos = embargos.Count == 0 ? _t.NenhumEmbargo
                    : Frases.Preencher(embargos.Count == 1 ? _t.UmEmbargo : _t.EmbargosQuantos, ("n", embargos.Count));
                sumario.Add(situacaoEmbargos != SituacaoFonte.Ok && embargos.Count == 0
                    ? new(_t.SumarioEmbargos, Situacao(situacaoEmbargos), "", NivelSumario.Faltou)
                    : new(_t.SumarioEmbargos, quantos, embargos.Count == 0 ? "" : Hectares(embargos.Sum(o => o.AreaDentroHa)),
                        embargos.Count == 0 ? NivelSumario.Ok : NivelSumario.Alerta));
                if (situacaoEmbargos != SituacaoFonte.Ok) faltou.Add(_t.FaltouEmbargos);
            }
            if (consulta.SituacaoAutos is { } situacaoAutos)
            {
                sumario.Add(situacaoAutos != SituacaoFonte.Ok && autos.Count == 0
                    ? new(_t.SumarioAutos, Situacao(situacaoAutos), "", NivelSumario.Faltou)
                    : PorDistancia(_t.SumarioAutos, autos, NivelSumario.Alerta, NivelSumario.Atencao));
                if (situacaoAutos != SituacaoFonte.Ok) faltou.Add(_t.FaltouAutos);
            }
            if (consulta.SituacaoQueimadas is { } situacaoQueimadas)
            {
                var desde = consulta.QueimadasDesde ?? Marco.Year;
                var rotulo = Frases.Preencher(_t.SumarioQueimadas, ("ano", desde));
                sumario.Add(situacaoQueimadas != SituacaoFonte.Ok && focos.Count == 0
                    ? new(rotulo, Situacao(situacaoQueimadas), "", NivelSumario.Faltou)
                    : PorDistancia(rotulo, focos, NivelSumario.Atencao, NivelSumario.Ok));
                if (situacaoQueimadas != SituacaoFonte.Ok) faltou.Add(_t.FaltouQueimadas);
                // Todos os anos procurados, com zero também (zero é resposta)
                var ultimo = Math.Max(HorarioOficial.Dia(consulta.ConsultadoEm).Year, focos.Select(f => f.Data?.Year ?? 0).DefaultIfEmpty(0).Max());
                for (var ano = desde; ano <= ultimo; ano++)
                {
                    var doAno = focos.Where(f => f.Data?.Year == ano).ToList();
                    focosPorAno.Add(new(ano, doAno.Count(f => f.Dentro), doAno.Count(f => !f.Dentro)));
                }
            }
        }

        // Fontes novas: processos minerários, certificação, o que o CAR declara, uso do solo, pastagem e relevo
        var mineracao = ocorrencias.Where(o => o.Fonte == FonteOcorrencia.Mineracao).OrderByDescending(o => o.AreaDentroHa).ToList();
        var areaMineracao = consulta.AreaMineracaoHa > 0 || mineracao.Count == 0 ? consulta.AreaMineracaoHa : mineracao.Max(o => o.AreaDentroHa);
        if (consulta.SituacaoMineracao is { } situacaoMineracao)
        {
            sumario.Add(situacaoMineracao != SituacaoFonte.Ok && mineracao.Count == 0
                ? new(_t.SumarioMineracao, NaoFoiPossivel(_t.NomeMineracao), "", NivelSumario.Faltou)
                : new(_t.SumarioMineracao, mineracao.Count == 0 ? _t.NenhumProcesso
                        : Frases.Preencher(_t.MineracaoResumo, ("processos", Contar(mineracao.Count, _t.NenhumProcesso, _t.UmProcesso, _t.ProcessosQuantos)),
                            ("pct", Porcentagem(Parte(areaMineracao, consulta.AreaHa)))),
                    mineracao.Count == 0 ? "" : string.Join(" · ", mineracao.Select(m => m.Numero).Distinct()),
                    mineracao.Count == 0 ? NivelSumario.Ok : NivelSumario.Atencao));
            if (situacaoMineracao != SituacaoFonte.Ok) faltou.Add(FaltouFonte(_t.NomeMineracao));
        }
        var certificadas = ocorrencias.Where(o => o.Fonte is FonteOcorrencia.Sigef or FonteOcorrencia.Snci)
            .OrderByDescending(o => o.AreaDentroHa).ToList();
        var certificado = certificadas.Any(o => CobreParteDoImovel(o, consulta.AreaHa));
        if (consulta.SituacaoCertificacao is { } situacaoCertificacao)
        {
            // Sem o SNCI (o INCRA tirou do ar), "não possui" vale só para o SIGEF e o sumário diz o que não foi olhado
            var soSigef = !consulta.SnciConsultado;
            sumario.Add(situacaoCertificacao != SituacaoFonte.Ok && !certificado
                ? new(_t.SumarioCertificacao, NaoFoiPossivel(_t.NomeIncra), "", NivelSumario.Faltou)
                : new(_t.SumarioCertificacao, certificado ? _t.Possui : soSigef ? _t.NaoPossuiSigef : _t.NaoPossui,
                    certificado ? string.Join(" · ", certificadas.Where(o => CobreParteDoImovel(o, consulta.AreaHa))
                        .Select(o => $"{(o.Fonte == FonteOcorrencia.Sigef ? "SIGEF" : "SNCI")} {o.Numero}"))
                    : soSigef ? _t.SnciNaoConsultado : "",
                    certificado ? NivelSumario.Ok : NivelSumario.Atencao));
            if (situacaoCertificacao != SituacaoFonte.Ok) faltou.Add(FaltouFonte(_t.NomeIncra));
        }
        var areaImovel = consulta.AreaDeclaradaHa ?? consulta.AreaHa;
        var percentualRl = PercentualReservaLegal(consulta.Uf, consulta.Bioma);
        DeclaradoCar? declarado = null;
        if (consulta.SituacaoCarTemas == SituacaoFonte.Ok)
            declarado = Declarar(consulta, camadas.Where(c => c.Camada == CamadaMapa.CarTema).ToList(), areaImovel, percentualRl);
        else if (consulta.SituacaoCarTemas is not null) faltou.Add(FaltouFonte(_t.NomeCarTemas));
        CoberturaImovel? cobertura = null;
        if (consulta.SituacaoCobertura == SituacaoFonte.Ok)
            cobertura = Cobrir(consulta, camadas.Where(c => c.Camada == CamadaMapa.Cobertura).ToList(), percentualRl, declarado);
        else if (consulta.SituacaoCobertura is not null) faltou.Add(FaltouFonte(_t.NomeCobertura));
        PastagemImovel? pastagem = null;
        if (consulta.SituacaoPastagem == SituacaoFonte.Ok)
            pastagem = Pastar(consulta, camadas);
        else if (consulta.SituacaoPastagem is not null) faltou.Add(FaltouFonte(_t.NomePastagem));
        RelevoRelatorio? relevo = null;
        if (consulta.SituacaoRelevo == SituacaoFonte.Ok && consulta.AltitudeMinimaM is { } altMin && consulta.AltitudeMaximaM is { } altMax
            && consulta.AltitudeMediaM is { } altMedia && consulta.DeclividadeMediaPct is { } declMedia)
            relevo = Relevar(consulta, camadas.Where(c => c.Camada == CamadaMapa.Declividade).ToList(), altMin, altMax, altMedia, declMedia);
        else if (consulta.SituacaoRelevo is not null) faltou.Add(FaltouFonte(_t.NomeRelevo));

        var avisos = new List<string> { Frases.Preencher(_t.AvisoDeclaratorio, ("condicao", consulta.Condicao ?? "—")) };
        if (depois.Count + alertasDepois.Count > 0) avisos.Add(_t.AvisoMarco);
        if (alertas.Count > 0) avisos.Add(_t.AvisoAlerta);
        if (mineracao.Count > 0) avisos.Add(_t.AvisoMineracao);
        if (embargos.Count > 0) avisos.Add(_t.AvisoEmbargo);
        avisos.Add(_t.AvisoInpeLegal);
        if (autos.Count > 0) avisos.Add(_t.AvisoAutos);
        if (focos.Count > 0) avisos.Add(_t.AvisoFocos);
        avisos.Add(_t.AvisoNaoSubstitui);

        return new RelatorioCar(consulta, EmTarefas(consulta.AreaHa), NomeStatus(consulta.StatusImovel), NomeTipo(consulta.TipoImovel),
            desmatamento, porAno, antes.Count, areaAntes, depois.Count, areaDepois, unidades, terras, embargos, autos, focos, focosPorAno,
            sumario, faltou, avisos)
        {
            Alertas = alertas,
            AreaDepoisDoMarcoHa = consulta.SituacaoAlertas is null ? areaDepois
                : consulta.AreaDepoisDoMarcoHa > 0 || depois.Count + alertasDepois.Count == 0 ? consulta.AreaDepoisDoMarcoHa
                : Math.Max(areaDepois, alertasDepois.Sum(a => a.AreaDentroHa)),
            Mineracao = mineracao,
            AreaMineracaoHa = areaMineracao,
            Certificadas = certificadas,
            Certificado = certificado,
            Declarado = declarado,
            Cobertura = cobertura,
            Pastagem = pastagem,
            Relevo = relevo,
            AntesDasFontesNovas = consulta.SituacaoAlertas is null && consulta.SituacaoMineracao is null && consulta.SituacaoCarTemas is null,
        };
    }

    /// <summary>
    /// A linha do marco com o PRODES e os alertas: o que achou, com a área juntada (sem contar duas vezes) e a de cada
    /// fonte; nada achado só é "nada" com as duas fontes respondendo; com uma fora, diz qual não foi possível consultar.
    /// </summary>
    private LinhaSumario LinhaMarco(ConsultaCar consulta, IReadOnlyList<OcorrenciaCar> prodesDepois, List<OcorrenciaCar> alertasDepois,
        decimal areaProdes)
    {
        var prodesOk = consulta.SituacaoProdes == SituacaoFonte.Ok;
        var alertasOk = consulta.SituacaoAlertas == SituacaoFonte.Ok;
        var faltaram = new List<string>();
        if (!prodesOk) faltaram.Add(NaoFoiPossivel(_t.NomeProdes));
        if (!alertasOk) faltaram.Add(NaoFoiPossivel(_t.NomeAlerta));
        var achados = prodesDepois.Count + alertasDepois.Count;
        if (achados > 0)
        {
            var juntas = consulta.AreaDepoisDoMarcoHa > 0 ? consulta.AreaDepoisDoMarcoHa : Math.Max(areaProdes, alertasDepois.Sum(a => a.AreaDentroHa));
            var partes = new List<string> { Hectares(juntas) };
            if (prodesOk || prodesDepois.Count > 0) partes.Add(Frases.Preencher(_t.MarcoFonte, ("fonte", _t.SiglaProdes), ("area", Hectares(areaProdes))));
            if (alertasOk || alertasDepois.Count > 0)
                partes.Add(Frases.Preencher(_t.MarcoFonte, ("fonte", _t.SiglaAlerta), ("area", Hectares(alertasDepois.Sum(a => a.AreaDentroHa)))));
            partes.AddRange(faltaram);
            return new(_t.SumarioMarco, Frases.Preencher(achados == 1 ? _t.UmaOcorrencia : _t.Ocorrencias, ("n", achados)),
                string.Join(" · ", partes), NivelSumario.Alerta);
        }
        if (faltaram.Count == 0) return new(_t.SumarioMarco, _t.NadaDepoisDoMarco, _t.MarcoAmbas, NivelSumario.Ok);
        if (faltaram.Count == 2) return new(_t.SumarioMarco, _t.FonteForaDoAr, string.Join(" · ", faltaram), NivelSumario.Faltou);
        var respondeu = prodesOk ? _t.SiglaProdes : _t.SiglaAlerta;
        return new(_t.SumarioMarco, faltaram[0], Frases.Preencher(_t.MarcoSoUma, ("fonte", respondeu)), NivelSumario.Faltou);
    }

    /// <summary>
    /// As retificações do CAR pela consulta pública: "2 retificações; a última em 05/03/2021" ou "Sem retificação; inscrito
    /// em 20/10/2017". Nulo quando a consulta pública não veio.
    /// </summary>
    public string? Retificacao(ConsultaCar consulta) =>
        consulta.SituacaoCarTemas != SituacaoFonte.Ok ? null
        : consulta.CarRetificacoes is > 0
            ? Frases.Preencher(consulta.CarRetificacoes == 1 ? _t.UmaRetificacao : _t.Retificacoes, ("n", consulta.CarRetificacoes),
                ("data", consulta.CarUltimaRetificacao is { } d ? d.ToString("dd/MM/yyyy", Numeros.PtBr) : "—"))
            : consulta.CarUltimaRetificacao is { } ultima
                ? Frases.Preencher(_t.RetificadoEm, ("data", ultima.ToString("dd/MM/yyyy", Numeros.PtBr)))
                : Frases.Preencher(_t.SemRetificacao, ("data", consulta.CriadoNoCar is { } criado
                    ? HorarioOficial.Dia(criado).ToString("dd/MM/yyyy", Numeros.PtBr) : "—"));

    /// <summary>"Não foi possível consultar o MapBiomas Alerta agora".</summary>
    /// <summary>
    /// A fonte respondeu (com ou sem dado para o lugar). Nula (consulta de antes da fonte) ou fora do ar não entra na lista
    /// de fontes do relatório: a falha já aparece como "não foi possível consultar" no resumo e na seção.
    /// </summary>
    public static bool Respondeu(SituacaoFonte? situacao) => situacao is SituacaoFonte.Ok or SituacaoFonte.SemDado;

    public string NaoFoiPossivel(string fonte) => Frases.Preencher(_t.NaoFoiPossivel, ("fonte", fonte));

    private string FaltouFonte(string fonte) => Frases.Preencher(_t.FaltouFonte, ("fonte", fonte));

    /// <summary>
    /// Parcela certificada que cobre parte do imóvel: pelo menos 2% dele e 0,5 ha (menos que isso é parcela vizinha
    /// encostando na divisa, pela diferença entre os desenhos).
    /// </summary>
    public static bool CobreParteDoImovel(OcorrenciaCar parcela, decimal areaImovelHa) =>
        parcela.AreaDentroHa >= 0.5m && parcela.AreaDentroHa >= areaImovelHa * 0.02m;

    /// <summary>Estados inteiros da Amazônia Legal (o Maranhão entra só a oeste do meridiano 44, que aqui não se separa).</summary>
    private static readonly HashSet<string> AmazoniaLegal = new(StringComparer.Ordinal) { "AC", "AP", "AM", "PA", "RR", "RO", "MT", "TO", "MA" };

    /// <summary>
    /// Reserva legal mínima, em % do imóvel, pela regra geral do Código Florestal (Lei 12.651/2012, art. 12): na Amazônia
    /// Legal, 80% em área de floresta (bioma Amazônia) e 35% em cerrado; nas demais regiões (e em campos gerais), 20%.
    /// Exceções (imóvel de até 4 módulos fiscais em 2008, art. 67; APP no cômputo, art. 15; zoneamento) não entram.
    /// </summary>
    public static decimal PercentualReservaLegal(string uf, Bioma? bioma) =>
        !AmazoniaLegal.Contains(uf) ? 20m
        : bioma switch
        {
            Bioma.Amazonia => 80m,
            Bioma.Cerrado => 35m,
            _ => 20m,
        };

    private DeclaradoCar Declarar(ConsultaCar consulta, List<CamadaCar> temas, decimal areaImovel, decimal percentualRl)
    {
        decimal Area(params string[] classes) => temas.Where(t => classes.Contains(t.Classe)).Sum(t => t.AreaHa);
        var servidao = Area("servidao");
        var liquida = Math.Max(0, areaImovel - servidao);
        var averbada = Area("rl_averbada");
        var aprovada = Area("rl_aprovada");
        var proposta = Area("rl_proposta");
        var situacaoRl = averbada > 0 ? _t.RlAverbada : aprovada > 0 ? _t.RlAprovada : proposta > 0 ? _t.RlProposta : _t.RlNaoDeclarada;
        var rl = averbada + aprovada + proposta;
        var minima = Math.Round(liquida * percentualRl / 100m, 2);
        var consolidado = Area("area_consolidada");
        var pousio = Area("area_pousio");
        var retificacao = Retificacao(consulta) ?? "—";
        var nativa = Area("vegetacao_nativa");
        // Como no demonstrativo do SICAR: o que sobra do imóvel fora da vegetação nativa, do uso consolidado e da servidão
        var regeneracao = Math.Max(0, areaImovel - nativa - consolidado - pousio - servidao);
        // A legenda do mapa mostra a mesma regeneração da tabela (a medida do desenho difere um pouco da área declarada)
        decimal AreaNaLegenda(CamadaCar t) => t.Classe == "sem_declaracao" ? regeneracao : t.AreaHa;
        var classes = temas.OrderBy(t => OrdemTemas.IndexOf(t.Classe) is var i && i < 0 ? 99 : i)
            .Select(t => new ClasseArea(t.Classe, _t.TemasCar.TryGetValue(t.Classe, out var nome) ? nome : t.Classe, AreaNaLegenda(t),
                Parte(AreaNaLegenda(t), consulta.AreaHa), CoresTemas.TryGetValue(t.Classe, out var cor) ? cor : "#78716c"))
            .ToList();
        return new DeclaradoCar(areaImovel, liquida, servidao, consolidado, pousio, Area("app"), Area("uso_restrito"), nativa,
            regeneracao, consolidado + pousio, situacaoRl, rl, percentualRl, minima, rl - minima, Area("rl_sem_vegetacao"),
            retificacao, classes);
    }

    private static readonly List<string> OrdemTemas =
        ["vegetacao_nativa", "rl_proposta", "rl_aprovada", "rl_averbada", "rl_sem_vegetacao", "app", "uso_restrito", "area_consolidada",
         "area_pousio", "servidao", "sem_declaracao"];

    /// <summary>Cores das camadas do CAR no mapa (a legenda tem o nome ao lado: a cor nunca vai sozinha).</summary>
    public static readonly IReadOnlyDictionary<string, string> CoresTemas = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["vegetacao_nativa"] = "#15803d", ["rl_proposta"] = "#65a30d", ["rl_aprovada"] = "#4d7c0f", ["rl_averbada"] = "#3f6212",
        ["rl_sem_vegetacao"] = "#ca8a04", ["app"] = "#0284c7", ["uso_restrito"] = "#7c3aed", ["area_consolidada"] = "#d97706",
        ["area_pousio"] = "#a16207", ["servidao"] = "#57534e", ["sem_declaracao"] = "#e7e5e4",
    };

    private CoberturaImovel Cobrir(ConsultaCar consulta, List<CamadaCar> classes, decimal percentualRl, DeclaradoCar? declarado)
    {
        var total = consulta.AreaHa;
        var lista = classes
            .Select(c => int.TryParse(c.Classe, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var codigo)
                ? (Codigo: codigo, c.AreaHa) : (Codigo: 0, c.AreaHa))
            .GroupBy(c => c.Codigo)
            .Select(g => new ClasseArea(g.Key.ToString(System.Globalization.CultureInfo.InvariantCulture),
                _t.CoberturaClasses.TryGetValue(g.Key.ToString(System.Globalization.CultureInfo.InvariantCulture), out var nome) ? nome : Frases.Preencher(_t.ClasseDesconhecida, ("n", g.Key)),
                g.Sum(c => c.AreaHa), Parte(g.Sum(c => c.AreaHa), total), LegendaMapBiomas.Cor(g.Key)))
            .OrderByDescending(c => c.AreaHa).ToList();
        var predominante = lista.Count == 0 ? _t.CoberturaVazia
            : Frases.Preencher(_t.CoberturaPredominante, ("classe", lista[0].Nome.ToLowerInvariant()), ("pct", Porcentagem(lista[0].Percentual)),
                ("area", Hectares(lista[0].AreaHa)));
        var nativa = lista.Where(c => LegendaMapBiomas.Nativa(int.Parse(c.Classe, System.Globalization.CultureInfo.InvariantCulture))).Sum(c => c.AreaHa);
        var minima = Math.Round((declarado?.AreaLiquidaHa ?? consulta.AreaDeclaradaHa ?? total) * percentualRl / 100m, 2);
        return new CoberturaImovel(consulta.CoberturaReferencia ?? "MapBiomas", consulta.CoberturaAno, lista, predominante, nativa, percentualRl,
            minima, declarado?.ReservaLegalHa);
    }

    /// <summary>Faixas de idade da pastagem (anos), com a última aberta ("31 anos ou mais").</summary>
    private static readonly (int De, int Ate)[] FaixasIdade = [(1, 5), (6, 10), (11, 20), (21, 30), (31, int.MaxValue)];

    private PastagemImovel? Pastar(ConsultaCar consulta, IReadOnlyList<CamadaCar> camadas)
    {
        var idades = camadas.Where(c => c.Camada == CamadaMapa.PastagemIdade)
            .Select(c => (Anos: int.TryParse(c.Classe, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var n) ? n : 0, c.AreaHa))
            .Where(c => c.Anos > 0).OrderBy(c => c.Anos).ToList();
        var vigor = camadas.Where(c => c.Camada == CamadaMapa.PastagemVigor).ToList();
        var area = idades.Sum(i => i.AreaHa);
        // A série começa em 1985: a maior idade possível é "desde o começo" (pode ser mais velha)
        var maxima = (consulta.PastagemAno ?? HorarioOficial.Dia(consulta.ConsultadoEm).Year) - 1985 + 1;
        if (area == 0)
            return new PastagemImovel(consulta.PastagemReferencia ?? "MapBiomas", consulta.PastagemAno, 0, 0, 0, 0, maxima, [], []);
        var media = Math.Round(idades.Sum(i => i.Anos * i.AreaHa) / area, 1);
        var acumulada = 0m;
        var metade = idades[^1].Anos;
        foreach (var (anos, ha) in idades)
        {
            acumulada += ha;
            if (acumulada >= area / 2) { metade = anos; break; }
        }
        var faixas = FaixasIdade.Select(f =>
        {
            var ha = idades.Where(i => i.Anos >= f.De && i.Anos <= f.Ate).Sum(i => i.AreaHa);
            var nome = f.Ate == int.MaxValue ? Frases.Preencher(_t.AnosOuMais, ("n", f.De))
                : Frases.Preencher(_t.AnosFaixa, ("de", f.De), ("ate", f.Ate));
            return new ClasseArea($"{f.De}", nome, ha, Parte(ha, area), "#a3a3a3");
        }).ToList();
        var areaVigor = vigor.Sum(v => v.AreaHa);
        var niveis = new[] { ("1", _t.VigorBaixo, "#dc2626"), ("2", _t.VigorMedio, "#f59e0b"), ("3", _t.VigorAlto, "#16a34a") }
            .Select(v => new ClasseArea(v.Item1, v.Item2, vigor.Where(x => x.Classe == v.Item1).Sum(x => x.AreaHa),
                Parte(vigor.Where(x => x.Classe == v.Item1).Sum(x => x.AreaHa), areaVigor), v.Item3)).ToList();
        return new PastagemImovel(consulta.PastagemReferencia ?? "MapBiomas", consulta.PastagemAno, area, Parte(area, consulta.AreaHa), media,
            metade, maxima, faixas, areaVigor == 0 ? [] : niveis);
    }

    private RelevoRelatorio Relevar(ConsultaCar consulta, List<CamadaCar> classes, decimal minima, decimal maxima, decimal media, decimal declividade)
    {
        var total = classes.Sum(c => c.AreaHa);
        var lista = LeitorRecortes.ClassesRelevo.Select(c =>
        {
            var ha = classes.Where(x => x.Classe == c.Classe).Sum(x => x.AreaHa);
            return new ClasseArea(c.Classe, _t.ClassesRelevo.TryGetValue(c.Classe, out var nome) ? nome : c.Classe, ha, Parte(ha, total),
                CoresRelevo.TryGetValue(c.Classe, out var cor) ? cor : "#a3a3a3");
        }).ToList();
        var maior = lista.MaxBy(c => c.AreaHa);
        var predominante = maior is null || maior.AreaHa == 0 ? ""
            : Frases.Preencher(_t.RelevoPredominante, ("classe", maior.Nome.ToLowerInvariant()), ("pct", Porcentagem(maior.Percentual)));
        return new RelevoRelatorio(consulta.RelevoReferencia ?? "Copernicus DEM GLO-30", minima, maxima, media, declividade, lista, predominante);
    }

    /// <summary>Cores das classes de declividade (do claro ao escuro).</summary>
    public static readonly IReadOnlyDictionary<string, string> CoresRelevo = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["plano"] = "#fef9c3", ["suave_ondulado"] = "#fde68a", ["ondulado"] = "#fbbf24", ["forte_ondulado"] = "#ea580c",
        ["montanhoso"] = "#b91c1c", ["escarpado"] = "#581c87",
    };

    /// <summary>Parte (%) de um total, com uma casa.</summary>
    public static decimal Parte(decimal area, decimal total) => total <= 0 ? 0 : Math.Round(area * 100m / total, 1);

    /// <summary>"55,6%".</summary>
    public static string Porcentagem(decimal percentual) => $"{percentual.ToString("#,##0.0", Numeros.PtBr)}%";

    private static string Contar(int n, string nenhum, string um, string varios) =>
        n == 0 ? nenhum : n == 1 ? um : Frases.Preencher(varios, ("n", n));

    /// <summary>Linha de pontos: quantos no imóvel (nível <paramref name="noImovel"/>) e quantos a até 1 km (nível <paramref name="emVolta"/>).</summary>
    private LinhaSumario PorDistancia(string fonte, List<PontoCar> pontos, NivelSumario noImovel, NivelSumario emVolta)
    {
        var dentro = pontos.Count(p => p.Dentro);
        var fora = pontos.Count - dentro;
        return new(fonte,
            dentro == 0 ? _t.NenhumNoImovel : Frases.Preencher(_t.NoImovel, ("n", dentro)),
            fora == 0 ? _t.NadaAoRedor : Frases.Preencher(_t.AoRedor, ("n", fora)),
            dentro > 0 ? noImovel : fora > 0 ? emVolta : NivelSumario.Ok);
    }

    private string Ocorrencias(int quantidade) =>
        quantidade == 0 ? _t.SemOcorrencia : Frases.Preencher(quantidade == 1 ? _t.UmaOcorrencia : _t.Ocorrencias, ("n", quantidade));

    private string Situacao(SituacaoFonte situacao) => situacao == SituacaoFonte.ForaDoAr ? _t.FonteForaDoAr : _t.FonteSemDado;

    /// <summary>"11,32 ha (26 tarefas)".</summary>
    public static string Hectares(decimal hectares) =>
        $"{hectares.ToString("#,##0.00", Numeros.PtBr)} ha ({Tarefas.Formatar(EmTarefas(hectares))})";
}
