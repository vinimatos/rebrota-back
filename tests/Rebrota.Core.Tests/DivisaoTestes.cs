using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Tests;

/// <summary>Regras da divisão de área sem banco: a linha marcada, o corte, os nomes, os lotes e quem pode dividir.</summary>
public class DivisaoTestes
{
    private static readonly ServicoDivisao Regra = new(Frases.Padrao, new ConfiguracaoDivisao());

    [Fact]
    public void LerLinha_DoisPontosOuMais_Aceita()
    {
        var linha = ServicoDivisao.LerLinha("[[-41.7,-12.5],[-41.69,-12.51],[-41.68,-12.52]]");
        Assert.NotNull(linha);
        Assert.Equal(3, linha.Count);
        Assert.Equal(new PontoDaLinha(-41.7, -12.5), linha[0]);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("nada")]
    [InlineData("[[-41.7,-12.5]]")]
    [InlineData("[[-41.7,-12.5],[-41.7,-12.5]]")]
    [InlineData("[[-200,-12.5],[-41.7,-12.6]]")]
    [InlineData("[[-41.7],[-41.7,-12.6]]")]
    [InlineData("{\"a\":1}")]
    public void LerLinha_Invalida_DevolveNulo(string? json) => Assert.Null(ServicoDivisao.LerLinha(json));

    [Fact]
    public void LerLinha_MaisPontosQueOLimite_DevolveNulo()
    {
        var pontos = string.Join(",", Enumerable.Range(0, ServicoDivisao.MaximoDePontos + 1).Select(i => $"[-41.{i:00},-12.5]"));
        Assert.Null(ServicoDivisao.LerLinha($"[{pontos}]"));
    }

    [Fact]
    public void WktProlongado_EstendeAsPontasUnsMetros()
    {
        var wkt = ServicoDivisao.WktProlongado([new PontoDaLinha(-41.7, -12.5), new PontoDaLinha(-41.69, -12.5)]);
        // Linha de oeste para leste: a primeira ponta vai mais para oeste e a última, mais para leste (~25 m)
        var numeros = wkt["LINESTRING(".Length..^1].Split(',').Select(p => p.Split(' ').Select(double.Parse).ToArray()).ToArray();
        Assert.True(numeros[0][0] < -41.7 && numeros[0][0] > -41.7005);
        Assert.True(numeros[1][0] > -41.69 && numeros[1][0] < -41.6895);
        Assert.Equal(-12.5, numeros[0][1], 9);
    }

    [Fact]
    public void LerLinha_PontoAMenosDeUmMetroDoAnterior_EhOMesmoToque()
    {
        // 0,000005° de longitude são uns 0,5 m: o segundo toque cai em cima do primeiro
        var linha = ServicoDivisao.LerLinha("[[-41.7,-12.5],[-41.700005,-12.5],[-41.69,-12.5]]");
        Assert.NotNull(linha);
        Assert.Equal(2, linha.Count);
        Assert.Null(ServicoDivisao.LerLinha("[[-41.7,-12.5],[-41.700005,-12.5]]"));
    }

    [Fact]
    public void WktProlongado_PontosAmontoadosNaPonta_NaoViramADirecao()
    {
        // Linha de oeste para leste com um tremido de 3 m para trás no fim (como o dedo que treme ao soltar):
        // a ponta continua sendo esticada para leste, não para oeste
        var wkt = ServicoDivisao.WktProlongado([new PontoDaLinha(-41.7, -12.5), new PontoDaLinha(-41.69, -12.5),
            new PontoDaLinha(-41.69003, -12.5)]);
        var numeros = wkt["LINESTRING(".Length..^1].Split(',').Select(p => p.Split(' ').Select(double.Parse).ToArray()).ToArray();
        Assert.True(numeros[^1][0] > -41.69003, $"esticou para o lado errado: {wkt}");
    }

    [Theory]
    [InlineData("Área aberta", new string[] { "Área aberta", "Caatinga" }, "Área aberta 1", "Área aberta 2")]
    [InlineData("Área aberta 1", new string[] { "Área aberta 1", "Área aberta 2" }, "Área aberta 3", "Área aberta 4")]
    [InlineData("Área aberta 11", new string[] { "Área aberta 11", "área aberta 1" }, "Área aberta 2", "Área aberta 3")]
    [InlineData("7", new string[] { "7", "Pasto 1" }, "Pasto 2", "Pasto 3")]
    public void SugerirNomes_ProximosNumerosLivres_SemEmendarNumero(string area, string[] emUso, string a, string b)
    {
        Assert.Equal((a, b), ServicoDivisao.SugerirNomes(area, emUso));
    }

