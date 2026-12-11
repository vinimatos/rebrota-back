using System.Text;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Tests;

public class ResultadoDoScriptTestes
{
    // Mesmo formato do serie_cenas.csv que o analisar_fazenda.py grava (pandas: NaN vira campo vazio)
    private const string Csv = """
        data,item,nuvem_cena_pct,zona,pixels_zona,pixels_validos_pct,ndvi,ndti,ndvi_p25,ndvi_p75
        2026-11-08,S2B_24LUM_20261108_0_L2A,3.2,area_aberta,11800,97.5,0.18,0.06,0.15,0.21
        2026-11-08,S2B_24LUM_20261108_0_L2A,3.2,caatinga,1560,99.1,0.33,0.10,0.30,0.36
        2026-11-08,S2B_24LUM_20261108_0_L2A,3.2,fazenda,13360,97.7,0.20,0.07,0.16,0.27
        2026-11-03,S2C_24LUM_20261103_0_L2A,41.0,area_aberta,11800,52.0,0.25,0.08,0.2,0.3
        2026-11-03,S2C_24LUM_20261103_0_L2A,41.0,caatinga,1560,0.0,,,,
        2026-10-29,S2A_24LUM_20261029_0_L2A,10.0,area_aberta,11800,90.0,1.4,0.1,0.2,0.3
        2026-10-29,S2A_24LUM_20261029_0_L2A,10.0,caatinga,1560,90.0,0.4,0.1,0.3,0.5
        """;

    private static readonly Guid Aberta = Guid.NewGuid();
    private static readonly Guid Caatinga = Guid.NewGuid();

    private static IReadOnlyList<LinhaCena> Ler(string csv) => ResultadoDoScript.Ler(new MemoryStream(Encoding.UTF8.GetBytes(csv)));

    [Fact]
    public void Ler_ArquivoDoScript()
    {
        var linhas = Ler(Csv);

        Assert.Equal(7, linhas.Count);
        Assert.Equal(new DateOnly(2026, 11, 8), linhas[0].Data);
        Assert.Equal(0.18, linhas[0].Ndvi);
        Assert.Null(linhas[4].Ndvi);
    }

    [Theory]
    [InlineData("cenas_brutas.csv", true)]
    [InlineData("Cenas_Brutas (1).csv", true)]
    [InlineData("C:\\fakepath\\cenas_brutas.csv", true)]
    [InlineData("resultado/cenas_brutas.csv", true)]
    [InlineData("serie_cenas.csv", false)]
    [InlineData("campo_formoso_cenas.csv", false)]
    [InlineData(null, false)]
    public void EhCenasBrutas_PeloNome_QueOCabecalhoEOMesmoDoSerieCenas(string? nome, bool brutas)
    {
        Assert.Equal(ArquivoDoScript.SerieCenas,
            ResultadoDoScript.Identificar("data,item,satelite,nuvem_cena_pct,zona,pixels_zona,pixels_validos_pct,ndvi,ndti,ndvi_p25,ndvi_p75"));
        Assert.Equal(brutas, ResultadoDoScript.EhCenasBrutas(nome));
    }

    [Fact]
    public void Planejar_ZonaVaiParaAAreaDeMesmoNome_ValidaCom80PorCento_TravaDeSanidade()
    {
        var plano = ResultadoDoScript.Planejar(Ler(Csv), [(Aberta, "Área aberta"), (Caatinga, "Caatinga")]);

        // A imagem de 29/10 tem NDVI 1,4 na área aberta: nada dela é gravado, nem a caatinga
        Assert.Equal(["S2A_24LUM_20261029_0_L2A"], plano.CenasRecusadas);
        Assert.Equal(3, plano.Leituras.Count);
        var aberta8 = plano.Leituras.Single(l => l.AreaId == Aberta && l.Cena.Contains("1108", StringComparison.Ordinal));
        Assert.True(aberta8.Valida);
        Assert.False(plano.Leituras.Single(l => l.AreaId == Aberta && l.Cena.Contains("1103", StringComparison.Ordinal)).Valida);
        Assert.Equal(1, plano.ZonasIgnoradas["fazenda"]);
        Assert.Equal(1, plano.LinhasSemPixelLimpo);
        Assert.Equal(2, plano.Imagens.Count);
        Assert.Equal("sentinel-2b", plano.Imagens.Single(i => i.Cena.StartsWith("S2B", StringComparison.Ordinal)).Satelite);
    }

