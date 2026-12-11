using System.Globalization;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Tests;

/// <summary>O material da obra contado do desenho e o curral de manejo pronto.</summary>
public class MaterialDaObraTestes
{
    private static readonly FrasesMelhorias T = Frases.Padrao.Melhorias;
    private const double Lat0 = -12.5, Lon0 = -41.7;
    private static readonly double PorGrauX = 111320 * Math.Cos(Lat0 * Math.PI / 180);
    private const double PorGrauY = 110574;

    // Metros (x para o leste, y para o norte) para "[lon,lat]"
    private static string C(double x, double y) =>
        string.Create(CultureInfo.InvariantCulture, $"[{Lon0 + x / PorGrauX:0.##########},{Lat0 + y / PorGrauY:0.##########}]");

    private static PecaMelhoria Area(ModeloPeca modelo, params (double X, double Y)[] cantos) =>
        new(0, CamadaPeca.Plano, modelo, $$"""{"type":"Polygon","coordinates":[[{{string.Join(",", cantos.Append(cantos[0]).Select(c => C(c.X, c.Y)))}}]]}""",
            null, null, null, null, null, null, (decimal)Math.Abs(Area(cantos)));

    private static double Area((double X, double Y)[] c) =>
        c.Select((p, i) => p.X * c[(i + 1) % c.Length].Y - c[(i + 1) % c.Length].X * p.Y).Sum() / 2;

    private static PecaMelhoria Quadrado(double x0, double y0, double lado) =>
        Area(ModeloPeca.Curral, (x0, y0), (x0 + lado, y0), (x0 + lado, y0 + lado), (x0, y0 + lado));

    private static PecaMelhoria Ponto(ModeloPeca modelo, double x, double y, decimal largura, decimal comprimento, CamadaPeca camada = CamadaPeca.Plano,
        decimal giro = 0) =>
        new(0, camada, modelo, $$"""{"type":"Point","coordinates":{{C(x, y)}}}""", null, largura, comprimento, giro, null, null, null);

    private static decimal Quantos(IReadOnlyList<ItemMaterial> itens, string descricao) => itens.Single(i => i.Descricao == descricao).Quantidade;

    private static string Tabua => Frases.Preencher(T.MaterialTabua, ("n", MaterialDaObra.Fiadas));

    [Fact]
    public void Curral_DeDezPorDez_TemUmMouraoACadaDoisMetrosECincoFiadasDeTabua()
    {
        var itens = MaterialDaObra.Calcular([Quadrado(0, 0, 10)], T);

        Assert.Equal(20, Quantos(itens, T.MaterialMourao));
        Assert.Equal(200, Quantos(itens, Tabua));
        Assert.Equal(T.UnidadeMetro, itens.Single(i => i.Descricao == Tabua).Unidade);
    }

    [Fact]
    public void DoisCurrais_LadoALado_OLadoDivididoContaUmaVezSo()
    {
        var itens = MaterialDaObra.Calcular([Quadrado(0, 0, 10), Quadrado(10, 0, 10)], T);

        // 70 m de cerca (e não 80): 20 mourões do primeiro e 14 a mais do segundo
        Assert.Equal(350, Quantos(itens, Tabua));
        Assert.Equal(34, Quantos(itens, T.MaterialMourao));
    }

    [Fact]
    public void Porteira_EmCimaDaCerca_AbreOVaoDela()
    {
        // O lado de baixo corre de leste a oeste: a porteira girada 90°
        var itens = MaterialDaObra.Calcular([Quadrado(0, 0, 10), Ponto(ModeloPeca.Porteira, 5, 0.3, 0.15m, 3m, giro: 90)], T);

        Assert.Equal(185, Quantos(itens, Tabua));
        // Os 20 de sempre, agora com dois segurando a porteira
        Assert.Equal(20, Quantos(itens, T.MaterialMourao));
        Assert.Equal(1, Quantos(itens, Frases.Preencher(T.MaterialPorteira, ("metros", "3 m"))));
    }

    [Fact]
    public void Porteira_LongeDaCerca_OuAtravessada_NaoAbreNada()
    {
        var longe = MaterialDaObra.Calcular([Quadrado(0, 0, 10), Ponto(ModeloPeca.Porteira, 5, 3, 0.15m, 3m, giro: 90)], T);
        var atravessada = MaterialDaObra.Calcular([Quadrado(0, 0, 10), Ponto(ModeloPeca.Porteira, 5, 0, 0.15m, 3m)], T);

        Assert.Equal(200, Quantos(longe, Tabua));
        Assert.Equal(200, Quantos(atravessada, Tabua));
    }

    [Fact]
    public void CercaDeArame_TemEstacaACadaTresMetrosERolosDe500m()
    {
        var cerca = new PecaMelhoria(0, CamadaPeca.Plano, ModeloPeca.Cerca, $$"""{"type":"LineString","coordinates":[{{C(0, 0)}},{{C(300, 0)}}]}""",
            null, null, null, null, null, 300, null);

        var itens = MaterialDaObra.Calcular([cerca], T);

        Assert.Equal(101, Quantos(itens, T.MaterialEstaca));
        Assert.Equal(3, Quantos(itens, Frases.Preencher(T.MaterialArame, ("n", MaterialDaObra.Fios))));
    }

