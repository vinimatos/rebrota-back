using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Tests;

/// <summary>Avisos do mercado: só o preço dispara, a conta mudou de lado ou mudou muito, um por lote por semana.</summary>
public sealed class AvisosDoMercadoTestes
{
    private static readonly DateOnly Hoje = new(2026, 12, 8);
    private static readonly FrasesAvisosMercado T = Frases.Padrao.Mercado.Avisos;
    private static readonly ParametrosConfinamento P = ParametrosConfinamento.Padrao;
    private static readonly Guid Fazenda = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid Represa = Guid.Parse("22222222-0000-0000-0000-000000000001");
    private static readonly Guid Baixada = Guid.Parse("22222222-0000-0000-0000-000000000002");

    /// <summary>1.000 arrobas até a venda e R$ 300.000 de custo: empata em R$ 300 (de R$ 294 a R$ 306 é empate).</summary>
    private static ResultadoDoLote Conta(decimal? arroba, decimal arrobas = 1000m, decimal custo = 300000m) =>
        new([], FaseDoLote.Engorda, Hoje.AddDays(90), 90, 3, 20m, arrobas, custo, 0, 0, 0, custo / arrobas, arroba, OrigemGanho.Informado);

    private static LoteParaAviso Lote(decimal? arroba, Guid? id = null, string nome = "Represa") => new(id ?? Represa, nome, Conta(arroba));

    private static Dictionary<Guid, BaseDoLote> Base(decimal preco, DateOnly? avisado = null, Guid? id = null) =>
        new() { [id ?? Represa] = new(id ?? Represa, preco, avisado ?? Hoje.AddDays(-30), avisado) };

    [Fact]
    public void LoteSemBase_GanhaAPrimeira_SemAviso()
    {
        var rodada = ServicoAvisosDoMercado.Lotes([Lote(320m)], new Dictionary<Guid, BaseDoLote>(), Hoje, P);
        Assert.Empty(rodada.Avisos);
        Assert.Equal([(Represa, 320m)], rodada.Bases);
    }

    [Fact]
    public void LoteSemPreco_NaoEntra()
    {
        var rodada = ServicoAvisosDoMercado.Lotes([Lote(null)], Base(300m), Hoje, P);
        Assert.Empty(rodada.Avisos);
        Assert.Empty(rodada.Bases);
    }

    [Fact]
    public void MudancaPequena_NoMesmoLado_NaoAvisa()
    {
        // De R$ 318 para R$ 320: R$ 2.000 a mais, menos de 5% do custo (R$ 15.000)
        Assert.Empty(ServicoAvisosDoMercado.Lotes([Lote(320m)], Base(318m), Hoje, P).Avisos);
    }

    [Theory]
    [InlineData(300, 320, MotivoAvisoDoLote.PassouALucro)]
    [InlineData(320, 300, MotivoAvisoDoLote.PassouAEmpatar)]
    [InlineData(300, 290, MotivoAvisoDoLote.PassouAPrejuizo)]
    public void ContaMudouDeLado_Avisa(int antes, int agora, MotivoAvisoDoLote motivo)
    {
        var aviso = Assert.Single(ServicoAvisosDoMercado.Lotes([Lote(agora)], Base(antes), Hoje, P).Avisos);
        Assert.Equal(motivo, aviso.Motivo);
        Assert.Equal((agora - antes) * 1000m, aviso.Diferenca);
    }

    [Fact]
    public void MudancaGrande_NoMesmoLado_AvisaSubiuOuCaiu()
    {
        // Lucro antes e depois: de R$ 335 para R$ 320 são R$ 15.000 a menos (5% do custo)
        var caiu = Assert.Single(ServicoAvisosDoMercado.Lotes([Lote(320m)], Base(335m), Hoje, P).Avisos);
        Assert.Equal((MotivoAvisoDoLote.Caiu, -15000m), (caiu.Motivo, caiu.Diferenca));

        var subiu = Assert.Single(ServicoAvisosDoMercado.Lotes([Lote(340m)], Base(320m), Hoje, P).Avisos);
        Assert.Equal(MotivoAvisoDoLote.Subiu, subiu.Motivo);

        // O limite é parâmetro: com 10%, os mesmos R$ 15.000 não avisam
        Assert.Empty(ServicoAvisosDoMercado.Lotes([Lote(320m)], Base(335m), Hoje, P.Com(("aviso_mercado_mudanca_pct", 10m))).Avisos);
    }

    [Fact]
    public void SoOPrecoDispara_AContaDeAntesUsaOMesmoLote()
    {
        // A mesma arroba de antes, mesmo com o lote em prejuízo: nada mudou no mercado, nada a avisar
        var lote = new LoteParaAviso(Represa, "Represa", Conta(280m, custo: 320000m));
        Assert.Empty(ServicoAvisosDoMercado.Lotes([lote], Base(280m), Hoje, P).Avisos);
    }

    [Fact]
    public void UmAvisoPorLoteACadaSemana()
    {
        Assert.Empty(ServicoAvisosDoMercado.Lotes([Lote(320m)], Base(300m, avisado: Hoje.AddDays(-6)), Hoje, P).Avisos);
        Assert.Single(ServicoAvisosDoMercado.Lotes([Lote(320m)], Base(300m, avisado: Hoje.AddDays(-7)), Hoje, P).Avisos);
        Assert.Empty(ServicoAvisosDoMercado.Lotes([Lote(320m)], Base(300m, avisado: Hoje.AddDays(-7)), Hoje,
            P.Com(("aviso_mercado_dias", 14m))).Avisos);
    }