    [Fact]
    public void Planejar_MesmaCenaRepetida_FicaADeMaisAreaLimpa()
    {
        var csv = """
            data,item,nuvem_cena_pct,zona,pixels_zona,pixels_validos_pct,ndvi,ndti,ndvi_p25,ndvi_p75
            2026-11-08,S2B_X,3,caatinga,10,81,0.30,0.1,,
            2026-11-08,S2B_X,3,caatinga,10,95,0.31,0.1,,
            """;

        var plano = ResultadoDoScript.Planejar(Ler(csv), [(Caatinga, "Caatinga")]);

        Assert.Equal(0.31, Assert.Single(plano.Leituras).Ndvi);
    }

    [Theory]
    [InlineData("", "O arquivo está vazio.")]
    [InlineData("data,item,ndvi\n2026-01-01,x,0.1", "Não parece o serie_cenas.csv do script: faltam as colunas zona, pixels_validos_pct, ndti.")]
    [InlineData("data,item,zona,pixels_validos_pct,ndvi,ndti\n08/11/2026,x,caatinga,90,0.1,0.1", "Linha 2: data inválida \"08/11/2026\" (esperado AAAA-MM-DD).")]
    [InlineData("data,item,zona,pixels_validos_pct,ndvi,ndti\n2026-11-08,x,caatinga,90,abc,0.1", "Linha 2: valor inválido \"abc\" na coluna ndvi.")]
    public void Ler_ArquivoErrado_ExplicaOProblema(string csv, string mensagem)
    {
        var erro = Assert.Throws<ArquivoInvalidoException>(() => Ler(csv));

        Assert.Equal(mensagem, erro.Message);
    }

    [Theory]
    [InlineData("S2B_24LUM_20240105_0_L2A", "sentinel-2b", false)]
    [InlineData("S2C_24LUM_20261103_0_L2A", "sentinel-2c", false)]
    [InlineData("LC08_L2SP_216068_20240910_02_T1", "landsat-8", true)]
    [InlineData("LC09_L2SP_216068_20240918_02_T1", "landsat-9", true)]
    [InlineData("LE07_L2SP_216068_20100928_02_T1", "landsat-7", true)]
    [InlineData("LT05_L2SP_216068_19950911_02_T1", "landsat-5", true)]
    public void Satelite_PeloIdDaCena(string cena, string satelite, bool landsat)
    {
        Assert.Equal(satelite, ResultadoDoScript.Satelite(cena));
        Assert.Equal(landsat, ResultadoDoScript.EhLandsat(cena));
    }

    [Fact]
    public void Planejar_LandsatVaiComoLandsat()
    {
        var csv = """
            data,item,satelite,nuvem_cena_pct,zona,pixels_zona,pixels_validos_pct,ndvi,ndti,ndvi_p25,ndvi_p75
            2024-09-10,LC08_L2SP_216068_20240910_02_T1,landsat-8,12,caatinga,180,100,0.30,0.1,0.28,0.33
            """;

        var plano = ResultadoDoScript.Planejar(Ler(csv), [(Caatinga, "Caatinga")]);

        Assert.Equal("landsat-8", Assert.Single(plano.Imagens).Satelite);
        Assert.True(Assert.Single(plano.Leituras).Valida);
    }

    [Fact]
    public void Conferir_MesmoDia_SentinelAntesDoLandsat()
    {
        // No dia 10 o Landsat está 100% limpo e o Sentinel-2 só 85%: vale o Sentinel-2, como no script
        var cenas = Ler("""
            data,item,satelite,nuvem_cena_pct,zona,pixels_zona,pixels_validos_pct,ndvi,ndti,ndvi_p25,ndvi_p75
            2024-09-10,LC08_L2SP_216068_20240910_02_T1,landsat-8,1,caatinga,180,100,0.50,0.20,,
            2024-09-10,S2B_24LVN_20240910_0_L2A,sentinel-2b,20,caatinga,1600,85,0.30,0.10,,
            2024-09-18,LC09_L2SP_216068_20240918_02_T1,landsat-9,1,caatinga,180,100,0.40,0.12,,
            """);
        var mensal = new List<LinhaMensal> { new("caatinga", 2024, 9, 0.35, 0.11, 2) };

        var conferencia = ResultadoDoScript.Conferir(cenas, mensal);

        Assert.True(conferencia.Confere, string.Join("; ", conferencia.Divergencias));
        Assert.False(ResultadoDoScript.Conferir(cenas, [new("caatinga", 2024, 9, 0.45, 0.16, 2)]).Confere);
    }