    [Fact]
    public void Galpao_TemEsteiosEmVoltaETelhadoDaArea()
    {
        var itens = MaterialDaObra.Calcular([Area(ModeloPeca.Galpao, (0, 0), (12, 0), (12, 8), (0, 8))], T);

        Assert.Equal(10, Quantos(itens, T.MaterialEsteio));
        Assert.Equal(96, Quantos(itens, T.MaterialTelhado));
    }

    [Fact]
    public void SoAMelhoriaConta_OQueJaExisteNao_EPecasIguaisVaoJuntas()
    {
        var itens = MaterialDaObra.Calcular([
            Ponto(ModeloPeca.Balanca, 0, 0, 1m, 2.6m),
            Ponto(ModeloPeca.Cocho, 5, 0, 0.6m, 5m),
            Ponto(ModeloPeca.Cocho, 9, 0, 0.6m, 5m),
            Ponto(ModeloPeca.Tronco, 20, 0, 0.8m, 2.4m, CamadaPeca.Hoje),
        ], T);

        Assert.Equal(["Balança 1 × 2,6 m", "Cocho 0,6 × 5 m"], itens.Select(i => i.Descricao));
        Assert.Equal([1m, 2m], itens.Select(i => i.Quantidade));
        Assert.Empty(MaterialDaObra.Calcular([Ponto(ModeloPeca.Tronco, 0, 0, 0.8m, 2.4m, CamadaPeca.Hoje)], T));
    }

    [Theory]
    [InlineData(TamanhoCurral.Pequeno)]
    [InlineData(TamanhoCurral.Medio)]
    [InlineData(TamanhoCurral.Grande)]
    public void CurralPronto_PassaNaLeituraDoDesenho_SemLinhaCruzada_ECom2MeioM2PorCabeca(TamanhoCurral tamanho)
    {
        var pecas = ModelosProntos.Curral(tamanho, T);
        var feicoes = pecas.Select(p =>
        {
            var geometria = p.Modelo.Forma() == FormaPeca.Ponto
                ? $$"""{"type":"Point","coordinates":{{C(p.Pontos[0].X, p.Pontos[0].Y)}}}"""
                : $$"""{"type":"Polygon","coordinates":[[{{string.Join(",", p.Pontos.Append(p.Pontos[0]).Select(q => C(q.X, q.Y)))}}]]}""";
            var extras = p.Largura is null ? "" : string.Create(CultureInfo.InvariantCulture,
                $$""","largura":{{p.Largura}},"comprimento":{{p.Comprimento}},"rotacao":{{p.Rotacao}}""");
            return $$$"""{"type":"Feature","geometry":{{{geometria}}},"properties":{"camada":"plano","modelo":"{{{p.Modelo.Banco()}}}"{{{extras}}}}}""";
        });

        var (lidas, erro) = ServicoMelhorias.LerDesenho($$"""{"type":"FeatureCollection","features":[{{string.Join(",", feicoes)}}]}""");

        Assert.Null(erro);
        Assert.Equal(pecas.Count, lidas!.Count);
        Assert.All(pecas.Where(p => p.Rotulo is not null), p => Assert.InRange(p.Rotulo!.Length, 1, 40));
        Assert.True(ModelosProntos.AreaEspera(tamanho) / ModelosProntos.Cabecas(tamanho) >= 2.4);
        // Todas as peças do curral (espera, seringa, brete, tronco, balança, apartação, embarcadouro) e o meio no zero
        Assert.Contains(pecas, p => p.Modelo == ModeloPeca.Brete);
        Assert.Contains(pecas, p => p.Modelo == ModeloPeca.Embarcadouro);
        var xs = pecas.SelectMany(p => p.Pontos).Select(q => q.X).ToList();
        Assert.Equal(0, (xs.Min() + xs.Max()) / 2, 1);
    }

    [Fact]
    public void CurralPronto_AsPorteirasAbremOCaminhoDoGado()
    {
        var pecas = ModelosProntos.Curral(TamanhoCurral.Medio, T);
        var gravadas = pecas.Select(p => p.Modelo.Forma() == FormaPeca.Ponto
            ? Ponto(p.Modelo, p.Pontos[0].X, p.Pontos[0].Y, p.Largura!.Value, p.Comprimento!.Value, giro: p.Rotacao!.Value)
            : Area(p.Modelo, [.. p.Pontos])).ToList();

        var itens = MaterialDaObra.Calcular(gravadas, T);

        // Entrada (3 m), boca da seringa (6 m), guilhotina (0,8 m), apartação (2 m) e rampa (1 m)
        Assert.Equal(5, itens.Where(i => i.Descricao.StartsWith("Porteira", StringComparison.Ordinal)).Sum(i => i.Quantidade));
        // Sem as porteiras, a cerca seria maior: o vão delas sai
        var semPorteira = MaterialDaObra.Calcular(gravadas.Where(p => p.Modelo != ModeloPeca.Porteira), T);
        // (6 + 3 + 0,8 + 2 + 1) m × 5 fiadas = 64 m de tábua (1 m de folga: os metros arredondam para cima)
        Assert.InRange(Quantos(semPorteira, Tabua) - Quantos(itens, Tabua), 63m, 65m);
    }
}
