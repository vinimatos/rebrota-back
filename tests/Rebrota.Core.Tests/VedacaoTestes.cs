using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Tests;

/// <summary>Vedação de pasto: validação, o cartão (prazo, comida pelo satélite, época) e o ponto de atenção.</summary>
public sealed class VedacaoTestes
{
    private static readonly ServicoVedacao Servico = new(Frases.Padrao);
    private static readonly Guid Area = Guid.NewGuid();

    private static Vedacao Aberta(DateOnly desde, int? dias = null) => new(1, Area, "Pasto de Cima", desde, dias, null, false);

    /// <summary>Dois anos de fotos a cada 10 dias, variando de 0,2 a 0,8; <paramref name="comida"/> troca o valor perto de um dia.</summary>
    private static List<LeituraPonto> Historico(DateOnly ate, params (DateOnly Dia, double Valor)[] comida)
    {
        var lista = new List<LeituraPonto>();
        for (var d = ate.AddDays(-730); d <= ate; d = d.AddDays(10))
        {
            var valor = comida.FirstOrDefault(c => Math.Abs(c.Dia.DayNumber - d.DayNumber) < 5) is { Dia.Year: > 1 } achou
                ? achou.Valor : 0.2 + 0.6 * ((d.DayNumber / 10) % 7) / 6.0;
            lista.Add(new LeituraPonto(d, valor, valor / 2));
        }
        return lista;
    }

    [Fact]
    public void Validar_DataDiasLoteEJaVedada()
    {
        var hoje = new DateOnly(2026, 3, 10);
        Assert.Empty(Servico.Validar(hoje, "60", false, false, hoje, out var dias));
        Assert.Equal(60, dias);
        Assert.Empty(Servico.Validar(hoje, " ", false, false, hoje, out dias));
        Assert.Null(dias);
        Assert.Contains("Desde", Servico.Validar(null, null, false, false, hoje, out _).Keys);
        Assert.Contains("Desde", Servico.Validar(hoje.AddDays(1), null, false, false, hoje, out _).Keys);
        Assert.Contains("Dias", Servico.Validar(hoje, "0", false, false, hoje, out _).Keys);
        Assert.Contains("Dias", Servico.Validar(hoje, "2,5", false, false, hoje, out _).Keys);
        Assert.Equal(Frases.Padrao.Vedacao.ComGado, Servico.Validar(hoje, null, false, true, hoje, out _)[""]);
        Assert.Equal(Frases.Padrao.Vedacao.JaVedado, Servico.Validar(hoje, null, true, true, hoje, out _)[""]);
    }

    [Fact]
    public void Cartao_SemVedacao_DicaSoNoFimDaEpocaDasChuvas()
    {
        Assert.Equal(Frases.Padrao.Vedacao.Epoca, Servico.Cartao([], [], EpocaDasChuvas.DoSertao, new DateOnly(2026, 3, 10)).Epoca);
        Assert.Null(Servico.Cartao([], [], EpocaDasChuvas.DoSertao, new DateOnly(2026, 6, 10)).Epoca);
        Assert.Null(Servico.Cartao([], [], EpocaDasChuvas.DoSertao, new DateOnly(2026, 12, 10)).Epoca);
        // Com a chuva espalhada pelo ano e os meses mais secos de agosto a outubro, a dica vem de maio a julho
        var espalhada = EpocaDasChuvas.DoSertao with { Origem = OrigemDaEpoca.Espalhada, SecaInicio = 8, SecaMeses = 3 };
        Assert.Equal(Frases.Padrao.Vedacao.EpocaEspalhada, Servico.Cartao([], [], espalhada, new DateOnly(2026, 6, 10)).Epoca);
        Assert.Null(Servico.Cartao([], [], espalhada, new DateOnly(2026, 3, 10)).Epoca);
    }

