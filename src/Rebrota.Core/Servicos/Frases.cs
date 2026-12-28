using System.Text.Json;
using Rebrota.Core.Dominio;

namespace Rebrota.Core.Servicos;

/// <summary>
/// Textos da tela do produtor, lidos de <c>Textos/frases.pt-BR.json</c>. A regra decide qual frase
/// vale; o arquivo decide como ela é escrita.
/// </summary>
public sealed class Frases
{
    public Dictionary<string, FrasesTipo> Tipos { get; init; } = [];
    public FrasesCapimSeco CapimSeco { get; init; } = new();
    public FrasesRitmo Ritmo { get; init; } = new();
    public FrasesAcoes Acao { get; init; } = new();
    public FrasesResumo Resumo { get; init; } = new();
    public FrasesFoto Foto { get; init; } = new();
    public FrasesRegua Regua { get; init; } = new();
    public FrasesConfianca Confianca { get; init; } = new();
    public string Represa { get; init; } = "";
    public FrasesGado Gado { get; init; } = new();
    public FrasesPrevisao Previsao { get; init; } = new();
    public FrasesChuva Chuva { get; init; } = new();
    public FrasesLinhaDoTempo LinhaDoTempo { get; init; } = new();
    public FrasesTrimestre Trimestre { get; init; } = new();
    public FrasesClima Clima { get; init; } = new();
    public FrasesRepresa Represas { get; init; } = new();
    public FrasesHoraDeMudar HoraDeMudar { get; init; } = new();
    public FrasesCapim Capim { get; init; } = new();
    public FrasesVedacao Vedacao { get; init; } = new();
    public FrasesSolo Solo { get; init; } = new();
    public FrasesCapimPorTerra CapimPorTerra { get; init; } = new();
    public FrasesContaSemente ContaSemente { get; init; } = new();
    public FrasesEscore Escore { get; init; } = new();
    public FrasesCalendario Calendario { get; init; } = new();
    public FrasesEstoque Estoque { get; init; } = new();
    public FrasesPalma Palma { get; init; } = new();
    public FrasesCustos Custos { get; init; } = new();
    public FrasesDeslocamento Deslocamento { get; init; } = new();
    public FrasesMelhorias Melhorias { get; init; } = new();
    public FrasesProtocolo Protocolo { get; init; } = new();
    public FrasesDivisao Divisao { get; init; } = new();
    public FrasesAtencao Atencao { get; init; } = new();
    public FrasesPainel Painel { get; init; } = new();
    public FrasesTelaLimpa TelaLimpa { get; init; } = new();
    public FrasesTelaPasto TelaPasto { get; init; } = new();
    public FrasesAvisoPasto AvisoPasto { get; init; } = new();
    public FrasesSemSinal SemSinal { get; init; } = new();
    public FrasesCampoData CampoData { get; init; } = new();
    public FrasesSaude Saude { get; init; } = new();
    public FrasesManutencao Manutencao { get; init; } = new();
    public FrasesAutonomia Autonomia { get; init; } = new();
    public FrasesAguaDoLote AguaDoLote { get; init; } = new();
    public FrasesInverno Inverno { get; init; } = new();
    public FrasesCalor Calor { get; init; } = new();
    public FrasesVerminose Verminose { get; init; } = new();
    public FrasesUreiaNaChuva UreiaNaChuva { get; init; } = new();
    public FrasesAvisosDoSino AvisosDoSino { get; init; } = new();
    public FrasesComidaDoLote ComidaDoLote { get; init; } = new();
    public FrasesPrevisaoPasto PrevisaoPasto { get; init; } = new();
    public FrasesRelatorioSeca RelatorioSeca { get; init; } = new();
    public FrasesRelatorioGastos RelatorioGastos { get; init; } = new();
    public FrasesChanceDeFaltar ChanceDeFaltar { get; init; } = new();
    public FrasesSecaLonga SecaLonga { get; init; } = new();
    public FrasesMudou Mudou { get; init; } = new();
    public FrasesPrimeirosPassos PrimeirosPassos { get; init; } = new();
    public FrasesCredito Credito { get; init; } = new();
    public FrasesLeite Leite { get; init; } = new();
    public FrasesConsultaCar ConsultaCar { get; init; } = new();
    public FrasesCarNaFazenda CarNaFazenda { get; init; } = new();
    public FrasesAutorizacaoDados AutorizacaoDados { get; init; } = new();
    public FrasesEntrar Entrar { get; init; } = new();
    public FrasesVerificacao Verificacao { get; init; } = new();
    public FrasesEmails Emails { get; init; } = new();
    public FrasesSimulador Simulador { get; init; } = new();
    public FrasesCadastro Cadastro { get; init; } = new();
    public FrasesConvites Convites { get; init; } = new();
    public FrasesConfinamento Confinamento { get; init; } = new();
    public FrasesPracas Pracas { get; init; } = new();
    public FrasesResultadoLote ResultadoLote { get; init; } = new();
    public FrasesMercado Mercado { get; init; } = new();
    public FrasesVendaPorAnimal VendaPorAnimal { get; init; } = new();
    public FrasesSuplementoPaga SuplementoPaga { get; init; } = new();
    public FrasesReproducao Reproducao { get; init; } = new();
    public FrasesPrevisaoDoTempo PrevisaoDoTempo { get; init; } = new();
    public FrasesLotacao Lotacao { get; init; } = new();
    public FrasesComidaParaASeca ComidaParaASeca { get; init; } = new();
    public FrasesCenariosDeChuva CenariosDeChuva { get; init; } = new();
    public FrasesCapimPeloSatelite CapimPeloSatelite { get; init; } = new();
    public FrasesGuiaDeTransito GuiaDeTransito { get; init; } = new();
    public FrasesDetalheLote DetalheLote { get; init; } = new();
    public FrasesSugestoesSeca SugestoesSeca { get; init; } = new();
    public FrasesQualidadeAgua QualidadeAgua { get; init; } = new();

    private static readonly JsonSerializerOptions Opcoes = new() { PropertyNameCaseInsensitive = true, ReadCommentHandling = JsonCommentHandling.Skip };

    /// <summary>As frases embutidas no Core.</summary>
    public static Frases Padrao { get; } = Carregar(
        typeof(Frases).Assembly.GetManifestResourceStream("Rebrota.Core.Textos.frases.pt-BR.json")
        ?? throw new InvalidOperationException("Arquivo de frases não encontrado no Core."));

    public static Frases Carregar(Stream json) =>
        JsonSerializer.Deserialize<Frases>(json, Opcoes) ?? throw new InvalidOperationException("Arquivo de frases vazio.");

    /// <summary>Piquete usa as frases do pasto; caatinga tem as suas.</summary>
    public FrasesTipo DoTipo(TipoArea tipo) =>
        Tipos.TryGetValue(tipo == TipoArea.Caatinga ? "caatinga" : "pasto", out var frases)
            ? frases
            : throw new InvalidOperationException($"Faltam as frases do tipo {tipo} no arquivo de frases.");