    [Theory]
    [InlineData(ResultadoCorte.LinhaCruzada)]
    [InlineData(ResultadoCorte.SobreACerca)]
    [InlineData(ResultadoCorte.NaoAtravessou)]
    public void Mensagem_CadaProblemaTemFrasePropria(ResultadoCorte corte)
    {
        var mensagem = Regra.Mensagem(corte, []);
        Assert.False(string.IsNullOrWhiteSpace(mensagem));
        Assert.NotEqual(Frases.Padrao.Divisao.LinhaInvalida, mensagem);
    }

    [Fact]
    public void ValidarNome_ExigeNomeLivre()
    {
        var usados = new HashSet<string>(["Caatinga"], StringComparer.OrdinalIgnoreCase);
        Assert.Null(ServicoDivisao.ValidarNome("Manga", usados));
        Assert.NotNull(ServicoDivisao.ValidarNome(" caatinga ", usados));
        Assert.NotNull(ServicoDivisao.ValidarNome("a", usados));
    }

    [Fact]
    public void Avaliar_UmaParte_NaoAtravessou() => Assert.Equal(ResultadoCorte.NaoAtravessou, Regra.Avaliar([291m]));

    [Fact]
    public void Avaliar_TresPartes_MaisDeDuas() => Assert.Equal(ResultadoCorte.MaisDeDuasPartes, Regra.Avaliar([100m, 100m, 91m]));

    [Fact]
    public void Avaliar_ParteMenorQueOMinimo_PartePequena()
    {
        Assert.Equal(ResultadoCorte.PartePequena, Regra.Avaliar([288.1m, 2.9m]));
        var mensagem = Regra.Mensagem(ResultadoCorte.PartePequena, [288.1m, 2.9m]);
        Assert.Contains("2,9 tarefas", mensagem);
        Assert.Contains("3 tarefas", mensagem);
    }

    [Fact]
    public void Avaliar_DuasPartesComOMinimo_Ok()
    {
        Assert.Equal(ResultadoCorte.Ok, Regra.Avaliar([288m, 3m]));
        Assert.Null(Regra.Mensagem(ResultadoCorte.Ok, [288m, 3m]));
    }

    [Fact]
    public void Avaliar_MinimoDaConfiguracao()
    {
        var regra = new ServicoDivisao(Frases.Padrao, new ConfiguracaoDivisao { TarefasMinimas = 10 });
        Assert.Equal(ResultadoCorte.PartePequena, regra.Avaliar([200m, 9.9m]));
    }

    [Fact]
    public void ValidarNomes_Validos_SemErro() =>
        Assert.Empty(ServicoDivisao.ValidarNomes("Manga dos bezerros", "Manga dos garrotes", ["Área aberta", "Caatinga"]));

    [Fact]
    public void ValidarNomes_Problemas_ErroPorCampo()
    {
        Assert.True(ServicoDivisao.ValidarNomes("", "Manga", []).ContainsKey("NomeA"));
        Assert.True(ServicoDivisao.ValidarNomes("Manga", "caatinga", ["Caatinga"]).ContainsKey("NomeB"));
        Assert.True(ServicoDivisao.ValidarNomes("Manga", " MANGA ", []).ContainsKey("NomeB"));
        Assert.True(ServicoDivisao.ValidarNomes(new string('a', 61), "Manga", []).ContainsKey("NomeA"));
    }

    [Fact]
    public void LotesSemParte_CadaLoteTemDeEscolher()
    {
        Guid a = Guid.NewGuid(), b = Guid.NewGuid(), c = Guid.NewGuid();
        var faltam = ServicoDivisao.LotesSemParte([a, b, c], new Dictionary<Guid, int> { [a] = 1, [b] = 3 });
        Assert.Equal([b, c], faltam);
    }

    [Fact]
    public void PodeDividir_DonoESuporte_OutroProdutorEAdministradorNao()
    {
        Guid dono = Guid.NewGuid(), outro = Guid.NewGuid();
        Assert.True(ServicoDivisao.PodeDividir(dono, dono, suporte: false));
        Assert.True(ServicoDivisao.PodeDividir(dono, outro, suporte: true));
        // Produtor de outra fazenda (a página responde 404) e administrador comum (só olha)
        Assert.False(ServicoDivisao.PodeDividir(dono, outro, suporte: false));
    }

