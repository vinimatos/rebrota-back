using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Tests;

public class GadoTestes
{
    private static readonly DateOnly Hoje = new(2026, 11, 15);
    private static readonly ServicoGado Servico = new(Frases.Padrao, new ConfiguracaoGado());

    [Fact]
    public void Lotacao_UaSomaQuantidadeVezesPesoDividoPor450()
    {
        // 40 × 450 = 18.000 kg = 40 UA; 30 × 300 = 9.000 kg = 20 UA
        var lotacao = Servico.Lotacao([new LoteParaLotacao(40, 450m), new LoteParaLotacao(30, 300m)]);

        Assert.Equal(70, lotacao.Animais);
        Assert.Equal(60m, lotacao.Ua);
        Assert.True(lotacao.TodosComPeso);
    }

    [Fact]
    public void Lotacao_LoteSemPesoContaAnimalMasFicaForaDasUa()
    {
        var lotacao = Servico.Lotacao([new LoteParaLotacao(10, 450m), new LoteParaLotacao(25, null)]);

        Assert.Equal(35, lotacao.Animais);
        Assert.Equal(10m, lotacao.Ua);
        Assert.Equal(1, lotacao.LotesSemPeso);
        Assert.False(lotacao.TodosComPeso);
    }

    [Fact]
    public void Lotacao_KgPorUaVemDaConfiguracao()
    {
        var servico = new ServicoGado(Frases.Padrao, new ConfiguracaoGado { KgPorUa = 500m });
        Assert.Equal(9m, servico.Lotacao([new LoteParaLotacao(10, 450m)]).Ua);
    }

    [Fact]
    public void Frases_FatoComAnimaisUaETarefas()
    {
        var frases = Servico.FrasesDaArea(Servico.Lotacao([new LoteParaLotacao(1200, 337.5m)]), 291m, Selo.Normal);

        Assert.Equal(["Há 1.200 animais nesta área, em 291 tarefas."], frases);
    }

    [Fact]
    public void Frases_SemPesoNaoMostraUaEDizQueFaltaOPeso()
    {
        var frases = Servico.FrasesDaArea(Servico.Lotacao([new LoteParaLotacao(40, null)]), 38.5m, Selo.Normal);

        Assert.Equal(["Há 40 animais nesta área, em 38,5 tarefas.", "Falta o peso do gado para fazer a conta da lotação."], frases);
    }

    [Fact]
    public void Frases_UmLoteSemPesoEntreOutros()
    {
        var frases = Servico.FrasesDaArea(Servico.Lotacao([new LoteParaLotacao(40, 400m), new LoteParaLotacao(5, null)]), 291m, Selo.Normal);

        Assert.Equal("Falta o peso de um lote para fazer a conta da lotação.", frases[1]);
    }

    [Theory]
    [InlineData(Selo.Atencao)]
    [InlineData(Selo.Critico)]
    public void Frases_PastoSecoComGadoPedeParaConferir(Selo selo)
    {
        var frases = Servico.FrasesDaArea(Servico.Lotacao([new LoteParaLotacao(40, 450m)]), 291m, selo);

        Assert.Equal("O pasto está seco e há gado nesta área. Vale conferir se o pasto está rapado.", frases[^1]);
    }

    [Theory]
    [InlineData(Selo.Bom)]
    [InlineData(Selo.Normal)]
    [InlineData(Selo.SemDados)]
    public void Frases_SemAlertaQuandoOPastoNaoEstaSeco(Selo selo)
    {
        var frases = Servico.FrasesDaArea(Servico.Lotacao([new LoteParaLotacao(40, 450m)]), 291m, selo);

        Assert.DoesNotContain(frases, f => f.Contains("seco", StringComparison.Ordinal));
    }

    [Fact]
    public void Frases_SemGadoNaoDizNada()
    {
        Assert.Empty(Servico.FrasesDaArea(Servico.Lotacao([]), 291m, Selo.Critico));
    }

    [Fact]
    public void Frases_SemLimiteConfiguradoNuncaClassificaALotacao()
    {
        // 1.000 UA em 10 tarefas: sem limite configurado, só o fato
        var frases = Servico.FrasesDaArea(Servico.Lotacao([new LoteParaLotacao(1000, 450m)]), 10m, Selo.Normal);

        Assert.Single(frases);
    }

    [Fact]
    public void Frases_ComLimiteConfiguradoAvisaQuandoPassa()
    {
        var servico = new ServicoGado(Frases.Padrao, new ConfiguracaoGado { LimiteUaPorTarefa = 0.5m });

        var acima = servico.FrasesDaArea(servico.Lotacao([new LoteParaLotacao(60, 450m)]), 100m, Selo.Normal);
        var abaixo = servico.FrasesDaArea(servico.Lotacao([new LoteParaLotacao(40, 450m)]), 100m, Selo.Normal);

        Assert.Equal("Tem mais gado por tarefa do que o limite configurado para esta fazenda.", acima[^1]);
        Assert.Single(abaixo);
    }

    [Fact]
    public void MudarDeArea_FechaOLugarAbertoNaDataDaMudanca()
    {
        var areaA = Guid.NewGuid();
        var areaB = Guid.NewGuid();
        LoteLocal[] historico =
        [
            new() { Id = 1, AreaId = null, Desde = new(2026, 9, 1), Ate = new(2026, 10, 1) },
            new() { Id = 2, AreaId = areaA, Desde = new(2026, 10, 1) },
        ];

        var (mudanca, erro, _) = ServicoGado.MudarDeArea(historico, areaB, new DateOnly(2026, 11, 10), Hoje);

        Assert.Null(erro);
        Assert.Equal(new MudancaDeArea(2, areaB, new DateOnly(2026, 11, 10)), mudanca);
    }

