using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Tests;

/// <summary>Etapa 1 das previsões: peso do lote daqui a 30 dias e água contando o ganho de peso.</summary>
public class ProjecaoTestes
{
    private static readonly DateOnly Hoje = new(2026, 11, 17);
    private static readonly ServicoGanho Ganho = new(Frases.Padrao, new ConfiguracaoGado());
    private static readonly ServicoRepresa Represa = new(Frases.Padrao, new ConfiguracaoRepresa(), new ConfiguracaoGado());

    private static Pesagem P(int mes, int dia, decimal peso) => new(new DateOnly(2026, mes, dia), peso, 40);

    [Fact]
    public void Projetar_FaixaDeNenhumGanhoAteOGanhoDasUltimasPesagens()
    {
        // 285 kg em 13/9 e 312 kg em 2/11: 27 kg em 50 dias = 0,54 kg/dia. Em 17/12 (45 dias depois da pesagem): 336 kg
        var pesagens = new[] { P(9, 13, 285m), P(11, 2, 312m) };

        var p = Ganho.Projetar(pesagens, Hoje)!;

        Assert.Equal(new DateOnly(2026, 12, 17), p.Data);
        Assert.Equal(312m, p.PesoDe);
        Assert.Equal(336m, p.PesoAte);
        Assert.Equal(8, p.ConsumoAMaisPct);
        var frases = Ganho.FrasesProjecao(p, pesagens, Hoje);
        Assert.Equal("Peso de cada animal, de nenhum ganho até o ganho das últimas pesagens (312 kg a 336 kg).", frases[0]);
        Assert.Equal("Com mais peso, o gado come e bebe mais: até 8% a mais do que na última pesagem.", frases[1]);
        Assert.StartsWith("Na seca o ganho costuma cair.", frases[2]);
    }

    [Fact]
    public void Projetar_SemDuasPesagensESemDado()
    {
        var uma = new[] { P(11, 2, 312m) };

        Assert.Null(Ganho.Projetar(uma, Hoje));
        Assert.Null(Ganho.Projetar([], Hoje));
        Assert.Equal(["Sem dado. Para prever o peso, o app precisa de duas pesagens do lote com 14 dias ou mais entre elas."],
            Ganho.FrasesProjecao(null, uma, Hoje));
    }

    [Fact]
    public void Projetar_UltimaPesagemVelhaDemaisESemDado()
    {
        var velhas = new[] { P(3, 1, 250m), P(5, 1, 280m) };

        Assert.Null(Ganho.Projetar(velhas, Hoje));
        Assert.Equal(["Sem dado. A última pesagem é de 1 de maio: pese de novo para ver o peso daqui a 30 dias."],
            Ganho.FrasesProjecao(null, velhas, Hoje));
    }

    [Fact]
    public void Projetar_PerdendoPesoMostraAFaixaParaBaixoSemConsumoAMais()
    {
        var pesagens = new[] { P(10, 1, 320m), P(11, 1, 305m) };

        var p = Ganho.Projetar(pesagens, Hoje)!;

        Assert.True(p.Perdendo);
        Assert.Equal(305m, p.PesoAte);
        Assert.True(p.PesoDe < 305m);
        Assert.Equal(0, p.ConsumoAMaisPct);
        Assert.StartsWith("Nas últimas pesagens o lote estava perdendo peso.", Assert.Single(Ganho.FrasesProjecao(p, pesagens, Hoje)));
    }

    /// <summary>Um ano de fotos: cheia (5.000 m²) e, nas últimas, metade.</summary>
    private static List<LeituraAgua> Historico()
    {
        var lista = Enumerable.Range(0, 12).Select(i => new LeituraAgua(new DateOnly(2025, 6, 1).AddDays(20 * i), 5000, 100)).ToList();
        lista.AddRange([new(Hoje.AddDays(-25), 2500, 95), new(Hoje.AddDays(-15), 2500, 90), new(Hoje.AddDays(-5), 2500, 100)]);
        return lista;
    }

    [Fact]
    public void Agua_ComGanhoPodeAcabarAntes()
    {
        var parado = new LoteBebendo(Guid.NewGuid(), "Garrotes", 200, 300m, new DateOnly(2026, 11, 2));
        var ganhando = parado with { GanhoKgDia = 1m };

        var semGanho = Represa.Avaliar(Guid.NewGuid(), "Represa", 2.5, Historico(), [parado], Hoje);
        var comGanho = Represa.Avaliar(Guid.NewGuid(), "Represa", 2.5, Historico(), [ganhando], Hoje);

        Assert.DoesNotContain(semGanho.Linhas, l => l.StartsWith("Com o gado ganhando peso", StringComparison.Ordinal));
        Assert.Contains(comGanho.Linhas, l => l.StartsWith("Com o gado ganhando peso no ritmo das últimas pesagens", StringComparison.Ordinal));
        // A data do meio (frase principal) não muda: só a mais cedo da faixa
        Assert.Equal(semGanho.FrasePrincipal, comGanho.FrasePrincipal);
    }

    [Fact]
    public void Consumo_PesoParaDeCrescerDepoisDoLimite()
    {
        var lote = new LoteBebendo(Guid.NewGuid(), "Garrotes", 10, 450m, new DateOnly(2026, 1, 1), 1m);
        var base0 = Represa.ConsumoM3Dia([lote]);
        var em90 = Represa.ConsumoM3Dia([lote], new DateOnly(2026, 1, 1).AddDays(90));
        var em400 = Represa.ConsumoM3Dia([lote], new DateOnly(2026, 1, 1).AddDays(400));
        var em180 = Represa.ConsumoM3Dia([lote], new DateOnly(2026, 1, 1).AddDays(ServicoRepresa.DiasMaximosDeGanho));

        Assert.Equal(0.5, base0, 6);
        Assert.Equal(0.5 * 540 / 450, em90, 6);
        Assert.Equal(em180, em400, 6);
    }
}
