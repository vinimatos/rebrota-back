using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Tests;

/// <summary>
/// "Quanto o lote vai dar" e "É uma boa compra?". O exemplo é o do Cássio: 30 bezerros de 7 arrobas (210 kg) por
/// R$ 100.000, recria até 15 arrobas em uns 10 meses (0,8 kg por dia), engorda até 18 arrobas em mais 3 (1 kg por dia) e
/// R$ 30.000 de suplemento.
/// </summary>
public class ResultadoDoLoteTestes
{
    private static readonly DateOnly Hoje = new(2026, 12, 8);
    private static readonly ServicoResultadoDoLote Servico = new(Frases.Padrao, new ConfiguracaoGado());

    private static EntradaResultado Cassio(decimal? arroba = 300m, decimal custoMes = 0m, decimal? ganhoRecria = 0.8m, decimal? ganhoEngorda = 1m,
        decimal? medido = null, decimal peso = 210m, decimal? metaRecria = 15m) =>
        new(30, 100_000m, Hoje, peso, Hoje, metaRecria, 18m, ganhoRecria, ganhoEngorda, medido, 30_000m, custoMes, 0m, arroba);

    [Fact]
    public void Exemplo_DoCassio_FasesNasDatasDoAudio()
    {
        var r = Servico.Calcular(Cassio(), Hoje)!;

        // 210 → 450 kg a 0,8 por dia: 300 dias (10 meses); 450 → 540 kg a 1 kg por dia: 90 dias (3 meses)
        Assert.Equal(2, r.Fases.Count);
        Assert.Equal((FaseDoLote.Recria, 300, Hoje.AddDays(300)), (r.Fases[0].Fase, r.Fases[0].Dias, r.Fases[0].Fim));
        Assert.Equal((FaseDoLote.Engorda, 90, Hoje.AddDays(390)), (r.Fases[1].Fase, r.Fases[1].Dias, r.Fases[1].Fim));
        Assert.Equal(FaseDoLote.Recria, r.FaseAtual);
        Assert.Equal(Hoje.AddDays(390), r.DataVenda);
        Assert.Equal(13, r.Meses);
    }

    [Fact]
    public void Exemplo_DoCassio_EquilibrioELucro()
    {
        var r = Servico.Calcular(Cassio(), Hoje)!;

        // 30 × 18 arrobas = 540 arrobas; R$ 130.000 ÷ 540 = R$ 240,74 a arroba empata
        Assert.Equal(540m, r.ArrobasDoLote);
        Assert.Equal(130_000m, r.CustoTotal);
        Assert.Equal(240.74m, r.PrecoEquilibrio);
        // A R$ 300: R$ 162.000 de venda, R$ 32.000 de lucro
        Assert.Equal(162_000m, r.Receita);
        Assert.Equal(32_000m, r.Resultado);
        Assert.Equal(SituacaoResultado.Lucro, r.Situacao);
        Assert.Equal("Lucro de R$ 32.000", Servico.Manchete(r));
        Assert.Equal("Empata com a arroba a R$ 240,74.", Servico.Equilibrio(r));
    }

    [Fact]
    public void CustoDaFazenda_EntraPorCabecaEmCadaMes()
    {
        // R$ 50 por cabeça por mês, 30 cabeças, 390 dias = 13 meses: R$ 19.500
        var r = Servico.Calcular(Cassio(custoMes: 50m), Hoje)!;

        Assert.Equal(19_500m, r.Operacional);
        Assert.Equal(149_500m, r.CustoTotal);
        Assert.Equal(276.85m, r.PrecoEquilibrio);
    }

    [Theory]
    [InlineData(240, SituacaoResultado.Empata)]   // R$ 400 abaixo do custo: perto do equilíbrio, empata
    [InlineData(245, SituacaoResultado.Empata)]
    [InlineData(200, SituacaoResultado.Prejuizo)]
    [InlineData(420, SituacaoResultado.Lucro)]
    public void Situacao_PelaArroba(int arroba, SituacaoResultado esperada) =>
        Assert.Equal(esperada, Servico.Calcular(Cassio(arroba: arroba), Hoje)!.Situacao);

