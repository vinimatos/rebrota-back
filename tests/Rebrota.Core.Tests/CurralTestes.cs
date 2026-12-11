using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Tests;

/// <summary>
/// O curral do confinamento sem banco: quantas cabeças cabem (área, cocho e sombra, o menor), o máximo, a lotação, a
/// água do dia e da reserva, a conferência do cadastro e as frases da tela do produtor.
/// </summary>
public class CurralTestes
{
    private static readonly ParametrosConfinamento Padrao = ParametrosConfinamento.Padrao;
    private static readonly FrasesConfinamento Textos = Frases.Padrao.Confinamento;
    private static readonly DateOnly Hoje = new(2026, 12, 3);

    private static Curral Curral(decimal comprimento = 30, decimal largura = 20, decimal? cocho = null, bool doisLados = false,
        decimal? sombraC = null, decimal? sombraL = null, FonteDoCurral? fonte = null, params LoteNoCurral[] lotes) =>
        new(Guid.NewGuid(), Guid.NewGuid(), "Curral do confinamento", comprimento, largura, comprimento * largura, cocho, doisLados, sombraC, sombraL,
            sombraC * sombraL, fonte, null, DateTimeOffset.UnixEpoch, lotes);

    private static FonteDoCurral Cisterna(int? litros) => new(null, 1, "Cisterna da casa", TipoEstrutura.Cisterna, litros);

    [Fact]
    public void Capacidade_EhOMenorEntreAreaCochoESombra()
    {
        // 30 × 20 = 600 m²: 50 pela área (12 m²); cocho de 15 m de um lado: 1.500 cm ÷ 70 = 21; sombra 10 × 5 = 50 m² ÷ 2,5 = 20
        var capacidade = ServicoCurral.Capacidade(600m, 15m, false, 50m, Padrao);

        Assert.Equal(new CapacidadeDoCurral(20, LimiteDoCurral.Sombra, 50, 21, 20, 60), capacidade);
    }

    [Fact]
    public void Capacidade_CochoDosDoisLadosServeODobro()
    {
        var umLado = ServicoCurral.Capacidade(600m, 15m, false, null, Padrao);
        var doisLados = ServicoCurral.Capacidade(600m, 15m, true, null, Padrao);

        Assert.Equal((21, LimiteDoCurral.Cocho), (umLado.Cabecas, umLado.Limite));
        Assert.Equal((42, LimiteDoCurral.Cocho), (doisLados.Cabecas, doisLados.Limite));
        Assert.Null(doisLados.PelaSombra);
    }

    [Fact]
    public void Capacidade_SoComAArea_OMaximoVemDaAreaMinima()
    {
        var capacidade = ServicoCurral.Capacidade(600m, null, false, null, Padrao);

        // 600 ÷ 12 = 50 recomendadas; 600 ÷ 10 = 60 no máximo
        Assert.Equal(new CapacidadeDoCurral(50, LimiteDoCurral.Area, 50, null, null, 60), capacidade);
    }

    [Fact]
    public void Capacidade_SegueOsNumerosDaFazenda()
    {
        var numeros = Padrao.Com(("area_m2_por_cabeca", 15m), ("area_m2_minima_por_cabeca", 12m));

        var capacidade = ServicoCurral.Capacidade(600m, null, false, null, numeros);

        Assert.Equal((40, 50), (capacidade.Cabecas, capacidade.Maximo));
    }

    [Fact]
    public void Capacidade_MaximoNuncaFicaAbaixoDoRecomendado()
    {
        // Números trocados (mínima maior que a recomendada): o máximo acompanha o recomendado
        var numeros = Padrao.Com(("area_m2_por_cabeca", 10m), ("area_m2_minima_por_cabeca", 20m));

        var capacidade = ServicoCurral.Capacidade(600m, null, false, null, numeros);

        Assert.Equal((60, 60), (capacidade.Cabecas, capacidade.Maximo));
    }