    [Fact]
    public void Texto_UmLote_ComOLinkDaConta()
    {
        var avisos = ServicoAvisosDoMercado.Lotes([Lote(320m)], Base(300m), Hoje, P).Avisos;
        var texto = ServicoAvisosDoMercado.TextoDosLotes(avisos, Fazenda, T)!;
        Assert.Equal("O lote Represa passou a dar lucro", texto.Titulo);
        Assert.Equal("A arroba foi de R$ 300,00 para R$ 320,00. Na conta do lote até a venda, são R$ 20.000 a mais.", texto.Texto);
        Assert.Equal($"/lote/{Represa}#conta", texto.Link);

        var caiu = ServicoAvisosDoMercado.TextoDosLotes(ServicoAvisosDoMercado.Lotes([Lote(320m)], Base(335m), Hoje, P).Avisos, Fazenda, T)!;
        Assert.Equal("A arroba caiu: o lote Represa vai dar menos", caiu.Titulo);
        Assert.Contains("R$ 15.000 a menos", caiu.Texto);
    }

    [Fact]
    public void Texto_VariosLotes_UmAvisoSoComOsNomes()
    {
        var bases = new Dictionary<Guid, BaseDoLote>(Base(300m)) { [Baixada] = new(Baixada, 300m, Hoje.AddDays(-30), null) };
        var avisos = ServicoAvisosDoMercado.Lotes([Lote(320m), Lote(320m, Baixada, "Baixada")], bases, Hoje, P).Avisos;
        var texto = ServicoAvisosDoMercado.TextoDosLotes(avisos, Fazenda, T)!;
        Assert.Equal("O preço da arroba mudou a conta de 2 lotes", texto.Titulo);
        Assert.Contains("Represa e Baixada", texto.Texto);
        Assert.Equal($"/fazenda/{Fazenda}/mercado", texto.Link);
        Assert.Null(ServicoAvisosDoMercado.TextoDosLotes([], Fazenda, T));
    }

    private static TrocaDoMagro Troca(decimal arrobas) =>
        new(arrobas, new Cotacao(1, null, CategoriaCotacao.BoiMagro, UnidadeCotacao.Cabeca, 375m, "Feira de Santana", "feira de santana", "BA",
            Hoje.AddDays(-2), arrobas * 300m, OrigemCotacao.Manual, "Cooperfeira", null, null, DateTimeOffset.UnixEpoch), 300m);

    private static MesDoPreco Gordo(int ano, int mes, decimal media) => new(ano, mes, media, media, media, 10);

    [Fact]
    public void Troca_MaisEmContaQueAMedia_Avisa()
    {
        // Três meses com 10 arrobas de boi gordo por boi magro; hoje 9,5 (5% a menos)
        (int, int, decimal)[] magros = [(2026, 9, 3000m), (2026, 10, 3100m), (2026, 11, 3200m), (2026, 12, 2000m)];
        MesDoPreco[] gordos = [Gordo(2026, 9, 300m), Gordo(2026, 10, 310m), Gordo(2026, 11, 320m), Gordo(2026, 12, 320m)];
        var aviso = ServicoAvisosDoMercado.Troca(Troca(9.5m), magros, gordos, Hoje)!;
        // O mês de hoje (2.000 ÷ 320) fica fora da média
        Assert.Equal((9.5m, 10m, 3), (aviso.Arrobas, aviso.Media, aviso.Meses));
        var texto = ServicoAvisosDoMercado.TextoDaTroca(aviso, Fazenda, T);
        Assert.Equal("Hoje um boi magro sai por 9,5 arrobas de boi gordo. Na média de 3 meses, foram 10.", texto.Texto);
        Assert.Equal($"/fazenda/{Fazenda}/mercado#boi-magro", texto.Link);

        // Pouco abaixo da média, não avisa
        Assert.Null(ServicoAvisosDoMercado.Troca(Troca(9.6m), magros, gordos, Hoje));
    }

    [Fact]
    public void Troca_ComMenosDeTresMeses_OuSemOMagro_NaoAvisa()
    {
        (int, int, decimal)[] magros = [(2026, 10, 3100m), (2026, 11, 3200m)];
        MesDoPreco[] gordos = [Gordo(2026, 9, 300m), Gordo(2026, 10, 310m), Gordo(2026, 11, 320m)];
        Assert.Null(ServicoAvisosDoMercado.Troca(Troca(8m), magros, gordos, Hoje));
        Assert.Null(ServicoAvisosDoMercado.Troca(null, magros, gordos, Hoje));
        // Mês do magro sem o gordo não conta
        Assert.Null(ServicoAvisosDoMercado.Troca(Troca(8m), [.. magros, (2026, 8, 3000m)], gordos, Hoje));
    }

    [Fact]
    public void Chaves_SaoDeCadaPessoa()
    {
        var ana = Guid.NewGuid();
        var beto = Guid.NewGuid();
        Assert.NotEqual(ServicoAvisosDoMercado.ChaveDoLote(ana, Represa, Hoje), ServicoAvisosDoMercado.ChaveDoLote(beto, Represa, Hoje));
        Assert.Equal(ServicoAvisosDoMercado.ChaveDaTroca(ana, Hoje), ServicoAvisosDoMercado.ChaveDaTroca(ana, Hoje.AddDays(10)));
        Assert.NotEqual(ServicoAvisosDoMercado.ChaveDaTroca(ana, Hoje), ServicoAvisosDoMercado.ChaveDaTroca(ana, Hoje.AddDays(30)));
    }

    [Fact]
    public void Frases_TodasPreenchidas()
    {
        foreach (var propriedade in typeof(FrasesAvisosMercado).GetProperties())
            Assert.False(string.IsNullOrWhiteSpace((string?)propriedade.GetValue(T)), $"Falta a frase mercado.avisos.{propriedade.Name}.");
    }
}