    [Theory]
    [InlineData("Área aberta", "area_aberta")]
    [InlineData("Caatinga", "caatinga")]
    [InlineData(" Piquete 1 ", "piquete_1")]
    public void NomeDeZona_ComoOScriptNomeia(string nome, string zona) => Assert.Equal(zona, ResultadoDoScript.NomeDeZona(nome));
}

public class CalculoFaixaNormalTestes
{
    [Fact]
    public void FaixaDoMes_SobreAMedianaMensalDeCadaAnoAnterior()
    {
        var leituras = new List<LeituraDoDia>
        {
            // Novembro: medianas por ano 0,30 (2022), 0,25 (2023), 0,40 (2024), 0,35 (2025)
            new(new DateOnly(2022, 11, 5), 0.28, 0.1), new(new DateOnly(2022, 11, 20), 0.32, 0.1),
            new(new DateOnly(2023, 11, 10), 0.25, 0.1),
            new(new DateOnly(2024, 11, 3), 0.40, 0.1), new(new DateOnly(2024, 11, 13), 0.10, 0.1), new(new DateOnly(2024, 11, 23), 0.45, 0.1),
            new(new DateOnly(2025, 11, 8), 0.35, 0.1),
            // O ano atual não entra na faixa
            new(new DateOnly(2026, 11, 8), 0.01, 0.1),
        };

        var faixas = CalculoFaixaNormal.Calcular(leituras, 2026);

        var nov = faixas.Single(f => f.Indice == Indice.Ndvi && f.Mes == 11);
        Assert.Equal(new Dictionary<int, double> { [2022] = 0.30, [2023] = 0.25, [2024] = 0.40, [2025] = 0.35 }, nov.ValoresAnuais);
        // Medianas ordenadas 0,25 0,30 0,35 0,40: quantis com interpolação linear (pandas)
        Assert.Equal(0.2875, nov.P25, 6);
        Assert.Equal(0.325, nov.Mediana, 6);
        Assert.Equal(0.3625, nov.P75, 6);
        Assert.Equal(0.25, nov.Menor);
        Assert.Equal(0.40, nov.Maior);
        Assert.Equal(2, faixas.Count); // novembro de NDVI e de NDTI; meses sem dado ficam de fora
    }
}

public class SituacaoAcessoTestes
{
    private static readonly DateTimeOffset Agora = new(2026, 11, 16, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Situacao_DoAcesso()
    {
        Assert.Equal(SituacaoAcesso.Desativado, RegrasUsuario.Situacao(new Usuario { Ativo = false, BloqueadoAte = Agora.AddHours(1) }, Agora));
        Assert.Equal(SituacaoAcesso.Bloqueado, RegrasUsuario.Situacao(new Usuario { Ativo = true, BloqueadoAte = Agora.AddMinutes(5), TrocarSenha = true }, Agora));
        Assert.Equal(SituacaoAcesso.AguardandoTrocaDeSenha, RegrasUsuario.Situacao(new Usuario { Ativo = true, TrocarSenha = true, BloqueadoAte = Agora.AddMinutes(-5) }, Agora));
        Assert.Equal(SituacaoAcesso.Ativo, RegrasUsuario.Situacao(new Usuario { Ativo = true }, Agora));
    }

    [Fact]
    public void SenhaTemporaria_FacilDeDitar()
    {
        var senha = RegrasUsuario.GerarSenhaTemporaria();

        Assert.Matches("^[a-hj-km-np-z2-9]{4}-[a-hj-km-np-z2-9]{4}$", senha);
        Assert.Null(RegrasUsuario.ValidarSenha(senha));
    }
}