    [Theory]
    [InlineData(0, LotacaoDoCurral.Vazio)]
    [InlineData(1, LotacaoDoCurral.Cabe)]
    [InlineData(50, LotacaoDoCurral.Cabe)]
    [InlineData(51, LotacaoDoCurral.AcimaDoRecomendado)]
    [InlineData(60, LotacaoDoCurral.AcimaDoRecomendado)]
    [InlineData(61, LotacaoDoCurral.AcimaDoMaximo)]
    public void Lotacao_PelaCapacidadeEPeloMaximo(int cabecas, LotacaoDoCurral esperada)
    {
        var capacidade = ServicoCurral.Capacidade(600m, null, false, null, Padrao);

        Assert.Equal(esperada, ServicoCurral.Lotacao(capacidade, cabecas));
    }

    [Fact]
    public void Agua_ConsumoDoDiaEReserva_CisternaPequenaFicaCurta()
    {
        // 20 cabeças × 50 L = 1.000 L por dia; 3 dias de reserva = 3.000 L; a cisterna de 2.000 L guarda 2 dias
        var agua = ServicoCurral.Agua(20, Cisterna(2000), Padrao);

        Assert.Equal(new AguaDoCurral(1000m, 3000m, 2m, true, false), agua);
    }

    [Fact]
    public void Agua_CisternaGrandePocoESemFonte()
    {
        Assert.Equal(new AguaDoCurral(1000m, 3000m, 16m, false, false), ServicoCurral.Agua(20, Cisterna(16000), Padrao));
        // Poço não acaba: não há conta de dias
        Assert.Equal(new AguaDoCurral(1000m, 3000m, null, false, false),
            ServicoCurral.Agua(20, new FonteDoCurral(null, 2, "Poço", TipoEstrutura.Poco, null), Padrao));
        Assert.True(ServicoCurral.Agua(20, null, Padrao).SemFonte);
        // Cisterna sem o tamanho informado: não dá para dizer quantos dias
        Assert.Null(ServicoCurral.Agua(20, Cisterna(null), Padrao).DiasGuardados);
    }

    [Fact]
    public void Agua_SegueOsNumerosDaFazenda()
    {
        var numeros = Padrao.Com(("agua_litros_cabeca_dia", 60m), ("agua_dias_reserva", 2m));

        Assert.Equal(new AguaDoCurral(1200m, 2400m, 1.7m, true, false), ServicoCurral.Agua(20, Cisterna(2000), numeros));
    }

    [Fact]
    public void Conferir_CadastroCompleto()
    {
        var fontes = new[] { Cisterna(16000) };

        var (curral, erros) = ServicoCurral.Conferir(" Curral 1 ", "30", "20,5", "15", true, "10", "5", "e:1", fontes, false, "-12.5", "-41.7");

        Assert.Empty(erros);
        Assert.Equal(new CurralNovo("Curral 1", 30m, 20.5m, 15m, true, 10m, 5m, null, 1, new PontoNoMapa(-12.5, -41.7)), curral);
    }

    [Fact]
    public void Conferir_SoOObrigatorio()
    {
        var (curral, erros) = ServicoCurral.Conferir("Curral 1", "30", "20", "", false, " ", "", "", [], false);

        Assert.Empty(erros);
        Assert.Equal(new CurralNovo("Curral 1", 30m, 20m, null, false, null, null, null, null, null), curral);
    }

    [Fact]
    public void Conferir_ErroPorCampo()
    {
        var (curral, erros) = ServicoCurral.Conferir("", "", "abc", "0,2", false, "10", "", "e:99", [Cisterna(1000)], false, "-12.5", null);

        Assert.Null(curral);
        Assert.Equal(["Agua", "Cocho", "Comprimento", "Largura", "Nome", "Ponto", "Sombra"], erros.Keys.Order());
        Assert.Contains("as duas medidas", erros["Sombra"], StringComparison.Ordinal);
    }

