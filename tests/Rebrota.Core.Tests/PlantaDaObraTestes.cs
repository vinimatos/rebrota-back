using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Tests;

/// <summary>
/// Planta do projeto na obra de curral: a leitura de exemplo (planta "Curral eficiente até 100 animais", lida à mão a
/// partir das cotas) passa pela conferência do servidor e vira as peças da obra.
/// </summary>
public sealed class PlantaDaObraTestes
{
    private static readonly FrasesPlanta T = Frases.Padrao.Planta;

    private static LeituraDaPlanta Exemplo() =>
        LeituraDaPlanta.Ler(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Dados", "planta-curral-100.json")))
        ?? throw new InvalidOperationException("Leitura de exemplo não abriu.");

    [Fact]
    public void Leitura_AbreOJsonDoEsquema()
    {
        var leitura = Exemplo();
        Assert.Equal(15, leitura.Recintos.Count);
        Assert.Equal(13, leitura.Porteiras.Count);
        Assert.Equal(23.35, leitura.Envolvente.LarguraM, 2);
        Assert.Contains(leitura.Recintos, r => r.Tipo == "seringa");
    }

    [Theory]
    [InlineData("")]
    [InlineData("não é json")]
    [InlineData("{\"cabecalho\":{}}")]
    public void Leitura_QuebradaVoltaNula(string json) => Assert.Null(LeituraDaPlanta.Ler(json));

    [Fact]
    public void Area_PelaFormulaDoLaco()
    {
        PontoDaPlanta[] quadrado = [new(0, 0), new(4, 0), new(4, 3), new(0, 3)];
        Assert.Equal(12, ConferenciaDaPlanta.Area(quadrado), 6);
    }

    [Fact]
    public void Conferencia_RefazAsContasEMostraOQueNaoBate()
    {
        var c = ConferenciaDaPlanta.Conferir(Exemplo(), T);

        // Curral 01: a planta diz 66,62 m², o desenho pelas cotas dá ~60 m² (mais de 3%)
        var curral01 = Assert.Single(c.Areas, a => a.RecintoId == "curral_01");
        Assert.False(curral01.Confere);
        Assert.True(curral01.DiferencaPercentual < -3);
        Assert.Contains(c.Pontos, p => p.Elemento == "curral_01" && p.Texto.StartsWith("Curral 01: a planta diz 66,62 m²", StringComparison.Ordinal));

        // A remanga bate (até 3%)
        Assert.True(Assert.Single(c.Areas, a => a.RecintoId == "remanga_01").Confere);

        // As dúvidas da leitura vêm junto, e os pontos vêm do mais grave para o menos grave
        Assert.Contains(c.Pontos, p => p.DaLeitura);
        Assert.Equal(c.Pontos.OrderByDescending(p => p.Gravidade).Select(p => p.Gravidade), c.Pontos.Select(p => p.Gravidade));

        // Nenhuma frase com marca sem preencher
        Assert.DoesNotContain(c.Pontos, p => p.Texto.Contains('{', StringComparison.Ordinal));
    }

    [Fact]
    public void Conferencia_CadeiaQueNaoSomaOTotal()
    {
        var leitura = Exemplo() with { CadeiasCotas = [new("topo", "teste", [10, 5.5], 16)] };
        var c = ConferenciaDaPlanta.Conferir(leitura, T);
        Assert.False(Assert.Single(c.Cadeias).Confere);
        Assert.Contains(c.Pontos, p => p.Texto == "As medidas de cima somam 15,5 m, mas o total escrito é 16 m.");
    }

    [Fact]
    public void Conferencia_PorteiraLongeDaCerca()
    {
        var leitura = Exemplo();
        var solta = new PorteiraDaPlanta("p_solta", new(100, 100), new(103, 100), 3, "fechada", "", "", ["curral_01", "remanga_01"], "estimado");
        var c = ConferenciaDaPlanta.Conferir(leitura with { Porteiras = [.. leitura.Porteiras, solta] }, T);
        Assert.Contains("p_solta", c.PorteirasForaDaCerca);
        Assert.Contains(c.Pontos, p => p.Texto.Contains("entre Curral 01 e Remanga 01", StringComparison.Ordinal));
    }

    [Fact]
    public void Conferencia_SemCurralEGrave()
    {
        var c = ConferenciaDaPlanta.Conferir(Exemplo() with { Recintos = [] }, T);
        Assert.True(c.TemGrave);
        Assert.Equal(T.SemCurral, c.Pontos[0].Texto);
    }

    [Fact]
    public void Cerca_EmArcoContaADistanciaAoArco()
    {
        // Quarto de círculo de raio 3 com centro em (0,0), de (3,0) a (0,3), no sentido do relógio (y para baixo)
        var arco = new CercaDaPlanta("c", "cerca_regua", new(3, 0), new(0, 3), new(0, 0), 3, 1.6, [], "cota");
        var no45 = new PontoDaPlanta(3 * Math.Cos(Math.PI / 4), 3 * Math.Sin(Math.PI / 4));
        Assert.True(ConferenciaDaPlanta.Distancia(no45, arco) < 0.01);
        // Do outro lado do círculo não é a cerca
        Assert.True(ConferenciaDaPlanta.Distancia(new(-3, 0), arco) > 2);
    }

    [Fact]
    public void Pecas_DoExemploNoFormatoDoModeloPronto()
    {
        var pecas = PlantaEmPecas.Pecas(Exemplo());

        // Currais com o nome da planta, em letra de gente
        Assert.Contains(pecas, p => p.Modelo == ModeloPeca.Curral && p.Rotulo == "Curral 02");
        Assert.Contains(pecas, p => p.Modelo == ModeloPeca.Curral && p.Rotulo == "Remanga 01");
        // Balança, tronco e embarcadouro do equipamento (sem repetir o recinto); a seringa estreita é brete
        Assert.Single(pecas, p => p.Modelo == ModeloPeca.Balanca);
        Assert.Single(pecas, p => p.Modelo == ModeloPeca.Tronco);
        Assert.Single(pecas, p => p.Modelo == ModeloPeca.Embarcadouro);
        Assert.Single(pecas, p => p.Modelo == ModeloPeca.Brete);
        Assert.Equal(13, pecas.Count(p => p.Modelo == ModeloPeca.Porteira));
        Assert.Equal(2, pecas.Count(p => p.Modelo == ModeloPeca.Bebedouro));
        Assert.Single(pecas, p => p.Modelo == ModeloPeca.Galpao);

        // O meio da obra no zero: o retângulo em volta vai de -L/2 a L/2
        var todos = pecas.SelectMany(p => p.Pontos).ToList();
        Assert.Equal(0, todos.Min(p => p.X) + todos.Max(p => p.X), 1);
        Assert.Equal(0, todos.Min(p => p.Y) + todos.Max(p => p.Y), 1);

        // A balança corre de cima para baixo na planta: giro 0 (comprimento para o norte)
        var balanca = Assert.Single(pecas, p => p.Modelo == ModeloPeca.Balanca);
        Assert.Equal(0m, balanca.Rotacao! % 180);
        Assert.Equal(3.2m, balanca.Comprimento);
    }

    [Theory]
    [InlineData(0, -1, 0)]
    [InlineData(1, 0, 90)]
    [InlineData(0, 1, 180)]
    [InlineData(-1, 0, 270)]
    public void Giro_DoTopoNoSentidoDoRelogio(double dx, double dy, double graus) => Assert.Equal(graus, PlantaEmPecas.Giro(dx, dy), 3);

    [Fact]
    public void Retangulo_DePeçaGirada()
    {
        // Retângulo 4 × 1 deitado (comprimento no x): giro 90
        PontoDaPlanta[] deitado = [new(0, 0), new(4, 0), new(4, 1), new(0, 1)];
        var r = PlantaEmPecas.Retangulo(deitado);
        Assert.Equal(4, r.Comprimento, 6);
        Assert.Equal(1, r.Largura, 6);
        Assert.Equal(90, r.Giro % 180, 3);
        Assert.Equal(2, r.Meio.X, 6);
        Assert.Equal(0.5, r.Meio.Y, 6);
    }

    [Fact]
    public void FrasesDaPlanta_TodasPreenchidas()
    {
        var vazias = typeof(FrasesPlanta).GetProperties().Where(p => string.IsNullOrWhiteSpace((string?)p.GetValue(T))).Select(p => p.Name);
        Assert.Empty(vazias);
    }
}