    [Fact]
    public void SemPreco_DaOEquilibrioSemDizerLucro()
    {
        var r = Servico.Calcular(Cassio(arroba: null), Hoje)!;

        Assert.Equal(SituacaoResultado.SemPreco, r.Situacao);
        Assert.Null(r.Resultado);
        Assert.Null(Servico.Manchete(r));
        Assert.Equal(240.74m, r.PrecoEquilibrio);
    }

    [Fact]
    public void Prejuizo_DizOValorSemSinal()
    {
        var r = Servico.Calcular(Cassio(arroba: 200m), Hoje)!;

        // 540 × 200 = 108.000; custo 130.000
        Assert.Equal("Prejuízo de R$ 22.000", Servico.Manchete(r));
    }

    [Fact]
    public void PrecoMaximo_DoBezerro_ParaEmpatarNaArroba()
    {
        var r = Servico.Calcular(Cassio(custoMes: 50m), Hoje)!;

        // A R$ 300: cada animal vale 18 × 300 = 5.400; sem a compra, custa (30.000 + 19.500) ÷ 30 = 1.650
        Assert.Equal(3_750m, ServicoResultadoDoLote.PrecoMaximoPorCabeca(r, 300m, 30));
        // Com a arroba baixa, nem de graça empata
        Assert.Equal(0m, ServicoResultadoDoLote.PrecoMaximoPorCabeca(r, 80m, 30));
    }

    [Fact]
    public void Ganho_SemInformado_UsaOdasPesagens()
    {
        var r = Servico.Calcular(Cassio(ganhoRecria: null, ganhoEngorda: null, medido: 0.6m), Hoje)!;

        Assert.Equal(OrigemGanho.Pesagens, r.OrigemGanho);
        Assert.All(r.Fases, f => Assert.Equal(0.6m, f.GanhoDia));
        // 330 kg a 0,6 por dia: 550 dias
        Assert.Equal(Hoje.AddDays(550), r.DataVenda);
    }

    [Fact]
    public void Ganho_SoUmInformado_ValeParaAsDuasFases()
    {
        var r = Servico.Calcular(Cassio(ganhoRecria: 0.8m, ganhoEngorda: null), Hoje)!;

        Assert.Equal(OrigemGanho.Informado, r.OrigemGanho);
        Assert.All(r.Fases, f => Assert.Equal(0.8m, f.GanhoDia));
    }

    [Fact]
    public void SemGanho_NaoProjeta()
    {
        Assert.Null(Servico.Calcular(Cassio(ganhoRecria: null, ganhoEngorda: null), Hoje));
    }

    [Fact]
    public void SemRecria_VaiDiretoParaAEngorda()
    {
        var r = Servico.Calcular(Cassio(metaRecria: null, peso: 450m), Hoje)!;

        Assert.Single(r.Fases);
        Assert.Equal(FaseDoLote.Engorda, r.FaseAtual);
    }

    [Fact]
    public void JaNoPeso_ProntoParaVenderHoje()
    {
        var r = Servico.Calcular(Cassio(peso: 560m), Hoje)!;

        Assert.Empty(r.Fases);
        Assert.Equal(FaseDoLote.Pronto, r.FaseAtual);
        Assert.Equal(Hoje, r.DataVenda);
        Assert.StartsWith("Já está no peso de vender (18 arrobas)", Servico.Venda(r, Hoje));
    }

    [Fact]
    public void PesoAntigo_FaseQuePassouNaoContaComoAgora()
    {
        // Pesado há 320 dias com 210 kg: pela conta, já passou da recria e está na engorda
        var entrada = Cassio() with { DataEntrada = Hoje.AddDays(-320), DataPeso = Hoje.AddDays(-320) };
        var r = Servico.Calcular(entrada, Hoje)!;

        Assert.Equal(FaseDoLote.Engorda, r.FaseAtual);
        Assert.Single(Servico.Fases(r, Hoje));
    }