    [Fact]
    public void Conferir_NomeRepetidoMedidaForaDaFaixaESombraMaiorQueOCurral()
    {
        var (_, erros) = ServicoCurral.Conferir("Curral 1", "1,5", "20", null, false, null, null, null, [], nomeEmUso: true);
        Assert.Equal(["Comprimento", "Nome"], erros.Keys.Order());
        Assert.Contains("Já existe um curral", erros["Nome"], StringComparison.Ordinal);

        var (_, sombra) = ServicoCurral.Conferir("Curral 1", "10", "10", null, false, "20", "10", null, [], false);
        Assert.Equal("A sombra ficou maior que o curral. Confira as medidas.", Assert.Single(sombra).Value);
    }

    [Fact]
    public void LerFonte_RepresaOuEstrutura()
    {
        var represa = Guid.NewGuid();
        Assert.Equal((represa, (long?)null), ServicoCurral.LerFonte($"r:{represa}"));
        Assert.Equal(((Guid?)null, 7L), ServicoCurral.LerFonte("e:7"));
        Assert.Null(ServicoCurral.LerFonte("x:7"));
        Assert.Null(ServicoCurral.LerFonte("e:-1"));
        Assert.Null(ServicoCurral.LerFonte(null));
    }

    [Fact]
    public void Descrever_FrasesDoProdutor_SemSiglaNemConta()
    {
        var lote = new LoteNoCurral(Guid.NewGuid(), "Garrotes", 18, new DateOnly(2026, 11, 8));
        var curral = Curral(cocho: 15, sombraC: 10, sombraL: 5, fonte: Cisterna(2000), lotes: lote);

        var tela = ServicoCurral.Descrever(curral, Padrao, Textos, Hoje);

        Assert.Equal((LotacaoDoCurral.Cabe, Selo.Bom, "Cabe"), (tela.Lotacao, tela.Selo, tela.SeloTexto));
        Assert.Equal("30 por 20 metros", tela.Medidas);
        Assert.Equal("Cabem 20 cabeças", tela.Cabem);
        Assert.StartsWith("A sombra é que segura", tela.Limite, StringComparison.Ordinal);
        Assert.Equal("Apertando, até 60 cabeças. Mais que isso o app não deixa pôr no curral.", tela.Maximo);
        Assert.Equal("Dentro agora: Garrotes, 18 cabeças, desde 8 de novembro.", tela.Dentro);
        Assert.Null(tela.AvisoLotacao);
        Assert.Equal("Cocho de 15 metros", tela.Cocho);
        Assert.Equal("Sombra de 10 por 5 metros", tela.Sombra);
        // 18 × 50 = 900 L por dia; a cisterna de 2.000 L guarda 2,2 dias, menos que os 3 de reserva
        Assert.Equal("Precisa de 900 litros de água por dia.", tela.AguaDoDia);
        Assert.Equal("Bom ter guardado 2.700 litros (3 dias).", tela.AguaReserva);
        Assert.StartsWith("Bebe em Cisterna da casa, que guarda água para só 2,2 dias", tela.AguaFonte, StringComparison.Ordinal);
        Assert.True(tela.AvisoAgua);
        string[] frases = [tela.Medidas, tela.Cabem, tela.Limite, tela.Maximo!, tela.Dentro, tela.Cocho, tela.Sombra, tela.AguaDoDia, tela.AguaReserva!, tela.AguaFonte];
        Assert.All(frases, f => Assert.DoesNotContain("m²", f, StringComparison.Ordinal));
        Assert.All(frases, f => Assert.DoesNotContain("{", f, StringComparison.Ordinal));
    }

    [Fact]
    public void Descrever_VazioMostraAAguaDoCurralCheio_ESemFonteESemCochoAvisam()
    {
        var tela = ServicoCurral.Descrever(Curral(), Padrao, Textos, Hoje);

        Assert.Equal((LotacaoDoCurral.Vazio, Selo.Normal, "Vazio"), (tela.Lotacao, tela.Selo, tela.SeloTexto));
        Assert.Equal(Textos.SemGado, tela.Dentro);
        // Cheio: 50 cabeças × 50 L
        Assert.Equal("Cheio, vai precisar de 2.500 litros de água por dia.", tela.AguaDoDia);
        Assert.Equal(Textos.SemFonte, tela.AguaFonte);
        Assert.True(tela.AvisoAgua);
        Assert.True(tela.SemCocho);
        Assert.True(tela.SemSombra);
    }