    [Fact]
    public void FraseAguardando_AntesEDepoisDaAprovacao()
    {
        var hoje = new DateOnly(2026, 11, 17);
        var parte = new ParteAguardando(Guid.NewGuid(), Guid.NewGuid(), "Área aberta", hoje, Aprovada: false);
        Assert.Contains("17 de novembro", Regra.FraseAguardando(parte, hoje));
        Assert.Contains("conferir o desenho", Regra.FraseAguardando(parte, hoje));
        Assert.Contains("próxima atualização", Regra.FraseAguardando(parte with { Aprovada = true }, hoje));
        Assert.Equal("Última situação de Área aberta, a área inteira:", Regra.FraseAntes(parte));
        Assert.Equal("Aguardando leitura", Regra.Selo);
    }

    [Fact]
    public void LinhaDoTempo_AreaDividida()
    {
        var linha = new LinhaDoTempo(Frases.Padrao, new ServicoGado(Frases.Padrao, new ConfiguracaoGado()), new ServicoGanho(Frases.Padrao, new ConfiguracaoGado()));
        var divisao = new DivisaoArea { OriginalNome = "Área aberta", NomeA = "Manga dos bezerros", NomeB = "Manga dos garrotes", Data = new DateOnly(2026, 11, 17) };
        var anos = linha.Montar([], [], [], new DateOnly(2026, 11, 17), [divisao]);
        var evento = Assert.Single(anos.Single().Eventos);
        Assert.Equal(TipoEventoFazenda.Area, evento.Tipo);
        Assert.Equal("Área aberta dividida em Manga dos bezerros e Manga dos garrotes", evento.Texto);
        Assert.Equal(Regra.Evento(divisao), evento.Texto);
    }

    [Fact]
    public void LinhaDoTempo_DivisaoDesfeita()
    {
        var linha = new LinhaDoTempo(Frases.Padrao, new ServicoGado(Frases.Padrao, new ConfiguracaoGado()), new ServicoGanho(Frases.Padrao, new ConfiguracaoGado()));
        var divisao = new DivisaoArea
        {
            OriginalNome = "Área aberta", NomeA = "Manga 1", NomeB = "Manga 2", Data = new DateOnly(2026, 11, 17),
            DesfeitaEm = DateTimeOffset.UtcNow, DesfeitaData = new DateOnly(2026, 11, 18),
        };
        var eventos = linha.Montar([], [], [], new DateOnly(2026, 11, 18), [divisao]).Single().Eventos;
        Assert.Equal("Divisão desfeita: Manga 1 e Manga 2 voltaram a ser Área aberta", eventos[0].Texto);
        Assert.Equal("Área aberta dividida em Manga 1 e Manga 2", eventos[1].Texto);
    }

    [Fact]
    public void LinhaDoTempo_CercaTirada()
    {
        var linha = new LinhaDoTempo(Frases.Padrao, new ServicoGado(Frases.Padrao, new ConfiguracaoGado()), new ServicoGanho(Frases.Padrao, new ConfiguracaoGado()));
        var juncao = new JuncaoArea { NomeA = "Manga 1", NomeB = "Manga 2", NomeNova = "Manga grande", Data = new DateOnly(2026, 11, 18) };
        var evento = Assert.Single(linha.Montar([], [], [], new DateOnly(2026, 11, 18), juncoes: [juncao]).Single().Eventos);
        Assert.Equal(TipoEventoFazenda.Area, evento.Tipo);
        Assert.Equal("Cerca tirada: Manga 1 e Manga 2 viraram Manga grande", evento.Texto);
    }

    [Theory]
    [InlineData(ResultadoJuncao.MesmaArea)]
    [InlineData(ResultadoJuncao.NaoEncostam)]
    [InlineData(ResultadoJuncao.ReservaDiferente)]
    [InlineData(ResultadoJuncao.Indisponivel)]
    public void MensagemJuncao_CadaProblemaTemFrase(ResultadoJuncao resultado)
    {
        Assert.False(string.IsNullOrWhiteSpace(Regra.Mensagem(new PreviaJuncao(resultado))));
        Assert.Null(Regra.Mensagem(new PreviaJuncao(ResultadoJuncao.Ok)));
    }

    [Fact]
    public void SugerirNomeJunto_OriginalDaDivisaoOuOMaior()
    {
        Assert.Equal("Área aberta", ServicoDivisao.SugerirNomeJunto(new PreviaJuncao(ResultadoJuncao.Ok, NomeOriginal: "Área aberta"), "Manga 1"));
        Assert.Equal("Manga 1", ServicoDivisao.SugerirNomeJunto(new PreviaJuncao(ResultadoJuncao.Ok), "Manga 1"));
    }
}