    [Fact]
    public void MudarDeArea_RecusaMesmaAreaDataFuturaEDataAntesDaChegada()
    {
        var area = Guid.NewGuid();
        LoteLocal[] historico = [new() { Id = 7, AreaId = area, Desde = new(2026, 10, 1) }];

        Assert.Equal((null, "O lote já está nessa área.", false), ServicoGado.MudarDeArea(historico, area, Hoje, Hoje));
        Assert.True(ServicoGado.MudarDeArea(historico, null, Hoje.AddDays(1), Hoje).ErroNaData);
        Assert.True(ServicoGado.MudarDeArea(historico, null, new DateOnly(2026, 9, 30), Hoje).ErroNaData);
    }

    [Fact]
    public void Acesso_SoODonoEOSuporteVeemOGado()
    {
        var dono = Guid.NewGuid();
        var outroProdutor = Guid.NewGuid();
        var administradorComum = Guid.NewGuid();

        Assert.True(ServicoGado.PodeVerDados(dono, dono, suporte: false));
        Assert.False(ServicoGado.PodeVerDados(dono, outroProdutor, suporte: false));
        Assert.False(ServicoGado.PodeVerDados(dono, administradorComum, suporte: false));
        Assert.True(ServicoGado.PodeVerDados(dono, administradorComum, suporte: true));
    }

    [Fact]
    public void Historico_LoteCriadoEMudancasDoMaisNovoParaOMaisAntigo()
    {
        LoteLocal[] locais =
        [
            new() { Id = 1, AreaId = Guid.NewGuid(), AreaNome = "Área aberta", Desde = new(2026, 9, 1), Ate = new(2026, 10, 3) },
            new() { Id = 2, AreaId = Guid.NewGuid(), AreaNome = "Caatinga", Desde = new(2026, 10, 3), Ate = new(2026, 11, 2) },
            new() { Id = 3, AreaId = null, Desde = new(2026, 11, 2) },
        ];

        var eventos = Servico.Historico(new DateOnly(2026, 9, 1), locais);

        Assert.Equal(
        [
            new EventoLote(new(2026, 11, 2), TipoEventoLote.MudouDeArea, "Lote mudou de área: lugar não informado"),
            new EventoLote(new(2026, 10, 3), TipoEventoLote.MudouDeArea, "Lote mudou de área: Caatinga"),
            new EventoLote(new(2026, 9, 1), TipoEventoLote.LoteCriado, "Lote criado em Área aberta"),
        ], eventos);
    }

    [Fact]
    public void Frases_CaatingaSecaComGadoTemFraseDaCaatinga()
    {
        var frases = Servico.FrasesDaArea(Servico.Lotacao([new LoteParaLotacao(40, 450m)]), 38.5m, Selo.Atencao, tipo: TipoArea.Caatinga);

        Assert.Equal("A caatinga está seca e há gado nesta área. Vale conferir quanto de folha e capim ainda tem.", frases[^1]);
    }

    [Fact]
    public void Frases_GadoNaReservaLegalLembraDoManejoAprovado()
    {
        var frases = Servico.FrasesDaArea(Servico.Lotacao([new LoteParaLotacao(40, 450m)]), 38.5m, Selo.Normal, reservaLegal: true);

        Assert.Equal("Esta área é a reserva legal da fazenda. Gado aqui depende de manejo aprovado; confira com seu técnico.", frases[^1]);
    }

    [Fact]
    public void Frases_ReservaLegalSemGadoNaoDizNada()
    {
        Assert.Empty(Servico.FrasesDaArea(Servico.Lotacao([]), 38.5m, Selo.Normal, reservaLegal: true));
    }

    [Fact]
    public void ReservaLegal_PercentualDaFazendaContraOMinimo()
    {
        // Campo Formoso: 329,5 tarefas; caatinga de 38,5 marcada = 11,7%, abaixo de 20%
        var abaixo = Servico.ReservaLegalDaFazenda(329.5m, [(38.5m, true, true), (291m, false, true)]);
        var acima = Servico.ReservaLegalDaFazenda(100m, [(25m, true, true), (75m, false, true)]);
        var desativada = Servico.ReservaLegalDaFazenda(100m, [(25m, true, false)]);

        Assert.Equal((11.7m, false), abaixo);
        Assert.Equal((25m, true), acima);
        Assert.Equal((0m, false), desativada);
        Assert.Null(Servico.ReservaLegalDaFazenda(null, []));
    }

    [Theory]
    [InlineData("380", 380)]
    [InlineData("380,5", 380.5)]
    [InlineData("380.5", 380.5)]
    [InlineData("1.200", 1200)]
    [InlineData("1.200,50", 1200.5)]
    [InlineData("0.450", 0.45)]
    [InlineData("0,45", 0.45)]
    [InlineData(" 380 kg ", 380)]
    [InlineData("R$ 2,30", 2.3)]
    public void Numeros_LeOQueOProdutorDigita(string texto, double esperado)
    {
        Assert.Equal((decimal)esperado, Numeros.Ler(texto));
    }

    [Theory]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("1,2,3")]
    public void Numeros_TextoQueNaoENumero(string texto)
    {
        Assert.Null(Numeros.Ler(texto));
    }

    [Fact]
    public void Numeros_FormatoBrasileiro()
    {
        Assert.Equal("1.200", Numeros.Inteiro(1200));
        Assert.Equal("12,4", Numeros.UmaCasa(12.4m));
        Assert.Equal("0,45 kg", Numeros.Kg(0.45m));
        Assert.Equal("R$ 1.234,57", Numeros.Reais(1234.567m));
        Assert.Equal("R$ 0,50", Numeros.Reais(0.5m));
    }
}