    [Fact]
    public void Descrever_GadoDemaisPedeParaTirar()
    {
        var curral = Curral(lotes: [new LoteNoCurral(Guid.NewGuid(), "Bois", 40, Hoje), new LoteNoCurral(Guid.NewGuid(), "Garrotes", 25, Hoje)]);

        var tela = ServicoCurral.Descrever(curral, Padrao, Textos, Hoje);

        Assert.Equal((LotacaoDoCurral.AcimaDoMaximo, Selo.Critico), (tela.Lotacao, tela.Selo));
        Assert.Equal("Tem 65 cabeças, mais que o máximo de 60. Tire 5 cabeças do curral.", tela.AvisoLotacao);
    }

    [Fact]
    public void Descrever_PocoERepresa()
    {
        var poco = ServicoCurral.Descrever(Curral(fonte: new FonteDoCurral(null, 3, "Poço do curral", TipoEstrutura.Poco, null)), Padrao, Textos, Hoje);
        var represa = ServicoCurral.Descrever(Curral(fonte: new FonteDoCurral(Guid.NewGuid(), null, "Represa Grande", null, null)), Padrao, Textos, Hoje);

        Assert.Equal("Bebe em Poço do curral, que não acaba enquanto a bomba e a rede funcionarem.", poco.AguaFonte);
        Assert.Equal("Bebe na represa Represa Grande. O satélite acompanha quanto ela tem.", represa.AguaFonte);
        Assert.False(poco.AvisoAgua || represa.AvisoAgua);
    }

    [Fact]
    public void MudarDeArea_ParaOCurral_EDeVoltaParaNaoSei()
    {
        var area = Guid.NewGuid();
        var curral = Guid.NewGuid();
        var noPasto = new LoteLocal { Id = 1, AreaId = area, AreaNome = "Pasto de Cima", Desde = new DateOnly(2026, 10, 1) };

        var (paraOCurral, erro, _) = ServicoGado.MudarDeArea([noPasto], null, Hoje, Hoje, curral);
        Assert.Null(erro);
        Assert.Equal(new MudancaDeArea(1, null, Hoje, curral), paraOCurral);

        var noCurral = new LoteLocal { Id = 2, CurralId = curral, CurralNome = "Curral 1", Desde = Hoje };
        Assert.Equal("O lote já está nesse curral.", ServicoGado.MudarDeArea([noCurral], null, Hoje, Hoje, curral).Erro);
        // Do curral para "não sei": as duas pontas nulas, mas o lugar mudou
        Assert.Equal(new MudancaDeArea(2, null, Hoje, null), ServicoGado.MudarDeArea([noCurral], null, Hoje, Hoje).Mudanca);
        Assert.Throws<ArgumentException>(() => ServicoGado.MudarDeArea([noPasto], area, Hoje, Hoje, curral));
    }

    [Fact]
    public void Historico_ContaAEntradaNoCurral()
    {
        var servico = new ServicoGado(Frases.Padrao, new ConfiguracaoGado());
        LoteLocal[] locais =
        [
            new() { Id = 1, AreaNome = "Pasto de Cima", Desde = new DateOnly(2026, 10, 1), Ate = new DateOnly(2026, 11, 8) },
            new() { Id = 2, CurralId = Guid.NewGuid(), CurralNome = "Curral 1", Desde = new DateOnly(2026, 11, 8) },
        ];

        var eventos = servico.Historico(new DateOnly(2026, 10, 1), locais);

        Assert.Equal("Lote entrou no curral: Curral 1", eventos[0].Texto);
        Assert.Equal("Lote criado em Pasto de Cima", eventos[1].Texto);
        Assert.Equal("Curral 1", locais[1].Lugar);
    }
}
