using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Tests;

/// <summary>Calendário da seca: datas pela chuva da fazenda (mês em que a chuva pega e o que mais chove), épocas comuns sem dado, situação e "é agora".</summary>
public sealed class CalendarioTestes
{
    private static readonly ServicoCalendario Servico = new(Frases.Padrao);
    private static readonly SituacaoDaFazenda Fazenda = new(2, 1, 3, 1);

    private static EtapaNaTela Etapa(CalendarioSeca c, EtapaCalendario etapa) => c.Etapas.Single(e => e.Etapa == etapa);

    /// <summary>Anos de chuva de 2020 até <paramref name="ate"/>: a chuva pega no começo de novembro, espalhada até abril, e fevereiro é o mês mais chuvoso.</summary>
    private static List<ChuvaDia> Chuva(DateOnly ate)
    {
        var lista = new List<ChuvaDia>();
        for (var d = new DateOnly(2020, 1, 1); d <= ate; d = d.AddDays(1))
        {
            var mm = d.Month switch
            {
                11 when d.Day is >= 3 and <= 5 => 8,
                11 or 12 or 1 or 3 or 4 when d.Day % 5 == 0 => 6,
                2 when d.Day % 2 == 0 => 10,
                _ => 0,
            };
            lista.Add(new(d, mm));
        }
        return lista;
    }

    [Fact]
    public void MesQueMaisChove_PrecisaDeDoisAnosDeCadaMes()
    {
        Assert.Equal(2, ServicoCalendario.MesQueMaisChove(Chuva(new DateOnly(2026, 11, 21))));
        Assert.Null(ServicoCalendario.MesQueMaisChove(Chuva(new DateOnly(2020, 12, 31))));
        Assert.Null(ServicoCalendario.MesQueMaisChove([]));
    }

    [Fact]
    public void Montar_ComAChuvaDaFazenda_DatasEAgora()
    {
        var hoje = new DateOnly(2026, 10, 15);
        var c = Servico.Montar(Chuva(hoje), Fazenda, hoje);

        Assert.Equal("Pela chuva da sua fazenda, a chuva costuma pegar em novembro e o mês que mais chove é fevereiro.", c.Origem);
        Assert.Equal([EtapaCalendario.Palma, EtapaCalendario.Plantio, EtapaCalendario.Ureia, EtapaCalendario.Silagem, EtapaCalendario.Vedar,
                EtapaCalendario.Conta, EtapaCalendario.Seca, EtapaCalendario.Vacinas],
            c.Etapas.Select(e => e.Etapa));
        Assert.Equal("Outubro, um mês antes de a chuva costumar pegar", c.Etapas[0].Quando);
        Assert.Equal("Novembro, quando a chuva costuma pegar", c.Etapas[1].Quando);
        Assert.Equal("Fevereiro, o mês que mais chove na fazenda", Etapa(c, EtapaCalendario.Silagem).Quando);
        Assert.Equal([EtapaCalendario.Palma], c.Etapas.Where(e => e.Agora).Select(e => e.Etapa));
        Assert.Equal("Palmais lançados no campo: 2.", c.Etapas[0].Situacao);
        Assert.Equal("Pastos vedados agora: 1.", Etapa(c, EtapaCalendario.Vedar).Situacao);
        Assert.Equal("Lotes sem nota do corpo há mais de 30 dias: 1.", Etapa(c, EtapaCalendario.Seca).Situacao);
    }

    [Fact]
    public void Montar_SemChuva_EpocasComunsDoSertao()
    {
        var c = Servico.Montar([], new SituacaoDaFazenda(0, 0, 0, 0), new DateOnly(2026, 3, 10));
        Assert.Equal(Frases.Padrao.Calendario.SemChuva, c.Origem);
        Assert.Equal(Frases.Padrao.Calendario.PalmaQuandoGeral, c.Etapas[0].Quando);
        // Março: silagem (janeiro a março) e vedar (fevereiro a abril)
        Assert.Equal([EtapaCalendario.Silagem, EtapaCalendario.Vedar], c.Etapas.Where(e => e.Agora).Select(e => e.Etapa));
        Assert.Equal(Frases.Padrao.Calendario.PalmaNenhum, c.Etapas[0].Situacao);
        Assert.Null(Etapa(c, EtapaCalendario.Seca).Situacao);
    }