    /// <summary>Troca {chave} pelo valor.</summary>
    public static string Preencher(string modelo, params (string Chave, object Valor)[] valores)
    {
        foreach (var (chave, valor) in valores)
            modelo = modelo.Replace("{" + chave + "}", Convert.ToString(valor, System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
        return modelo;
    }
}

public sealed class FrasesTipo
{
    public FrasesSituacao Situacao { get; init; } = new();
    public FrasesPosicao Posicao { get; init; } = new();
    public string DesdeQuando { get; init; } = "";
    public FrasesAnoPassado AnoPassado { get; init; } = new();
}

/// <summary>O ano passado, no mesmo mês, comparado com agora ("melhor" = o ano passado estava mais verde).</summary>
public sealed class FrasesAnoPassado
{
    public string Parecido { get; init; } = "";
    public string UmPoucoMelhor { get; init; } = "";
    public string BemMelhor { get; init; } = "";
    public string UmPoucoPior { get; init; } = "";
    public string BemPior { get; init; } = "";
}

public sealed class FrasesSituacao
{
    public string MuitoAcima { get; init; } = "";
    public string Acima { get; init; } = "";
    public string Normal { get; init; } = "";
    public string Abaixo { get; init; } = "";
    public string MuitoAbaixo { get; init; } = "";

    public string De(Situacao situacao) => situacao switch
    {
        Dominio.Situacao.MuitoAcima => MuitoAcima,
        Dominio.Situacao.Acima => Acima,
        Dominio.Situacao.Normal => Normal,
        Dominio.Situacao.Abaixo => Abaixo,
        _ => MuitoAbaixo,
    };
}

public sealed class FrasesPosicao
{
    public string MaisSecoUmAno { get; init; } = "";
    public string MaisSecoVariosAnos { get; init; } = "";
    public string MaisVerdeUmAno { get; init; } = "";
    public string MaisVerdeVariosAnos { get; init; } = "";
}

public sealed class FrasesCapimSeco
{
    public string VerdeComReserva { get; init; } = "";
    public string SecoComReserva { get; init; } = "";
    public string Rapado { get; init; } = "";
    public string Rebrota { get; init; } = "";
}

/// <summary>Só o ritmo fora do normal vira frase; no ritmo de sempre, o cartão não fala de ritmo.</summary>
public sealed class FrasesRitmo
{
    public string SecandoRapido { get; init; } = "";
    public string Verdejando { get; init; } = "";
}

/// <summary>Uma ação em duas formas: a do cartão e a do resumo da fazenda, com o nome da área.</summary>
public sealed class FraseAcao
{
    public string Cartao { get; init; } = "";
    public string Resumo { get; init; } = "";
}

public sealed class FrasesAcoes
{
    public FraseAcao Rapado { get; init; } = new();
    public FraseAcao SecoComReserva { get; init; } = new();
    public FraseAcao SecoSemCapim { get; init; } = new();
    public FraseAcao CaatingaSeca { get; init; } = new();
    public string ConfiraNoCampo { get; init; } = "";
}

public sealed class FrasesResumo
{
    public string MaisSeca { get; init; } = "";
    public string Normal { get; init; } = "";
    public string MaisVerde { get; init; } = "";
    public string Acao { get; init; } = "";

    /// <summary>Botão do painel que leva aos pastos (ao cartão da área da ação, quando há).</summary>
    public string VerPastos { get; init; } = "";

    /// <summary>"Meus pastos": o nome da lista de atalhos para os cartões das áreas mais secas, e o atalho para as que não
    /// cabem nela ("+{n} pastos").</summary>
    public string MaisSecas { get; init; } = "";
    public string OutrasMaisSecas { get; init; } = "";
}

public sealed class FrasesFoto
{
    public string Topo { get; init; } = "";
    public string Hoje { get; init; } = "";
    public string Ontem { get; init; } = "";
    public string HaDias { get; init; } = "";
    public string OutraFoto { get; init; } = "";
    public string NuvemCurta { get; init; } = "";
    public string NuvemCurtaMuitas { get; init; } = "";
    public string NuvemUma { get; init; } = "";
    public string NuvemVarias { get; init; } = "";
    public string NuvemMuitas { get; init; } = "";
    public string Proxima { get; init; } = "";
    public string Amanha { get; init; } = "";
    public string Volta { get; init; } = "";
    public string EmDia { get; init; } = "";
}

public sealed class FrasesRegua
{
    public string Normal { get; init; } = "";
    public string MaisSecoQueTodos { get; init; } = "";
    public string MaisVerdeQueTodos { get; init; } = "";
    public string Entre { get; init; } = "";
    /// <summary>Marca do ano sem nenhuma foto boa no mês, na régua e no gráfico.</summary>
    public string SemFoto { get; init; } = "";
    public string SemFotoUmAno { get; init; } = "";
    public string SemFotoAnos { get; init; } = "";
}

public sealed class FrasesConfianca
{
    public string SemFotoRecente { get; init; } = "";
    public string SemFoto { get; init; } = "";
    public string PoucosAnos { get; init; } = "";
}

public sealed class FrasesGado
{
    public string RacaoLote { get; init; } = "";
    public string RacaoLoteAjuda { get; init; } = "";
    public string ContasTitulo { get; init; } = "";
    public string VendasTitulo { get; init; } = "";
    public string LeiteTitulo { get; init; } = "";
    public string VendaRegistrada { get; init; } = "";
    public string LoteCadastrado { get; init; } = "";
    public string AnimalCadastrado { get; init; } = "";
    public string PesagemRegistrada { get; init; } = "";
    public string ComidaRegistrada { get; init; } = "";
    public string SalvarComida { get; init; } = "";
    public string QuantidadePorAnimal { get; init; } = "";
    public string QuantidadePeloLote { get; init; } = "";
    public string UmSaco { get; init; } = "";
    public string Sacos { get; init; } = "";
    public string ErroQuantidadeLote { get; init; } = "";
    public string ErroKgSaco { get; init; } = "";
    public string ErroLoteSemAnimais { get; init; } = "";
    public string ErroPorAnimalDemais { get; init; } = "";
    public string UreiaCuidado { get; init; } = "";
    /// <summary>Para que serve a ureia (só na seca): no cuidado do "O que ele come".</summary>
    public string UreiaFinalidade { get; init; } = "";
    public string UreiaLimite { get; init; } = "";
    public string UreiaSemPeso { get; init; } = "";
    public string NaArea { get; init; } = "";
    public string UmAnimalNaArea { get; init; } = "";
    public string NaAreaSemPeso { get; init; } = "";
    public string UmAnimalNaAreaSemPeso { get; init; } = "";
    public string FaltaPeso { get; init; } = "";
    public string FaltaPesoDeUmLote { get; init; } = "";
    public string FaltaPesoDeLotes { get; init; } = "";
    public string AcimaDoLimite { get; init; } = "";
    public string SecoComGado { get; init; } = "";
    public string SecoComGadoCaatinga { get; init; } = "";
    public string ReservaLegalComGado { get; init; } = "";
    /// <summary>Marca da área nas listas onde o produtor escolhe para onde vai o gado.</summary>
    public string ReservaLegal { get; init; } = "";
    /// <summary>Aviso depois de mudar o lote de lugar: o nome do lote e para onde foi.</summary>
    public string Mudou { get; init; } = "";
    public string Privacidade { get; init; } = "";
    public FrasesHistoricoLote Historico { get; init; } = new();
    public FrasesTelaLote TelaLote { get; init; } = new();
    public FrasesGanho Ganho { get; init; } = new();
    public FrasesReferencia Referencia { get; init; } = new();
}

/// <summary>Tela do pasto: os blocos recolhidos (régua, gráficos, mapa e retornos de campo), com a linha de resumo.</summary>
public sealed class FrasesTelaPasto
{
    public string Comparado { get; init; } = "";
    public string EsteAnoTitulo { get; init; } = "";
    public string EsteAnoResumo { get; init; } = "";
    public string MesResumo { get; init; } = "";
    public string MesSemFoto { get; init; } = "";
    public string MaisSeco { get; init; } = "";
    public string Normal { get; init; } = "";
    public string MaisVerde { get; init; } = "";
    public string SemBarra { get; init; } = "";
    public string MapaTitulo { get; init; } = "";
    public string MapaResumo { get; init; } = "";
    public string RetornosTitulo { get; init; } = "";
    public string SemRetorno { get; init; } = "";
    public string UmRetorno { get; init; } = "";
    public string Retornos { get; init; } = "";
}

/// <summary>Tela do lote: a linha de resumo no título de cada bloco recolhido.</summary>
public sealed class FrasesTelaLote
{
    public string UltimoPeso { get; init; } = "";
    public string SemPesagem { get; init; } = "";
    public string UltimoLeite { get; init; } = "";
    public string SemLeite { get; init; } = "";
    public string UltimaNota { get; init; } = "";
    public string SemNota { get; init; } = "";
    public string SoPasto { get; init; } = "";
    public string SemSaude { get; init; } = "";
    public string UmaDespesa { get; init; } = "";
    public string Despesas { get; init; } = "";
    public string SemDespesa { get; init; } = "";
    public string SemHistorico { get; init; } = "";
}

public sealed class FrasesGanho
{
    public string Ganhou { get; init; } = "";
    public string Perdeu { get; init; } = "";
    public string SemDado { get; init; } = "";
    /// <summary>Embaixo do "—" no número "Ganho por dia" do topo do lote.</summary>
    public string SemDadoCurto { get; init; } = "";
    public string Comparacao { get; init; } = "";
    public string ComparacaoOutroLote { get; init; } = "";
    public string CustoArroba { get; init; } = "";
    public string NotaCusto { get; init; } = "";
    public string CustoSemPreco { get; init; } = "";
    public string ProjecaoTitulo { get; init; } = "";
    public string ProjecaoFaixa { get; init; } = "";
    public string ProjecaoSemGanho { get; init; } = "";
    public string ProjecaoNoRitmo { get; init; } = "";
    public string Projecao { get; init; } = "";
    public string ProjecaoConsumo { get; init; } = "";
    public string ProjecaoSeca { get; init; } = "";
    public string ProjecaoPerdendo { get; init; } = "";
    public string ProjecaoParado { get; init; } = "";
    public string ProjecaoSemDado { get; init; } = "";
    public string ProjecaoPesagemAntiga { get; init; } = "";
}

/// <summary>Calendário da seca. Ver <see cref="ServicoCalendario"/>.</summary>
public sealed class FrasesCalendario
{
    public string Titulo { get; init; } = "";
    public string Explicacao { get; init; } = "";
    public string PelaChuva { get; init; } = "";
    public string PelaChuvaSoComeco { get; init; } = "";
    public string SemChuva { get; init; } = "";
    public string Agora { get; init; } = "";
    public string UreiaTitulo { get; init; } = "";
    public string UreiaQuando { get; init; } = "";
    public string UreiaQuandoGeral { get; init; } = "";
    public string UreiaTexto { get; init; } = "";
    public string UreiaFonte { get; init; } = "";
    public string PalmaTitulo { get; init; } = "";
    public string PalmaQuando { get; init; } = "";
    public string PalmaQuandoGeral { get; init; } = "";
    public string PalmaTexto { get; init; } = "";
    public string PalmaSituacao { get; init; } = "";
    public string PalmaNenhum { get; init; } = "";
    public string PlantioTitulo { get; init; } = "";
    public string PlantioQuando { get; init; } = "";
    public string PlantioQuandoGeral { get; init; } = "";
    public string PlantioTexto { get; init; } = "";
    public string SilagemTitulo { get; init; } = "";
    public string SilagemQuando { get; init; } = "";
    public string SilagemQuandoGeral { get; init; } = "";
    public string SilagemTexto { get; init; } = "";
    public string VedarTitulo { get; init; } = "";
    public string VedarQuando { get; init; } = "";
    public string VedarQuandoEspalhada { get; init; } = "";
    public string VedarTexto { get; init; } = "";
    public string VedarSituacao { get; init; } = "";
    public string VedarNenhum { get; init; } = "";
    public string ContaTitulo { get; init; } = "";
    public string ContaQuando { get; init; } = "";
    public string ContaQuandoEspalhada { get; init; } = "";
    public string ContaTexto { get; init; } = "";
    public string SecaTitulo { get; init; } = "";
    public string SecaQuando { get; init; } = "";
    public string SecaQuandoEspalhada { get; init; } = "";
    public string SecaTexto { get; init; } = "";
    public string SecaSituacao { get; init; } = "";
    public string SecaEmDia { get; init; } = "";
    public string VacinasTitulo { get; init; } = "";
    public string VacinasQuando { get; init; } = "";
    public string VacinasTexto { get; init; } = "";
    public List<string> VacinasItens { get; init; } = [];
    public string VacinasSituacao { get; init; } = "";
    public string VacinasEmDia { get; init; } = "";
    public string VacinasFonte { get; init; } = "";
    public string AftosaFonte { get; init; } = "";
    public string BruceloseFonte { get; init; } = "";
    public string Abrir { get; init; } = "";
}

/// <summary>Escore corporal (nota do corpo). Ver <see cref="ServicoEscore"/>.</summary>
public sealed class FrasesEscore
{
    /// <summary>O que cada nota inteira quer dizer ("1" a "5").</summary>
    public Dictionary<string, string> Descricoes { get; init; } = [];
    public string Titulo { get; init; } = "";
    public string Explicacao { get; init; } = "";
    public string Meia { get; init; } = "";
    public string Ultima { get; init; } = "";
    public string Subiu { get; init; } = "";
    public string Caiu { get; init; } = "";
    public string Igual { get; init; } = "";
    public string Nenhuma { get; init; } = "";
    public string Lembrete { get; init; } = "";
    public string Alvo { get; init; } = "";
    public string Dar { get; init; } = "";
    public string Nota { get; init; } = "";
    public string Data { get; init; } = "";
    public string Animais { get; init; } = "";
    public string Observacao { get; init; } = "";
    public string Salvo { get; init; } = "";
    public string Anulado { get; init; } = "";
    public string AbaixoRotulo { get; init; } = "";
    public string Abaixo { get; init; } = "";
    public string AbaixoPorQue { get; init; } = "";
    public string AbaixoConferir { get; init; } = "";
    public string QuedaRotulo { get; init; } = "";
    public string Queda { get; init; } = "";
    public string QuedaPorQue { get; init; } = "";
    public string QuedaConferir { get; init; } = "";
}

/// <summary>A conta da semente. Só as frases que a API manda; as outras da seção são da tela. Ver <see cref="ServicoSemente"/>.</summary>
public sealed class FrasesContaSemente
{
    public string Pedra { get; init; } = "";
}

/// <summary>Que capim combina com a terra do pasto. Ver <see cref="ServicoCapimPorTerra"/>.</summary>
public sealed class FrasesCapimPorTerra
{
    public string Titulo { get; init; } = "";
    public string Resumo { get; init; } = "";
    public string ResumoNenhum { get; init; } = "";
    public string GrupoCombina { get; init; } = "";
    public string GrupoCuidado { get; init; } = "";
    public string GrupoNaoCombina { get; init; } = "";
    public string NomeBuffel { get; init; } = "";
    public string NomeCorrente { get; init; } = "";
    public string NomeAndropogon { get; init; } = "";
    public string NomeMassai { get; init; } = "";
    public string NomePiataPaiaguas { get; init; } = "";
    public string NomeMarandu { get; init; } = "";
    public string NomeHumidicola { get; init; } = "";
    public string BomBuffel { get; init; } = "";
    public string BomBuffelPedra { get; init; } = "";
    public string BomCorrente { get; init; } = "";
    public string BomAndropogon { get; init; } = "";
    public string NaoAguentaAgua { get; init; } = "";
    public string AguentaMalAgua { get; init; } = "";
    public string VejaSeEmpoca { get; init; } = "";
    public string CorrenteAgua { get; init; } = "";
    public string SemPesquisaAgua { get; init; } = "";
    public string SemPesquisaPedra { get; init; } = "";
    public string SemPesquisaRasa { get; init; } = "";
    public string SemPesquisaPedraRasa { get; init; } = "";
    public string BuffelRasa { get; init; } = "";
    public string PedraVejaSeRasa { get; init; } = "";
    public string ChuvaPouca { get; init; } = "";
    public string ChuvaPerto { get; init; } = "";
    public string ChuvaPrecisa { get; init; } = "";
    public string ChuvaPastoCerto { get; init; } = "";
    public string ChuvaDemais { get; init; } = "";
    public string CorrenteChuva { get; init; } = "";
    public string AndropogonChuva { get; init; } = "";
    public string TerraAcida { get; init; } = "";
    public string MassaiAdubo { get; init; } = "";
    public string MassaiAreia { get; init; } = "";
    public string FertilidadeMedia { get; init; } = "";
    public string Humidicola { get; init; } = "";
    public string SoParaCapimNovo { get; init; } = "";
    public string Chuva { get; init; } = "";
    public string SemChuva { get; init; } = "";
    public string RasaComMata { get; init; } = "";
    public string PartesDiferentes { get; init; } = "";
    public string Faltam { get; init; } = "";
    public string FaltaTerra { get; init; } = "";
    public string FaltaPedra { get; init; } = "";
    public string FaltaRasa { get; init; } = "";
    public string FaltaEmpoca { get; init; } = "";
    public string Orientacao { get; init; } = "";
    public string FonteRotulo { get; init; } = "";
    public string Fonte { get; init; } = "";
}

/// <summary>O solo de cada pasto e o exame de solo. Ver <see cref="ServicoSolo"/>.</summary>
public sealed class FrasesSolo
{
    public string Titulo { get; init; } = "";
    public string TituloFazenda { get; init; } = "";
    public string Explicacao { get; init; } = "";
    public string ExplicacaoFazenda { get; init; } = "";
    public string SemConta { get; init; } = "";
    public string Responder { get; init; } = "";
    public string Corrigir { get; init; } = "";
    public string SemResposta { get; init; } = "";
    public string Andamento { get; init; } = "";
    public string TodosRespondidos { get; init; } = "";
    public string Terra { get; init; } = "";
    public string TerraAjuda { get; init; } = "";
    public string TerraAreia { get; init; } = "";
    public string TerraMisturada { get; init; } = "";
    public string TerraBarro { get; init; } = "";
    public string Pedra { get; init; } = "";
    public string PedraQuaseNada { get; init; } = "";
    public string PedraUmPouco { get; init; } = "";
    public string PedraMuita { get; init; } = "";
    public string Rasa { get; init; } = "";
    public string RasaAjuda { get; init; } = "";
    public string Empoca { get; init; } = "";
    public string PartesDiferentes { get; init; } = "";
    public string PartesDiferentesAjuda { get; init; } = "";
    public string Capim { get; init; } = "";
    public string CapimBuffel { get; init; } = "";
    public string CapimCorrente { get; init; } = "";
    public string CapimAndropogon { get; init; } = "";
    public string CapimBraquiaria { get; init; } = "";
    public string CapimHumidicola { get; init; } = "";
    public string CapimPanicum { get; init; } = "";
    public string CapimNativo { get; init; } = "";
    public string CapimOutro { get; init; } = "";
    public string CapimOutroNome { get; init; } = "";
    public string Sim { get; init; } = "";
    public string Nao { get; init; } = "";
    public string NaoSei { get; init; } = "";
    public string ResumoAreia { get; init; } = "";
    public string ResumoMisturada { get; init; } = "";
    public string ResumoBarro { get; init; } = "";
    public string ResumoQuaseNada { get; init; } = "";
    public string ResumoUmPouco { get; init; } = "";
    public string ResumoMuita { get; init; } = "";
    public string ResumoRasa { get; init; } = "";
    public string ResumoFunda { get; init; } = "";
    public string ResumoEmpoca { get; init; } = "";
    public string ResumoNaoEmpoca { get; init; } = "";
    public string ResumoNaoSabe { get; init; } = "";
    public string PartesDiferentesFrase { get; init; } = "";
    public string CapimFrase { get; init; } = "";
    public string QuemRespondeu { get; init; } = "";
    public string Salvo { get; init; } = "";
    public string ErroNenhuma { get; init; } = "";
    public string ErroOpcao { get; init; } = "";
    public string ErroCapimOutro { get; init; } = "";
    public string ExameTitulo { get; init; } = "";
    public string ExameConvite { get; init; } = "";
    public string ExameUmPorTerra { get; init; } = "";
    public string ExameTexturaJunto { get; init; } = "";
    public string ExamePedra { get; init; } = "";
    public string ExameTecnico { get; init; } = "";
    public string ExameComoTirar { get; init; } = "";
    public IReadOnlyList<string> ExamePassos { get; init; } = [];
    public string ExameFonte { get; init; } = "";
    public string ExameNovo { get; init; } = "";
    public string ExameNenhum { get; init; } = "";
    public string ExameUm { get; init; } = "";
    public string ExameVarios { get; init; } = "";
    public string ExameDe { get; init; } = "";
    public string ExameData { get; init; } = "";
    public string ExamePastos { get; init; } = "";
    public string ExamePastosAjuda { get; init; } = "";
    public string ExameValePara { get; init; } = "";
    public string ExameArquivo { get; init; } = "";
    public string ExameArquivoAjuda { get; init; } = "";
    public string ExameVerArquivo { get; init; } = "";
    public string ExameNumeros { get; init; } = "";
    public string ExameNumerosAjuda { get; init; } = "";
    public string Laboratorio { get; init; } = "";
    public string Areia { get; init; } = "";
    public string Argila { get; init; } = "";
    public string TexturaUnidade { get; init; } = "";
    public string Ph { get; init; } = "";
    public string PhMedidoEm { get; init; } = "";
    public string PhAgua { get; init; } = "";
    public string PhCloreto { get; init; } = "";
    public string PhNaAgua { get; init; } = "";
    public string PhNoCloreto { get; init; } = "";
    public string Fosforo { get; init; } = "";
    public string Potassio { get; init; } = "";
    public string PotassioUnidade { get; init; } = "";
    public string Aluminio { get; init; } = "";
    public string AluminioUnidade { get; init; } = "";
    public string SaturacaoBases { get; init; } = "";
    public string Observacao { get; init; } = "";
    public string Unidade { get; init; } = "";
    public string MedidoEm { get; init; } = "";
    public string UnidadeGPorKg { get; init; } = "";
    public string UnidadePorCento { get; init; } = "";
    public string UnidadeMgPorDm3 { get; init; } = "";
    public string UnidadeCmolcPorDm3 { get; init; } = "";
    public string UnidadeMmolcPorDm3 { get; init; } = "";
    public string ExameSalvo { get; init; } = "";
    public string ExameExcluir { get; init; } = "";
    public string ExameExcluirConfirmar { get; init; } = "";
    public string ExameExcluido { get; init; } = "";
    public string ErroData { get; init; } = "";
    public string ErroDataFutura { get; init; } = "";
    public string ErroDataAntiga { get; init; } = "";
    public string ErroPastos { get; init; } = "";
    public string ErroPastoSaiu { get; init; } = "";
    public string ErroLaboratorio { get; init; } = "";
    public string ErroObservacao { get; init; } = "";
    public string ErroNumero { get; init; } = "";
    public string ErroPh { get; init; } = "";
    public string ErroSaturacao { get; init; } = "";
    public string ErroSomaTextura { get; init; } = "";
    public string ErroUnidade { get; init; } = "";
    public string ErroSemLaudo { get; init; } = "";
    public string ErroArquivo { get; init; } = "";
    public string ErroArquivoGrande { get; init; } = "";
}

/// <summary>Pasto vedado (diferimento). Ver <see cref="ServicoVedacao"/>.</summary>
public sealed class FrasesVedacao
{
    public string Titulo { get; init; } = "";
    public string Explicacao { get; init; } = "";
    public string Epoca { get; init; } = "";
    public string EpocaEspalhada { get; init; } = "";
    public string Referencia { get; init; } = "";
    public string VedadoDesde { get; init; } = "";
    public string VedadoHoje { get; init; } = "";
    public string Prazo { get; init; } = "";
    public string Pronto { get; init; } = "";
    public string ComidaSubiu { get; init; } = "";
    public string ComidaParecida { get; init; } = "";
    public string ComidaCaiu { get; init; } = "";
    public string SemFoto { get; init; } = "";
    public string SemHistorico { get; init; } = "";
    public string Historico { get; init; } = "";
    public string HistoricoPorLote { get; init; } = "";
    public string Vedar { get; init; } = "";
    public string Liberar { get; init; } = "";
    public string Engano { get; init; } = "";
    public string Desde { get; init; } = "";
    public string Dias { get; init; } = "";
    public string DiasAjuda { get; init; } = "";
    public string Salvo { get; init; } = "";
    public string LiberadoSalvo { get; init; } = "";
    public string CanceladoSalvo { get; init; } = "";
    public string JaVedado { get; init; } = "";
    public string ComGado { get; init; } = "";
    public string LoteLibera { get; init; } = "";
    public string AtencaoRotulo { get; init; } = "";
    public string Atencao { get; init; } = "";
    public string AtencaoPorQue { get; init; } = "";
    public string AtencaoConferir { get; init; } = "";
}

/// <summary>Referências públicas (editáveis) da palma e os avisos de que ela não pode ser a única comida. Ver <see cref="ServicoPalma"/>.</summary>
public sealed class FrasesPalma
{
    public List<ReferenciaPalma> Referencias { get; init; } = [];
    public string Texto { get; init; } = "";
    public string Usar { get; init; } = "";
    public string Fonte { get; init; } = "";
    public string SoPalma { get; init; } = "";
    public string SemFibra { get; init; } = "";
}

/// <summary>Quantos kg de palma por dia a pesquisa usou para um animal (<see cref="Especie"/> em minúsculas: bovino, caprino, ovino).</summary>
public sealed class ReferenciaPalma
{
    public string Especie { get; init; } = "";
    public string Rotulo { get; init; } = "";
    public decimal Kg { get; init; }
}

/// <summary>Referência de campo (editável) para o formulário do que o lote come: % do peso vivo por dia.</summary>
public sealed class FrasesReferencia
{
    public string Nota { get; init; } = "";
    public string Texto { get; init; } = "";
    public string TextoComPeso { get; init; } = "";
    public Dictionary<string, FaixaReferencia> Tipos { get; init; } = [];
}

public sealed class FaixaReferencia
{
    public decimal De { get; init; }
    public decimal Ate { get; init; }
}

public sealed class FrasesHistoricoLote
{
    public string Criado { get; init; } = "";
    public string CriadoEm { get; init; } = "";
    public string MudouDeArea { get; init; } = "";
    public string EntrouNoCurral { get; init; } = "";
    public string NaoSei { get; init; } = "";
    public string Pesagem { get; init; } = "";
    public string Comecou { get; init; } = "";
    public string Parou { get; init; } = "";
    public string Alterado { get; init; } = "";
    public string Encerrado { get; init; } = "";
    /// <summary>Nome de cada campo editável do lote no histórico (nome, categoria, quantidade).</summary>
    public Dictionary<string, string> Campos { get; init; } = [];
}

public sealed class FrasesPrevisao
{
    public string Titulo { get; init; } = "";
    public string SujeitoPasto { get; init; } = "";
    public string SujeitoCaatinga { get; init; } = "";
    public string BoaChance { get; init; } = "";
    public string PodeVir { get; init; } = "";
    public string PrevisaoMostra { get; init; } = "";
    public string SeVier { get; init; } = "";
    public string Fraca { get; init; } = "";
    public string SemChuva { get; init; } = "";
    public string Aprendendo { get; init; } = "";
    public string Fonte { get; init; } = "";
}

/// <summary>"O que mudou" (uma foto do satélite × outra) e as notificações do pasto e da chuva.</summary>
public sealed class FrasesMudou
{
    public string Resumo { get; init; } = "";
    public string ResumoUm { get; init; } = "";
    public string ResumoTodos { get; init; } = "";
    public string ResumoNenhum { get; init; } = "";
    public string NenhumComFoto { get; init; } = "";
    public string Dias { get; init; } = "";
    public string UmDia { get; init; } = "";
    public string ComChuva { get; init; } = "";
    public string SemChuva { get; init; } = "";
    public string Parecidos { get; init; } = "";
    public string UmParecido { get; init; } = "";
    public string MaisSecos { get; init; } = "";
    public string UmMaisSeco { get; init; } = "";
    public string SemFoto { get; init; } = "";
    public string UmSemFoto { get; init; } = "";
    public string ChuvaEntre { get; init; } = "";
    public string ChuvaUmDia { get; init; } = "";
    public string SemChuvaEntre { get; init; } = "";
    public string ChuvaIncompleta { get; init; } = "";
    public string Descansando { get; init; } = "";
    public string SemGadoRegistrado { get; init; } = "";
    public string ComGado { get; init; } = "";
    public string Entrou { get; init; } = "";
    public string Saiu { get; init; } = "";
    public string EntrouESaiu { get; init; } = "";
    public string Lote { get; init; } = "";
    public string LoteUmaCabeca { get; init; } = "";
    public string EpocaIgual { get; init; } = "";
    public string EpocaMudou { get; init; } = "";
    public string DescansoMaisVerde { get; init; } = "";
    public string GadoMaisVerde { get; init; } = "";
    public string DescansoIgual { get; init; } = "";
    public string Cuidado { get; init; } = "";
    public string CaatingaExplica { get; init; } = "";
    public string TituloLista { get; init; } = "";
    public string ContaMaisVerdes { get; init; } = "";
    public string ContaParecidos { get; init; } = "";
    public string ContaMaisSecos { get; init; } = "";
    public string ContaSemFoto { get; init; } = "";
    public string ContasRotulo { get; init; } = "";
    public string GrupoMaisSecos { get; init; } = "";
    public string GrupoMaisSecosAjuda { get; init; } = "";
    public string GrupoMaisVerdes { get; init; } = "";
    public string GrupoParecidos { get; init; } = "";
    public string GrupoSemFoto { get; init; } = "";
    public string ResultadoBemMaisVerde { get; init; } = "";
    public string ResultadoMaisVerde { get; init; } = "";
    public string ResultadoParecido { get; init; } = "";
    public string ResultadoMaisSeco { get; init; } = "";
    public string ResultadoBemMaisSeco { get; init; } = "";
    public string ResultadoSemFoto { get; init; } = "";
    public string VerdeRotulo { get; init; } = "";
    public string VerdeDiferenca { get; init; } = "";
    public string VerdeOQueE { get; init; } = "";
    public string VerdeExplica { get; init; } = "";
    public string VerNoMapa { get; init; } = "";
    public string MapaComparar { get; init; } = "";
    public string MapaCompararLegenda { get; init; } = "";
    public string CompararArraste { get; init; } = "";
    public string MapaComoComparar { get; init; } = "";
    public string MapaComoMudanca { get; init; } = "";
    public string PoucasFotos { get; init; } = "";
    public string NotificacaoFotoTitulo { get; init; } = "";
    public string NotificacaoDescansoTitulo { get; init; } = "";
    public string NotificacaoDescansosTitulo { get; init; } = "";
    public string NotificacaoDescanso { get; init; } = "";
    public string NotificacaoDescansos { get; init; } = "";
    public string NotificacaoNaoRespondeuTitulo { get; init; } = "";
    public string NotificacaoNaoResponderamTitulo { get; init; } = "";
    public string NotificacaoNaoRespondeu { get; init; } = "";
    public string NotificacaoNaoResponderam { get; init; } = "";
    public string NotificacaoChuvaTitulo { get; init; } = "";
    public string NotificacaoChuva { get; init; } = "";
    public string NotificacaoDoisSatelitesTitulo { get; init; } = "";
    public string NotificacaoDoisSatelites { get; init; } = "";
    public string Entendi { get; init; } = "";
}

public sealed class FrasesChuva
{
    public string Evaporacao { get; init; } = "";
    public string Mes { get; init; } = "";
    public string MesSemChuva { get; init; } = "";
    public string MesSemDado { get; init; } = "";
    public string Ultima { get; init; } = "";
    public string SemChuva30 { get; init; } = "";
    public string Garoa { get; init; } = "";
    public string FonteSatelite { get; init; } = "";
    /// <summary>Título do bloco recolhido com os acumulados (este mês, 7, 30 e 90 dias).</summary>
    public string QuantoChoveu { get; init; } = "";
    /// <summary>A linha à vista do bloco fechado. Marcas: {mm}, {dias}.</summary>
    public string ResumoAcumulado { get; init; } = "";
    /// <summary>Título do bloco recolhido com a evaporação e os próximos 3 meses.</summary>
    public string Previsao { get; init; } = "";
}

public sealed class FrasesLinhaDoTempo
{
    public string AreaDividida { get; init; } = "";
    public string DivisaoDesfeita { get; init; } = "";
    public string PastosJuntados { get; init; } = "";
    public string NomeTrocado { get; init; } = "";
    public string CercaMudada { get; init; } = "";
    /// <summary>"Manga 1 e Manga 2", no antes e depois da divisão e da cerca tirada.</summary>
    public string DoisPastos { get; init; } = "";
    /// <summary>Nome de cada tipo de atividade (chave: o nome do <see cref="TipoAtividade"/> com a primeira letra minúscula).</summary>
    public Dictionary<string, string> Atividades { get; init; } = [];
    /// <summary>Nome de cada categoria de atividade (rebanho, pastos).</summary>
    public Dictionary<string, string> Categorias { get; init; } = [];

    public string Nome(TipoAtividade tipo) => Atividades.GetValueOrDefault(Chave(tipo.ToString()), tipo.ToString());
    public string Nome(CategoriaAtividade categoria) => Categorias.GetValueOrDefault(Chave(categoria.ToString()), categoria.ToString());
    private static string Chave(string nome) => char.ToLowerInvariant(nome[0]) + nome[1..];
    public string DoLote { get; init; } = "";
    public string ChuvaForte { get; init; } = "";
    public string Verdejou { get; init; } = "";
    public string NaoVerdejou { get; init; } = "";
    public string ResumoChuva { get; init; } = "";
    public string ResumoChuvaParcial { get; init; } = "";
    public string ResumoSemChuva { get; init; } = "";
    public string ResumoGanho { get; init; } = "";
    public string ResumoVerdejos { get; init; } = "";
    public string ResumoUmVerdejo { get; init; } = "";
    public string ResumoGaroa { get; init; } = "";
    public string ResumoMesChuva { get; init; } = "";
    public string ResumoMesChuvaParcial { get; init; } = "";
    public string ResumoMesSemChuva { get; init; } = "";
    public string ResumoMesMedia { get; init; } = "";
    public string ResumoMesAbaixoDaMedia { get; init; } = "";
    public string ResumoMesAcimaDaMedia { get; init; } = "";
    public string ResumoMesPertoDaMedia { get; init; } = "";
    public string GraficoTitulo { get; init; } = "";
    public string GraficoSemMedia { get; init; } = "";
    public string GraficoNota { get; init; } = "";
}

public sealed class FrasesTrimestre
{
    public string Titulo { get; init; } = "";
    public string Acima { get; init; } = "";
    public string Dentro { get; init; } = "";
    public string Abaixo { get; init; } = "";
    public string Fonte { get; init; } = "";
}

public sealed class FrasesClima
{
    public string Titulo { get; init; } = "";
    public string Fonte { get; init; } = "";
}

/// <summary>Protocolos de adaptação da ração.</summary>
public sealed class FrasesProtocolo
{
    public string Titulo { get; init; } = "";
    public string Explicacao { get; init; } = "";
    public string Modelos { get; init; } = "";
    public string ModelosNota { get; init; } = "";
    public string Orientacoes { get; init; } = "";
    public string OrientacoesNota { get; init; } = "";
    public string ComoDar { get; init; } = "";
    public string Cuidados { get; init; } = "";
    public string Fonte { get; init; } = "";
    public string AbrirFonte { get; init; } = "";
    public string Usar { get; init; } = "";
    public string CriaAjuste { get; init; } = "";
    public string CriaPeloRebanho { get; init; } = "";
    public string Vazio { get; init; } = "";
    public string Novo { get; init; } = "";
    public string Salvo { get; init; } = "";
    public string Semana { get; init; } = "";
    public string EmDiante { get; init; } = "";
    public string ComPeso { get; init; } = "";
    public string SemPeso { get; init; } = "";
    public string Escolher { get; init; } = "";
    public string TituloArea { get; init; } = "";
    public string ExplicacaoArea { get; init; } = "";
    public string Corrigido { get; init; } = "";
    public string Excluido { get; init; } = "";
    public string EmUso { get; init; } = "";
    public string CorrigirAjuda { get; init; } = "";
}

/// <summary>Custos fixos da fazenda e o custo da arroba com eles.</summary>
public sealed class FrasesCustos
{
    public string ArrobaComFixosEIdas { get; init; } = "";
    public string ArrobaSoFixosEIdas { get; init; } = "";
    public string IdasAFazenda { get; init; } = "";
    public string ParteDosLotesComIdas { get; init; } = "";
    public string IdaAFazenda { get; init; } = "";
    public string IdaAFazendaAjuda { get; init; } = "";
    public string IdasNota { get; init; } = "";
    public string Titulo { get; init; } = "";
    public string AbaGastos { get; init; } = "";
    public string AbaManutencao { get; init; } = "";
    public string TituloManutencao { get; init; } = "";
    public string IntroGastos { get; init; } = "";
    public string IntroManutencao { get; init; } = "";
    public string LancarGasto { get; init; } = "";
    public string RepeteTodoMes { get; init; } = "";
    public string RepeteTodoMesAjuda { get; init; } = "";
    public string FoiUmaVez { get; init; } = "";
    public string FoiUmaVezAjuda { get; init; } = "";
    public string GastosDoMes { get; init; } = "";
    public string SemGastosNoMes { get; init; } = "";
    public string TodoMes { get; init; } = "";
    public string UmaVez { get; init; } = "";
    public string TodosFixos { get; init; } = "";
    public string TodosFixosTitulo { get; init; } = "";
    public string TodasDespesas { get; init; } = "";
    public string TodasDespesasTitulo { get; init; } = "";
    public string Explicacao { get; init; } = "";
    public string Divisao { get; init; } = "";
    public string LotesSemPeso { get; init; } = "";
    public string Vazio { get; init; } = "";
    public string Lancar { get; init; } = "";
    public string Salvo { get; init; } = "";
    public string Parado { get; init; } = "";
    public string ArrobaComFixos { get; init; } = "";
    public string ArrobaSoFixos { get; init; } = "";
    public string Corrigido { get; init; } = "";
    public string Excluido { get; init; } = "";
    public string Duplicado { get; init; } = "";
    public string CorrigirAjuda { get; init; } = "";
    public string ExcluirAjuda { get; init; } = "";
    public string SemLancamentos { get; init; } = "";
    public string RacaoNota { get; init; } = "";
    public string Despesas { get; init; } = "";
    public string DespesasExplicacao { get; init; } = "";
    public string DeOutrasTelas { get; init; } = "";
    public string JaNasContas { get; init; } = "";
    public string NaManutencao { get; init; } = "";
    public string NaSaude { get; init; } = "";
    public string VerOnde { get; init; } = "";
    public string EhOutroGasto { get; init; } = "";
    public string CompraDe { get; init; } = "";
    public string CompraParecida { get; init; } = "";
    public string CompraLigar { get; init; } = "";
    public string CompraNova { get; init; } = "";
    public string CompraEscolha { get; init; } = "";
    public string CompraLigada { get; init; } = "";
    public string CompraLigadaDetalhe { get; init; } = "";
    public string NovaDespesa { get; init; } = "";
    public string DespesaSalva { get; init; } = "";
    public string DespesaCorrigida { get; init; } = "";
    public string DespesaExcluida { get; init; } = "";
    public string DespesaVazia { get; init; } = "";
    public string Relatorio { get; init; } = "";
    public string RelatorioExplicacao { get; init; } = "";
    public string RelatorioNotaLotes { get; init; } = "";
    public string AlteradoPorOutro { get; init; } = "";
    public string EngordaRotulo { get; init; } = "";
    public string EngordaNenhuma { get; init; } = "";
    public string EngordaAjuda { get; init; } = "";
    public string EngordaErro { get; init; } = "";
    public string IntroFixos { get; init; } = "";
    public string IntroDespesas { get; init; } = "";
    public string IntroRelatorio { get; init; } = "";
    public string PorTipo { get; init; } = "";
    public string ParteDosLotes { get; init; } = "";
    public string Diaria { get; init; } = "";
    public string DiariaLink { get; init; } = "";
    public string CustoCadastrado { get; init; } = "";
    public string DespesaCadastrada { get; init; } = "";
    public string MaisDetalhes { get; init; } = "";
    public string DiariaTitulo { get; init; } = "";
    public string DiariaAjuda { get; init; } = "";
    public string DiariaDias { get; init; } = "";
    public string DiariaDiasAjuda { get; init; } = "";
    public string DiariaValor { get; init; } = "";
    public string DiariaUma { get; init; } = "";
    public string DiariaVarias { get; init; } = "";
    public string DiariaTotal { get; init; } = "";
    public string DiariaOuTotal { get; init; } = "";
    public string DiariaErroDias { get; init; } = "";
    public string DiariaErroValor { get; init; } = "";
    public string DiariaErroDescricao { get; init; } = "";
}

/// <summary>Estoque de ração: compras, contagens e até quando dá.</summary>
public sealed class FrasesEstoque
{
    public string AtalhosTitulo { get; init; } = "";
    public string CampoTitulo { get; init; } = "";
    public string CalculadorasTitulo { get; init; } = "";
    public string MaisCertezaContagem { get; init; } = "";
    public string MaisCertezaSemContagem { get; init; } = "";
    public string Titulo { get; init; } = "";
    public string Explicacao { get; init; } = "";
    public string DaAte { get; init; } = "";
    public string Acabou { get; init; } = "";
    public string SemConsumo { get; init; } = "";
    public string Vazio { get; init; } = "";
    public string Compra { get; init; } = "";
    public string Contagem { get; init; } = "";
    public string ContagemAjuda { get; init; } = "";
    public string CompraSalva { get; init; } = "";
    public string RegistrarCompra { get; init; } = "";
    public string RegistrarSaida { get; init; } = "";
    public string RegistrarContagem { get; init; } = "";
    public string CadastrarReserva { get; init; } = "";
    public string ContagemSalva { get; init; } = "";
    public string UsarPreco { get; init; } = "";
    public string SemEstoqueTitulo { get; init; } = "";
    public string SemEstoqueExplica { get; init; } = "";
    public string SemEstoque { get; init; } = "";
    public string SemEstoqueOutroNome { get; init; } = "";
    public string SemEstoqueOutroTipo { get; init; } = "";
    public string SemEstoqueRegistrar { get; init; } = "";
    public string SemEstoqueLigar { get; init; } = "";
    public string SemEstoqueVerCompra { get; init; } = "";
    public string SaldoEmSacos { get; init; } = "";
    public string ErroSacos { get; init; } = "";
    public string ErroKgSaco { get; init; } = "";
    public string ValidadeVencida { get; init; } = "";
    public string ValidadeVaiSobrar { get; init; } = "";
    public string ValidadeSemConsumo { get; init; } = "";
    public string ValidadeAcabaAntes { get; init; } = "";
    public string ErroVenceEm { get; init; } = "";
    public string ErroVenceEmLonge { get; init; } = "";
    public string AvisoAcabaEm { get; init; } = "";
    public string AvisoAcabaAmanha { get; init; } = "";
    public string AvisoAcabou { get; init; } = "";
    public string AvisoMinimo { get; init; } = "";
    public string AvisoValidade { get; init; } = "";
    public string AvisoEmailAssunto { get; init; } = "";
    public string AvisoEmailAssuntoVarios { get; init; } = "";
    public string AvisoEmailTitulo { get; init; } = "";
    public string AvisoEmailPreviaVarios { get; init; } = "";
    public string AvisoEmailBotao { get; init; } = "";
    public string AvisoEmailComoParar { get; init; } = "";
    public string AvisosEmailPedido { get; init; } = "";
    public string AvisosEmailJaPedido { get; init; } = "";
    public string AvisosEmailParado { get; init; } = "";
    public string AvisosEmailSemEmail { get; init; } = "";
    public string AtencaoRotulo { get; init; } = "";
    public string AtencaoPorQue { get; init; } = "";
    public string AtencaoConferir { get; init; } = "";
    public string Saida { get; init; } = "";
    public string SaidaAjuda { get; init; } = "";
    public string SaidaSalva { get; init; } = "";
    public string Corrigido { get; init; } = "";
    public string Excluido { get; init; } = "";
    public string Duplicado { get; init; } = "";
    public string CorrigirAjuda { get; init; } = "";
    public string ExcluirAjuda { get; init; } = "";
    public string SemMovimentos { get; init; } = "";
    public string NadaLancado { get; init; } = "";
    public string AbaixoDoMinimo { get; init; } = "";
    public string MinimoNaTela { get; init; } = "";
    public string MinimoDefinir { get; init; } = "";
    public string MinimoMudar { get; init; } = "";
    public string MinimoTitulo { get; init; } = "";
    public string MinimoAjuda { get; init; } = "";
    public string MinimoSalvo { get; init; } = "";
    public string MinimoTirado { get; init; } = "";
    public string MinimoRotulo { get; init; } = "";
    public string MinimoPorQue { get; init; } = "";
}

/// <summary>Altura do capim e corte de 1 m² (só coleta).</summary>
public sealed class FrasesCapim
{
    public string Foto { get; init; } = "";
    public string ObservacaoEFoto { get; init; } = "";
    public string Medido { get; init; } = "";
    public string MedidoUm { get; init; } = "";
    public string NaoEhDias { get; init; } = "";
    public string PorAltura { get; init; } = "";
    public string PorAlturaItem { get; init; } = "";
    public string Titulo { get; init; } = "";
    public string Explicacao { get; init; } = "";
    public string LoteEntrou { get; init; } = "";
    public string MedirDeNovo { get; init; } = "";
    public string Ultima { get; init; } = "";
    public string UltimaComProxima { get; init; } = "";
    public string Medir { get; init; } = "";
    public string Corte { get; init; } = "";
    public string CorteAjuda { get; init; } = "";
    public string FotoAjuda { get; init; } = "";
    public string Salvo { get; init; } = "";
    public string CorteSalvo { get; init; } = "";

    // Capim seco a partir do corte
    public string CorteSalvoSeco { get; init; } = "";
    public string SecoBloco { get; init; } = "";
    public string SecoAjuda { get; init; } = "";
    public string SecoM2 { get; init; } = "";
    public string SecoOuAmostra { get; init; } = "";
    public string AmostraVerde { get; init; } = "";
    public string AmostraSeca { get; init; } = "";
    public string SecoTitulo { get; init; } = "";
    public string SecoResultado { get; init; } = "";
    public string SecoUm { get; init; } = "";
    public string SecoMedia { get; init; } = "";
    public string SecoForaUm { get; init; } = "";
    public string SecoFora { get; init; } = "";
    public string SecoEmUsoMao { get; init; } = "";
    public string SecoEmUsoCorte { get; init; } = "";
    public string SecoSemMedida { get; init; } = "";
    public string SecoPergunta { get; init; } = "";
    public string SecoUsar { get; init; } = "";
    public string SecoJaEmUso { get; init; } = "";
    public string SecoMaisNova { get; init; } = "";
    public string SecoUsado { get; init; } = "";
    public string SecoJaUsado { get; init; } = "";
    public string SecoMudou { get; init; } = "";
    public string ErroGramas { get; init; } = "";
    public string ErroSecoMaiorQueVerde { get; init; } = "";
    public string ErroFaltaAmostraVerde { get; init; } = "";
    public string ErroFaltaAmostraSeca { get; init; } = "";
    public string ErroAmostraSecaMaior { get; init; } = "";
    public string ErroAmostraGrande { get; init; } = "";
    public string ErroDuasFormas { get; init; } = "";

    // A medida do capim: a mesma escala na tela do pasto e na lotação (docs/capim-pela-altura.md)
    public string AlturaRotulo { get; init; } = "";
    public string AlturaAjuda { get; init; } = "";
    public string AlturaRenteAoChao { get; init; } = "";
    public string AlturaDicaRenteAoChao { get; init; } = "";
    public string AlturaTornozelo { get; init; } = "";
    public string AlturaDicaTornozelo { get; init; } = "";
    public string AlturaCanela { get; init; } = "";
    public string AlturaDicaCanela { get; init; } = "";
    public string AlturaJoelho { get; init; } = "";
    public string AlturaDicaJoelho { get; init; } = "";
    public string AlturaCintura { get; init; } = "";
    public string AlturaDicaCintura { get; init; } = "";
    public string CoberturaRotulo { get; init; } = "";
    public string CoberturaPouca { get; init; } = "";
    public string CoberturaMetade { get; init; } = "";
    public string CoberturaQuaseToda { get; init; } = "";
    public string CoberturaFrasePouca { get; init; } = "";
    public string CoberturaFraseMetade { get; init; } = "";
    public string CoberturaFraseQuaseToda { get; init; } = "";
    public string EstadoRotulo { get; init; } = "";
    public string EstadoVerde { get; init; } = "";
    public string EstadoMeioSeco { get; init; } = "";
    public string EstadoSeco { get; init; } = "";
    public string ErroAltura { get; init; } = "";
    public string ErroCobertura { get; init; } = "";
    public string ErroEstado { get; init; } = "";
    public string VaiParaLotacao { get; init; } = "";

    /// <summary>O rótulo da altura ("Na canela"); minúsculo, entra no meio da frase ("na canela").</summary>
    public string Altura(AlturaCapim altura) => altura switch
    {
        AlturaCapim.RenteAoChao => AlturaRenteAoChao,
        AlturaCapim.Tornozelo => AlturaTornozelo,
        AlturaCapim.Canela => AlturaCanela,
        AlturaCapim.Joelho => AlturaJoelho,
        _ => AlturaCintura,
    };

    /// <summary>A cobertura no meio da frase da medida ("cobre metade do chão").</summary>
    public string CoberturaNaFrase(CoberturaDoChao cobertura) => cobertura switch
    {
        CoberturaDoChao.Pouca => CoberturaFrasePouca,
        CoberturaDoChao.Metade => CoberturaFraseMetade,
        _ => CoberturaFraseQuaseToda,
    };

    /// <summary>O rótulo do estado do capim ("Seco").</summary>
    public string Estado(EstadoDoCapim estado) => estado switch
    {
        EstadoDoCapim.Verde => EstadoVerde,
        EstadoDoCapim.MeioSeco => EstadoMeioSeco,
        _ => EstadoSeco,
    };
}

/// <summary>"Quando mudar o lote" no detalhe do pasto e a pergunta de quando o gado saiu.</summary>
public sealed class FrasesHoraDeMudar
{
    public string Titulo { get; init; } = "";
    public string Faixa { get; init; } = "";
    public string Explicacao { get; init; } = "";
    public string ComGanho { get; init; } = "";
    public string Base { get; init; } = "";
    public string BaseAproximada { get; init; } = "";
    public string SemSaidas { get; init; } = "";
    public string UmaSaida { get; init; } = "";
    public string SaidasSemFoto { get; init; } = "";
    public string PoucoHistorico { get; init; } = "";
    public string PoucasFotos { get; init; } = "";
    public string NaoEstaCaindo { get; init; } = "";
    public string JaNoPonto { get; init; } = "";
    public string Longe { get; init; } = "";
    public string Aprende { get; init; } = "";
    public string Contar { get; init; } = "";
    public string Recontar { get; init; } = "";
    public string Legenda { get; init; } = "";
    public string FaixaGrafico { get; init; } = "";
    public string Mudei { get; init; } = "";
    public string MudeiNota { get; init; } = "";
    public string Pergunta { get; init; } = "";
    public string PerguntaAjuda { get; init; } = "";
    public string PerguntaNota { get; init; } = "";
    public string Salvo { get; init; } = "";
}

/// <summary>Rótulos dos componentes de tela limpa (Ver mais, confirmação em destaque, voltar do celular).</summary>
/// <summary>Painel da fazenda no Início (<see cref="ServicoPainelGerencial"/>).</summary>
public sealed class FrasesPainel
{
    public string Titulo { get; init; } = "";
    public string Ajuda { get; init; } = "";
    public string Pastagens { get; init; } = "";
    public string Agua { get; init; } = "";
    public string Rebanho { get; init; } = "";
    public string Financeiro { get; init; } = "";
    public string Planejamento { get; init; } = "";
    public string PedeAtencao { get; init; } = "";
    public string PedemAtencao { get; init; } = "";
    public string Condicao { get; init; } = "";
    public string CondicaoBoa { get; init; } = "";
    public string CondicaoUma { get; init; } = "";
    public string CondicaoVarias { get; init; } = "";

    /// <summary>
    /// "3 de 6 pastos mais secos que nos outros anos, nesta época.": a mesma frase no painel do Início e no alto de
    /// "Meus pastos" (o produtor toca no número e encontra o mesmo número do outro lado).
    /// </summary>
    public string CondicaoDosPastos(int secos, int total) => secos switch
    {
        0 => CondicaoBoa,
        1 => Frases.Preencher(CondicaoUma, ("m", total)),
        _ => Frases.Preencher(CondicaoVarias, ("n", secos), ("m", total)),
    };
    public string SemLeitura { get; init; } = "";
    public string Descanso { get; init; } = "";
    public string DescansoValor { get; init; } = "";
    public string Vedados { get; init; } = "";
    public string UmPasto { get; init; } = "";
    public string VariosPastos { get; init; } = "";
    public string Represas { get; init; } = "";
    public string RepresaUma { get; init; } = "";
    public string RepresasVarias { get; init; } = "";
    public string SemRepresa { get; init; } = "";
    public string FotoAgua { get; init; } = "";
    public string Animais { get; init; } = "";
    public string AnimaisValor { get; init; } = "";
    public string UmAnimal { get; init; } = "";
    public string VariosAnimais { get; init; } = "";
    public string UmLote { get; init; } = "";
    public string VariosLotes { get; init; } = "";
    public string SemLote { get; init; } = "";
    public string Lotacao { get; init; } = "";
    public string LotacaoValor { get; init; } = "";
    public string Peso { get; init; } = "";
    public string SemPesoUm { get; init; } = "";
    public string SemPesoVarios { get; init; } = "";
    public string UltimaPesagem { get; init; } = "";
    public string Leite { get; init; } = "";
    public string LeiteValor { get; init; } = "";
    public string GastosMes { get; init; } = "";
    public string GastosAno { get; init; } = "";
    public string VendasAno { get; init; } = "";
    public string LoteMaisGastou { get; init; } = "";
    public string LoteValor { get; init; } = "";
    public string Alertas { get; init; } = "";
    public string AlertasNenhum { get; init; } = "";
    public string AlertasUm { get; init; } = "";
    public string AlertasVarios { get; init; } = "";
    public string Agora { get; init; } = "";
    public string Chuva { get; init; } = "";
    public string ChuvaValor { get; init; } = "";
    public string SemChuva { get; init; } = "";
    public string Simular { get; init; } = "";
    public string VisaoGeral { get; init; } = "";
    public string Hoje { get; init; } = "";
    public string DespesasMes { get; init; } = "";
    public string VerDespesas { get; init; } = "";
    public string LancarDespesa { get; init; } = "";
    public string AguaNumero { get; init; } = "";
    public string VerAgua { get; init; } = "";
    public string CadastrarRepresa { get; init; } = "";
    public string VerRebanho { get; init; } = "";
    public string CadastrarLote { get; init; } = "";
    public string CondicaoPastos { get; init; } = "";
    public string VerPastagens { get; init; } = "";
    public string Boa { get; init; } = "";
    public string PastosSecos { get; init; } = "";
    public string SemDesenho { get; init; } = "";
    public string SemLeituraCurta { get; init; } = "";
    public string PastosBoaDetalhe { get; init; } = "";
    public string PastoSecoDetalhe { get; init; } = "";
    public string PastosSecosDetalhe { get; init; } = "";
    public string SemDesenhoDetalhe { get; init; } = "";
    public string SemLeituraDetalhe { get; init; } = "";
    public string AutonomiaEstimada { get; init; } = "";
    public string AutonomiaDetalhe { get; init; } = "";
    public string AutonomiaSuplemento { get; init; } = "";
    public string AutonomiaGuardada { get; init; } = "";
    public string SoPastoCurta { get; init; } = "";
    public string AutonomiaSoPasto { get; init; } = "";
    public string EmUmLote { get; init; } = "";
    public string EmVariosLotes { get; init; } = "";
    public string AguaUmaDetalhe { get; init; } = "";
    public string AguaVariasDetalhe { get; init; } = "";
    public string VerPrevisao { get; init; } = "";
    public string InformarComida { get; init; } = "";
    public string UmDia { get; init; } = "";
    public string VariosDias { get; init; } = "";
    public string Acabou { get; init; } = "";
    public string NaoAcabaCurta { get; init; } = "";
    public string MaisDeUmAnoCurta { get; init; } = "";
    public string FaltaLancar { get; init; } = "";
    public string AtencaoTitulo { get; init; } = "";
    public string AtencaoUm { get; init; } = "";
    public string AtencaoMais { get; init; } = "";
    public string EmDiaTitulo { get; init; } = "";
    public string FinanceiroSub { get; init; } = "";
    public string ResultadoTitulo { get; init; } = "";
    public string ResultadoFrase { get; init; } = "";
    public string NadaLancado { get; init; } = "";
    public string GraficoRotulo { get; init; } = "";
    public string GraficoUmMes { get; init; } = "";
    public string VerDetalhes { get; init; } = "";
    public string Preparar { get; init; } = "";
    public string PrepararAjuda { get; init; } = "";
    public string Configuracao { get; init; } = "";
    public string ProgressoRotulo { get; init; } = "";
    public string ProgressoValor { get; init; } = "";
    public string Concluido { get; init; } = "";
    public string EMaisEtapas { get; init; } = "";
    public string Continuar { get; init; } = "";
    public string DeixarParaDepois { get; init; } = "";
    public string MaisInformacoes { get; init; } = "";
    public string DeixarParaDepoisCurto { get; init; } = "";
    public string DeixarParaDepoisAjuda { get; init; } = "";
    public string MaisInformacoesAjuda { get; init; } = "";
    public string Rebrota { get; init; } = "";
    public string TudoDaFazenda { get; init; } = "";
    public IReadOnlyList<string> MesesCurtos { get; init; } = [];
    public string AutonomiaAcabou { get; init; } = "";
}

public sealed class FrasesTelaLimpa
{
    public string VerMais { get; init; } = "";
    public string VerMenos { get; init; } = "";
    public string LegendaMapa { get; init; } = "";
    public string MapaRepresa { get; init; } = "";
    public string MapaLimite { get; init; } = "";
    public string VerTodos { get; init; } = "";
    public string ComoFunciona { get; init; } = "";
    public string JaSalvo { get; init; } = "";
    public string RestoOpcional { get; init; } = "";
    public string SeQuiserComplete { get; init; } = "";
    public string MaisDetalhes { get; init; } = "";
    public string Opcional { get; init; } = "";
    public string FecharConfirmacao { get; init; } = "";
    public string VoltarMenu { get; init; } = "";
    public string VoltarInicio { get; init; } = "";
    public string VoltarPastos { get; init; } = "";
}

public sealed class FrasesRepresa
{
    public string Recebe { get; init; } = "";
    public string Titulo { get; init; } = "";
    public string PoucasFotos { get; init; } = "";
    public string NuncaViuAgua { get; init; } = "";
    public string SemFotoRecente { get; init; } = "";
    public string Seca { get; init; } = "";
    public string SecaComGado { get; init; } = "";
    public string Duracao { get; init; } = "";
    public string MaisDeUmAno { get; init; } = "";
    public string MaisDeUmAnoCurto { get; init; } = "";
    public string JaNoFim { get; init; } = "";
    public string Espelho { get; init; } = "";
    public string FaixaSemProfundidade { get; init; } = "";
    public string FaixaComProfundidade { get; init; } = "";
    public string Gado { get; init; } = "";
    public string ComGanho { get; init; } = "";
    public string ComGanhoUmDia { get; init; } = "";
    public string MetadeDoGado { get; init; } = "";
    public string MetadeDoGadoMaisDeUmAno { get; init; } = "";
    public string SemGado { get; init; } = "";
    public string Pequena { get; init; } = "";
    public string Fonte { get; init; } = "";
    public string PerguntaProfundidade { get; init; } = "";
    public string QuemBebe { get; init; } = "";
    public string SecaIncerteza { get; init; } = "";
    public string ComparacaoAnoPassado { get; init; } = "";
    public string Coberta { get; init; } = "";
    public string CobertaSemNivel { get; init; } = "";
    public string InformeNivel { get; init; } = "";
    public string NivelAntigo { get; init; } = "";
    public string NivelInformado { get; init; } = "";
    public string VaziaInformada { get; init; } = "";
    public string InformeTamanho { get; init; } = "";
    public string FonteInformada { get; init; } = "";
    public string FonteCoberta { get; init; } = "";
    public string PerguntaNivel { get; init; } = "";
    public string PerguntaTamanho { get; init; } = "";
    public string PerguntaCoberta { get; init; } = "";
    public string AjudaCoberta { get; init; } = "";
    public string SeloInformada { get; init; } = "";
    public string NivelEm { get; init; } = "";
    public string NoPasto { get; init; } = "";
    public string Convite { get; init; } = "";
    public string Cadastrada { get; init; } = "";
    public string OndeFicaTitulo { get; init; } = "";
    public string OndeFicaAjuda { get; init; } = "";
    public string SemPontoTitulo { get; init; } = "";
    public string SemPontoTexto { get; init; } = "";
    public string SemPontoTextoSemPasto { get; init; } = "";
    public string MarcarAgora { get; init; } = "";
    public string CadastrarSemMarcar { get; init; } = "";
    public string SubtituloCadastro { get; init; } = "";
    public string SabeMais { get; init; } = "";
    public string AjudaTamanhoCurta { get; init; } = "";
    public string AjudaTamanhoMais { get; init; } = "";
    public string AjudaProfundidadeCurta { get; init; } = "";
    public string AjudaProfundidadeMais { get; init; } = "";
    public string PorQue { get; init; } = "";
    public string CadastradaTitulo { get; init; } = "";
    public string PendenciaPonto { get; init; } = "";
    public string PendenciaProfundidade { get; init; } = "";
    public string InformarAgora { get; init; } = "";
    public string PendenciaTamanho { get; init; } = "";
    public string MudarNome { get; init; } = "";
    public string Situacao { get; init; } = "";
    public string Intro { get; init; } = "";
    public string ComoFuncionaSatelite { get; init; } = "";
    public string ComoFuncionaLimite { get; init; } = "";
    public string AtencaoNenhuma { get; init; } = "";
    public string AtencaoUma { get; init; } = "";
    public string AtencaoVarias { get; init; } = "";
    public string AtalhosTitulo { get; init; } = "";
    public string QualidadeTitulo { get; init; } = "";
    public string FontesTitulo { get; init; } = "";
    public string ContagemUma { get; init; } = "";
    public string ContagemVarias { get; init; } = "";
    public string UsarGps { get; init; } = "";
    public string PontoMarcado { get; init; } = "";
    public string PontoNoPasto { get; init; } = "";
    public string PontoForaDosPastos { get; init; } = "";
    public string PontoEmOutroPasto { get; init; } = "";
    public string SemGps { get; init; } = "";
    public string MapaRotulo { get; init; } = "";
    public string MarcarNoMapa { get; init; } = "";
    public string MarcarTitulo { get; init; } = "";
    public string MarcarAjuda { get; init; } = "";
    public string SemPonto { get; init; } = "";
    public string PontoSalvo { get; init; } = "";
    public string SalvarPonto { get; init; } = "";
    public string TirarPergunta { get; init; } = "";
    public string TirarAjuda { get; init; } = "";
    public string TirarLotes { get; init; } = "";
    public string TirarLotesVarios { get; init; } = "";
    public string TirarBotao { get; init; } = "";
    public string Tirada { get; init; } = "";
    public string TiradaResto { get; init; } = "";
    public string Tiradas { get; init; } = "";
    public string TiradaPor { get; init; } = "";
    public string VoltarParaLista { get; init; } = "";
    public string Voltou { get; init; } = "";
    public string VoltouResto { get; init; } = "";
}

public sealed class FrasesDivisao
{
    public string Selo { get; init; } = "";
    public string AguardandoConferencia { get; init; } = "";
    public string AguardandoFoto { get; init; } = "";
    public string Antes { get; init; } = "";
    public string Convite { get; init; } = "";
    /// <summary>Botão que abre as ferramentas embaixo do mapa dos pastos.</summary>
    public string Ferramentas { get; init; } = "";
    public string LinhaInvalida { get; init; } = "";
    public string LinhaCruzada { get; init; } = "";
    public string SobreACerca { get; init; } = "";
    public string NaoAtravessou { get; init; } = "";
    public string MaisDeDuasPartes { get; init; } = "";
    public string PartePequena { get; init; } = "";
    public string JuntarIndisponivel { get; init; } = "";
    public string JuntarMesmaArea { get; init; } = "";
    public string JuntarNaoEncostam { get; init; } = "";
    public string JuntarTiposDiferentes { get; init; } = "";
    public string JuntarReservaDiferente { get; init; } = "";
}

/// <summary>"O que merece sua atenção?" e "O que isso significa?" (<see cref="ServicoAtencao"/>).</summary>
public sealed class FrasesAtencao
{
    public string MaisCertezaPasto { get; init; } = "";
    public string MaisCertezaProfundidade { get; init; } = "";
    public string Titulo { get; init; } = "";
    public string Nada { get; init; } = "";
    public string PorQuePastoSeco { get; init; } = "";
    public string PorQuePastoMuitoSeco { get; init; } = "";
    public string PorQueCaatingaSeca { get; init; } = "";
    public string ConferirPasto { get; init; } = "";
    public string SemImagem { get; init; } = "";
    public string SemImagemRotulo { get; init; } = "";
    public string PorQueSemImagem { get; init; } = "";
    public string ConferirSemImagem { get; init; } = "";
    public string PorQueAguaAcabando { get; init; } = "";
    public string ConferirAguaAcabando { get; init; } = "";
    public string PorQueAguaAtencao { get; init; } = "";
    public string ConferirAguaAtencao { get; init; } = "";
    public string PorQueAguaNaoIdentificada { get; init; } = "";
    public string ConferirAguaNaoIdentificada { get; init; } = "";
    public string PorQueAguaVaziaInformada { get; init; } = "";
    public string ConferirAguaVaziaInformada { get; init; } = "";
    public string Profundidade { get; init; } = "";
    public string ProfundidadeRotulo { get; init; } = "";
    public string PorQueProfundidade { get; init; } = "";
    public string ConferirProfundidade { get; init; } = "";
    public string ProfundidadeVarias { get; init; } = "";
    public string ConferirProfundidadeVarias { get; init; } = "";
    public string AjudaTitulo { get; init; } = "";
    public FrasesSignificado Significado { get; init; } = new();
}

/// <summary>A situação em palavras do dia a dia, por tipo de área (mesmas chaves da situação).</summary>
public sealed class FrasesSignificado
{
    public FrasesSituacao Pasto { get; init; } = new();
    public FrasesSituacao Caatinga { get; init; } = new();
}

/// <summary>"Não bate com o que vejo" no cartão do pasto (<see cref="AvisoDoPasto"/>).</summary>
public sealed class FrasesAvisoPasto
{
    public string Avisar { get; init; } = "";
    /// <summary>Marca: {data}.</summary>
    public string Avisou { get; init; } = "";
    public string ContarMais { get; init; } = "";
    public string Exemplo { get; init; } = "";
    public string Foto { get; init; } = "";
    public string Enviar { get; init; } = "";
    public string Recebido { get; init; } = "";
    public string Desfazer { get; init; } = "";
}

/// <summary>Funcionar sem sinal: faixa do topo e fila de lançamentos guardados no celular. O JavaScript recebe estes textos embutidos na página.</summary>
public sealed class FrasesSemSinal
{
    public string DescricaoLeite { get; init; } = "";
    public string DescricaoVendaLeite { get; init; } = "";
    public string Faixa { get; init; } = "";
    public string FaixaSemData { get; init; } = "";
    public string EsperandoUm { get; init; } = "";
    public string EsperandoVarios { get; init; } = "";
    public string CorrigirUm { get; init; } = "";
    public string CorrigirVarios { get; init; } = "";
    public string EnviarAgora { get; init; } = "";
    public string Enviando { get; init; } = "";
    public string VerFila { get; init; } = "";
    public string EnviadosUm { get; init; } = "";
    public string EnviadosVarios { get; init; } = "";
    public string GuardadoTitulo { get; init; } = "";
    public string GuardadoTexto { get; init; } = "";
    public string PrecisaSinal { get; init; } = "";
    public string EntrarDeNovo { get; init; } = "";
    public string SairComFila { get; init; } = "";
    public string PaginaTitulo { get; init; } = "";
    public string PaginaTexto { get; init; } = "";
    public string TelaNaoGuardada { get; init; } = "";
    public string EntrarSemSinal { get; init; } = "";
    public string FilaVazia { get; init; } = "";
    public string EsperandoTitulo { get; init; } = "";
    public string CorrigirTitulo { get; init; } = "";
    public string CorrigirTexto { get; init; } = "";
    public string AbrirParaCorrigir { get; init; } = "";
    public string Descartar { get; init; } = "";
    public string DescartarConfirmar { get; init; } = "";
    public string LancadoEm { get; init; } = "";
    public string VoltarInicio { get; init; } = "";
    public string JaRegistrado { get; init; } = "";
    public string DescricaoPesagem { get; init; } = "";
    public string DescricaoAnimal { get; init; } = "";
    public string DescricaoPesagemAnimal { get; init; } = "";
    public string DescricaoMudar { get; init; } = "";
    public string DescricaoCurral { get; init; } = "";
    public string DescricaoTrato { get; init; } = "";
    public string DescricaoRacao { get; init; } = "";
    public string DescricaoCompra { get; init; } = "";
    public string DescricaoContagem { get; init; } = "";
    public string DescricaoSaida { get; init; } = "";
    public string DescricaoCapim { get; init; } = "";
    public string DescricaoCorte { get; init; } = "";
    public string DescricaoVedacao { get; init; } = "";
    public string DescricaoEscore { get; init; } = "";
    public string DescricaoRetorno { get; init; } = "";
    public string DescricaoSaidaPasto { get; init; } = "";
    public string DescricaoSaude { get; init; } = "";
    public string DescricaoSaudeLote { get; init; } = "";
    public string DescricaoRemedio { get; init; } = "";
    public string DescricaoEstrutura { get; init; } = "";
    public string DescricaoRepresa { get; init; } = "";
    public string DescricaoNivelRepresa { get; init; } = "";
    public string DescricaoOcorrencia { get; init; } = "";
    public string DescricaoVenda { get; init; } = "";
    public string DescricaoCorteCampo { get; init; } = "";
    public string DescricaoReservaCampo { get; init; } = "";
    public string DescricaoAnalise { get; init; } = "";
    public string DescricaoMedidaCapim { get; init; } = "";
    public string DescricaoSolo { get; init; } = "";
    public string DescricaoExameSolo { get; init; } = "";
    public string DescricaoFamacha { get; init; } = "";
    public string DescricaoCusto { get; init; } = "";
    public string DescricaoDespesa { get; init; } = "";
    public string DescricaoProtocolo { get; init; } = "";
    public string TelasGuardando { get; init; } = "";
    public string TelasProntas { get; init; } = "";
    public string TelasIncompletas { get; init; } = "";
}

/// <summary>Saúde do rebanho em "O que merece sua atenção?" (ServicoSaude).</summary>
public sealed class FrasesSaude
{
    public string Registrado { get; init; } = "";
    public string VerSaudeDoRebanho { get; init; } = "";
    public string SalvarLancamento { get; init; } = "";
    public string RemedioGuardado { get; init; } = "";
    public string GuardarRemedio { get; init; } = "";
    public string DoseAtrasadaRotulo { get; init; } = "";
    public string DoseSemanaRotulo { get; init; } = "";
    public string DoseAtrasada { get; init; } = "";
    public string DoseSemana { get; init; } = "";
    public string PorQueDose { get; init; } = "";
    public string ConferirDose { get; init; } = "";
    public string RemedioVencidoRotulo { get; init; } = "";
    public string RemedioVencendoRotulo { get; init; } = "";
    public string RemedioVencido { get; init; } = "";
    public string RemedioVencendo { get; init; } = "";
    public string PorQueRemedio { get; init; } = "";
    public string ConferirRemedio { get; init; } = "";
    public string PesoRotulo { get; init; } = "";
    public string Peso { get; init; } = "";
    public string PorQuePeso { get; init; } = "";
    public string ConferirPeso { get; init; } = "";
    public string Privacidade { get; init; } = "";
    public string CarenciaTitulo { get; init; } = "";
    public string CarenciaRotulo { get; init; } = "";
    public string CarenciaAjuda { get; init; } = "";
    public string CarenciaVenda { get; init; } = "";
    public string CarenciaSemAbate { get; init; } = "";
    public string CarenciaErro { get; init; } = "";
    public string CarenciaAte { get; init; } = "";
}

/// <summary>Manutenção da fazenda em "O que merece sua atenção?" (ServicoManutencao).</summary>
public sealed class FrasesManutencao
{
    public string ProblemaRotulo { get; init; } = "";
    public string Problema { get; init; } = "";
    public string PorQueProblema { get; init; } = "";
    public string PorQueProblemaAgua { get; init; } = "";
    public string ConferirProblema { get; init; } = "";
    public string RevisaoRotulo { get; init; } = "";
    public string Revisao { get; init; } = "";
    public string PorQueRevisao { get; init; } = "";
    public string ConferirRevisao { get; init; } = "";
    public string MedidasTitulo { get; init; } = "";
    public string MedidasAjuda { get; init; } = "";
    public string QuantidadeRotulo { get; init; } = "";
    public string ComprimentoRotulo { get; init; } = "";
    public string ComprimentoAjuda { get; init; } = "";
    public string LitrosRotulo { get; init; } = "";
    public string ExtensaoRotulo { get; init; } = "";
    public string ExtensaoAjuda { get; init; } = "";
    public string QuantidadeErro { get; init; } = "";
    public string ComprimentoErro { get; init; } = "";
    public string LitrosErro { get; init; } = "";
    public string ExtensaoErro { get; init; } = "";
    public string CadaDe { get; init; } = "";
    public string ComTotal { get; init; } = "";
    public string MetrosDeCocho { get; init; } = "";
    public string MetrosDeCerca { get; init; } = "";
    public string Litros { get; init; } = "";
    public string EmPastos { get; init; } = "";
    public string SalvarMedidas { get; init; } = "";
    public string MedidasSalvas { get; init; } = "";
    public string LancarCompra { get; init; } = "";
    public string LancarCompraAjuda { get; init; } = "";
    public string LancarOutraCompra { get; init; } = "";
    public string CompraLancada { get; init; } = "";
    public string VerDespesa { get; init; } = "";
    public string CompraRotulo { get; init; } = "";
    public string CompraAjuda { get; init; } = "";
    public string CompraDia { get; init; } = "";
    public string CadastradaComCompra { get; init; } = "";
    public string CustoRotulo { get; init; } = "";
    public string CustoAjuda { get; init; } = "";
    public string CustoJaLancado { get; init; } = "";
    public string CustoOutro { get; init; } = "";
    public string CustoNasContas { get; init; } = "";
    public string CompraDescricao { get; init; } = "";
    public string Cadastrada { get; init; } = "";
    public string CadastradaTitulo { get; init; } = "";
    public string RevisaoEFoto { get; init; } = "";
    public string HistoricoN { get; init; } = "";
    public string MedicoesN { get; init; } = "";
    public string PipaTitulo { get; init; } = "";
    public string PipaAjuda { get; init; } = "";
    public string PipaLitrosRotulo { get; init; } = "";
    public string PipaLitrosAjuda { get; init; } = "";
    public string PipaValorRotulo { get; init; } = "";
    public string PipaValorAjuda { get; init; } = "";
    public string PipaDia { get; init; } = "";
    public string PipaNivelRotulo { get; init; } = "";
    public string PipaNivelAjuda { get; init; } = "";
    public string PipaBotao { get; init; } = "";
    public string PipaSalvo { get; init; } = "";
    public string PipaSalvoDetalhe { get; init; } = "";
    public string PipaComNivel { get; init; } = "";
    public string PipaSemNivel { get; init; } = "";
    public string PipaLitros { get; init; } = "";
    public string PipaHistoricoN { get; init; } = "";
    public string PipaNenhum { get; init; } = "";
    public string PipaResumoUm { get; init; } = "";
    public string PipaResumoVarios { get; init; } = "";
    public string PipaResumoGasto { get; init; } = "";
    public string PipaExcluirPergunta { get; init; } = "";
    public string PipaExcluido { get; init; } = "";
    public string PipaExcluidoDetalhe { get; init; } = "";
    public string PipaNaoEncontrado { get; init; } = "";
    public string PipaDespesa { get; init; } = "";
    public string PipaErroDia { get; init; } = "";
    public string PipaErroDiaFuturo { get; init; } = "";
    public string PipaErroLitros { get; init; } = "";
    public string PipaErroMaisQueCabe { get; init; } = "";
    public string PipaErroValor { get; init; } = "";
    public string PipaErroNivel { get; init; } = "";
    public string PipaErroNivelAntigo { get; init; } = "";
    public string AguaDaFonte { get; init; } = "";
    public string CompletarLancar { get; init; } = "";
    public string CadastradaDetalhe { get; init; } = "";
    public string CadastradaCompra { get; init; } = "";
    public string CochoTitulo { get; init; } = "";
    public string CochoDa { get; init; } = "";
    public string CochoFalta { get; init; } = "";
    public string CochoNenhum { get; init; } = "";
    public string CochoSemMedida { get; init; } = "";
    public string CochoSemGado { get; init; } = "";
    public string CochoSemPasto { get; init; } = "";
    public string CochoComProblema { get; init; } = "";
    public string CochoRotulo { get; init; } = "";
    public string CochoCurto { get; init; } = "";
    public string CochoCurtoNenhum { get; init; } = "";
    public string PorQueCocho { get; init; } = "";
    public string ConferirCocho { get; init; } = "";
    public string AfetadosRotulo { get; init; } = "";
    public string AfetadosAjuda { get; init; } = "";
    public string AfetadosErro { get; init; } = "";
    public string Afetados { get; init; } = "";
    public string ComProblema { get; init; } = "";
    public string TodosComProblema { get; init; } = "";
    public string MudarTitulo { get; init; } = "";
    public string MudarAjuda { get; init; } = "";
    public string MudarQuantos { get; init; } = "";
    public string MudarDestino { get; init; } = "";
    public string MudarDestinoVazio { get; init; } = "";
    public string MudarJuntar { get; init; } = "";
    public string MudarPasto { get; init; } = "";
    public string MudarNome { get; init; } = "";
    public string MudarNomeAjuda { get; init; } = "";
    public string MudarDia { get; init; } = "";
    public string MudarBotao { get; init; } = "";
    public string MudarErroQuantos { get; init; } = "";
    public string MudarErroDestino { get; init; } = "";
    public string MudarErroNaoTem { get; init; } = "";
    public string MudarFeita { get; init; } = "";
    public string MudarSaiu { get; init; } = "";
    public string MudarVeio { get; init; } = "";
    public string MudarTodo { get; init; } = "";
    public string SemPasto { get; init; } = "";
    public string MudancasTitulo { get; init; } = "";
}

/// <summary>Autonomia da fazenda (ServicoAutonomia).</summary>
public sealed class FrasesAutonomia
{
    public string CarroPipa { get; init; } = "";
    public string VaiParaReserva { get; init; } = "";
    public string RecebeReserva { get; init; } = "";
    public string Titulo { get; init; } = "";
    public string SimularAjuda { get; init; } = "";
    public string SemRebanho { get; init; } = "";
    public string SemRebanhoBotao { get; init; } = "";
    public string Comida { get; init; } = "";
    public string Agua { get; init; } = "";
    public string Primeiro { get; init; } = "";
    public string ComidaSemDado { get; init; } = "";
    public string Suplemento { get; init; } = "";
    public string AguaSemDado { get; init; } = "";
    public string Faixa { get; init; } = "";
    public string FaixaUmDia { get; init; } = "";
    public string FaixaPodeFaltar { get; init; } = "";
    public string JaAcabou { get; init; } = "";
    public string MaisDeUmAno { get; init; } = "";
    public string NaoAcaba { get; init; } = "";
    public string NaoAcabaNota { get; init; } = "";
    public string PorDia { get; init; } = "";
    public string Litros { get; init; } = "";
    public string LitrosUteis { get; init; } = "";
    public string LitrosPorDia { get; init; } = "";
    public string SemContagem { get; init; } = "";
    public string SemNivel { get; init; } = "";
    public string NivelVelho { get; init; } = "";
    public string RepresaSemAgua { get; init; } = "";
    public string FaltaComida { get; init; } = "";
    public string QuemComeUm { get; init; } = "";
    public string QuemComeVarios { get; init; } = "";
    public string FaltaEstoque { get; init; } = "";
    public string FaltaEstoqueParecido { get; init; } = "";
    public string GuardadaLinha { get; init; } = "";
    public string GuardadaLinhaSemDias { get; init; } = "";
    public string GuardadaNoCampo { get; init; } = "";
    public string GuardadaSemPeso { get; init; } = "";
    public string Guardada { get; init; } = "";
    public string GuardadaItem { get; init; } = "";
    public string GuardadaItemSemDias { get; init; } = "";
    public string GuardadaSo { get; init; } = "";
    public string SoPasto { get; init; } = "";
    public string DestaqueSoPasto { get; init; } = "";
    public string DetalheSoPasto { get; init; } = "";
    public string NotaSoPasto { get; init; } = "";
    public string DestaqueGuardada { get; init; } = "";
    public string DetalheGuardada { get; init; } = "";
    public string NotaGuardada { get; init; } = "";
    public string FaltaAgua { get; init; } = "";
    public string Pasto { get; init; } = "";
    public string CurtaRotulo { get; init; } = "";
    public string Curta { get; init; } = "";
    public string PorQueComida { get; init; } = "";
    public string PorQueAgua { get; init; } = "";
    public string Conferir { get; init; } = "";
    public string ComoFunciona { get; init; } = "";
    public string BalancoTitulo { get; init; } = "";
    public string BalancoResumo { get; init; } = "";
    public string BalancoResumoUma { get; init; } = "";
    public string BalancoSemDado { get; init; } = "";
    public string SeSecarTitulo { get; init; } = "";
    public string SeSecarResumo { get; init; } = "";
    public string SeSecarSemOutra { get; init; } = "";
    public string MemoriaTitulo { get; init; } = "";
    public string MemoriaResumo { get; init; } = "";
    public string MemoriaResumoUm { get; init; } = "";
    public string FaltaTitulo { get; init; } = "";
    public string FaltaBotao { get; init; } = "";
    public string DetalhesTitulo { get; init; } = "";
    public string Simular { get; init; } = "";
    public string LadoComida { get; init; } = "";
    public string LadoSoPasto { get; init; } = "";
    public string LadoSuplemento { get; init; } = "";
    public string NotaSuplemento { get; init; } = "";
    public string LadoAgua { get; init; } = "";
    public string DestaqueFalta { get; init; } = "";
    public string DetalheFaltaComida { get; init; } = "";
    public string DetalheFaltaAgua { get; init; } = "";
    public string DestaqueNaoAcaba { get; init; } = "";
    public string DetalheNaoAcaba { get; init; } = "";
    public string DestaqueJaAcabou { get; init; } = "";
    public string DetalheJaAcabou { get; init; } = "";
    public string DestaqueDias { get; init; } = "";
    public string DetalheDias { get; init; } = "";
    public string DestaquePodeFaltar { get; init; } = "";
    public string DetalhePodeFaltar { get; init; } = "";
    public string DicaProfundidade { get; init; } = "";
    public string DetalheUmDia { get; init; } = "";
    public string AcabaPrimeiro { get; init; } = "";
    public string FaltaResumo { get; init; } = "";
    public string FaltaResumoUma { get; init; } = "";
    public string ESeTitulo { get; init; } = "";
    public string ComidaAcabou { get; init; } = "";
    public string SuplementoAcabou { get; init; } = "";
    public string AguaAcabou { get; init; } = "";
    public string NotaJaAcabou { get; init; } = "";
    public string CurtaAcabou { get; init; } = "";
}

/// <summary>Água do lote: o cartão na tela do lote, a tela Água do lote e o aviso depois de salvar. Ver <see cref="ServicoAguaDoLote"/>.</summary>
public sealed class FrasesAguaDoLote
{
    public string Titulo { get; init; } = "";
    public string BebeEm { get; init; } = "";
    public string SeAcabar { get; init; } = "";
    public string NaoMarcado { get; init; } = "";
    public string NaoMarcadoTexto { get; init; } = "";
    public string Escolher { get; init; } = "";
    public string Mudar { get; init; } = "";
    public string PrincipalPergunta { get; init; } = "";
    public string PrincipalAjuda { get; init; } = "";
    public string ReservaPergunta { get; init; } = "";
    public string ReservaAjuda { get; init; } = "";
    public string NenhumaOutra { get; init; } = "";
    public string SemFonte { get; init; } = "";
    public string Salvar { get; init; } = "";
    public string EscolhaPrincipal { get; init; } = "";
    public string EscolhaDaLista { get; init; } = "";
    public string ReservaIgual { get; init; } = "";
    public string SalvoTitulo { get; init; } = "";
    public string SalvoBebe { get; init; } = "";
    public string SalvoReserva { get; init; } = "";
    public string SalvoSemReserva { get; init; } = "";
    public string JaEstavaTitulo { get; init; } = "";
    public string JaEstavaTexto { get; init; } = "";
    public string VerConta { get; init; } = "";
    public string NaoEstaNaLista { get; init; } = "";
    public string CadastrarRepresa { get; init; } = "";
    public string CadastrarOutra { get; init; } = "";
    public string VariasAjuda { get; init; } = "";
    public string SalvoBebeVarias { get; init; } = "";
    public string SalvoReservaVarias { get; init; } = "";
    public string ListaE { get; init; } = "";
    public string TambemBebeEmOutra { get; init; } = "";
}

/// <summary>Começo do inverno e veranico (tela Chuva e ponto de atenção). Ver <see cref="ServicoInverno"/>.</summary>
public sealed class FrasesInverno
{
    /// <summary>A época das chuvas da fazenda, numa linha, e de onde ela saiu (<see cref="EpocaDasChuvas"/>).</summary>
    public string Epoca { get; init; } = "";
    public string EpocaEspalhada { get; init; } = "";
    public string EpocaDaFazenda { get; init; } = "";
    public string EpocaComum { get; init; } = "";
    public string EpocaEspalhadaExplica { get; init; } = "";
    public string EpocaPoucosAnos { get; init; } = "";
    public string MaisCertezaPluviometro { get; init; } = "";
    /// <summary>A nota discreta da ureia no cartão, com a chuva que pegou ou espera confirmar (sem rótulo nem cor).</summary>
    public string NotaUreia { get; init; } = "";
    public string Titulo { get; init; } = "";
    public string Pegou { get; init; } = "";
    public string PegouPassado { get; init; } = "";
    public string Esperando { get; init; } = "";
    public string AindaNao { get; init; } = "";
    public string NaoPegou { get; init; } = "";
    public string FalsoComeco { get; init; } = "";
    public string SemDado { get; init; } = "";
    public string DadosAte { get; init; } = "";
    public string Veranico { get; init; } = "";
    public string VeranicoAteOFim { get; init; } = "";
    public string Plantar { get; init; } = "";
    public string Regra { get; init; } = "";
    public string AnoAAno { get; init; } = "";
    public string AnoPegou { get; init; } = "";
    public string AnoEsperando { get; init; } = "";
    public string AnoNaoPegou { get; init; } = "";
    public string AnoAindaNao { get; init; } = "";
    public string Onde { get; init; } = "";
    public string VeranicoRotulo { get; init; } = "";
    public string VeranicoPorQue { get; init; } = "";
    public string FaltaDado { get; init; } = "";
    public string AnoFaltaDado { get; init; } = "";
    public string EsperandoCurto { get; init; } = "";
    public string FaltamDias { get; init; } = "";
    public string SeloPegou { get; init; } = "";
    public string SeloEsperando { get; init; } = "";
    public string SeloAindaNao { get; init; } = "";
    public string SeloNaoPegou { get; init; } = "";
    public string SeloFaltaDado { get; init; } = "";
    public string ComoDecide { get; init; } = "";
    public string ResumoAnos { get; init; } = "";
    public string ResumoAnosNenhum { get; init; } = "";
    public string LegendaPegou { get; init; } = "";
    public string LegendaEsperando { get; init; } = "";
}

/// <summary>Calor no gado (ponto de atenção). Ver <see cref="ServicoCalor"/>.</summary>
public sealed class FrasesCalor
{
    public string PorQueLeite { get; init; } = "";
    public string Onde { get; init; } = "";
    public string Rotulo { get; init; } = "";
    public string RotuloEmergencia { get; init; } = "";
    public string UmDia { get; init; } = "";
    public string Dias { get; init; } = "";
    public string PorQue { get; init; } = "";
    public string Conferir { get; init; } = "";
}

/// <summary>Época de verme (ponto de atenção da saúde). Ver <see cref="ServicoVerminose"/>.</summary>
public sealed class FrasesVerminose
{
    public string Rotulo { get; init; } = "";
    public string OndePequenos { get; init; } = "";
    public string OndeGado { get; init; } = "";
    public string Vimos { get; init; } = "";
    public string MaisLotes { get; init; } = "";
    public string PorQuePequenos { get; init; } = "";
    public string PorQueGado { get; init; } = "";
    public string ConferirPequenos { get; init; } = "";
    public string ConferirGado { get; init; } = "";
}

/// <summary>Ureia na chegada das chuvas (ponto de atenção do lote e sino). Ver <see cref="ServicoUreiaNaChuva"/>.</summary>
public sealed class FrasesUreiaNaChuva
{
    public string Rotulo { get; init; } = "";
    public string ChuvaForte { get; init; } = "";
    public string Pegou { get; init; } = "";
    public string Comecou { get; init; } = "";
    public string Previsao { get; init; } = "";
    public string Lote { get; init; } = "";
    public string LoteNomeDiz { get; init; } = "";
    public string PorQue { get; init; } = "";
    public string Conferir { get; init; } = "";
    public string ConferirPrevisao { get; init; } = "";
    public string NotificacaoTitulo { get; init; } = "";
}

/// <summary>Avisos do sino do que pede ação (dose, vacina, pasto seco, represa baixa). Ver <see cref="ServicoAvisosDoSino"/>.</summary>
public sealed class FrasesAvisosDoSino
{
    public string DoseTitulo { get; init; } = "";
    public string SemVacinaTitulo { get; init; } = "";
    public string SemVacinaNunca { get; init; } = "";
    public string SemVacinaDesde { get; init; } = "";
    public string SemVacinaConferir { get; init; } = "";
    public string PastoSecoTitulo { get; init; } = "";
    public string RepresaBaixaTitulo { get; init; } = "";
}

/// <summary>Cartão "Como pode ficar" da área (previsão do modelo que passou no portão). Ver <see cref="ServicoPrevisaoPasto"/>.</summary>
public sealed class FrasesPrevisaoPasto
{
    public string Titulo { get; init; } = "";
    public string Linha { get; init; } = "";
    public string Condicao { get; init; } = "";
    public string SujeitoPasto { get; init; } = "";
    public string SujeitoCaatinga { get; init; } = "";
    public string MaisSeco { get; init; } = "";
    public string TendeMaisSeco { get; init; } = "";
    public string PertoDoNormal { get; init; } = "";
    public string TendeMaisVerde { get; init; } = "";
    public string MaisVerde { get; init; } = "";
}

/// <summary>O relatório de gastos do ano em PDF e os destaques da tela do relatório.</summary>
public sealed class FrasesRelatorioGastos
{
    public string Titulo { get; init; } = "";
    public string TituloAno { get; init; } = "";
    public string PeriodoAnoTodo { get; init; } = "";
    public string PeriodoAteHoje { get; init; } = "";
    public string FeitoEm { get; init; } = "";
    public string Pagina { get; init; } = "";
    public string Rodape { get; init; } = "";
    public string TotalAteAgora { get; init; } = "";
    public string TotalDoAno { get; init; } = "";
    public string Fixos { get; init; } = "";
    public string Despesas { get; init; } = "";
    public string Racao { get; init; } = "";
    public string RacaoCurto { get; init; } = "";
    public string Destaques { get; init; } = "";
    public string PorMes { get; init; } = "";
    public string MesAMes { get; init; } = "";
    public string Mes { get; init; } = "";
    public string Total { get; init; } = "";
    public string PorTipo { get; init; } = "";
    public string ParteDoTotal { get; init; } = "";
    public string PorLote { get; init; } = "";
    public string ComoFunciona { get; init; } = "";
    public string SemGastos { get; init; } = "";
    public string NadaNoMes { get; init; } = "";
    public string MaiorMes { get; init; } = "";
    public string Media { get; init; } = "";
    public string MaiorParte { get; init; } = "";
    public string MaiorTipo { get; init; } = "";
    public string ComparaMais { get; init; } = "";
    public string ComparaMenos { get; init; } = "";
    public string ComparaIgual { get; init; } = "";
    public string MenosDeUm { get; init; } = "";
    public string ParteFixos { get; init; } = "";
    public string ParteDespesas { get; init; } = "";
    public string ParteRacao { get; init; } = "";
    public string ParteIdas { get; init; } = "";
    public string BaixarPdf { get; init; } = "";
    public string BaixarPdfAjuda { get; init; } = "";
    public string ErroPdf { get; init; } = "";
    public string Planilha { get; init; } = "";
    public string ErroPlanilha { get; init; } = "";
    public string ConfiraInternet { get; init; } = "";
}

/// <summary>Relatório de seca para crédito e seguro (tela para imprimir). Ver <see cref="ServicoRelatorioSeca"/>.</summary>
public sealed class FrasesRelatorioSeca
{
    public string Titulo { get; init; } = "";
    public string Subtitulo { get; init; } = "";
    public string Link { get; init; } = "";
    public string LinkAjuda { get; init; } = "";
    public string Imprimir { get; init; } = "";
    public string ResumoChuva { get; init; } = "";
    public string ResumoPasto { get; init; } = "";
    public string SemDado { get; init; } = "";
    public string SemDadoCurto { get; init; } = "";
    public string EstacaoSeca { get; init; } = "";
    public string MuitoAbaixo { get; init; } = "";
    public string Abaixo { get; init; } = "";
    public string Normal { get; init; } = "";
    public string Acima { get; init; } = "";
    public string PastoMuitoSeco { get; init; } = "";
    public string PastoSeco { get; init; } = "";
    public string PastoVerde { get; init; } = "";
    public string Aviso { get; init; } = "";
    public string Conferido { get; init; } = "";
}

/// <summary>Chance de faltar comida e água antes da chuva (Autonomia e Visão geral). Ver <see cref="ServicoChanceDeFaltar"/>.</summary>
public sealed class FrasesChanceDeFaltar
{
    public string Titulo { get; init; } = "";
    public string Alguns { get; init; } = "";
    public string Todos { get; init; } = "";
    public string Nenhum { get; init; } = "";
    public string Explicacao { get; init; } = "";
}

/// <summary>
/// Campo de data e de mês em dd/mm/aaaa (datas.js): o navegador mostra o campo nativo no formato do aparelho
/// (mm/dd/yyyy num Chrome em inglês), por isso o produtor escreve num campo de texto e o nativo, escondido, leva o valor.
/// Marcas: {data}.
/// </summary>
public sealed class FrasesCampoData
{
    public string ModeloDia { get; init; } = "";
    public string ModeloMes { get; init; } = "";
    public string FormatoDia { get; init; } = "";
    public string FormatoMes { get; init; } = "";
    public string Obrigatorio { get; init; } = "";
    public string Depois { get; init; } = "";
    public string Antes { get; init; } = "";
    public string AbrirCalendario { get; init; } = "";
}

/// <summary>Seca longa (Visão geral, Autonomia e simulador). Ver <see cref="ServicoSecaLonga"/>.</summary>
public sealed class FrasesSecaLonga
{
    public string Titulo { get; init; } = "";
    public string Explicacao { get; init; } = "";
    public string Resumo { get; init; } = "";
    public string Chega { get; init; } = "";
    public string NoLimite { get; init; } = "";
    public string NaoChega { get; init; } = "";
    public string SemDado { get; init; } = "";
    public string HistoriaTitulo { get; init; } = "";
    public IReadOnlyList<string> Historia { get; init; } = [];
    public string HistoriaNota { get; init; } = "";
    public string ColunaSeca { get; init; } = "";
    public string ColunaComida { get; init; } = "";
    public string ColunaAgua { get; init; } = "";
    public string IgualEmTodas { get; init; } = "";
    public IReadOnlyList<FrasesDuracaoDeSeca> Duracoes { get; init; } = [];
}

/// <summary>Uma duração de seca: os dias, o nome curto ("1 ano") e com o que ela se parece ("como a seca de 2012").</summary>
public sealed class FrasesDuracaoDeSeca
{
    public int Dias { get; init; }
    public string Rotulo { get; init; } = "";
    public string Lembra { get; init; } = "";
    /// <summary>O "lembra" curto, para o cartão de escolher a seca no simulador.</summary>
    public string LembraCurto { get; init; } = "";
}

/// <summary>Um passo dos primeiros passos: o nome, o que fazer, por que importa e o texto do botão.</summary>
public sealed class FrasesPasso
{
    public string Titulo { get; init; } = "";
    public string OQueFazer { get; init; } = "";
    public string PorQue { get; init; } = "";
    public string Botao { get; init; } = "";
}

/// <summary>Primeiros passos da fazenda (<see cref="ServicoPrimeirosPassos"/>). Marcas: {feitos}, {total}, {nomes}, {mais}, {passo}.</summary>
public sealed class FrasesPrimeirosPassos
{
    public string Titulo { get; init; } = "";
    public string Explicacao { get; init; } = "";
    public string Essenciais { get; init; } = "";
    public string EssenciaisAjuda { get; init; } = "";
    public string Recomendados { get; init; } = "";
    public string RecomendadosAjuda { get; init; } = "";
    public string Preparo { get; init; } = "";
    public string SemDesenho { get; init; } = "";
    public string SemFoto { get; init; } = "";
    public string Progresso { get; init; } = "";
    public string Proximo { get; init; } = "";
    public string TudoPronto { get; init; } = "";
    public string VerTodos { get; init; } = "";
    public string Falta { get; init; } = "";
    public string FaltaEMais { get; init; } = "";
    public string FacaAntes { get; init; } = "";
    public string SemFonteDeAgua { get; init; } = "";
    public string NaoUso { get; init; } = "";
    public string NaoUsoAjuda { get; init; } = "";
    public string VoltarAMostrar { get; init; } = "";
    public string NaoUsoSalvo { get; init; } = "";
    public string VoltouSalvo { get; init; } = "";
    public string FazerDepois { get; init; } = "";
    public string FazerDepoisAjuda { get; init; } = "";
    public string FazerDepoisSalvo { get; init; } = "";
    public string ParaDepois { get; init; } = "";
    public string FazerAgora { get; init; } = "";
    public string Confirmar { get; init; } = "";
    public string ConfirmadoSalvo { get; init; } = "";
    public string Feitos { get; init; } = "";
    public string RecomendadosResumo { get; init; } = "";
    public Dictionary<string, FrasesPasso> Passos { get; init; } = [];

    /// <summary>As frases do passo, pela chave do JSON (o nome do passo com a primeira letra minúscula: "aguaDoLote").</summary>
    public FrasesPasso DoPasso(PassoInicial passo)
    {
        var nome = passo.ToString();
        return Passos.TryGetValue(char.ToLowerInvariant(nome[0]) + nome[1..], out var frases)
            ? frases
            : throw new InvalidOperationException($"Faltam as frases do passo {passo} no arquivo de frases.");
    }
}

/// <summary>Crédito rural: documentos e linhas do Banco do Brasil. Ver <see cref="ServicoCredito"/>.</summary>
public sealed class FrasesCredito
{
    public string Titulo { get; init; } = "";
    public string Explicacao { get; init; } = "";
    public string Aviso { get; init; } = "";
    public string EscolhaTitulo { get; init; } = "";
    public string EscolhaExplicacao { get; init; } = "";
    public string PerfilPergunta { get; init; } = "";
    public string ObjetivoPergunta { get; init; } = "";
    public string Mostrar { get; init; } = "";
    public string VerTodas { get; init; } = "";
    public string VerOutras { get; init; } = "";
    public string LinhasTitulo { get; init; } = "";
    public string LinhasTodas { get; init; } = "";
    public string LinhasFiltradas { get; init; } = "";
    public string NenhumaLinha { get; init; } = "";
    public string ParaQuem { get; init; } = "";
    public string Financia { get; init; } = "";
    public string NaFazenda { get; init; } = "";
    public string Pagamento { get; init; } = "";
    public string ComoPedir { get; init; } = "";
    public string DocumentosAMais { get; init; } = "";
    public string SoOsDeTodas { get; init; } = "";
    public string DocumentosTitulo { get; init; } = "";
    public string DocumentosExplicacao { get; init; } = "";
    public string AMaisTitulo { get; init; } = "";
    public string AMaisTodas { get; init; } = "";
    public string AMaisFiltradas { get; init; } = "";
    public string ParaQue { get; init; } = "";
    public string OndeTirar { get; init; } = "";
    public string PassosTitulo { get; init; } = "";
    public IReadOnlyList<string> Passos { get; init; } = [];
    public string DicasTitulo { get; init; } = "";
    public IReadOnlyList<string> Dicas { get; init; } = [];
    public string SecaTitulo { get; init; } = "";
    public string SecaTexto { get; init; } = "";
    public string RebrotaTitulo { get; init; } = "";
    public string RebrotaExplicacao { get; init; } = "";
    public string RebrotaSeca { get; init; } = "";
    public string RebrotaFinanceiro { get; init; } = "";
    public string RebrotaRebanho { get; init; } = "";
    public string Imprimir { get; init; } = "";
    public string Fonte { get; init; } = "";
    public string Partes { get; init; } = "";
    public string ParteLinhas { get; init; } = "";
    public string ParteDocumentos { get; init; } = "";
    public string ParteBanco { get; init; } = "";
    public string Conta { get; init; } = "";
    public string Pronto { get; init; } = "";
    public string SuaEscolha { get; init; } = "";
    public string TrocarEscolha { get; init; } = "";
    public string QualquerPerfil { get; init; } = "";
    public string QualquerObjetivo { get; init; } = "";
    public string ProximoDocumentos { get; init; } = "";
    public string ProximoBanco { get; init; } = "";
    public string VoltarLinhas { get; init; } = "";
    public string VerDocumentos { get; init; } = "";
    public string Tenho { get; init; } = "";
    public string NaoPreciso { get; init; } = "";
    public string Desfazer { get; init; } = "";
    public string AindaVale { get; init; } = "";
    public string MarcadoEm { get; init; } = "";
    public string NaoPrecisoTexto { get; init; } = "";
    public string ConferirValidade { get; init; } = "";
    public string Progresso { get; init; } = "";
    public string ProgressoCompleto { get; init; } = "";
    public string ProgressoAjuda { get; init; } = "";
    public string SalvoTenho { get; init; } = "";
    public string SalvoNaoPreciso { get; init; } = "";
    public string SalvoDesfeito { get; init; } = "";
    public Dictionary<string, FrasesOpcaoCredito> Perfis { get; init; } = [];
    public Dictionary<string, FrasesOpcaoCredito> Objetivos { get; init; } = [];
    public Dictionary<string, string> Grupos { get; init; } = [];
    public IReadOnlyList<FrasesDocumentoCredito> Documentos { get; init; } = [];
    public IReadOnlyList<FrasesLinhaCredito> Linhas { get; init; } = [];
}

/// <summary>Um perfil ou objetivo para o produtor escolher: o nome curto e o que ele quer dizer.</summary>
public sealed class FrasesOpcaoCredito
{
    public string Nome { get; init; } = "";
    public string Explicacao { get; init; } = "";
}

/// <param name="DeTodas">Pedido em toda linha (a lista básica); falso para os que só algumas linhas pedem.</param>
public sealed class FrasesDocumentoCredito
{
    public string Chave { get; init; } = "";
    public string Grupo { get; init; } = "";
    public bool DeTodas { get; init; }
    public string Nome { get; init; } = "";
    public string Quando { get; init; } = "";
    public string ParaQue { get; init; } = "";
    public string OndeTirar { get; init; } = "";
}

/// <summary>Uma linha de crédito: perfis, objetivos e documentos a mais pelas chaves (conferidas por <see cref="ServicoCredito"/>).</summary>
public sealed class FrasesLinhaCredito
{
    public string Chave { get; init; } = "";
    public string Nome { get; init; } = "";
    public string Apelido { get; init; } = "";
    public string ParaQuem { get; init; } = "";
    public IReadOnlyList<string> Financia { get; init; } = [];
    public string NaFazenda { get; init; } = "";
    public string Pagamento { get; init; } = "";
    public string ComoPedir { get; init; } = "";
    public IReadOnlyList<string> Perfis { get; init; } = [];
    public IReadOnlyList<string> Objetivos { get; init; } = [];
    public IReadOnlyList<string> Documentos { get; init; } = [];
}

/// <summary>O leite: ficha do lote, lançamento do dia, venda e o resumo da fazenda. Ver <see cref="ServicoLeite"/>.</summary>
public sealed class FrasesLeite
{
    public string Titulo { get; init; } = "";
    public string SemLancamento { get; init; } = "";
    public string Media { get; init; } = "";
    public string UmDia { get; init; } = "";
    public string VariosDias { get; init; } = "";
    public string Parecido { get; init; } = "";
    public string Subiu { get; init; } = "";
    public string Caiu { get; init; } = "";
    public string SoAntigo { get; init; } = "";
    public string LembreteLancar { get; init; } = "";
    public string Custo { get; init; } = "";
    public string CustoNota { get; init; } = "";
    public string CustoSemPreco { get; init; } = "";
    public string Preco { get; init; } = "";
    public string SemPreco { get; init; } = "";
    public string Sobra { get; init; } = "";
    public string Falta { get; init; } = "";
    public string PorDia { get; init; } = "";
    public string CaiuRotulo { get; init; } = "";
    public string CaiuVimos { get; init; } = "";
    public string CaiuPorQue { get; init; } = "";
    public string CaiuConferir { get; init; } = "";
    public string Lancar { get; init; } = "";
    public string Corrigir { get; init; } = "";
    public string LitrosAjuda { get; init; } = "";
    public string Salvo { get; init; } = "";
    public string Corrigido { get; init; } = "";
    public string Excluido { get; init; } = "";
    public string JaTemNoDia { get; init; } = "";
    public string Duplicado { get; init; } = "";
    public string AlteradoPorOutro { get; init; } = "";
    public string Ultimos { get; init; } = "";
    public string FinalidadePergunta { get; init; } = "";
    public string FinalidadeAjuda { get; init; } = "";
    public string FinalidadeLeite { get; init; } = "";
    public string FinalidadeCorte { get; init; } = "";
    public string FazendaTitulo { get; init; } = "";
    public string FazendaExplicacao { get; init; } = "";
    public string FazendaPorDia { get; init; } = "";
    public string FazendaSemLeiteRecente { get; init; } = "";
    public string SemLoteDeLeite { get; init; } = "";
    public string Lotes { get; init; } = "";
    public string Vendas { get; init; } = "";
    public string VendasExplicacao { get; init; } = "";
    public string NovaVenda { get; init; } = "";
    public string CorrigirVenda { get; init; } = "";
    public string VendaSalva { get; init; } = "";
    public string VendaCorrigida { get; init; } = "";
    public string VendaExcluida { get; init; } = "";
    public string VendaVazia { get; init; } = "";
    public string Meses { get; init; } = "";
    public string MesesNota { get; init; } = "";
}

/// <summary>A segunda etapa da entrada (o código por e-mail) e o e-mail da conta em Minha conta.</summary>
public sealed class FrasesVerificacao
{
    public string Titulo { get; init; } = "";
    public string Texto { get; init; } = "";
    public string NaoChegou { get; init; } = "";
    public string CodigoRotulo { get; init; } = "";
    public string CodigoErro { get; init; } = "";
    public string CodigoIncorreto { get; init; } = "";
    public string CodigoVencido { get; init; } = "";
    public string CodigoEsgotado { get; init; } = "";
    public string LembrarAparelho { get; init; } = "";
    public string Confirmar { get; init; } = "";
    public string Confirmando { get; init; } = "";
    public string Reenviar { get; init; } = "";
    public string ReenviarEm { get; init; } = "";
    public string Reenviado { get; init; } = "";
    public string Aguarde { get; init; } = "";
    public string Limite { get; init; } = "";
    public string NaoSaiu { get; init; } = "";
    public string SemCodigo { get; init; } = "";
    public string SemCodigoAjuda { get; init; } = "";
    public string Venceu { get; init; } = "";
    public string Voltar { get; init; } = "";
    public string EmailTitulo { get; init; } = "";
    public string EmailAjuda { get; init; } = "";
    public string EmailRotulo { get; init; } = "";
    public string EmailErro { get; init; } = "";
    public string EmailEmUso { get; init; } = "";
    public string EmailSenhaRotulo { get; init; } = "";
    public string EmailSenhaErro { get; init; } = "";
    public string EmailSalvar { get; init; } = "";
    public string EmailSalvo { get; init; } = "";
    public string EmailSalvoDetalhe { get; init; } = "";
    public string EmailRemovido { get; init; } = "";
    public string EmailRemovidoDetalhe { get; init; } = "";
    public string EmailSemMudanca { get; init; } = "";
    public string EmailConfirmado { get; init; } = "";
    public string EmailNaoConfirmado { get; init; } = "";
}

/// <summary>Os e-mails que o Rebrota manda (ModelosDeEmail, na API).</summary>
public sealed class FrasesEmails
{
    public string Ola { get; init; } = "";
    public string OlaSemNome { get; init; } = "";
    public string Abrir { get; init; } = "";
    public string Rodape { get; init; } = "";
    public string Despedida { get; init; } = "";
    public string Assinatura { get; init; } = "";
    public string LinkAlternativo { get; init; } = "";
    public string CodigoAssunto { get; init; } = "";
    public string CodigoPrevia { get; init; } = "";
    public string CodigoTitulo { get; init; } = "";
    public string CodigoLegenda { get; init; } = "";
    public string CodigoValidade { get; init; } = "";
    public string CodigoNaoPasse { get; init; } = "";
    public string CodigoTexto { get; init; } = "";
    public string CodigoAviso { get; init; } = "";
    public string PedidoAssunto { get; init; } = "";
    public string PedidoPrevia { get; init; } = "";
    public string PedidoTitulo { get; init; } = "";
    public string PedidoTexto { get; init; } = "";
    public string AprovadoAssunto { get; init; } = "";
    public string AprovadoPrevia { get; init; } = "";
    public string AprovadoTitulo { get; init; } = "";
    public string AprovadoTexto { get; init; } = "";
    public string AprovadoPassosTitulo { get; init; } = "";
    public string AprovadoPassoEntrar { get; init; } = "";
    public string AprovadoPassoFazenda { get; init; } = "";
    public string AprovadoBotao { get; init; } = "";
    public string BloqueioAssunto { get; init; } = "";
    public string BloqueioPrevia { get; init; } = "";
    public string BloqueioTitulo { get; init; } = "";
    public string BloqueioTexto { get; init; } = "";
    public string BloqueioAviso { get; init; } = "";
    public string EmailTrocadoAssunto { get; init; } = "";
    public string EmailTrocadoPrevia { get; init; } = "";
    public string EmailTrocadoTitulo { get; init; } = "";
    public string EmailTrocadoTexto { get; init; } = "";
    public string EmailRemovidoTexto { get; init; } = "";
    public string EmailTrocadoAviso { get; init; } = "";
    public string ConviteAssunto { get; init; } = "";
    public string ConviteAssuntoFazenda { get; init; } = "";
    public string ConvitePrevia { get; init; } = "";
    public string ConviteTitulo { get; init; } = "";
    public string ConviteTexto { get; init; } = "";
    public string ConviteLegenda { get; init; } = "";
    public string ConviteValidade { get; init; } = "";
    public string ConviteNota { get; init; } = "";
    public string ConvitePassosTitulo { get; init; } = "";
    public string ConvitePassoBotao { get; init; } = "";
    public string ConvitePassoSenha { get; init; } = "";
    public string ConvitePassoFazenda { get; init; } = "";
    public string ConviteBotao { get; init; } = "";
    public string ConviteRodape { get; init; } = "";
}

/// <summary>Convidar fazendeiros: as recusas, os avisos e as linhas da lista que a API devolve.</summary>
public sealed class FrasesConvites
{
    public string NaoConvida { get; init; } = "";
    public string SemFazenda { get; init; } = "";
    public string LimiteZero { get; init; } = "";
    public string LimiteAtingido { get; init; } = "";
    public string MuitosHoje { get; init; } = "";
    public string EmailErro { get; init; } = "";
    public string EmailComConta { get; init; } = "";
    public string EmailJaConvidadoPorVoce { get; init; } = "";
    public string EmailJaConvidado { get; init; } = "";
    public string NomeErro { get; init; } = "";
    public string FazendaErro { get; init; } = "";
    public string EnviadoTitulo { get; init; } = "";
    public string EnviadoDetalhe { get; init; } = "";
    public string NaoSaiuTitulo { get; init; } = "";
    public string NaoSaiuDetalhe { get; init; } = "";
    public string ReenviadoTitulo { get; init; } = "";
    public string ReenviadoDetalhe { get; init; } = "";
    public string ReenviadoNaoSaiuTitulo { get; init; } = "";
    public string ReenviadoNaoSaiuDetalhe { get; init; } = "";
    public string NaoReenvia { get; init; } = "";
    public string CanceladoTitulo { get; init; } = "";
    public string CanceladoDetalhe { get; init; } = "";
    public string CanceladoVaga { get; init; } = "";
    public string JaCancelado { get; init; } = "";
    public string NaoCancela { get; init; } = "";
    public string NaoEncontrado { get; init; } = "";
    public string SituacaoValendo { get; init; } = "";
    public string SituacaoUsado { get; init; } = "";
    public string SituacaoVencido { get; init; } = "";
    public string SituacaoRevogado { get; init; } = "";
    public string LinhaValendo { get; init; } = "";
    public string LinhaValendoSemEmail { get; init; } = "";
    public string LinhaUsado { get; init; } = "";
    public string LinhaVencido { get; init; } = "";
    public string LinhaRevogado { get; init; } = "";
    public string SuporteLimites { get; init; } = "";
    public string SuporteLimiteErro { get; init; } = "";
    public string SuporteRegraLimiteErro { get; init; } = "";
    public string SuporteRegra { get; init; } = "";
    public string SuporteRegraErro { get; init; } = "";
    public string RegraPadrao { get; init; } = "";
    public string RegraSemLimite { get; init; } = "";
    public string RegraLimite { get; init; } = "";
}

/// <summary>A tela de entrada (<c>/entrar</c>): a chamada, a prévia de como o pasto aparece e o formulário.</summary>
public sealed class FrasesEntrar
{
    public string MarcaLinha { get; init; } = "";
    public string Titulo { get; init; } = "";
    public string Subtitulo { get; init; } = "";
    public string CenaExemplo { get; init; } = "";
    public string CenaAlternativa { get; init; } = "";
    public string CenaPasto { get; init; } = "";
    public string CenaPastoSituacao { get; init; } = "";
    public string CenaAgua { get; init; } = "";
    public string CenaAguaSituacao { get; init; } = "";
    public string CenaRebanho { get; init; } = "";
    public string CenaRebanhoSituacao { get; init; } = "";
    public string CenaContas { get; init; } = "";
    public string CenaContasSituacao { get; init; } = "";
    public string PilaresTitulo { get; init; } = "";
    public string PilarPastosTitulo { get; init; } = "";
    public string PilarPastosTexto { get; init; } = "";
    public string PilarRebanhoTitulo { get; init; } = "";
    public string PilarRebanhoTexto { get; init; } = "";
    public string PilarRecursosTitulo { get; init; } = "";
    public string PilarRecursosTexto { get; init; } = "";
    public string PilarGestaoTitulo { get; init; } = "";
    public string PilarGestaoTexto { get; init; } = "";
    public string Tecnologia { get; init; } = "";
    public string ComoTitulo { get; init; } = "";
    public string ComoIntro { get; init; } = "";
    public string ComoSateliteTitulo { get; init; } = "";
    public string ComoSateliteTexto { get; init; } = "";
    public string ComoPrevisaoTitulo { get; init; } = "";
    public string ComoPrevisaoTexto { get; init; } = "";
    public string ComoAguaTitulo { get; init; } = "";
    public string ComoAguaTexto { get; init; } = "";
    public string ComoChuvaTitulo { get; init; } = "";
    public string ComoChuvaTexto { get; init; } = "";
    public string SemSinalTitulo { get; init; } = "";
    public string SemSinalTexto { get; init; } = "";
    public string FormTitulo { get; init; } = "";
    public string Login { get; init; } = "";
    public string LoginAjuda { get; init; } = "";
    public string Senha { get; init; } = "";
    public string MostrarSenha { get; init; } = "";
    public string EsconderSenha { get; init; } = "";
    public string Lembrar { get; init; } = "";
    public string Entrar { get; init; } = "";
    public string Entrando { get; init; } = "";
    public string ErroLogin { get; init; } = "";
    public string ErroSenha { get; init; } = "";
    public string Recusado { get; init; } = "";
    public string Bloqueado { get; init; } = "";
    public string EmAnalise { get; init; } = "";
    public string NaoAprovado { get; init; } = "";
    public string SemSinal { get; init; } = "";
    public string EsqueceuTitulo { get; init; } = "";
    public string Esqueceu { get; init; } = "";
    public string EsqueceuWhatsApp { get; init; } = "";
    public string EsqueceuMensagem { get; init; } = "";
    public string ProfissionalTitulo { get; init; } = "";
    public string ProfissionalTexto { get; init; } = "";
    public string CriarContaTitulo { get; init; } = "";
    public string CriarContaTexto { get; init; } = "";
    public string CriarConta { get; init; } = "";
    public string Conhecer { get; init; } = "";
}

/// <summary>Consulta por CAR (técnico de campo e agente de crédito). Ver <see cref="ServicoConsultaCar"/>.</summary>
public sealed class FrasesConsultaCar
{
    public string Titulo { get; init; } = "";
    public string Subtitulo { get; init; } = "";
    public string RelatorioTraz { get; init; } = "";
    public string NovaConsulta { get; init; } = "";
    public string Campo { get; init; } = "";
    public string CampoAjuda { get; init; } = "";
    public string CampoExemplo { get; init; } = "";
    public string CampoExemploCurto { get; init; } = "";
    public string Consultar { get; init; } = "";
    public string Consultando { get; init; } = "";
    public string ConsultarDeNovo { get; init; } = "";
    public string ErroVazio { get; init; } = "";
    public string ErroFormato { get; init; } = "";
    public string ErroUf { get; init; } = "";
    public string ErroMunicipio { get; init; } = "";
    public string NaoAchado { get; init; } = "";
    public string SicarForaDoAr { get; init; } = "";
    public string Limite { get; init; } = "";
    public string Feita { get; init; } = "";
    public string Reaproveitada { get; init; } = "";
    public string MinhasConsultas { get; init; } = "";
    public string NenhumaConsulta { get; init; } = "";
    public string NenhumaConsultaTexto { get; init; } = "";
    public string Imprimir { get; init; } = "";
    public string SumarioCar { get; init; } = "";
    public string SumarioProdes { get; init; } = "";
    public string SumarioMarco { get; init; } = "";
    public string SumarioUnidades { get; init; } = "";
    public string SumarioTerras { get; init; } = "";
    public string SemOcorrencia { get; init; } = "";
    public string UmaOcorrencia { get; init; } = "";
    public string Ocorrencias { get; init; } = "";
    public string SemSobreposicao { get; init; } = "";
    public string SemDesmatamento { get; init; } = "";
    public string NadaDepoisDoMarco { get; init; } = "";
    public string FonteForaDoAr { get; init; } = "";
    public string FonteSemDado { get; init; } = "";
    public string FaltouProdesForaDoAr { get; init; } = "";
    public string FaltouProdesSemDado { get; init; } = "";
    public string FaltouAreasForaDoAr { get; init; } = "";
    public string FaltouAreasSemDado { get; init; } = "";
    public string AvisoDeclaratorio { get; init; } = "";
    public string AvisoMarco { get; init; } = "";
    public string AvisoInpeLegal { get; init; } = "";
    public string AvisoNaoSubstitui { get; init; } = "";
    public string FonteSicar { get; init; } = "";
    public string FonteProdes { get; init; } = "";
    public string FonteAreasProtegidas { get; init; } = "";
    public string Mapa { get; init; } = "";
    public string ListaSemDesmatamento { get; init; } = "";
    public string ListaDesmatamento { get; init; } = "";
    public string ListaDepois { get; init; } = "";
    public string ListaProdesFaltou { get; init; } = "";
    public string RelatorioTitulo { get; init; } = "";
    public string RelatorioImovel { get; init; } = "";
    public string ConsultadoEm { get; init; } = "";
    public string Identificacao { get; init; } = "";
    public string Desmatamento { get; init; } = "";
    public string DesmatamentoNota { get; init; } = "";
    public string AntesDoMarco { get; init; } = "";
    public string DepoisDoMarco { get; init; } = "";
    public string AreasProtegidas { get; init; } = "";
    public string Avisos { get; init; } = "";
    public string Fontes { get; init; } = "";
    public string SumarioEmbargos { get; init; } = "";
    public string SumarioAutos { get; init; } = "";
    public string SumarioQueimadas { get; init; } = "";
    public string NenhumEmbargo { get; init; } = "";
    public string UmEmbargo { get; init; } = "";
    public string EmbargosQuantos { get; init; } = "";
    public string NenhumNoImovel { get; init; } = "";
    public string NoImovel { get; init; } = "";
    public string AoRedor { get; init; } = "";
    public string NadaAoRedor { get; init; } = "";
    public string FaltouEmbargos { get; init; } = "";
    public string FaltouAutos { get; init; } = "";
    public string FaltouQueimadas { get; init; } = "";
    public string FaltouAntiga { get; init; } = "";
    public string AvisoEmbargo { get; init; } = "";
    public string AvisoAutos { get; init; } = "";
    public string AvisoFocos { get; init; } = "";
    public string EmbargosEAutos { get; init; } = "";
    public string Embargos { get; init; } = "";
    public string Autos { get; init; } = "";
    public string SemEmbargo { get; init; } = "";
    public string SemAutos { get; init; } = "";
    public string EmbargoIbama { get; init; } = "";
    public string EmbargoIcmbio { get; init; } = "";
    public string AutoInfracao { get; init; } = "";
    public string LocalAproximado { get; init; } = "";
    public string DentroDoImovel { get; init; } = "";
    public string ADistancia { get; init; } = "";
    public string NaDivisa { get; init; } = "";
    public string AreaDentro { get; init; } = "";
    public string Multa { get; init; } = "";
    public string Focos { get; init; } = "";
    public string FocosNota { get; init; } = "";
    public string SemFocos { get; init; } = "";
    public string FocosAno { get; init; } = "";
    public string FocosNoImovel { get; init; } = "";
    public string FocosAoRedor { get; init; } = "";
    public string CadaFoco { get; init; } = "";
    public string FonteIbama { get; init; } = "";
    public string FonteIcmbio { get; init; } = "";
    public string FonteQueimadas { get; init; } = "";
    public string LegendaEmbargo { get; init; } = "";
    public string LegendaAuto { get; init; } = "";
    public string LegendaFoco { get; init; } = "";
    public string ListaEmbargo { get; init; } = "";
    public string ListaFocos { get; init; } = "";
    public string EnviarTitulo { get; init; } = "";
    public string EnviarTexto { get; init; } = "";
    public string EnviarCelular { get; init; } = "";
    public string EnviarCelularAjuda { get; init; } = "";
    public string EnviarFazenda { get; init; } = "";
    public string EnviarFazendaAjuda { get; init; } = "";
    public string EnviarFazendaCampo { get; init; } = "";
    public string Enviar { get; init; } = "";
    public string ReconhecidaMesmoCar { get; init; } = "";
    public string ReconhecidaDesenho { get; init; } = "";
    public string ErroCelular { get; init; } = "";
    public string ErroSemProdutor { get; init; } = "";
    public string ErroFazenda { get; init; } = "";
    public string Enviado { get; init; } = "";
    public string JaEstaComEle { get; init; } = "";
    public string Envios { get; init; } = "";
    public string EnvioCelular { get; init; } = "";
    public string EnvioFazenda { get; init; } = "";
    public string EnvioAguardando { get; init; } = "";
    public string EnvioAceito { get; init; } = "";
    public string EnvioRecusado { get; init; } = "";
    public string EnvioRetirado { get; init; } = "";
    public string SeloAguardando { get; init; } = "";
    public string SeloAceito { get; init; } = "";
    public string SeloRecusado { get; init; } = "";
    public string SeloRetirado { get; init; } = "";
    public string Retirar { get; init; } = "";
    public string RetirarAjuda { get; init; } = "";
    public string Retirado { get; init; } = "";
    public string NaoRetirado { get; init; } = "";
    public string LimiteEnvios { get; init; } = "";
    // Fontes novas (MapBiomas Alerta, ANM, camadas do CAR, INCRA, MapBiomas, relevo)
    public string NomeProdes { get; init; } = "";
    public string NomeAlerta { get; init; } = "";
    public string NomeMineracao { get; init; } = "";
    public string NomeCarTemas { get; init; } = "";
    public string NomeIncra { get; init; } = "";
    public string NomeCobertura { get; init; } = "";
    public string NomePastagem { get; init; } = "";
    public string NomeRelevo { get; init; } = "";
    public string SiglaProdes { get; init; } = "";
    public string SiglaAlerta { get; init; } = "";
    public string NaoFoiPossivel { get; init; } = "";
    public string FaltouFonte { get; init; } = "";
    public string FaltouAntigaNovas { get; init; } = "";
    public string SumarioAlertas { get; init; } = "";
    public string SumarioMineracao { get; init; } = "";
    public string SumarioCertificacao { get; init; } = "";
    public string NenhumAlerta { get; init; } = "";
    public string UmAlerta { get; init; } = "";
    public string AlertasQuantos { get; init; } = "";
    public string NenhumProcesso { get; init; } = "";
    public string UmProcesso { get; init; } = "";
    public string ProcessosQuantos { get; init; } = "";
    public string MineracaoResumo { get; init; } = "";
    public string Possui { get; init; } = "";
    public string NaoPossui { get; init; } = "";
    public string MarcoFonte { get; init; } = "";
    public string MarcoAmbas { get; init; } = "";
    public string MarcoSoUma { get; init; } = "";
    public string AvisoAlerta { get; init; } = "";
    public string AvisoMineracao { get; init; } = "";
    public string AlertasTitulo { get; init; } = "";
    public string AlertasNota { get; init; } = "";
    public string SemAlertas { get; init; } = "";
    public string AlertaCodigo { get; init; } = "";
    public string AlertaDetectado { get; init; } = "";
    public string AlertaPublicado { get; init; } = "";
    public string AlertaArea { get; init; } = "";
    public string AlertaClasse { get; init; } = "";
    public string AlertaBioma { get; init; } = "";
    public string MineracaoTitulo { get; init; } = "";
    public string MineracaoNota { get; init; } = "";
    public string SemProcessos { get; init; } = "";
    public string ProcessoNumero { get; init; } = "";
    public string ProcessoFase { get; init; } = "";
    public string ProcessoSubstancia { get; init; } = "";
    public string ProcessoTitular { get; init; } = "";
    public string ProcessoUso { get; init; } = "";
    public string ProcessoArea { get; init; } = "";
    public string ProcessoAreaValor { get; init; } = "";
    public string ProcessoAreaTotal { get; init; } = "";
    public string TitularOculto { get; init; } = "";
    public string MineracaoUniao { get; init; } = "";
    public string CertificacaoTitulo { get; init; } = "";
    public string CertificacaoSigef { get; init; } = "";
    public string CertificacaoSnci { get; init; } = "";
    public string NaoPossuiSigef { get; init; } = "";
    public string SnciNaoConsultado { get; init; } = "";
    public string SnciNaoConsultadoCurto { get; init; } = "";
    public string AvisoSemSnci { get; init; } = "";
    public string Parcela { get; init; } = "";
    public string ParcelaArea { get; init; } = "";
    public string ParcelaVizinha { get; init; } = "";
    public string AvisoCertificacao { get; init; } = "";
    public string DeclaradoTitulo { get; init; } = "";
    public string DeclaradoAreaImovel { get; init; } = "";
    public string DeclaradoAreaLiquida { get; init; } = "";
    public string DeclaradoConsolidado { get; init; } = "";
    public string DeclaradoPousio { get; init; } = "";
    public string DeclaradoAberta { get; init; } = "";
    public string DeclaradoApp { get; init; } = "";
    public string DeclaradoUsoRestrito { get; init; } = "";
    public string DeclaradoVegetacao { get; init; } = "";
    public string DeclaradoRegeneracao { get; init; } = "";
    public string DeclaradoRegeneracaoAjuda { get; init; } = "";
    public string DeclaradoRl { get; init; } = "";
    public string DeclaradoRlSituacao { get; init; } = "";
    public string DeclaradoRlDeclarada { get; init; } = "";
    public string DeclaradoRlMinima { get; init; } = "";
    public string DeclaradoRlExcedente { get; init; } = "";
    public string DeclaradoRlPassivo { get; init; } = "";
    public string DeclaradoRlEmDia { get; init; } = "";
    public string DeclaradoRlARecompor { get; init; } = "";
    public string DeclaradoRetificacao { get; init; } = "";
    public string DeclaradoCamadas { get; init; } = "";
    public string RlProposta { get; init; } = "";
    public string RlAprovada { get; init; } = "";
    public string RlAverbada { get; init; } = "";
    public string RlNaoDeclarada { get; init; } = "";
    public string UmaRetificacao { get; init; } = "";
    public string Retificacoes { get; init; } = "";
    public string RetificadoEm { get; init; } = "";
    public string SemRetificacao { get; init; } = "";
    public string AvisoDeclarado { get; init; } = "";
    public string CoberturaTitulo { get; init; } = "";
    public string CoberturaNota { get; init; } = "";
    public string CoberturaClasse { get; init; } = "";
    public string CoberturaArea { get; init; } = "";
    public string CoberturaParte { get; init; } = "";
    public string CoberturaPredominante { get; init; } = "";
    public string CoberturaVazia { get; init; } = "";
    public string ClasseDesconhecida { get; init; } = "";
    public string RlComparacao { get; init; } = "";
    public string RlExigida { get; init; } = "";
    public string RlDeclarada { get; init; } = "";
    public string RlSatelite { get; init; } = "";
    public string RlSemCar { get; init; } = "";
    public string AvisoCobertura { get; init; } = "";
    public string PastagemTitulo { get; init; } = "";
    public string PastagemNota { get; init; } = "";
    public string PastagemArea { get; init; } = "";
    public string PastagemParte { get; init; } = "";
    public string IdadeMedia { get; init; } = "";
    public string IdadeMetade { get; init; } = "";
    public string Anos { get; init; } = "";
    public string AnosFaixa { get; init; } = "";
    public string AnosOuMais { get; init; } = "";
    public string IdadeNoMaximo { get; init; } = "";
    public string IdadesTitulo { get; init; } = "";
    public string VigorTitulo { get; init; } = "";
    public string VigorBaixo { get; init; } = "";
    public string VigorMedio { get; init; } = "";
    public string VigorAlto { get; init; } = "";
    public string VigorIndisponivel { get; init; } = "";
    public string SemPastagem { get; init; } = "";
    public string AvisoPastagem { get; init; } = "";
    public string RelevoTitulo { get; init; } = "";
    public string RelevoNota { get; init; } = "";
    public string AltitudeMinima { get; init; } = "";
    public string AltitudeMaxima { get; init; } = "";
    public string AltitudeMedia { get; init; } = "";
    public string DeclividadeMedia { get; init; } = "";
    public string Metros { get; init; } = "";
    public string RelevoPredominante { get; init; } = "";
    public string AvisoRelevo { get; init; } = "";
    public string FonteAlerta { get; init; } = "";
    public string FonteMineracao { get; init; } = "";
    public string FonteCarTemas { get; init; } = "";
    public string FonteIncra { get; init; } = "";
    public string FonteIncraSigef { get; init; } = "";
    public string FonteCobertura { get; init; } = "";
    public string FontePastagem { get; init; } = "";
    public string FontePastagemSemVigor { get; init; } = "";
    public string FonteRelevo { get; init; } = "";
    public string LegendaAlerta { get; init; } = "";
    public string LegendaMineracao { get; init; } = "";
    public string MapaCamadas { get; init; } = "";
    public string CamadaOcorrencias { get; init; } = "";
    public string CamadaCar { get; init; } = "";
    public string CamadaCobertura { get; init; } = "";
    public string CamadaDeclividade { get; init; } = "";
    public string LegendaSemDado { get; init; } = "";
    public Dictionary<string, string> TemasCar { get; init; } = [];
    public Dictionary<string, string> CoberturaClasses { get; init; } = [];
    public Dictionary<string, string> ClassesRelevo { get; init; } = [];
    /// <summary>Textos do agente de crédito para os dados da fazenda (fase 3).</summary>
    public FrasesDadosDaFazenda Dados { get; init; } = new();
    /// <summary>Anotações da visita no relatório (<see cref="ServicoNotaVisita"/>).</summary>
    public FrasesNotaVisita Notas { get; init; } = new();
    /// <summary>Busca e filtros de "Minhas consultas" (<see cref="BuscaConsultas"/>).</summary>
    public FrasesBuscaConsultas Busca { get; init; } = new();
    /// <summary>Consulta pela localização: o ponto marcado na fazenda, com ou sem sinal.</summary>
    public FrasesConsultaLocal Local { get; init; } = new();
    /// <summary>Situação do imóvel no SICAR (AT, PE, SU, CA) por extenso.</summary>
    public Dictionary<string, string> Status { get; init; } = [];
    /// <summary>Tipo do imóvel (IRU, AST, PCT) por extenso.</summary>
    public Dictionary<string, string> Tipos { get; init; } = [];
    /// <summary>Nome de cada bioma, pela chave gravada no banco (mata_atlantica).</summary>
    public Dictionary<string, string> Biomas { get; init; } = [];
}

/// <summary>Anotações da visita no relatório da consulta por CAR.</summary>
public sealed class FrasesNotaVisita
{
    public string Titulo { get; init; } = "";
    public string Atalho { get; init; } = "";
    public string Texto { get; init; } = "";
    public string Campo { get; init; } = "";
    public string CampoAjuda { get; init; } = "";
    public string Foto { get; init; } = "";
    public string FotoAjuda { get; init; } = "";
    public string Salvar { get; init; } = "";
    public string Salvando { get; init; } = "";
    public string Salva { get; init; } = "";
    public string Repetida { get; init; } = "";
    public string Nenhuma { get; init; } = "";
    public string ErroVazia { get; init; } = "";
    public string ErroLonga { get; init; } = "";
    public string ErroFotoTipo { get; init; } = "";
    public string ErroFotoGrande { get; init; } = "";
    public string SemSinalDescricao { get; init; } = "";
    public string FotoDe { get; init; } = "";
    public string UmaNaLista { get; init; } = "";
    public string NaLista { get; init; } = "";
}

/// <summary>Busca e filtros de "Minhas consultas".</summary>
public sealed class FrasesBuscaConsultas
{
    public string Campo { get; init; } = "";
    public string Buscar { get; init; } = "";
    public string Filtros { get; init; } = "";
    public string Todas { get; init; } = "";
    public string ComOcorrencia { get; init; } = "";
    public string SemOcorrencia { get; init; } = "";
    public string NoLocal { get; init; } = "";
    public string ComAnotacao { get; init; } = "";
    public string Nenhuma { get; init; } = "";
    public string Limpar { get; init; } = "";
    public string Mostrando { get; init; } = "";
}

/// <summary>Relatório do CAR na fazenda do produtor (fase 2). Ver <see cref="ServicoCarNaFazenda"/>.</summary>
public sealed class FrasesCarNaFazenda
{
    public string FaltouAvisosMata { get; init; } = "";
    public string MataAvisoAno { get; init; } = "";
    public string Titulo { get; init; } = "";
    public string Subtitulo { get; init; } = "";
    public string EnviadoPor { get; init; } = "";
    public string DadosDe { get; init; } = "";
    public string Codigo { get; init; } = "";
    public string Municipio { get; init; } = "";
    public string Situacao { get; init; } = "";
    public string Tamanho { get; init; } = "";
    public string SituacaoDesconhecida { get; init; } = "";
    public string Resumo { get; init; } = "";
    public string Mapa { get; init; } = "";
    public string LegendaContorno { get; init; } = "";
    public string LegendaAntes { get; init; } = "";
    public string LegendaDepois { get; init; } = "";
    public string LegendaEmbargo { get; init; } = "";
    public string LegendaMulta { get; init; } = "";
    public string LegendaFogo { get; init; } = "";
    public string LegendaParque { get; init; } = "";
    public string LegendaTerraIndigena { get; init; } = "";
    public string RotuloMata { get; init; } = "";
    public string RotuloEmbargo { get; init; } = "";
    public string RotuloMulta { get; init; } = "";
    public string RotuloFogo { get; init; } = "";
    public string RotuloProtegida { get; init; } = "";
    public string MataDepoisTitulo { get; init; } = "";
    public string MataDepoisNada { get; init; } = "";
    public string MataDepois { get; init; } = "";
    public string MataAntesTitulo { get; init; } = "";
    public string MataAntesNada { get; init; } = "";
    public string MataAntes { get; init; } = "";
    public string MataAno { get; init; } = "";
    public string MataNota { get; init; } = "";
    public string UmTrecho { get; init; } = "";
    public string Trechos { get; init; } = "";
    public string EmbargoTitulo { get; init; } = "";
    public string EmbargoNada { get; init; } = "";
    public string Embargo { get; init; } = "";
    public string EmbargoItem { get; init; } = "";
    public string EmbargoItemUnico { get; init; } = "";
    public string UmEmbargo { get; init; } = "";
    public string Embargos { get; init; } = "";
    public string Em { get; init; } = "";
    public string SemData { get; init; } = "";
    public string LocalAproximado { get; init; } = "";
    public string MultaTitulo { get; init; } = "";
    public string MultaNada { get; init; } = "";
    public string UmaMulta { get; init; } = "";
    public string Multas { get; init; } = "";
    public string PontoItem { get; init; } = "";
    public string FogoTitulo { get; init; } = "";
    public string FogoNada { get; init; } = "";
    public string FogoAno { get; init; } = "";
    public string FogoNota { get; init; } = "";
    public string UmFoco { get; init; } = "";
    public string Focos { get; init; } = "";
    public string DentroQuantos { get; init; } = "";
    public string PertoQuantos { get; init; } = "";
    public string Dentro { get; init; } = "";
    public string NaDivisa { get; init; } = "";
    public string AMetros { get; init; } = "";
    public string ProtegidaTitulo { get; init; } = "";
    public string ProtegidaNada { get; init; } = "";
    public string Protegida { get; init; } = "";
    public string Faltou { get; init; } = "";
    public string FaltouMata { get; init; } = "";
    public string FaltouEmbargo { get; init; } = "";
    public string FaltouMultas { get; init; } = "";
    public string FaltouFogo { get; init; } = "";
    public string FaltouProtegidas { get; init; } = "";
    public string FaltouAntiga { get; init; } = "";
    public string OQueFazer { get; init; } = "";
    public string FazerCarParado { get; init; } = "";
    public string FazerMataDepois { get; init; } = "";
    public string FazerEmbargo { get; init; } = "";
    public string FazerMulta { get; init; } = "";
    public string FazerConferirCar { get; init; } = "";
    public string FazerNaoECertidao { get; init; } = "";
    public string Fontes { get; init; } = "";
    public string AvisoTitulo { get; init; } = "";
    public string AvisoTexto { get; init; } = "";
    public string AvisosSecao { get; init; } = "";
    public string AceitarTitulo { get; init; } = "";
    public string AceitarTexto { get; init; } = "";
    public string AceitarPelaFazenda { get; init; } = "";
    public string EscolherFazenda { get; init; } = "";
    public string ReconhecidaMesmoCar { get; init; } = "";
    public string ReconhecidaDesenho { get; init; } = "";
    public string Aceitar { get; init; } = "";
    public string Recusar { get; init; } = "";
    public string RecusarAjuda { get; init; } = "";
    public string SemFazenda { get; init; } = "";
    public string ErroFazenda { get; init; } = "";
    public string Aceito { get; init; } = "";
    public string Recusado { get; init; } = "";
    public string JaRespondido { get; init; } = "";
    public string Documento { get; init; } = "";
    public string DocumentoDe { get; init; } = "";
    public string DocumentoVer { get; init; } = "";
    public string AlertaMataTitulo { get; init; } = "";
    public string AlertaMata { get; init; } = "";
    public string AlertaVer { get; init; } = "";
    public string Tirar { get; init; } = "";
    public string TirarAjuda { get; init; } = "";
    public string Tirado { get; init; } = "";
    public string VoltarDocumentos { get; init; } = "";
    public string SeloOk { get; init; } = "";
    public string SeloAtencao { get; init; } = "";
    public string SeloAlerta { get; init; } = "";
    public string SeloFaltou { get; init; } = "";
    public string Imprimir { get; init; } = "";
    public string FonteMapa { get; init; } = "";
}

/// <summary>Textos do agente de crédito para os dados da fazenda (fase 3 da consulta por CAR, em <c>consultaCar.dados</c>).</summary>
public sealed class FrasesDadosDaFazenda
{
    public string PedirTitulo { get; init; } = "";
    public string PedirTexto { get; init; } = "";
    public string PedirCelular { get; init; } = "";
    public string PedirFazenda { get; init; } = "";
    public string Pedir { get; init; } = "";
    public string Pedido { get; init; } = "";
    public string JaPediu { get; init; } = "";
    public string NaoPediu { get; init; } = "";
    public string SoCredito { get; init; } = "";
    public string Pedidos { get; init; } = "";
    public string VerTodos { get; init; } = "";
    public string ListaTitulo { get; init; } = "";
    public string ListaSubtitulo { get; init; } = "";
    public string ListaNenhuma { get; init; } = "";
    public string ListaValendo { get; init; } = "";
    public string ListaOutros { get; init; } = "";
    public string PeloCelular { get; init; } = "";
    public string PelaFazenda { get; init; } = "";
    public string PeloProdutor { get; init; } = "";
    public string Partes { get; init; } = "";
    public string Aguardando { get; init; } = "";
    public string Valendo { get; init; } = "";
    public string Vencida { get; init; } = "";
    public string Recusada { get; init; } = "";
    public string Tirada { get; init; } = "";
    public string Desistiu { get; init; } = "";
    public string Renovada { get; init; } = "";
    public string Faltam { get; init; } = "";
    public string FaltaUm { get; init; } = "";
    public string VenceHoje { get; init; } = "";
    public string SeloAguardando { get; init; } = "";
    public string SeloValendo { get; init; } = "";
    public string SeloVencida { get; init; } = "";
    public string SeloRecusada { get; init; } = "";
    public string SeloTirada { get; init; } = "";
    public string SeloRenovada { get; init; } = "";
    public string Abrir { get; init; } = "";
    public string PedirDeNovo { get; init; } = "";
    public string PedirDeNovoAjuda { get; init; } = "";
    public string Desistir { get; init; } = "";
    public string DesistirAjuda { get; init; } = "";
    public string Desistido { get; init; } = "";
    public string NaoDesistido { get; init; } = "";
    public string RetratoTitulo { get; init; } = "";
    public string RetratoAutorizado { get; init; } = "";
    public string RetratoAdmin { get; init; } = "";
    public string RetratoLeitura { get; init; } = "";
    public string RetratoAoVivo { get; init; } = "";
    public string RetratoNota { get; init; } = "";
    public string Imprimir { get; init; } = "";
    public string FazendaMunicipio { get; init; } = "";
    public string FazendaArea { get; init; } = "";
    public string FazendaDono { get; init; } = "";
    public string FazendaSemDesenho { get; init; } = "";
    public string CarTitulo { get; init; } = "";
    public string CarNenhum { get; init; } = "";
    public string CarLinha { get; init; } = "";
    public string CarMataDepois { get; init; } = "";
    public string CarSemMataDepois { get; init; } = "";
    public string CarEmbargos { get; init; } = "";
    public string CarSemEmbargo { get; init; } = "";
    public string CarFaltou { get; init; } = "";
    public string ChuvaNota { get; init; } = "";
    public string ChuvaSemDado { get; init; } = "";
    public string RebanhoTotal { get; init; } = "";
    public string RebanhoCorte { get; init; } = "";
    public string RebanhoLeite { get; init; } = "";
    public string RebanhoPorTipo { get; init; } = "";
    public string RebanhoNenhum { get; init; } = "";
    public string PesagensTitulo { get; init; } = "";
    public string PesagensNenhuma { get; init; } = "";
    public string PesagemLinha { get; init; } = "";
    public string VendasTitulo { get; init; } = "";
    public string VendasNenhuma { get; init; } = "";
    public string VendasTotal { get; init; } = "";
    public string VendaLinha { get; init; } = "";
    public string PastoNenhum { get; init; } = "";
    public string DinheiroAno { get; init; } = "";
    public string DinheiroAnoInteiro { get; init; } = "";
    public string DinheiroFixos { get; init; } = "";
    public string DinheiroDespesas { get; init; } = "";
    public string DinheiroRacao { get; init; } = "";
    public string DinheiroIdas { get; init; } = "";
    public string DinheiroTotal { get; init; } = "";
    public string DinheiroPorTipo { get; init; } = "";
    public string DinheiroNada { get; init; } = "";
    public string DinheiroNota { get; init; } = "";
    public string RespostasTitulo { get; init; } = "";
    public string RespostasTexto { get; init; } = "";
    public string RespostaCarAceito { get; init; } = "";
    public string RespostaCarRecusado { get; init; } = "";
    public string RespostaDadosAceito { get; init; } = "";
    public string RespostaDadosRecusado { get; init; } = "";
    public string RespostaDe { get; init; } = "";
}

/// <summary>Uma parte do retrato da fazenda, como o produtor vê ao autorizar: o nome e o que ela mostra.</summary>
public sealed class FrasesParteRetrato
{
    public string Nome { get; init; } = "";
    public string Texto { get; init; } = "";
}

/// <summary>Textos do produtor para a autorização do agente de crédito (fase 3). Ver <see cref="ServicoAutorizacaoDados"/>.</summary>
public sealed class FrasesAutorizacaoDados
{
    public string AvisoTitulo { get; init; } = "";
    public string AvisoTexto { get; init; } = "";
    public string AvisoFazenda { get; init; } = "";
    public string Titulo { get; init; } = "";
    public string PedidoDe { get; init; } = "";
    public string ComoFunciona { get; init; } = "";
    public string EscolherFazenda { get; init; } = "";
    public string PelaFazenda { get; init; } = "";
    public string EscolherPartes { get; init; } = "";
    public string EscolherPartesAjuda { get; init; } = "";
    public string Aceitar { get; init; } = "";
    public string Recusar { get; init; } = "";
    public string RecusarAjuda { get; init; } = "";
    public string SemFazenda { get; init; } = "";
    public string ErroFazenda { get; init; } = "";
    public string ErroPartes { get; init; } = "";
    public string Aceito { get; init; } = "";
    public string Recusado { get; init; } = "";
    public string JaRespondido { get; init; } = "";
    public string SecaoTitulo { get; init; } = "";
    public string SecaoTexto { get; init; } = "";
    public string SecaoNenhum { get; init; } = "";
    public string SecaoSoDono { get; init; } = "";
    public string Quem { get; init; } = "";
    public string QuemCelular { get; init; } = "";
    public string Ate { get; init; } = "";
    public string Venceu { get; init; } = "";
    public string Tirada { get; init; } = "";
    public string Renovada { get; init; } = "";
    public string Esperando { get; init; } = "";
    public string EsperandoVer { get; init; } = "";
    public string Ve { get; init; } = "";
    public string UltimaAbertura { get; init; } = "";
    public string NuncaAbriu { get; init; } = "";
    public string Tirar { get; init; } = "";
    public string TirarAjuda { get; init; } = "";
    public string Tirado { get; init; } = "";
    public string NaoTirado { get; init; } = "";
    public string VerAberto { get; init; } = "";
    public string DiretaTitulo { get; init; } = "";
    public string DiretaTexto { get; init; } = "";
    public string DiretaCelular { get; init; } = "";
    public string DiretaCelularAjuda { get; init; } = "";
    public string DiretaBotao { get; init; } = "";
    public string ErroCelular { get; init; } = "";
    public string ErroSemAgente { get; init; } = "";
    public string Autorizado { get; init; } = "";
    public string AberturasTitulo { get; init; } = "";
    public string AberturasTexto { get; init; } = "";
    public string AberturasNenhuma { get; init; } = "";
    public string Abertura { get; init; } = "";
    /// <summary>As partes mostradas numa abertura.</summary>
    public string Viu { get; init; } = "";
    public string Voltar { get; init; } = "";
    public string AutorizacaoDe { get; init; } = "";
    /// <summary>Cada parte do retrato pela chave gravada no banco (<c>identificacao</c>, <c>dinheiro</c>).</summary>
    public Dictionary<string, FrasesParteRetrato> Partes { get; init; } = [];
}

/// <summary>Consulta pela localização (seção consultaCar.local): tela do profissional.</summary>
public sealed class FrasesConsultaLocal
{
    public string UsarGps { get; init; } = "";
    public string GpsCurto { get; init; } = "";
    public string GpsBotao { get; init; } = "";
    public string GpsBotaoCurto { get; init; } = "";
    public string GpsDica { get; init; } = "";
    public string Anotar { get; init; } = "";
    public string Nota { get; init; } = "";
    public string NotaAjuda { get; init; } = "";
    public string Pegando { get; init; } = "";
    public string Melhorando { get; init; } = "";
    public string Negado { get; init; } = "";
    public string SemLocalizacao { get; init; } = "";
    public string SemSuporte { get; init; } = "";
    public string SemSinalDescricao { get; init; } = "";
    public string ErroLocal { get; init; } = "";
    public string ErroForaDoBrasil { get; init; } = "";
    public string ErroPrecisao { get; init; } = "";
    public string ErroNota { get; init; } = "";
    public string AvisoConsultado { get; init; } = "";
    public string AvisoEscolher { get; init; } = "";
    public string AvisoNenhum { get; init; } = "";
    public string AvisoEsperando { get; init; } = "";
    public string AvisoRepetido { get; init; } = "";
    public string PontosTitulo { get; init; } = "";
    public string PontosTexto { get; init; } = "";
    public string Marcado { get; init; } = "";
    public string RecebidoDepois { get; init; } = "";
    public string PrecisaoDe { get; init; } = "";
    public string SituacaoEsperando { get; init; } = "";
    public string SituacaoEscolher { get; init; } = "";
    public string SituacaoNenhum { get; init; } = "";
    public string SituacaoConsultado { get; init; } = "";
    public string DetalheTitulo { get; init; } = "";
    public string Coordenadas { get; init; } = "";
    public string AbrirNoMapa { get; init; } = "";
    public string EsperandoTexto { get; init; } = "";
    public string BuscarAgora { get; init; } = "";
    public string Buscando { get; init; } = "";
    public string EscolherTitulo { get; init; } = "";
    public string EscolherTexto { get; init; } = "";
    public string Dentro { get; init; } = "";
    public string ADistancia { get; init; } = "";
    public string ConsultarEste { get; init; } = "";
    public string ErroEscolha { get; init; } = "";
    public string NenhumTexto { get; init; } = "";
    public string DigitarNumero { get; init; } = "";
    public string MotivoSicar { get; init; } = "";
    public string MotivoLimite { get; init; } = "";
    public string MotivoNaoAchado { get; init; } = "";
    public string RelatorioTitulo { get; init; } = "";
    public string RelatorioTexto { get; init; } = "";
    public string RelatorioLinha { get; init; } = "";
    public string RelatorioDepois { get; init; } = "";
    public string Legenda { get; init; } = "";
    public string NoMapa { get; init; } = "";
    public string SeloNoLocal { get; init; } = "";
}

/// <summary>Confinamento: o curral, quantas cabeças cabem e a água dele. Ver <see cref="ServicoCurral"/>.</summary>
public sealed class FrasesConfinamento
{
    public string Titulo { get; init; } = "";
    public string Explicacao { get; init; } = "";
    public string Vazio { get; init; } = "";
    public string Cabeca { get; init; } = "";
    public string Cabecas { get; init; } = "";
    public string Medidas { get; init; } = "";
    public string Cabem { get; init; } = "";
    public string CabemNenhuma { get; init; } = "";
    public string LimiteArea { get; init; } = "";
    public string LimiteCocho { get; init; } = "";
    public string LimiteSombra { get; init; } = "";
    public string Maximo { get; init; } = "";
    public string Dentro { get; init; } = "";
    public string LoteDentro { get; init; } = "";
    public string SemGado { get; init; } = "";
    public string SeloVazio { get; init; } = "";
    public string SeloCabe { get; init; } = "";
    public string SeloApertado { get; init; } = "";
    public string SeloDemais { get; init; } = "";
    public string Apertado { get; init; } = "";
    public string Demais { get; init; } = "";
    public string Cocho { get; init; } = "";
    public string CochoDoisLados { get; init; } = "";
    public string SemCocho { get; init; } = "";
    public string Sombra { get; init; } = "";
    public string SemSombra { get; init; } = "";
    public string AguaDoDia { get; init; } = "";
    public string AguaCheio { get; init; } = "";
    public string AguaReserva { get; init; } = "";
    public string AguaGuarda { get; init; } = "";
    public string AguaCurta { get; init; } = "";
    public string AguaNaoAcaba { get; init; } = "";
    public string AguaRepresa { get; init; } = "";
    public string AguaSemTamanho { get; init; } = "";
    public string AguaFonte { get; init; } = "";
    public string SemFonte { get; init; } = "";
    public string Cadastrar { get; init; } = "";
    public string Cadastrado { get; init; } = "";
    public string Corrigido { get; init; } = "";
    public string Excluido { get; init; } = "";
    public string ExcluirAjuda { get; init; } = "";
    public string ExcluirComGado { get; init; } = "";
    public string NaoEncontrado { get; init; } = "";
    public string AlteradoPorOutro { get; init; } = "";
    public string PontoFora { get; init; } = "";
    public string SemFontes { get; init; } = "";
    public string MudarTitulo { get; init; } = "";
    public string MudarOpcao { get; init; } = "";
    public string MudarOpcaoVazio { get; init; } = "";
    public string MudarNaoCabe { get; init; } = "";
    public string MudarApertado { get; init; } = "";
    public string Numeros { get; init; } = "";
    public string NumerosAjuda { get; init; } = "";
    public string Alimentos { get; init; } = "";
    public string AlimentosAjuda { get; init; } = "";
    public string AlimentosVazio { get; init; } = "";
    public string Adicionar { get; init; } = "";
    public string Adicionado { get; init; } = "";
    public string OutroAlimento { get; init; } = "";
    public string AlimentoCadastrado { get; init; } = "";
    public string AlimentoCorrigido { get; init; } = "";
    public string AlimentoExcluido { get; init; } = "";
    public string AlimentoExcluirAjuda { get; init; } = "";
    public string AlimentoNaoEncontrado { get; init; } = "";
    public string AlimentoAlteradoPorOutro { get; init; } = "";
    public string AlimentoRepetido { get; init; } = "";
    public string NomeEmUso { get; init; } = "";
    public string ProdutoEmUso { get; init; } = "";
    public string SemPreco { get; init; } = "";
    public string PrecoInformado { get; init; } = "";
    public string PrecoCompra { get; init; } = "";
    public string PrecoGravado { get; init; } = "";
    public string PrecoExcluido { get; init; } = "";
    public string PrecoRepetido { get; init; } = "";
    public string Dieta { get; init; } = "";
    public string DietaAjuda { get; init; } = "";
    public string DietaPorCabeca { get; init; } = "";
    public string DietaLote { get; init; } = "";
    public string DietaCusto { get; init; } = "";
    public string DietaCustoLote { get; init; } = "";
    public string DietaSemPreco { get; init; } = "";
    public string Quilos { get; init; } = "";
    public string Gramas { get; init; } = "";
    public string ItemLista { get; init; } = "";
    public string Ciclos { get; init; } = "";
    public string CiclosAjuda { get; init; } = "";
    public string CiclosVazio { get; init; } = "";
    public string NovoCiclo { get; init; } = "";
    public string CicloEntrada { get; init; } = "";
    public string CicloPronto { get; init; } = "";
    public string CicloSobra { get; init; } = "";
    public string CicloSobraLote { get; init; } = "";
    public string CicloFalta { get; init; } = "";
    public string CicloFaltaLote { get; init; } = "";
    public string CicloEmpata { get; init; } = "";
    public string CicloEquilibrio { get; init; } = "";
    public string CicloCenarios { get; init; } = "";
    public string ValorSobra { get; init; } = "";
    public string ValorFalta { get; init; } = "";
    public string ValorZero { get; init; } = "";
    public string CicloSemArroba { get; init; } = "";
    public string CicloSemReposicao { get; init; } = "";
    public string CicloSemDiaria { get; init; } = "";
    public string CicloArrobaVelha { get; init; } = "";
    public string CicloComida { get; init; } = "";
    public string CicloAcostumar { get; init; } = "";
    public string FaseDia { get; init; } = "";
    public string FaseDias { get; init; } = "";
    public string FaseFinal { get; init; } = "";
    public string FaseCocho { get; init; } = "";
    public string CicloGravado { get; init; } = "";
    public string CicloCorrigido { get; init; } = "";
    public string CicloExcluido { get; init; } = "";
    public string CicloExcluirAjuda { get; init; } = "";
    public string CicloNaoEncontrado { get; init; } = "";
    public string CicloAlteradoPorOutro { get; init; } = "";
    public string CicloNomeEmUso { get; init; } = "";
    public string CicloNaoPlanejado { get; init; } = "";
    public string CicloRepetido { get; init; } = "";
    public string PrecoOferta { get; init; } = "";
    public string PrecoOfertaGravado { get; init; } = "";
    public string PrecoOfertaRepetido { get; init; } = "";
    public string AlimentoEmUso { get; init; } = "";
    public string EmAndamento { get; init; } = "";
    public string EmAndamentoAjuda { get; init; } = "";
    public string TratoDeHoje { get; init; } = "";
    public string TratoFeito { get; init; } = "";
    public string TratoFalta { get; init; } = "";
    public string TratoTitulo { get; init; } = "";
    public string TratoAjuda { get; init; } = "";
    public string CochoPergunta { get; init; } = "";
    public IReadOnlyList<string> CochoNotas { get; init; } = [];
    public string FezesPergunta { get; init; } = "";
    public IReadOnlyList<string> FezesNotas { get; init; } = [];
    public string DoentesPergunta { get; init; } = "";
    public string BebedouroPergunta { get; init; } = "";
    public string TratoHoje { get; init; } = "";
    public string TratoLote { get; init; } = "";
    public string TratoPorTrato { get; init; } = "";
    public string TratoEscolha { get; init; } = "";
    public string TratoPrimeiro { get; init; } = "";
    public string TratoLimpo { get; init; } = "";
    public string TratoMeta { get; init; } = "";
    public string TratoSobrou { get; init; } = "";
    public string TratoSobraAlta { get; init; } = "";
    public string TratoMudou { get; init; } = "";
    public string TratoPodeMudar { get; init; } = "";
    public string TratoEsperaCocho { get; init; } = "";
    public string TratoEsperaFezes { get; init; } = "";
    public string TratoAlertaSobra { get; init; } = "";
    public string TratoAlertaFezes { get; init; } = "";
    public string TratoBebedouro { get; init; } = "";
    public string TratoDoentes { get; init; } = "";
    public string TratoOutraQuantidade { get; init; } = "";
    public string TratoOutraAjuda { get; init; } = "";
    public string TratoSobraPesada { get; init; } = "";
    public string TratoLongeDoPlano { get; init; } = "";
    public string TratoColocou { get; init; } = "";
    public string TratoGravado { get; init; } = "";
    public string TratoCorrigido { get; init; } = "";
    public string TratoRepetido { get; init; } = "";
    public string TratoJaTemNoDia { get; init; } = "";
    public string TratoAlteradoPorOutro { get; init; } = "";
    public string TratoNaoAndamento { get; init; } = "";
    public string Comecar { get; init; } = "";
    public string ComecarAjuda { get; init; } = "";
    public string ComecarEntrada { get; init; } = "";
    public string ComecarEntradaAjuda { get; init; } = "";
    public string Comecado { get; init; } = "";
    public string EngordaComecada { get; init; } = "";
    public string CochoESombra { get; init; } = "";
    public string CadastrarAlimento { get; init; } = "";
    public string ComecarNaoPlanejado { get; init; } = "";
    public string ComecarLoteEmOutra { get; init; } = "";
    public string ComecarLoteSemLugar { get; init; } = "";
    public string ComecarLugarDepois { get; init; } = "";
    public string EntradaFalta { get; init; } = "";
    public string EntradaGravada { get; init; } = "";
    public string DiaDoCiclo { get; init; } = "";
    public string PesoTitulo { get; init; } = "";
    public string PesarLote { get; init; } = "";
    public string GanhoSemPesagem { get; init; } = "";
    public string GanhoCedo { get; init; } = "";
    public string GanhoReal { get; init; } = "";
    public string GanhoNenhum { get; init; } = "";
    public string GanhoFaltam { get; init; } = "";
    public string GanhoPertoDoPeso { get; init; } = "";
    public string GanhoNaData { get; init; } = "";
    public string GanhoPronto { get; init; } = "";
    public string GanhoAbaixo { get; init; } = "";
    public string HoraDePesar { get; init; } = "";
    public string HoraDePesarPrimeira { get; init; } = "";
    public string ProximaPesagem { get; init; } = "";
    public string CarenciaNaSaida { get; init; } = "";
    public string VendaEncerraEngorda { get; init; } = "";
    public string EngordaEncerrada { get; init; } = "";
    public string ResultadoTitulo { get; init; } = "";
    public string ResultadoEncerrada { get; init; } = "";
    public string ResultadoVendas { get; init; } = "";
    public string ResultadoSemVenda { get; init; } = "";
    public string ResultadoPeso { get; init; } = "";
    public string ResultadoGastos { get; init; } = "";
    public string ResultadoSobrou { get; init; } = "";
    public string ResultadoFaltou { get; init; } = "";
    public string ResultadoReposicaoPlano { get; init; } = "";
    public string ResultadoComidaSemPreco { get; init; } = "";
    public string EncerradaEm { get; init; } = "";
    public string VerComoFoi { get; init; } = "";
    public string LancarDespesa { get; init; } = "";
    public string AlertasTitulo { get; init; } = "";
    public string AlertaUrgente { get; init; } = "";
    public string AlertaAgua { get; init; } = "";
    public string AlertaAguaUmDia { get; init; } = "";
    public string AlertaAguaAcabou { get; init; } = "";
    public string AlertaAguaConferir { get; init; } = "";
    public string AlertaAguaRotulo { get; init; } = "";
    public string AlertaAguaPorQue { get; init; } = "";
    public string AlertaComida { get; init; } = "";
    public string AlertaComidaItem { get; init; } = "";
    public string AlertaComidaItemAcabou { get; init; } = "";
    public string AlertaComidaConferir { get; init; } = "";
    public string AlertaComidaRotulo { get; init; } = "";
    public string AlertaComidaPorQue { get; init; } = "";
    public string AlertaMargem { get; init; } = "";
    public string AlertaMargemConferir { get; init; } = "";
    public string AlertaMargemRotulo { get; init; } = "";
    public string AlertaMargemPorQue { get; init; } = "";
    public string AlertaGanho { get; init; } = "";
    public string AlertaGanhoDias { get; init; } = "";
    public string AlertaGanhoDiasSemValor { get; init; } = "";
    public string AlertaGanhoPeso { get; init; } = "";
    public string AlertaGanhoPesoSemValor { get; init; } = "";
    public string AlertaGanhoConferir { get; init; } = "";
    public string AlertaGanhoRotulo { get; init; } = "";
    public string AlertaGanhoPorQue { get; init; } = "";
    public string CompararTitulo { get; init; } = "";
    public string CompararExplicacao { get; init; } = "";
    public string CompararLote { get; init; } = "";
    public string CompararComoNoPlano { get; init; } = "";
    public string CompararVerConta { get; init; } = "";
    public string CompararVender { get; init; } = "";
    public string CompararSegurar { get; init; } = "";
    public string CompararSegurarComida { get; init; } = "";
    public string CompararSegurarAcaba { get; init; } = "";
    public string CompararAcabaPasto { get; init; } = "";
    public string CompararAcabaComida { get; init; } = "";
    public string CompararAcabaAgua { get; init; } = "";
    public string CompararGanhoZero { get; init; } = "";
    public string CompararGanhoSemPesagem { get; init; } = "";
    public string CompararPerdaSemPesagem { get; init; } = "";
    public string CompararConfinar { get; init; } = "";
    public string CompararSemPlano { get; init; } = "";
    public string CompararLoteTitulo { get; init; } = "";
    public string CompararLoteExplicacao { get; init; } = "";
    public string CompararPlano { get; init; } = "";
    public string CompararSemConfinar { get; init; } = "";
    public string CompararAteAChuva { get; init; } = "";
    public string CompararAtalho { get; init; } = "";
    public string CompararPlanejar { get; init; } = "";
    public string CompararMercadoTitulo { get; init; } = "";
    public string CompararMercadoIntro { get; init; } = "";
    public string CompararLoteSemPeso { get; init; } = "";
    public string CompararSoBovino { get; init; } = "";
    public string CompararJaNoPeso { get; init; } = "";
    public string CompararCenarios { get; init; } = "";
    public string CompararArrobaPaga { get; init; } = "";
    public string CompararMelhor { get; init; } = "";
    public string CompararOpcaoVender { get; init; } = "";
    public string CompararOpcaoSegurar { get; init; } = "";
    public string CompararOpcaoConfinar { get; init; } = "";
    public string CompararAMais { get; init; } = "";
    public string CompararAMenos { get; init; } = "";
    public string CompararIgual { get; init; } = "";
    public string CompararDecisao { get; init; } = "";
    public string CompararSemPreco { get; init; } = "";
    public string CompararSemPeso { get; init; } = "";
    public string CompararCartaoVender { get; init; } = "";
    public string CompararCartaoSegurar { get; init; } = "";
    public string CompararCartaoConfinar { get; init; } = "";
    public string CompararSeloMelhor { get; init; } = "";
    public string CompararPrecoUsado { get; init; } = "";
}

/// <summary>O preço da arroba nas praças, na venda e no simulador (só a busca automática e os lançados à mão).</summary>
public sealed class FrasesPracas
{
    public string TituloBoiGordo { get; init; } = "";
    public string TituloVacaGorda { get; init; } = "";
    public string TituloNovilhaGorda { get; init; } = "";
    public string SemVacaGorda { get; init; } = "";
    public string SemNovilhaGorda { get; init; } = "";
    /// <summary>A venda de bezerros: a lista é a do boi gordo, só para comparar, e não vem no campo do preço.</summary>
    public string ReferenciaBezerro { get; init; } = "";
    public string Distancia { get; init; } = "";
    public string MesmaCidade { get; init; } = "";
    public string Data { get; init; } = "";
    public string Antigo { get; init; } = "";
    public string Usar { get; init; } = "";
    public string UsarRotulo { get; init; } = "";
    public string MaisPerto { get; init; } = "";
    public string VerMais { get; init; } = "";
    public string VerOutras { get; init; } = "";
    public string Nota { get; init; } = "";
    public string SugeridaVenda { get; init; } = "";
    public string SugeridaSimulador { get; init; } = "";
    public string MaisPertoVelha { get; init; } = "";
    public string AtribuicaoOutrosEstados { get; init; } = "";
    public string AtribuicaoDoEstado { get; init; } = "";

    public string Titulo(CategoriaCotacao categoria) => categoria switch
    {
        CategoriaCotacao.VacaGorda => TituloVacaGorda,
        CategoriaCotacao.NovilhaGorda => TituloNovilhaGorda,
        _ => TituloBoiGordo,
    };

    /// <summary>Sem preço da categoria do lote, a lista é a do boi gordo: a frase diz isso (nula quando não faltou).</summary>
    public string? SemPrecoDe(CategoriaCotacao? categoria) => categoria switch
    {
        CategoriaCotacao.VacaGorda => SemVacaGorda,
        CategoriaCotacao.NovilhaGorda => SemNovilhaGorda,
        _ => null,
    };
}

/// <summary>Cadastro do produtor pela tela de entrar e a fazenda pelo número do CAR.</summary>
public sealed class FrasesCadastro
{
    public string Titulo { get; init; } = "";
    public string Subtitulo { get; init; } = "";
    public string NomeRotulo { get; init; } = "";
    public string NomeErro { get; init; } = "";
    public string LoginRotulo { get; init; } = "";
    public string LoginAjuda { get; init; } = "";
    public string LoginErro { get; init; } = "";
    public string LoginEmUso { get; init; } = "";
    public string SenhaRotulo { get; init; } = "";
    public string SenhaAjuda { get; init; } = "";
    public string ConfirmarRotulo { get; init; } = "";
    public string ConfirmarErro { get; init; } = "";
    public string Criar { get; init; } = "";
    public string JaTem { get; init; } = "";
    public string Entrar { get; init; } = "";
    public string Muitos { get; init; } = "";
    public string Criado { get; init; } = "";
    public string CriadoDetalhe { get; init; } = "";
    public string Convite { get; init; } = "";
    public string ConviteRotulo { get; init; } = "";
    public string ConviteAjuda { get; init; } = "";
    public string ConviteConferir { get; init; } = "";
    public string ConviteConferindo { get; init; } = "";
    public string ConviteAceito { get; init; } = "";
    public string ConviteAceitoEmail { get; init; } = "";
    public string ConviteAceitoDe { get; init; } = "";
    public string ConviteAceitoDeFazenda { get; init; } = "";
    public string ConviteTrocar { get; init; } = "";
    public string ConviteErro { get; init; } = "";
    public string ConviteNaoExiste { get; init; } = "";
    public string ConviteUsado { get; init; } = "";
    public string ConviteVencido { get; init; } = "";
    public string ConviteRevogado { get; init; } = "";
    public string ConviteOutroEmail { get; init; } = "";
    public string ConviteMuitos { get; init; } = "";
    /// <summary>A tela não conseguiu seguir por uma falha do sistema (fora do ar, resposta sem texto): só no aplicativo.</summary>
    public string Falhou { get; init; } = "";
    public string CriadoTexto { get; init; } = "";
    public string CriadoSemLogin { get; init; } = "";
    public string CriadoEntrar { get; init; } = "";
    public string CriaRotulo { get; init; } = "";
    public string CriaAjuda { get; init; } = "";
    public string CriaErro { get; init; } = "";
    public string EmAnaliseTitulo { get; init; } = "";
    public string EmAnaliseTexto { get; init; } = "";
    public string EmAnaliseSemLogin { get; init; } = "";
    public string EmAnaliseVoltar { get; init; } = "";
    public string PerguntaCriaTitulo { get; init; } = "";
    public string PerguntaCriaTexto { get; init; } = "";
    public string PerguntaCriaSalvar { get; init; } = "";
    public string PerguntaCriaDepois { get; init; } = "";
    public string PerguntaCriaSalvo { get; init; } = "";
    public string FazendaTitulo { get; init; } = "";
    public string FazendaSubtitulo { get; init; } = "";
    public string CarRotulo { get; init; } = "";
    public string CarAjuda { get; init; } = "";
    public string Buscar { get; init; } = "";
    public string Buscando { get; init; } = "";
    public string ForaDoAr { get; init; } = "";
    public string NaoAchou { get; init; } = "";
    public string Cancelado { get; init; } = "";
    public string PreviaTitulo { get; init; } = "";
    public string PreviaLinha { get; init; } = "";
    public string Situacao { get; init; } = "";
    public string PreviaAjuda { get; init; } = "";
    public string NomeFazendaRotulo { get; init; } = "";
    public string NomeFazendaAjuda { get; init; } = "";
    public string NomeFazendaErro { get; init; } = "";
    public string Cadastrar { get; init; } = "";
    public string OutroCar { get; init; } = "";
    public string JaCadastrado { get; init; } = "";
    public string EntraEmOutra { get; init; } = "";
    public string Limite { get; init; } = "";
    public string Criada { get; init; } = "";
    public string CriadaDetalhe { get; init; } = "";
    public string KmlTitulo { get; init; } = "";
    public string KmlTexto { get; init; } = "";
    public string FalarSuporte { get; init; } = "";
    public string MensagemSuporte { get; init; } = "";
    public string SemFazendaTitulo { get; init; } = "";
    public string SemFazendaTexto { get; init; } = "";
    public string CadastrarOutra { get; init; } = "";
    public string SeloAConferir { get; init; } = "";
    public string AConferir { get; init; } = "";
    public string GpsBotao { get; init; } = "";
    public string GpsBotaoCurto { get; init; } = "";
    public string GpsDica { get; init; } = "";
    public string GpsErro { get; init; } = "";
    public string GpsImpreciso { get; init; } = "";
    public string GpsForaDoBrasil { get; init; } = "";
    public string GpsNenhum { get; init; } = "";
    public string GpsDentro { get; init; } = "";
    public string GpsADistancia { get; init; } = "";
    public string GpsVoceAqui { get; init; } = "";
    public string GpsGuardado { get; init; } = "";
    public string GpsEsperando { get; init; } = "";
    public string GpsRetomando { get; init; } = "";
    public string GpsTentarDepois { get; init; } = "";
    public string GpsTentarAgora { get; init; } = "";
    public string NumeroGuardado { get; init; } = "";
    public string NumeroEsperando { get; init; } = "";
    public string NumeroRetomando { get; init; } = "";
    public string NumeroTentarDepois { get; init; } = "";
    public string EscolherTitulo { get; init; } = "";
    public string EscolherTexto { get; init; } = "";
    public string EscolherBotao { get; init; } = "";
}

/// <summary>Simulador "E se...": a porta "Simular a venda" do lote e os rótulos da tela limpa.</summary>
public sealed class FrasesSimulador
{
    public string Subtitulo { get; init; } = "";
    public string ComoFunciona { get; init; } = "";
    public string TituloVenda { get; init; } = "";
    public string SubtituloVenda { get; init; } = "";
    public string DuracaoUmaLinha { get; init; } = "";
    public string Mudar { get; init; } = "";
    public string OutrasMudancas { get; init; } = "";
    public string Guardados { get; init; } = "";
}

/// <summary>A ida à fazenda (deslocamento / visitas), os equipamentos e os caminhos salvos.</summary>
public sealed class FrasesDeslocamento
{
    public string Titulo { get; init; } = "";
    public string TituloCorrigir { get; init; } = "";
    public string Intro { get; init; } = "";
    public string ComoFunciona1 { get; init; } = "";
    public string ComoFunciona2 { get; init; } = "";
    public string ComoFunciona3 { get; init; } = "";
    public string ComoFunciona4 { get; init; } = "";
    public string Dia { get; init; } = "";
    public string Caminho { get; init; } = "";
    public string CaminhoKm { get; init; } = "";
    public string OutroCaminho { get; init; } = "";
    public string Origem { get; init; } = "";
    public string OrigemExemplo { get; init; } = "";
    public string KmIda { get; init; } = "";
    public string KmIdaAjuda { get; init; } = "";
    public string SalvarCaminho { get; init; } = "";
    public string CaminhosLink { get; init; } = "";
    public string ComoFoi { get; init; } = "";
    public string QualVeiculo { get; init; } = "";
    public string NenhumVeiculo { get; init; } = "";
    public string SemEquipamento { get; init; } = "";
    public string CadastrarEquipamentoLink { get; init; } = "";
    public string PrecoLitro { get; init; } = "";
    public string PrecoUltima { get; init; } = "";
    public string Valor { get; init; } = "";
    public string ValorAjuda { get; init; } = "";
    public string PelaConta { get; init; } = "";
    public string MaisDetalhes { get; init; } = "";
    public string SoIda { get; init; } = "";
    public string SoIdaAjuda { get; init; } = "";
    public string Consumo { get; init; } = "";
    public string ConsumoExemplo { get; init; } = "";
    public string Combustivel { get; init; } = "";
    public string CombustivelNenhum { get; init; } = "";
    public string Desgaste { get; init; } = "";
    public string DesgasteAjuda { get; init; } = "";
    public string Pedagio { get; init; } = "";
    public string Alimentacao { get; init; } = "";
    public string Motivo { get; init; } = "";
    public string MotivoExemplo { get; init; } = "";
    public string ErroDia { get; init; } = "";
    public string ErroDiaFuturo { get; init; } = "";
    public string ErroNumero { get; init; } = "";
    public string ErroValor { get; init; } = "";
    public string ErroMotivo { get; init; } = "";
    public string ErroOrigem { get; init; } = "";
    public string ErroCaminho { get; init; } = "";
    public string ErroEquipamento { get; init; } = "";
    public string Salva { get; init; } = "";
    public string Cadastrada { get; init; } = "";
    public string Corrigida { get; init; } = "";
    public string Excluida { get; init; } = "";
    public string ExcluirTitulo { get; init; } = "";
    public string ExcluirAjuda { get; init; } = "";
    public string ExcluirBotao { get; init; } = "";
    public string ValorInformado { get; init; } = "";
    public string ValorInformadoConta { get; init; } = "";
    public string ValorDaConta { get; init; } = "";
    public string Historico { get; init; } = "";
    public string EquipamentosTitulo { get; init; } = "";
    public string EquipamentosIntro { get; init; } = "";
    public string EquipamentosVazio { get; init; } = "";
    public string EquipamentosBotao { get; init; } = "";
    public string EquipamentosNenhum { get; init; } = "";
    public string EquipamentosUm { get; init; } = "";
    public string EquipamentosVarios { get; init; } = "";
    public string CadastrarEquipamento { get; init; } = "";
    public string CadastrarOutroEquipamento { get; init; } = "";
    public string EquipamentoNome { get; init; } = "";
    public string EquipamentoNomeExemplo { get; init; } = "";
    public string EquipamentoTipo { get; init; } = "";
    public string EquipamentoConsumo { get; init; } = "";
    public string EquipamentoCadastrado { get; init; } = "";
    public string EquipamentoSalvo { get; init; } = "";
    public string EquipamentoCorrigido { get; init; } = "";
    public string EquipamentoRepetido { get; init; } = "";
    public string EquipamentoTirado { get; init; } = "";
    public string EquipamentoVoltou { get; init; } = "";
    public string ErroNome { get; init; } = "";
    public string ErroTipo { get; init; } = "";
    public string Corrigir { get; init; } = "";
    public string SalvarCorrecao { get; init; } = "";
    public string TirarDaLista { get; init; } = "";
    public string VoltarParaLista { get; init; } = "";
    public string ForaDaLista { get; init; } = "";
    public string CaminhosTitulo { get; init; } = "";
    public string CaminhosIntro { get; init; } = "";
    public string CaminhosVazio { get; init; } = "";
    public string CadastrarCaminho { get; init; } = "";
    public string CadastrarOutroCaminho { get; init; } = "";
    public string CaminhoSalvo { get; init; } = "";
    public string CaminhoCadastrado { get; init; } = "";
    public string CaminhoCorrigido { get; init; } = "";
    public string CaminhoRepetido { get; init; } = "";
    public string CaminhoTirado { get; init; } = "";
    public string CaminhoVoltou { get; init; } = "";
    public string ErroKm { get; init; } = "";
    public string CaminhoMapaDepois { get; init; } = "";
    public IReadOnlyList<string> MotivoSugestoes { get; init; } = [];
}

/// <summary>Melhorias e obras (frases.pt-BR.json, seção "melhorias").</summary>
public sealed class FrasesMelhorias
{
    public string Titulo { get; init; } = "";
    public string Intro { get; init; } = "";
    public string ComoFunciona1 { get; init; } = "";
    public string ComoFunciona2 { get; init; } = "";
    public string ComoFunciona3 { get; init; } = "";
    public string ComoFunciona4 { get; init; } = "";
    public string Planejar { get; init; } = "";
    public string PlanejarOutra { get; init; } = "";
    public string Nenhuma { get; init; } = "";
    public string Arquivadas { get; init; } = "";
    public string TituloNova { get; init; } = "";
    public string IntroNova { get; init; } = "";
    public string OQueE { get; init; } = "";
    public string Nome { get; init; } = "";
    public string NomeAjuda { get; init; } = "";
    public string NomeObra { get; init; } = "";
    public string Criar { get; init; } = "";
    public string ErroTipo { get; init; } = "";
    public string ErroNome { get; init; } = "";
    public string Criada { get; init; } = "";
    public string CriadaAviso { get; init; } = "";
    public string MapaTitulo { get; init; } = "";
    public string VerEm { get; init; } = "";
    public string Ver2d { get; init; } = "";
    public string Ver3d { get; init; } = "";
    public string Ajuda3d { get; init; } = "";
    public string Sem3d { get; init; } = "";
    public string Carregando3d { get; init; } = "";
    public string CamadaHoje { get; init; } = "";
    public string CamadaPlano { get; init; } = "";
    public string Mostrar { get; init; } = "";
    public string SemDesenho { get; init; } = "";
    public string SemJs { get; init; } = "";
    public string Desenhar { get; init; } = "";
    public string DesenharEm { get; init; } = "";
    public string EscolhaPeca { get; init; } = "";
    public string AjudaPonto { get; init; } = "";
    public string AjudaLinha { get; init; } = "";
    public string AjudaArea { get; init; } = "";
    public string Aproximou { get; init; } = "";
    public string Longe { get; init; } = "";
    public string Terminar { get; init; } = "";
    public string Desfazer { get; init; } = "";
    public string MarcarAqui { get; init; } = "";
    public string MiraPonto { get; init; } = "";
    public string CliquePonto { get; init; } = "";
    public string TracoLinhaZero { get; init; } = "";
    public string TracoLinha { get; init; } = "";
    public string TracoAreaZero { get; init; } = "";
    public string TracoArea { get; init; } = "";
    public string TracoAreaUm { get; init; } = "";
    public string TracoLinhaUm { get; init; } = "";
    public string TracoAreaFechar { get; init; } = "";
    public string MaterialTitulo { get; init; } = "";
    public string MaterialNota { get; init; } = "";
    public string MaterialMourao { get; init; } = "";
    public string MaterialTabua { get; init; } = "";
    public string MaterialEstaca { get; init; } = "";
    public string MaterialArame { get; init; } = "";
    public string MaterialEsteio { get; init; } = "";
    public string MaterialTelhado { get; init; } = "";
    public string MaterialPorteira { get; init; } = "";
    public string UnidadePeca { get; init; } = "";
    public string UnidadeMetro { get; init; } = "";
    public string UnidadeRolo { get; init; } = "";
    public string UnidadeM2 { get; init; } = "";
    public string PorNoOrcamento { get; init; } = "";
    public string ModeloEspera { get; init; } = "";
    public string ModeloSeringa { get; init; } = "";
    public string ModeloApartacao { get; init; } = "";
    public string ModeloPequeno { get; init; } = "";
    public string ModeloMedio { get; init; } = "";
    public string ModeloGrande { get; init; } = "";
    public string ModeloDetalhe { get; init; } = "";
    public string ComoComecar { get; init; } = "";
    public string ComecarDesenhar { get; init; } = "";
    public string ComecarDesenharDetalhe { get; init; } = "";
    public string ComecarModelo { get; init; } = "";
    public string ComecarModeloDetalhe { get; init; } = "";
    public string ComecarHoje { get; init; } = "";
    public string ComecarHojeDetalhe { get; init; } = "";
    public string ModeloPor { get; init; } = "";
    public string ModeloPosto { get; init; } = "";
    public string ModeloPronto { get; init; } = "";
    public string VistaEmVolta { get; init; } = "";
    public string VistaDeCima { get; init; } = "";
    public string VistaOlho { get; init; } = "";
    public string Vistas3d { get; init; } = "";
    public string LegendaJaExiste { get; init; } = "";
    public string LegendaVaiConstruir { get; init; } = "";
    public string LegendaEscala { get; init; } = "";
    public string Ajuda3dMouse { get; init; } = "";
    public string CantoNoLugar { get; init; } = "";
    public string CantosEmOrdem { get; init; } = "";
    public string FormaCruzada { get; init; } = "";
    public string DicaComputador { get; init; } = "";
    public string Atalhos { get; init; } = "";
    public string TirarUltimo { get; init; } = "";
    public string Cancelar { get; init; } = "";
    public string PecaEscolhida { get; init; } = "";
    public string GirarEsquerda { get; init; } = "";
    public string GirarDireita { get; init; } = "";
    public string Largura { get; init; } = "";
    public string Comprimento { get; init; } = "";
    public string Altura { get; init; } = "";
    public string Rotulo { get; init; } = "";
    public string TirarPeca { get; init; } = "";
    public string FecharPeca { get; init; } = "";
    public string Arrastar { get; init; } = "";
    public string SalvarDesenho { get; init; } = "";
    public string SairSemSalvar { get; init; } = "";
    public string NaoSalvo { get; init; } = "";
    public string DesenhoSalvo { get; init; } = "";
    public string DesenhoAlterado { get; init; } = "";
    public string ErroDesenho { get; init; } = "";
    public string ForaDaFazenda { get; init; } = "";
    public string MedidasTitulo { get; init; } = "";
    public string MedidasHoje { get; init; } = "";
    public string MedidaLinha { get; init; } = "";
    public string MedidaLinhas { get; init; } = "";
    public string MedidaArea { get; init; } = "";
    public string MedidaAreas { get; init; } = "";
    public string MedidasNota { get; init; } = "";
    public string SituacaoTitulo { get; init; } = "";
    public string MudarSituacao { get; init; } = "";
    public string Previsao { get; init; } = "";
    public string Descricao { get; init; } = "";
    public string DescricaoAjuda { get; init; } = "";
    public string SalvarSituacao { get; init; } = "";
    public string SituacaoSalva { get; init; } = "";
    public string ErroPrevisao { get; init; } = "";
    public string ErroDescricao { get; init; } = "";
    public string PrevisaoEm { get; init; } = "";
    public string OrcamentoTitulo { get; init; } = "";
    public string OrcamentoVazio { get; init; } = "";
    public string Item { get; init; } = "";
    public string ItemAjuda { get; init; } = "";
    public string Quantidade { get; init; } = "";
    public string Unidade { get; init; } = "";
    public string UnidadeAjuda { get; init; } = "";
    public string ValorUnitario { get; init; } = "";
    public string AdicionarItem { get; init; } = "";
    public string ItemPosto { get; init; } = "";
    public string ItemTirado { get; init; } = "";
    public string TirarItem { get; init; } = "";
    public string TotalOrcado { get; init; } = "";
    public string ItensMaximo { get; init; } = "";
    public string ErroItem { get; init; } = "";
    public string ErroUnidade { get; init; } = "";
    public string ErroNumero { get; init; } = "";
    public string GastosTitulo { get; init; } = "";
    public string GastoAteAgora { get; init; } = "";
    public string GastoDoOrcado { get; init; } = "";
    public string LancarGasto { get; init; } = "";
    public string SemGastos { get; init; } = "";
    public string GastosNota { get; init; } = "";
    public string FotosTitulo { get; init; } = "";
    public string FotosIntro { get; init; } = "";
    public string Foto { get; init; } = "";
    public string Legenda { get; init; } = "";
    public string GuardarFoto { get; init; } = "";
    public string FotoGuardada { get; init; } = "";
    public string TirarFoto { get; init; } = "";
    public string FotoTirada { get; init; } = "";
    public string SemFotos { get; init; } = "";
    public string ErroFoto { get; init; } = "";
    public string ErroFotoTipo { get; init; } = "";
    public string ErroFotoGrande { get; init; } = "";
    public string FotosMaximo { get; init; } = "";
    public string LevarManutencao { get; init; } = "";
    public string LevarAjuda { get; init; } = "";
    public string Levada { get; init; } = "";
    public string VerNaManutencao { get; init; } = "";
    public string Arquivar { get; init; } = "";
    public string ArquivarAjuda { get; init; } = "";
    public string Arquivada { get; init; } = "";
    public string Desarquivar { get; init; } = "";
    public string Desarquivada { get; init; } = "";
    public string EstaArquivada { get; init; } = "";
    public string ObraDoGasto { get; init; } = "";
    public string NenhumaObra { get; init; } = "";
    public string ErroObra { get; init; } = "";
    public string Pecas { get; init; } = "";
    public string UmaPeca { get; init; } = "";
    public string SemPecas { get; init; } = "";
    public string Represa { get; init; } = "";
    public string RepresaNenhuma { get; init; } = "";
    public string RepresaAjuda { get; init; } = "";
    public string ErroRepresa { get; init; } = "";
    public string RepresaDaObra { get; init; } = "";
    public string RepresaSemDesenho { get; init; } = "";
    public string VerRepresa { get; init; } = "";
    public string LimpezaComoFunciona { get; init; } = "";
    public string PlanejarLimpeza { get; init; } = "";
    public string LimpezaPlanejada { get; init; } = "";
    public string LimpezaPronta { get; init; } = "";
}

/// <summary>"Quanto o lote vai dar" e "É uma boa compra?" (<see cref="ServicoResultadoDoLote"/>).</summary>
public sealed class FrasesResultadoLote
{
    public string Titulo { get; init; } = "";
    public string AbaixoRotulo { get; init; } = "";
    public string AbaixoGanho { get; init; } = "";
    public string AbaixoKg { get; init; } = "";
    public string AbaixoKgSemValor { get; init; } = "";
    public string AbaixoVenda { get; init; } = "";
    public string AbaixoVendaSemCusto { get; init; } = "";
    public string AbaixoConferir { get; init; } = "";
    public string AbaixoPorQue { get; init; } = "";
    public string AbaixoVerPasto { get; init; } = "";
    public string Intro { get; init; } = "";
    public string Lucro { get; init; } = "";
    public string Prejuizo { get; init; } = "";
    public string Empata { get; init; } = "";
    public string PelaArrobaHoje { get; init; } = "";
    public string ComAArroba { get; init; } = "";
    public string Equilibrio { get; init; } = "";
    public string Faixa { get; init; } = "";
    public string NaRecria { get; init; } = "";
    public string NaEngorda { get; init; } = "";
    public string Pronto { get; init; } = "";
    public string JaNoPeso { get; init; } = "";
    public string FaseRecria { get; init; } = "";
    public string FaseVenda { get; init; } = "";
    public string VendeEm { get; init; } = "";
    public string Compra { get; init; } = "";
    public string Suplemento { get; init; } = "";
    public string CustoFazenda { get; init; } = "";
    public string DespesasLancadas { get; init; } = "";
    public string Total { get; init; } = "";
    public string GanhoDasPesagens { get; init; } = "";
    public string GanhoInformado { get; init; } = "";
    public string CustoDosFixos { get; init; } = "";
    public string CustoInformado { get; init; } = "";
    public string SemCustoFazenda { get; init; } = "";
    public string SemSuplemento { get; init; } = "";
    public string ComoFunciona { get; init; } = "";
    public string CustoTitulo { get; init; } = "";
    public string DeOndeVeio { get; init; } = "";
    public string SemConta { get; init; } = "";
    public string SemContaTexto { get; init; } = "";
    public string InformarCompra { get; init; } = "";
    public string Ajustar { get; init; } = "";
    public string SemGanho { get; init; } = "";
    public string SemPreco { get; init; } = "";
    public string FaltaPeso { get; init; } = "";
    public string Cartao { get; init; } = "";
    public string CartaoSemPreco { get; init; } = "";
    public string FormTitulo { get; init; } = "";
    public string FormIntro { get; init; } = "";
    public string CampoAnimais { get; init; } = "";
    public string CampoValor { get; init; } = "";
    public string CampoValorAjuda { get; init; } = "";
    public string CampoPeso { get; init; } = "";
    public string CampoPesoAjuda { get; init; } = "";
    public string CampoData { get; init; } = "";
    public string CampoMetaRecria { get; init; } = "";
    public string CampoMetaRecriaAjuda { get; init; } = "";
    public string CampoMetaVenda { get; init; } = "";
    public string CampoGanhoRecria { get; init; } = "";
    public string CampoGanhoEngorda { get; init; } = "";
    public string CampoGanhoAjuda { get; init; } = "";
    public string CampoGanho { get; init; } = "";
    public string CampoGanhoCalcAjuda { get; init; } = "";
    public string CampoSuplemento { get; init; } = "";
    public string CampoSuplementoAjuda { get; init; } = "";
    public string CampoCustoMes { get; init; } = "";
    public string CampoCustoMesAjuda { get; init; } = "";
    public string CampoCustoMesCalcAjuda { get; init; } = "";
    public string CampoArroba { get; init; } = "";
    public string CampoArrobaAjuda { get; init; } = "";
    public string Salvar { get; init; } = "";
    public string Salva { get; init; } = "";
    public string AlteradoPorOutro { get; init; } = "";
    public string CalcTitulo { get; init; } = "";
    public string CalcIntro { get; init; } = "";
    public string CalcPreco { get; init; } = "";
    public string CalcCategoria { get; init; } = "";
    public string Calcular { get; init; } = "";
    public string BoaCompra { get; init; } = "";
    public string NoLimite { get; init; } = "";
    public string NaoCompensa { get; init; } = "";
    public string PrecoMaximo { get; init; } = "";
    public string PrecoMaximoAjuda { get; init; } = "";
    public string NemDeGraca { get; init; } = "";
    public string Cadastrar { get; init; } = "";
    public string CalcSemArroba { get; init; } = "";
    public string CalcSemGanho { get; init; } = "";
    public string CalcMeusLotes { get; init; } = "";
    public string UsarGanho { get; init; } = "";
    public string InicioTitulo { get; init; } = "";
    public string InicioTotal { get; init; } = "";
    public string InicioConvite { get; init; } = "";
    public string InicioFaltam { get; init; } = "";
    public string InicioFaltaUm { get; init; } = "";
    public string InicioVerRebanho { get; init; } = "";
    public string ErroAnimais { get; init; } = "";
    public string ErroValor { get; init; } = "";
    public string ErroPeso { get; init; } = "";
    public string ErroData { get; init; } = "";
    public string ErroDataFutura { get; init; } = "";
    public string ErroMetaVenda { get; init; } = "";
    public string ErroMetaAbaixo { get; init; } = "";
    public string ErroMetaRecria { get; init; } = "";
    public string ErroGanho { get; init; } = "";
    public string ErroCusto { get; init; } = "";
    public string OpcionalConta { get; init; } = "";
    public string OpcionalContaComGanho { get; init; } = "";
    public string Metas { get; init; } = "";
    public string SeloLucro { get; init; } = "";
    public string SeloEmpata { get; init; } = "";
    public string SeloPrejuizo { get; init; } = "";
    public string SeloSemConta { get; init; } = "";
    public string ArrobaDaPraca { get; init; } = "";
    public string FaltaGanhoCurto { get; init; } = "";
    public string CalcAnimais { get; init; } = "";
    public string CalcPeso { get; init; } = "";
    public string CalcOpcional { get; init; } = "";
    public string CalcFalta { get; init; } = "";
    public string CalcEquilibrioTitulo { get; init; } = "";
    public string ConfiraACompra { get; init; } = "";
    public string InicioTotalLucro { get; init; } = "";
    public string InicioTotalPrejuizo { get; init; } = "";
    public string InicioTotalEmpata { get; init; } = "";
    public string InicioFaltaCompra { get; init; } = "";
    public string InicioFaltaCompraUm { get; init; } = "";
    public string SuplementoDoLote { get; init; } = "";
    public string CampoSuplementoDoLote { get; init; } = "";
}

/// <summary>A reprodução: estação de monta, diagnóstico de prenhez, vazias, partos e concepção cedo.</summary>
public sealed class FrasesReproducao
{
    public string Titulo { get; init; } = "";
    public string Intro { get; init; } = "";
    public string EstacaoTitulo { get; init; } = "";
    public string Periodo { get; init; } = "";
    public string EstacaoAndamento { get; init; } = "";
    public string EstacaoAcabou { get; init; } = "";
    public string EstacaoVaiComecar { get; init; } = "";
    public string SemEstacao { get; init; } = "";
    public string SemEstacaoTexto { get; init; } = "";
    public string MarcarEstacao { get; init; } = "";
    public string MarcarProxima { get; init; } = "";
    public string CorrigirEstacao { get; init; } = "";
    public string SemMatrizes { get; init; } = "";
    public string LotesTitulo { get; init; } = "";
    public string ExameAPartir { get; init; } = "";
    public string HoraDoExame { get; init; } = "";
    public string ExameAtrasado { get; init; } = "";
    public string ExameAtrasadoRotulo { get; init; } = "";
    public string SemExame { get; init; } = "";
    public string Resultado { get; init; } = "";
    public string ResultadoSemVazias { get; init; } = "";
    public string Total { get; init; } = "";
    public string UmaVazia { get; init; } = "";
    public string VaziasQuantas { get; init; } = "";
    public string VaziasCusto { get; init; } = "";
    public string VaziasSemCusto { get; init; } = "";
    public string VaziasRotulo { get; init; } = "";
    public string VaziasPorQue { get; init; } = "";
    public string VaziasConferir { get; init; } = "";
    public string LancarExame { get; init; } = "";
    public string LancarOutro { get; init; } = "";
    public string LanceiErrado { get; init; } = "";
    public string Anulado { get; init; } = "";
    public string PartosTitulo { get; init; } = "";
    public string PartosNoPeriodo { get; init; } = "";
    public string UmParto { get; init; } = "";
    public string PartosTexto { get; init; } = "";
    public string CedoTitulo { get; init; } = "";
    public string CedoValor { get; init; } = "";
    public string CedoSemValor { get; init; } = "";
    public string CedoConferir { get; init; } = "";
    public string PontoExame { get; init; } = "";
    public string PontoExamePorQue { get; init; } = "";
    public string PontoExameConferir { get; init; } = "";
    public string ComoFunciona { get; init; } = "";
    public string EstacaoFormTitulo { get; init; } = "";
    public string EstacaoFormIntro { get; init; } = "";
    public string CampoInicio { get; init; } = "";
    public string CampoFim { get; init; } = "";
    public string CampoFimAjuda { get; init; } = "";
    public string SalvarEstacao { get; init; } = "";
    public string EstacaoSalva { get; init; } = "";
    public string ExameFormTitulo { get; init; } = "";
    public string ExameFormIntro { get; init; } = "";
    public string CampoLote { get; init; } = "";
    public string CampoData { get; init; } = "";
    public string CampoExaminadas { get; init; } = "";
    public string CampoPrenhes { get; init; } = "";
    public string TercosTitulo { get; init; } = "";
    public string TercosAjuda { get; init; } = "";
    public string CampoCedo { get; init; } = "";
    public string CampoMeio { get; init; } = "";
    public string CampoTarde { get; init; } = "";
    public string SalvarExame { get; init; } = "";
    public string ExameSalvo { get; init; } = "";
    public string SeQuiser { get; init; } = "";
    public string Cabecas { get; init; } = "";
    public string NoLote { get; init; } = "";
    public string ErroInicio { get; init; } = "";
    public string ErroInicioLonge { get; init; } = "";
    public string ErroFim { get; init; } = "";
    public string ErroCurta { get; init; } = "";
    public string ErroLonga { get; init; } = "";
    public string ErroCruza { get; init; } = "";
    public string ErroData { get; init; } = "";
    public string ErroDataFutura { get; init; } = "";
    public string ErroSemEstacao { get; init; } = "";
    public string ErroCedoDemais { get; init; } = "";
    public string ErroExaminadas { get; init; } = "";
    public string ErroMaisQueOLote { get; init; } = "";
    public string ErroPrenhes { get; init; } = "";
    public string ErroPrenhesMais { get; init; } = "";
    public string ErroTercos { get; init; } = "";
    public string ErroTercosSoma { get; init; } = "";
    public string ErroLote { get; init; } = "";
    public string ErroComExame { get; init; } = "";
    public string NascimentosTitulo { get; init; } = "";
    public string Nascimentos { get; init; } = "";
    public string NascimentosExplica { get; init; } = "";
}

/// <summary>"O suplemento se paga?": a conta do custo do suplemento e do ganho a mais que ele precisa dar.</summary>
public sealed class FrasesSuplementoPaga
{
    public string Titulo { get; init; } = "";
    public string Intro { get; init; } = "";
    public string CampoPreco { get; init; } = "";
    public string CampoPeso { get; init; } = "";
    public string CampoConsumo { get; init; } = "";
    public string AjudaConsumo { get; init; } = "";
    public string AjudaConsumoSemPeso { get; init; } = "";
    public string CampoOutra { get; init; } = "";
    public string CampoArroba { get; init; } = "";
    public string CampoGanhoCom { get; init; } = "";
    public string CampoGanhoSal { get; init; } = "";
    public string AjudaGanhos { get; init; } = "";
    public string Opcional { get; init; } = "";
    public string Calcular { get; init; } = "";
    public string Falta { get; init; } = "";
    public string CustoDia { get; init; } = "";
    public string CustoMes { get; init; } = "";
    public string SePagaCom { get; init; } = "";
    public string DoQueSoSal { get; init; } = "";
    public string SemArroba { get; init; } = "";
    public string SePaga { get; init; } = "";
    public string NaoSePaga { get; init; } = "";
    public string Sobra { get; init; } = "";
    public string FaltaPagar { get; init; } = "";
    public string CustoArroba { get; init; } = "";
    public string Subir { get; init; } = "";
    public string Baixar { get; init; } = "";
    public string TabelaTitulo { get; init; } = "";
    public string TabelaGanho { get; init; } = "";
    public string TabelaNota { get; init; } = "";
    public string PastoRapado { get; init; } = "";
    public string ComoSaber { get; init; } = "";
    public string ComoFunciona { get; init; } = "";
    public string DoLote { get; init; } = "";
    public string DoEstoque { get; init; } = "";
    public string NoLote { get; init; } = "";
    public string NoLoteSemArroba { get; init; } = "";
    public string VerConta { get; init; } = "";
    public string ErroPreco { get; init; } = "";
    public string ErroPeso { get; init; } = "";
    public string ErroConsumo { get; init; } = "";
    public string ErroGanho { get; init; } = "";
    public string ErroArroba { get; init; } = "";
}

/// <summary>"Próximos dias": a previsão do tempo com duas fontes (<see cref="ServicoPrevisaoDoTempo"/>).</summary>
public sealed class FrasesPrevisaoDoTempo
{
    public string Titulo { get; init; } = "";
    public string Hoje { get; init; } = "";
    public string Amanha { get; init; } = "";
    /// <summary>"Quinta, 10 de dezembro". Marcas: {semana}, {data}.</summary>
    public string Dia { get; init; } = "";
    /// <summary>Os dias da semana, de domingo a sábado, sem o "-feira".</summary>
    public string[] Semana { get; init; } = ["", "", "", "", "", "", ""];
    public string SemChuva { get; init; } = "";
    public string Garoa { get; init; } = "";
    public string Chuva { get; init; } = "";
    public string Chance { get; init; } = "";
    public string Calor { get; init; } = "";
    public string NomeMetNorway { get; init; } = "";
    public string NomeOpenMeteo { get; init; } = "";
    public string FonteUma { get; init; } = "";
    public string FonteDuas { get; init; } = "";
    public string NaoBatem { get; init; } = "";
    public string PeloAcerto { get; init; } = "";
    public string AindaComparando { get; init; } = "";
    public string CreditoMetNorway { get; init; } = "";
    public string CreditoOpenMeteo { get; init; } = "";
    /// <summary>Na linha da fonte das áreas ("Previsão do tempo de 8 de dezembro, {quem}").</summary>
    public string QuemMetNorway { get; init; } = "";
    public string QuemOpenMeteo { get; init; } = "";
    public string QuemDuas { get; init; } = "";
}

/// <summary>"Mercado do boi": o preço da praça mais perto, como ele andou, o boi magro e os lotes (<see cref="ServicoMercado"/>).</summary>
public sealed class FrasesMercado
{
    public string Titulo { get; init; } = "";
    public string Intro { get; init; } = "";
    public string PrecoRegiao { get; init; } = "";
    public string NaSuaCidade { get; init; } = "";
    public string PracaDistancia { get; init; } = "";
    public string OndeEQuando { get; init; } = "";
    public string Velho { get; init; } = "";
    public string SemPreco { get; init; } = "";
    public string SemPrecoAjuda { get; init; } = "";
    public string Subiu { get; init; } = "";
    public string Caiu { get; init; } = "";
    public string Parecido { get; init; } = "";
    public string SeusLotes { get; init; } = "";
    public string SeusLotesIntro { get; init; } = "";
    public string SemCompra { get; init; } = "";
    public string SemLotes { get; init; } = "";
    public string AcaoCompra { get; init; } = "";
    public string HistoricoTitulo { get; init; } = "";
    public string Ano { get; init; } = "";
    public string HistoricoPouco { get; init; } = "";
    public string GraficoRotulo { get; init; } = "";
    public string VerNumeros { get; init; } = "";
    public string ColunaMes { get; init; } = "";
    public string ColunaPreco { get; init; } = "";
    public string SemCotacaoNoMes { get; init; } = "";
    public string TrocaTitulo { get; init; } = "";
    public string Troca { get; init; } = "";
    public string TrocaPeso { get; init; } = "";
    public string TrocaFonte { get; init; } = "";
    public string TrocaOferta { get; init; } = "";
    public string TrocaAjuda { get; init; } = "";
    public string SemTroca { get; init; } = "";
    public string PracasTitulo { get; init; } = "";
    public string PracasNota { get; init; } = "";
    public string ComoFuncionaPreco { get; init; } = "";
    public string ComoFuncionaReferencia { get; init; } = "";
    public string ComoFuncionaLotes { get; init; } = "";
    public string ComoFuncionaDecisao { get; init; } = "";
    public string Atalho { get; init; } = "";
    public string BolsaTitulo { get; init; } = "";
    public string BolsaAgora { get; init; } = "";
    public string BolsaIndisponivel { get; init; } = "";
    public string CenarioBolsa { get; init; } = "";
    public string CenarioBolsaUm { get; init; } = "";
    public string CenarioAcima { get; init; } = "";
    public string CenarioAbaixo { get; init; } = "";
    public string CenarioIgual { get; init; } = "";
    public string InicioAbrir { get; init; } = "";
    public string ComparativoB3 { get; init; } = "";
    public string ComparativoVer { get; init; } = "";
    public string BolsaIntro { get; init; } = "";
    public string BolsaColunaMes { get; init; } = "";
    public string BolsaColunaPreco { get; init; } = "";
    public string BolsaColunaRegiao { get; init; } = "";
    public string BolsaDiferencaAbaixo { get; init; } = "";
    public string BolsaDiferencaAcima { get; init; } = "";
    public string BolsaJuntando { get; init; } = "";
    public string BolsaFonte { get; init; } = "";
    public string BolsaVelha { get; init; } = "";
    public string BolsaLote { get; init; } = "";
    public string BolsaLoteRegiao { get; init; } = "";
    public string ComoFuncionaBolsa { get; init; } = "";
    public FrasesAvisosMercado Avisos { get; init; } = new();
    public FrasesResumoMercado Resumo { get; init; } = new();
    public FrasesEstadoMercado Estado { get; init; } = new();
}

/// <summary>Como a arroba andou em vários anos, pela média mensal do estado (<see cref="ServicoMediaDoEstado"/>).</summary>
public sealed class FrasesEstadoMercado
{
    public string Titulo { get; init; } = "";
    public string GraficoRotulo { get; init; } = "";
    public string Epoca { get; init; } = "";
    public string ColunaAno { get; init; } = "";
    public string ColunaMedia { get; init; } = "";
    public string AteMes { get; init; } = "";
    public string Fonte { get; init; } = "";
}

/// <summary>O resumo do mercado (<see cref="ServicoResumoDoMercado"/>): o que importa hoje, escrito pelas regras.</summary>
public sealed class FrasesResumoMercado
{
    public string Titulo { get; init; } = "";
    public string Nota { get; init; } = "";
    public string Preco { get; init; } = "";
    public string PrecoVelho { get; init; } = "";
    public string SemPreco { get; init; } = "";
    public string Subiu { get; init; } = "";
    public string Caiu { get; init; } = "";
    public string Parecido { get; init; } = "";
    public string PrejuizoUm { get; init; } = "";
    public string PrejuizoVarios { get; init; } = "";
    public string EmpateUm { get; init; } = "";
    public string EmpateVarios { get; init; } = "";
    public string LucroUm { get; init; } = "";
    public string LucroTodos { get; init; } = "";
    public string BolsaAbaixo { get; init; } = "";
    public string BolsaAcima { get; init; } = "";
    public string BolsaPerto { get; init; } = "";
    public string BolsaFaixa { get; init; } = "";
    public string BolsaFaixaIgual { get; init; } = "";
    public string BolsaSoBolsa { get; init; } = "";
    public string BolsaSoBolsaIgual { get; init; } = "";
}

/// <summary>Avisos do mercado no sino, só para quem pediu (<see cref="ServicoAvisosDoMercado"/>), e a caixa do pedido na tela.</summary>
public sealed class FrasesAvisosMercado
{
    public string Titulo { get; init; } = "";
    public string Explica { get; init; } = "";
    public string Pedir { get; init; } = "";
    public string Recebendo { get; init; } = "";
    public string Parar { get; init; } = "";
    public string Pedido { get; init; } = "";
    public string JaPedido { get; init; } = "";
    public string Parado { get; init; } = "";
    public string TituloLucro { get; init; } = "";
    public string TituloEmpata { get; init; } = "";
    public string TituloPrejuizo { get; init; } = "";
    public string TituloSubiu { get; init; } = "";
    public string TituloCaiu { get; init; } = "";
    public string TextoAMais { get; init; } = "";
    public string TextoAMenos { get; init; } = "";
    public string TituloVarios { get; init; } = "";
    public string TextoVarios { get; init; } = "";
    public string TituloTroca { get; init; } = "";
    public string TextoTroca { get; init; } = "";
}

/// <summary>Quanto gado a comida aguenta (o ajuste de lotação), com a comida guardada e o capim medido de cada pasto.</summary>
public sealed class FrasesLotacao
{
    public string Titulo { get; init; } = "";
    public string Intro { get; init; } = "";
    public string Atalho { get; init; } = "";
    public string AlvoRotulo { get; init; } = "";
    public string AlvoAjuda { get; init; } = "";
    public string VerConta { get; init; } = "";
    public string SemAlvo { get; init; } = "";
    public string Chega { get; init; } = "";
    public string ChegaSelo { get; init; } = "";
    public string NoLimite { get; init; } = "";
    public string NoLimiteSelo { get; init; } = "";
    public string NaoChega { get; init; } = "";
    public string NaoChegaSelo { get; init; } = "";
    public string QuemNaConta { get; init; } = "";
    public string Falta { get; init; } = "";
    public string FaltaAte { get; init; } = "";
    public string SoPastoDaria { get; init; } = "";
    public string DiasPasto { get; init; } = "";
    public string DiasComReservas { get; init; } = "";
    public string DiasSoReservas { get; init; } = "";
    public string Faixa { get; init; } = "";
    public string Datas { get; init; } = "";
    public string SobraTitulo { get; init; } = "";
    public string SobraIntro { get; init; } = "";
    public string SobraLote { get; init; } = "";
    public string SobraMarcados { get; init; } = "";
    public string MarcadosImprodutivos { get; init; } = "";
    public string MarcadosAbate { get; init; } = "";
    public string SobraDecide { get; init; } = "";
    public string SobraMarcar { get; init; } = "";
    public string AvisosTitulo { get; init; } = "";
    public string AvisoDataPassada { get; init; } = "";
    public string AvisoSemAnimais { get; init; } = "";
    public string AvisoSemPeso { get; init; } = "";
    public string AvisoNoCurral { get; init; } = "";
    public string AvisoSemMedida { get; init; } = "";
    public string AvisoNenhumaMedida { get; init; } = "";
    public string AvisoSemComida { get; init; } = "";
    public string ReservasTitulo { get; init; } = "";
    public string Reserva { get; init; } = "";
    public string ReservaMenosDeUmDia { get; init; } = "";
    public string ReservaSemDias { get; init; } = "";
    public string ReservaNoCampo { get; init; } = "";
    public string SemReservas { get; init; } = "";
    public string AvisoDieta { get; init; } = "";
    public string AvisoPalma { get; init; } = "";
    public string MedidaTitulo { get; init; } = "";
    public string MedidaIntro { get; init; } = "";
    public string MedidaComoTitulo { get; init; } = "";
    public string MedidaComo { get; init; } = "";
    public string MedidosTitulo { get; init; } = "";
    public string SemMedidaVarios { get; init; } = "";
    public string MedirCapim { get; init; } = "";
    public string MedirCapimAjuda { get; init; } = "";
    public string KgTecnico { get; init; } = "";
    public string KgTecnicoAjuda { get; init; } = "";
    public string MedidaPelaAltura { get; init; } = "";

    public string Medida { get; init; } = "";
    public string MedidaDoCorte { get; init; } = "";
    public string MedidaDosCortes { get; init; } = "";
    public string MedidaCorteDica { get; init; } = "";
    public string ReservaCalculadaComo { get; init; } = "";
    public string ComoSilagemSorgo { get; init; } = "";
    public string ComoFenoBuffel { get; init; } = "";
    public string SemMedida { get; init; } = "";
    public string MedidaPasto { get; init; } = "";
    public string MedidaKg { get; init; } = "";
    public string MedidaKgAjuda { get; init; } = "";
    public string MedidaData { get; init; } = "";
    public string MedidaObservacao { get; init; } = "";
    public string GravarMedida { get; init; } = "";
    public string MedidaGravada { get; init; } = "";
    public string MedidaJaGravada { get; init; } = "";
    public string TirarMedida { get; init; } = "";
    public string MedidaTirada { get; init; } = "";
    public string ErroPasto { get; init; } = "";
    public string ErroKg { get; init; } = "";
    public string ErroData { get; init; } = "";
    public string ComoDemanda { get; init; } = "";
    public string ComoDemandaVaria { get; init; } = "";
    public string ComoUso { get; init; } = "";
    public string ComoReservas { get; init; } = "";
    public string ComoFaixa { get; init; } = "";
    public string ComoProvisorio { get; init; } = "";
    public string ComoFontes { get; init; } = "";
}

/// <summary>Raça, fase das fêmeas e descarte do lote; Famacha das cabras e ovelhas.</summary>
public sealed class FrasesDetalheLote
{
    public string Titulo { get; init; } = "";
    public string Intro { get; init; } = "";
    public string Atalho { get; init; } = "";
    public string RacaRotulo { get; init; } = "";
    public string RacaAjuda { get; init; } = "";
    public string RacaExemplo { get; init; } = "";
    public IReadOnlyList<string> RacasBovino { get; init; } = [];
    public IReadOnlyList<string> RacasOvino { get; init; } = [];
    public IReadOnlyList<string> RacasCaprino { get; init; } = [];
    public string FaseTitulo { get; init; } = "";
    public string FaseIntro { get; init; } = "";
    public string Prenhes { get; init; } = "";
    public string Paridas { get; init; } = "";
    public string Vazias { get; init; } = "";
    public string DescarteTitulo { get; init; } = "";
    public string DescarteIntro { get; init; } = "";
    public string Improdutivos { get; init; } = "";
    public string PesoAbate { get; init; } = "";
    public string NaoMudaConta { get; init; } = "";
    public string Gravar { get; init; } = "";
    public string Gravado { get; init; } = "";
    public string ErroNumero { get; init; } = "";
    public string ErroFases { get; init; } = "";
    public string ErroDescarte { get; init; } = "";
    public string ErroRaca { get; init; } = "";
    public string PassouDaQuantidade { get; init; } = "";
    public string FamachaTitulo { get; init; } = "";
    public string FamachaIntro { get; init; } = "";
    public string FamachaNota { get; init; } = "";
    public string FamachaNota1 { get; init; } = "";
    public string FamachaNota2 { get; init; } = "";
    public string FamachaNota3 { get; init; } = "";
    public string FamachaNota4 { get; init; } = "";
    public string FamachaNota5 { get; init; } = "";
    public string FamachaData { get; init; } = "";
    public string FamachaObservacao { get; init; } = "";
    public string FamachaGravar { get; init; } = "";
    public string FamachaGravada { get; init; } = "";
    public string FamachaJaGravada { get; init; } = "";
    public string FamachaTirar { get; init; } = "";
    public string FamachaTirada { get; init; } = "";
    public string FamachaHistorico { get; init; } = "";
    public string FamachaSemRegistro { get; init; } = "";
    public string FamachaLinha { get; init; } = "";
    public string FamachaClaros { get; init; } = "";
    public string FamachaProcure { get; init; } = "";
    public string FamachaErroNotas { get; init; } = "";
    public string FamachaErroMais { get; init; } = "";
    public string FamachaErroData { get; init; } = "";
}

/// <summary>
/// Outras ideias para a seca (no Calendário da seca): o sistema caatinga, capim-buffel e leguminosas e, só para a fazenda
/// com água salobra, a erva-sal. As fontes da palma, da silagem, do feno e da vedação ficam vazias até o responsável
/// preencher (a tela só mostra a fonte preenchida).
/// </summary>
public sealed class FrasesSugestoesSeca
{
    public string Titulo { get; init; } = "";
    public string Intro { get; init; } = "";
    public string CblTitulo { get; init; } = "";
    public string CblTexto { get; init; } = "";
    public string CblOnde { get; init; } = "";
    public string CblFonte { get; init; } = "";
    public string PalmaFonte { get; init; } = "";
    public string SilagemFonte { get; init; } = "";
    public string FenoFonte { get; init; } = "";
    public string VedarFonte { get; init; } = "";
    public string FonteRotulo { get; init; } = "";
    public string SalobraTitulo { get; init; } = "";
    public string SalobraPergunta { get; init; } = "";
    public string SalobraSim { get; init; } = "";
    public string SalobraNao { get; init; } = "";
    public string SalobraMarcada { get; init; } = "";
    public string SalobraDesmarcada { get; init; } = "";
    public string ErvaSalTitulo { get; init; } = "";
    public string ErvaSalTexto { get; init; } = "";
    public string ErvaSalAvisoSolo { get; init; } = "";
    public string ErvaSalAvisoSal { get; init; } = "";
    public string ErvaSalFonte { get; init; } = "";
}

/// <summary>O cartão "Comida para a seca" do Início (<see cref="ServicoComidaParaASeca"/>).</summary>
public sealed class FrasesComidaParaASeca
{
    public string Titulo { get; init; } = "";
    public string Intro { get; init; } = "";
    public string PorQueEssaData { get; init; } = "";
    public string SemData { get; init; } = "";
    public string ChuvaPegou { get; init; } = "";
    public string SemConta { get; init; } = "";
    public string SemContaSuplemento { get; init; } = "";
    public string SemContaSoPasto { get; init; } = "";
    public string LancarComida { get; init; } = "";
    public string MedirCapim { get; init; } = "";
    public string PartesRotulo { get; init; } = "";
    public string ParteCapim { get; init; } = "";
    public string ParteComida { get; init; } = "";
    public string ParteSoPasto { get; init; } = "";
    public string ParteAgua { get; init; } = "";
    public string CapimOk { get; init; } = "";
    public string CapimFalta { get; init; } = "";
    public string ComidaOk { get; init; } = "";
    public string ComidaFalta { get; init; } = "";
    public string ComidaSuplemento { get; init; } = "";
    public string ComidaSoPasto { get; init; } = "";
    public string AguaOk { get; init; } = "";
    public string AguaAtencao { get; init; } = "";
    public string AguaFalta { get; init; } = "";
    public string AguaMinimo { get; init; } = "";
    public string AguaMinimoUm { get; init; } = "";
    public string AguaAntes { get; init; } = "";
    public string AguaFaixa { get; init; } = "";
    public string AguaQual { get; init; } = "";
    public string Fontes { get; init; } = "";
    public string SeloDa { get; init; } = "";
    public string SeloLimite { get; init; } = "";
    public string SeloFalta { get; init; } = "";
    public string SeloSemConta { get; init; } = "";
    public string VerConta { get; init; } = "";
    public string VerAutonomia { get; init; } = "";
    public string Simular { get; init; } = "";
    public string ComidaAcabou { get; init; } = "";
    public string ConferirEstoque { get; init; } = "";
}

/// <summary>Ano bom, normal e seco pela chuva da fazenda (<see cref="ServicoCenariosDeChuva"/>).</summary>
public sealed class FrasesCenariosDeChuva
{
    public string Titulo { get; init; } = "";
    public string Intro { get; init; } = "";
    public string ComidaTitulo { get; init; } = "";
    public string AcabaAntesEmTodos { get; init; } = "";
    public string AnoBom { get; init; } = "";
    public string AnoNormal { get; init; } = "";
    public string AnoSeco { get; init; } = "";
    public string Rotulo { get; init; } = "";
    public string RotuloNaoPegou { get; init; } = "";
    public string Comida { get; init; } = "";
    public string Segurar { get; init; } = "";
    public string AcabaAntes { get; init; } = "";
}

/// <summary>O capim pelo satélite, calibrado com os cortes, e o pasto que perde força (<see cref="ServicoCapimPeloSatelite"/>).</summary>
public sealed class FrasesCapimPeloSatelite
{
    public string PeloSatelite { get; init; } = "";
    public string SemCalibracao { get; init; } = "";
    public string PerdeForcaRotulo { get; init; } = "";
    public string PerdeForca { get; init; } = "";
    public string PerdeForcaComChuva { get; init; } = "";
    public string PerdeForcaPorQue { get; init; } = "";
    public string PerdeForcaConferir { get; init; } = "";
}

/// <summary>A folha para pedir a guia de trânsito do gado (<see cref="ServicoGuiaDeTransito"/>).</summary>
public sealed class FrasesGuiaDeTransito
{
    public string Titulo { get; init; } = "";
    public string Intro { get; init; } = "";
    public string NaoEmite { get; init; } = "";
    public string ComoFunciona { get; init; } = "";
    public string Origem { get; init; } = "";
    public string OrigemValor { get; init; } = "";
    public string Cadastro { get; init; } = "";
    public string CadastroValor { get; init; } = "";
    public string Animais { get; init; } = "";
    public string AnimaisValor { get; init; } = "";
    public string Sexo { get; init; } = "";
    public string Femeas { get; init; } = "";
    public string Machos { get; init; } = "";
    public string SexoInformar { get; init; } = "";
    public string Idade { get; init; } = "";
    public string IdadeValor { get; init; } = "";
    public string Finalidade { get; init; } = "";
    public string FinalidadeAbate { get; init; } = "";
    public string FinalidadeEngorda { get; init; } = "";
    public string FinalidadeReproducao { get; init; } = "";
    public string FinalidadeOutra { get; init; } = "";
    public string Destino { get; init; } = "";
    public string DestinoValor { get; init; } = "";
    public string Transporte { get; init; } = "";
    public string TransporteValor { get; init; } = "";
    public string Vacina { get; init; } = "";
    public string VacinaSemNome { get; init; } = "";
    public string VacinasTitulo { get; init; } = "";
    public string Carencia { get; init; } = "";
    public string SemBrucelose { get; init; } = "";
    public string SemVacina { get; init; } = "";
    public string AvisosTitulo { get; init; } = "";
    public string PassosTitulo { get; init; } = "";
    public string Quantos { get; init; } = "";
    public string ParaQue { get; init; } = "";
    public string VerFolha { get; init; } = "";
    public string Levar { get; init; } = "";
    public string Atalho { get; init; } = "";
    public List<string> Passos { get; init; } = [];
}

/// <summary>Ficha da fonte de água e medida do sal (frases.pt-BR.json, seção "qualidadeAgua").</summary>
public sealed class FrasesQualidadeAgua
{
    public string Subtitulo { get; init; } = "";
    public IReadOnlyList<FrasesPerguntaFicha> Perguntas { get; init; } = [];
    public string ResumoSemFicha { get; init; } = "";
    public string ResumoEmDia { get; init; } = "";
    public string ResumoUmAviso { get; init; } = "";
    public string ResumoAvisos { get; init; } = "";
    public string SalSemMedidaCurta { get; init; } = "";
    public string LongeResumoUm { get; init; } = "";
    public string LongeResumoVarios { get; init; } = "";
    public string LongeResumoSemPontos { get; init; } = "";
    public string LongeResumoTudoPerto { get; init; } = "";
    public string FichaTitulo { get; init; } = "";
    public string FichaResponder { get; init; } = "";
    public string FichaDe { get; init; } = "";
    public string FichaTudoCerto { get; init; } = "";
    public string FichaGuardada { get; init; } = "";
    public string FichaGuardadaAvisos { get; init; } = "";
    public string FichaGuardadaUmAviso { get; init; } = "";
    public FrasesAvisosDaFicha Avisos { get; init; } = new();
    public string SalTitulo { get; init; } = "";
    public string SalSemMedida { get; init; } = "";
    public string SalComoMedir { get; init; } = "";
    public string SalGuardada { get; init; } = "";
    public string SalExcluida { get; init; } = "";
    public IReadOnlyList<FrasesOpcao> Unidades { get; init; } = [];
    public FrasesFaixasSal Faixas { get; init; } = new();
    public FrasesFaixasSal PelaCondutividade { get; init; } = new();
    public FrasesFaixasSal PelosSolidos { get; init; } = new();
    public string AosPoucos { get; init; } = "";
    public string BebemAqui { get; init; } = "";
    public string CuidadoCom { get; init; } = "";
    public string LongeTitulo { get; init; } = "";
    public string LongeLinha { get; init; } = "";
    public string LongeOQueFazer { get; init; } = "";
    public string LongePorque { get; init; } = "";
    public string LongeConta { get; init; } = "";
    public string LongeSemPontos { get; init; } = "";
    public string LongeTudoPerto { get; init; } = "";
    public string ReferenciasTitulo { get; init; } = "";
    public IReadOnlyList<FrasesLink> Referencias { get; init; } = [];
}

/// <summary>Uma pergunta da ficha: a chave no pedido, o texto, as respostas e quando ela aparece.</summary>
public sealed class FrasesPerguntaFicha
{
    public string Chave { get; init; } = "";
    public string Texto { get; init; } = "";
    /// <summary>Só para represa (o gado entrar na água).</summary>
    public bool SoRepresa { get; init; }
    /// <summary>Só quando a fonte tem bebedouro (o piso em volta dele).</summary>
    public bool SoComBebedouro { get; init; }
    public IReadOnlyList<FrasesOpcao> Opcoes { get; init; } = [];
}

public sealed class FrasesOpcao
{
    public string Valor { get; init; } = "";
    public string Texto { get; init; } = "";
}

public sealed class FrasesLink
{
    public string Titulo { get; init; } = "";
    public string Link { get; init; } = "";
}

public sealed class FrasesAvisoDaFicha
{
    public string Titulo { get; init; } = "";
    public string OQueFazer { get; init; } = "";
    public string Porque { get; init; } = "";
}

public sealed class FrasesAvisosDaFicha
{
    public FrasesAvisoDaFicha BichoMorto { get; init; } = new();
    public FrasesAvisoDaFicha GadoEntra { get; init; } = new();
    public FrasesAvisoDaFicha CorVerde { get; init; } = new();
    public FrasesAvisoDaFicha CorBarrenta { get; init; } = new();
    /// <summary>A água barrenta na cisterna, no poço ou na caixa (o gado não pisa dentro dela).</summary>
    public FrasesAvisoDaFicha CorBarrentaFonte { get; init; } = new();
    public FrasesAvisoDaFicha BebedouroSujo { get; init; } = new();
    public FrasesAvisoDaFicha SemBebedouro { get; init; } = new();
    public FrasesAvisoDaFicha SemPiso { get; init; } = new();
    public FrasesAvisoDaFicha SemSombra { get; init; } = new();
}

/// <summary>Uma frase por faixa do sal (a tabela dos sólidos não tem o "uso limitado": fica vazia).</summary>
public sealed class FrasesFaixasSal
{
    public string Excelente { get; init; } = "";
    public string MuitoBoa { get; init; } = "";
    public string ServeParaOGado { get; init; } = "";
    public string Limitada { get; init; } = "";
    public string MuitoLimitada { get; init; } = "";
    public string NaoUse { get; init; } = "";

    public string Da(FaixaSal faixa) => faixa switch
    {
        FaixaSal.Excelente => Excelente,
        FaixaSal.MuitoBoa => MuitoBoa,
        FaixaSal.ServeParaOGado => ServeParaOGado,
        FaixaSal.Limitada => Limitada,
        FaixaSal.MuitoLimitada => MuitoLimitada,
        _ => NaoUse,
    };
}

/// <summary>A venda animal por animal: a resposta e as linhas da conta (marcas {valor}, {n}, {arrobas}, {preco}, {kg}, {pct}, {restam}).</summary>
public sealed class FrasesVendaPorAnimal
{
    public string Resposta { get; init; } = "";
    public string LinhaArrobas { get; init; } = "";
    public string LinhaCabecas { get; init; } = "";
    public string LinhaQuilos { get; init; } = "";
    public string LinhaTotal { get; init; } = "";
    public string LinhaFunrural { get; init; } = "";
    public string LinhaComissao { get; init; } = "";
    public string LinhaFrete { get; init; } = "";
    public string DescontosPassam { get; init; } = "";
    public string Registrada { get; init; } = "";
    public string Encerrada { get; init; } = "";
    public string RegistradaQuantidade { get; init; } = "";
    public string EncerradaQuantidade { get; init; } = "";
    public string Simulacao { get; init; } = "";
    public string SimulacaoSemGanho { get; init; } = "";
    public string BrincosNaQuantidade { get; init; } = "";
}

/// <summary>As perguntas de um toque sobre o que o lote come e a conta com a troca combinada (<see cref="ServicoComidaDoLote"/>).</summary>
public sealed class FrasesComidaDoLote
{
    public string Pergunta { get; init; } = "";
    public string Ajuda { get; init; } = "";
    public string IgualUm { get; init; } = "";
    public string IgualVarios { get; init; } = "";
    public string Outra { get; init; } = "";
    public string SoPasto { get; init; } = "";
    public string TrocaPergunta { get; init; } = "";
    public string TrocaAjuda { get; init; } = "";
    public string TrocaSimUm { get; init; } = "";
    public string TrocaSimVarios { get; init; } = "";
    public string TrocaNao { get; init; } = "";
    public string AcabouPergunta { get; init; } = "";
    public string AcabouAjudaConta { get; init; } = "";
    public string AcabouAjudaDias { get; init; } = "";
    public string AcabouSim { get; init; } = "";
    public string AcabouAindaNao { get; init; } = "";
    public string SoComUm { get; init; } = "";
    public string SoComVarios { get; init; } = "";
    public string ComTrocaUm { get; init; } = "";
    public string ComTrocaVarios { get; init; } = "";
    public string ComTrocaUmCurta { get; init; } = "";
    public string ComTrocaVariosCurta { get; init; } = "";
    public string DepoisUm { get; init; } = "";
    public string DepoisVarios { get; init; } = "";
    public string DepoisUmCurta { get; init; } = "";
    public string DepoisVariosCurta { get; init; } = "";
    public string Registrado { get; init; } = "";
    public string IgualRegistrado { get; init; } = "";
    public string SoPastoRegistrado { get; init; } = "";
    public string TrocaCombinada { get; init; } = "";
    public string TrocaRecusada { get; init; } = "";
    public string TrocaFeita { get; init; } = "";
    public string Adiada { get; init; } = "";
    public string JaRespondido { get; init; } = "";
}