    [Fact]
    public void Fases_PorExtenso()
    {
        var r = Servico.Calcular(Cassio(), Hoje)!;

        // 300 dias depois de 8/12/2026: 4/10/2027; mais 90: 2/1/2028
        Assert.Equal(["Recria até 15 arrobas: o começo de outubro de 2027", "Engorda até 18 arrobas e venda: o começo de janeiro de 2028"],
            Servico.Fases(r, Hoje));
    }

    [Fact]
    public void Faixa_DoEmpate()
    {
        var r = Servico.Calcular(Cassio(), Hoje)!;

        Assert.Equal((236m, 246m), ServicoResultadoDoLote.FaixaDeEmpate(r));
        Assert.Equal("Acima de R$ 246 a arroba é lucro; abaixo de R$ 236, prejuízo.", Servico.Faixa(r));
    }

    [Fact]
    public void Custos_SoAsPartesQueEntram()
    {
        var r = Servico.Calcular(Cassio(), Hoje)!;

        Assert.Equal(["Compra dos animais", "Suplemento", "Custo total"], Servico.Custos(r).Select(c => c.Rotulo));
    }

    [Theory]
    [InlineData(CategoriaLote.Bezerro, CategoriaCotacao.BoiGordo)]
    [InlineData(CategoriaLote.Garrote, CategoriaCotacao.BoiGordo)]
    [InlineData(CategoriaLote.Novilha, CategoriaCotacao.NovilhaGorda)]
    [InlineData(CategoriaLote.Vaca, CategoriaCotacao.VacaGorda)]
    [InlineData(CategoriaLote.Cabrito, null)]
    public void CotacaoDaVenda_PelaCategoria(CategoriaLote categoria, CategoriaCotacao? esperada) =>
        Assert.Equal(esperada, ServicoResultadoDoLote.CotacaoDaVenda(categoria));

    [Fact]
    public void Validar_CamposCertos()
    {
        Assert.Empty(Servico.Validar(30, 100_000, 210, Hoje, 15, 18, 0.8m, 1m, 30_000, 50, Hoje));
        var erros = Servico.Validar(0, null, 5, Hoje.AddDays(1), 20, 18, 0, 5, -1, -1, Hoje);
        Assert.Equal(["Animais", "Valor", "Peso", "Data", "MetaRecria", "GanhoRecria", "GanhoEngorda", "Suplemento", "CustoMes"], erros.Keys);
        // Peso de venda abaixo do de entrada
        Assert.Contains("MetaVenda", Servico.Validar(30, 100_000, 600, Hoje, null, 18, null, null, null, null, Hoje).Keys);
        // A calculadora não pede o dia
        Assert.Empty(Servico.Validar(30, 100_000, 210, null, null, 18, 0.8m, null, null, null, Hoje, exigeData: false));
    }

    [Fact]
    public void SuplementoDoDia_SomaDeHojeAteAVenda()
    {
        // Sem o gasto todo, o que o lote come hoje: R$ 1,51 por animal por dia × 30 animais × 390 dias = R$ 17.667
        var r = Servico.Calcular(Cassio() with { Suplemento = 0, SuplementoDia = 1.51m }, Hoje)!;

        Assert.Equal(17_667m, r.Suplemento);
        Assert.Equal(117_667m, r.CustoTotal);
        Assert.Contains("Suplemento: o que o lote come hoje, R$ 1,51 por animal por dia, até a venda.",
            Servico.DeOndeVeio(r, 0, OrigemCustoFazenda.Nenhum, true, 1.51m));
    }

    [Fact]
    public void Somar_OsLotesComPreco()
    {
        var lucro = Servico.Calcular(Cassio(arroba: 300m), Hoje)!;        // + 32.000
        var prejuizo = Servico.Calcular(Cassio(arroba: 200m), Hoje)!;     // − 22.000
        var semPreco = Servico.Calcular(Cassio(arroba: null), Hoje)!;

        var total = ServicoResultadoDoLote.Somar([lucro, prejuizo, semPreco])!.Value;
        Assert.Equal((10_000m, SituacaoResultado.Lucro), total);
        Assert.Equal("Os lotes somam lucro de R$ 10.000 pela arroba de hoje", Servico.Total(total));
        Assert.Null(ServicoResultadoDoLote.Somar([semPreco]));
    }
}