    [Fact]
    public void Cartao_Aberta_DiasPrazoENoPonto()
    {
        var hoje = new DateOnly(2026, 4, 14);
        var c = Servico.Cartao([Aberta(new DateOnly(2026, 3, 5), 60)], [], EpocaDasChuvas.DoSertao, hoje);
        Assert.False(c.NoPonto);
        Assert.Equal("Vedado desde 5 de março, há 40 dias.", c.Frases[0]);
        Assert.Equal("Você pensou em deixar 60 dias: fica no ponto em 4 de maio.", c.Frases[1]);
        Assert.Equal(Frases.Padrao.Vedacao.SemHistorico, c.Frases[2]);

        var depois = Servico.Cartao([Aberta(new DateOnly(2026, 3, 5), 60)], [], EpocaDasChuvas.DoSertao, new DateOnly(2026, 5, 4));
        Assert.True(depois.NoPonto);
        Assert.Equal("O prazo que você pensou terminou em 4 de maio.", depois.Frases[1]);
        Assert.Equal(Frases.Padrao.Vedacao.VedadoHoje, Servico.Cartao([Aberta(hoje)], [], EpocaDasChuvas.DoSertao, hoje).Frases[0]);
    }

    [Fact]
    public void Cartao_Anteriores_ComPrazoEQuemLiberou()
    {
        var hoje = new DateOnly(2026, 11, 21);
        var c = Servico.Cartao([new Vedacao(2, Area, "Pasto", new DateOnly(2026, 3, 5), null, new DateOnly(2026, 6, 3), true),
            new Vedacao(1, Area, "Pasto", new DateOnly(2025, 3, 1), 60, new DateOnly(2025, 5, 1), false)], [], EpocaDasChuvas.DoSertao, hoje);
        Assert.Null(c.Aberta);
        Assert.Equal(["Vedado de 5 de março a 3 de junho (90 dias), até um lote entrar.", "Vedado de 1 de março de 2025 a 1 de maio de 2025 (61 dias)."],
            c.Anteriores);
    }

    [Fact]
    public void Comida_SubiuParecidaCaiu_PelaFotoDeQuandoVedou()
    {
        var desde = new DateOnly(2026, 3, 5);
        var hoje = new DateOnly(2026, 4, 30);
        var v = Aberta(desde);
        // A última foto antes de hoje é a de 26 de abril (a série anda de 10 em 10 dias a partir de hoje − 730)
        string Frase(double inicio, double agora) =>
            Servico.FraseComida(v, Historico(hoje, (desde, inicio), (new DateOnly(2026, 4, 28), agora)), hoje);
        Assert.StartsWith("Pela foto do satélite de", Frase(0.3, 0.7));
        Assert.Contains("há mais comida", Frase(0.3, 0.7));
        Assert.Contains("parecida", Frase(0.5, 0.51));
        Assert.Contains("há menos comida", Frase(0.7, 0.3));
    }

    [Fact]
    public void Comida_SemFotoDepoisDaVedacao_OuSemHistorico()
    {
        var desde = new DateOnly(2026, 4, 25);
        var hoje = new DateOnly(2026, 4, 30);
        Assert.Equal(Frases.Padrao.Vedacao.SemFoto, Servico.FraseComida(Aberta(desde), Historico(hoje), hoje));
        Assert.Equal(Frases.Padrao.Vedacao.SemHistorico, Servico.FraseComida(Aberta(desde), Historico(hoje).TakeLast(10).ToList(), hoje));
    }

    [Fact]
    public void Pontos_SoAbertaComPrazoVencido()
    {
        var hoje = new DateOnly(2026, 5, 10);
        var pontos = Servico.Pontos([Aberta(new DateOnly(2026, 3, 5), 60), Aberta(new DateOnly(2026, 4, 1), 60), Aberta(new DateOnly(2026, 3, 1))], hoje);
        var p = Assert.Single(pontos);
        Assert.Equal((RecursoAtencao.Vedacao, Area, "Pasto de Cima", "O prazo de vedação que você pensou terminou em 4 de maio."),
            (p.Recurso, p.AreaId, p.Onde, p.OQueVimos));
    }
}