    [Fact]
    public void Montar_MaioEJunho_ContaESeca()
    {
        Assert.Equal([EtapaCalendario.Conta, EtapaCalendario.Seca],
            Servico.Montar([], Fazenda, new DateOnly(2026, 5, 2)).Etapas.Where(e => e.Agora).Select(e => e.Etapa));
        // Fim de setembro, sem chuva da fazenda: ainda é seca e já é época de preparar a palma (setembro e outubro)
        Assert.Equal([EtapaCalendario.Palma, EtapaCalendario.Seca],
            Servico.Montar([], Fazenda, new DateOnly(2026, 9, 30)).Etapas.Where(e => e.Agora).Select(e => e.Etapa));
        Assert.Equal(Frases.Padrao.Calendario.SecaEmDia,
            Etapa(Servico.Montar([], new SituacaoDaFazenda(0, 0, 2, 0), new DateOnly(2026, 6, 1)), EtapaCalendario.Seca).Situacao);
    }

    [Fact]
    public void Ureia_SoNaSeca_EhAgoraQuandoAChuvaCostumaPegar()
    {
        var hoje = new DateOnly(2026, 11, 10);
        var c = Servico.Montar(Chuva(hoje), Fazenda, hoje);

        var ureia = Etapa(c, EtapaCalendario.Ureia);
        Assert.Equal("Suspender quando a chuva pegar, em geral em novembro", ureia.Quando);
        Assert.Contains("a Embrapa orienta suspender quando as chuvas chegam", ureia.Texto);
        Assert.Null(ureia.Situacao);
        Assert.Equal([EtapaCalendario.Plantio, EtapaCalendario.Ureia], c.Etapas.Where(e => e.Agora).Select(e => e.Etapa));
        // Sem anos de chuva da fazenda: a chegada das chuvas comum no sertão (outubro a dezembro)
        var geral = Etapa(Servico.Montar([], Fazenda, new DateOnly(2026, 12, 1)), EtapaCalendario.Ureia);
        Assert.Equal((Frases.Padrao.Calendario.UreiaQuandoGeral, true), (geral.Quando, geral.Agora));
        Assert.False(Etapa(Servico.Montar([], Fazenda, new DateOnly(2026, 6, 1)), EtapaCalendario.Ureia).Agora);
    }

    [Fact]
    public void Vacinas_LotesDeGadoSemVacinaNoAno_EhAgoraComOsNomes()
    {
        var hoje = new DateOnly(2026, 11, 10);
        var (vacas, bois, cabras, novilhas) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        EventoSaude Ev(Guid lote, TipoSaude tipo, DateOnly data) => new(1, lote, "", tipo, data, "Polivalente", null, null, null, null, null);
        var sem = ServicoCalendario.LotesSemVacina(
            [(vacas, "Vacas", CategoriaLote.Vaca), (bois, "Bois", CategoriaLote.Boi), (cabras, "Cabras", CategoriaLote.Cabra), (novilhas, "Novilhas", CategoriaLote.Novilha)],
            [Ev(vacas, TipoSaude.Vacina, hoje.AddDays(-200)), Ev(bois, TipoSaude.Vacina, hoje.AddDays(-400)), Ev(novilhas, TipoSaude.Vermifugo, hoje.AddDays(-10))],
            hoje);
        // Cabras ficam fora (o texto das vacinas é do gado); vermífugo não conta como vacina
        Assert.Equal(["Bois", "Novilhas"], sem);

        var etapa = Servico.Montar([], new SituacaoDaFazenda(0, 0, 4, 0, sem), hoje).Etapas[^1];
        Assert.Equal(EtapaCalendario.Vacinas, etapa.Etapa);
        Assert.True(etapa.Agora);
        Assert.Contains("Bois, Novilhas", etapa.Situacao);
        Assert.Contains(etapa.Itens!, i => i.StartsWith("Brucelose: obrigatória nas bezerras de 3 a 8 meses", StringComparison.Ordinal));

        var emDia = Servico.Montar([], new SituacaoDaFazenda(0, 0, 1, 0, []), hoje).Etapas[^1];
        Assert.False(emDia.Agora);
        Assert.Equal(Frases.Padrao.Calendario.VacinasEmDia, emDia.Situacao);
        Assert.Null(Servico.Montar([], new SituacaoDaFazenda(0, 0, 0, 0), hoje).Etapas[^1].Situacao);
    }
}
