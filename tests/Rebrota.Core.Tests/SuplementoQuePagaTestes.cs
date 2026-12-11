using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Tests;

/// <summary>
/// "O suplemento se paga?". O exemplo é o do produtor: bezerro de 180 kg, proteico energético a R$ 2,80 o kg, a 0,3% ou
/// a 0,5% do peso, e a arroba do boi gordo a R$ 410.
/// </summary>
public class SuplementoQuePagaTestes
{
    private static readonly ServicoSuplementoQuePaga Servico = new(Frases.Padrao, new ConfiguracaoGado());

    private static ProjecaoSuplemento Exemplo(decimal? arroba = 410m, decimal? com = null, decimal? sal = null) =>
        Servico.Calcular(new EntradaSuplemento(180m, 2.80m, 0.3m, 0.5m, arroba, com, sal));

    [Fact]
    public void CustoPorDiaEPorMes()
    {
        var p = Exemplo();

        // 0,3% de 180 kg = 540 g × R$ 2,80 = R$ 1,51 por dia, uns R$ 45 por mês; 0,5% = 900 g, R$ 2,52 e R$ 76
        Assert.Equal((0.54m, 1.51m), (p.Dose.KgDia, p.Dose.CustoDia));
        Assert.Equal("R$ 1,51 por dia por animal", Servico.CustoDia(p.Dose));
        Assert.Equal("cerca de R$ 45 por mês", Servico.CustoMes(p.Dose));
        Assert.Equal((0.9m, 2.52m), (p.Outra!.KgDia, p.Outra.CustoDia));
        Assert.Equal("cerca de R$ 76 por mês", Servico.CustoMes(p.Outra));
    }

    [Fact]
    public void CustoDeCadaArrobaGanha_ComoNaTabela()
    {
        var p = Exemplo();

        // 0,3%: 250 g → R$ 181; 350 g → R$ 130; 450 g → R$ 101. 0,5%: 450 g → R$ 168; 550 g → R$ 137; 650 g → R$ 116
        var porGanho = p.Tabela.ToDictionary(l => l.GanhoDia);
        Assert.Equal((181m, 130m, 101m), (Math.Round(porGanho[0.25m].CustoArroba), Math.Round(porGanho[0.35m].CustoArroba), Math.Round(porGanho[0.45m].CustoArroba)));
        Assert.Equal((168m, 137m, 116m), (Math.Round(porGanho[0.45m].CustoArrobaOutra!.Value), Math.Round(porGanho[0.55m].CustoArrobaOutra!.Value),
            Math.Round(porGanho[0.65m].CustoArrobaOutra!.Value)));
    }

    [Fact]
    public void GanhoQuePaga_PelaArroba()
    {
        var p = Exemplo();

        // O kg vivo a R$ 410 ÷ 30 = R$ 13,67: R$ 1,51 ÷ 13,67 = uns 110 g a mais por dia
        Assert.Equal("Se paga com 110 g a mais de ganho por dia", Servico.SePagaCom(p.Dose));
        // Subir para 0,5%: R$ 1,01 a mais por dia, uns 75 g a mais
        Assert.Equal("Subir para 0,5% custa R$ 1,01 a mais por dia e se paga com 75 g a mais de ganho.", Servico.Comparacao(p));
    }

    [Fact]
    public void SemArroba_SoOCusto()
    {
        var p = Exemplo(arroba: null);

        Assert.Null(p.Dose.GanhoQuePaga);
        Assert.Null(Servico.SePagaCom(p.Dose));
        Assert.Null(Servico.Comparacao(p));
        Assert.Equal("R$ 1,51 por animal por dia (R$ 45 por mês)", Servico.NoLote(p.Dose));
    }

    [Theory]
    [InlineData(0.45, 0.30, true, "Dá 150 g a mais por dia: sobram R$ 16 por animal por mês.")]
    [InlineData(0.35, 0.30, false, "Dá 50 g a mais por dia: faltam R$ 25 por animal por mês para pagar.")]
    public void ComOsDoisGanhos_DizSeSePaga(double com, double sal, bool sePaga, string frase)
    {
        var p = Exemplo(com: (decimal)com, sal: (decimal)sal);

        Assert.Equal(sePaga, p.SePaga);
        Assert.Equal(frase, Servico.Veredito(p));
    }

    [Fact]
    public void GanhoDoProdutor_EntraNaTabelaMarcado()
    {
        var p = Exemplo(com: 0.4m);

        Assert.Contains(p.Tabela, l => l is { GanhoDia: 0.4m, DoProdutor: true });
        Assert.Equal("Cada arroba ganha sai a R$ 113 de suplemento.", Servico.CustoArroba(p));
    }

    [Fact]
    public void Baixar_AOutraDoseCustaMenos()
    {
        var p = Servico.Calcular(new EntradaSuplemento(180m, 2.80m, 0.5m, 0.3m, 410m));

        Assert.StartsWith("Baixar para 0,3% economiza R$ 1,01 por dia", Servico.Comparacao(p));
    }

    [Fact]
    public void Validar_CamposCertos()
    {
        Assert.Empty(Servico.Validar(2.8m, 180, 0.3m, 0.5m, 410, 0.45m, 0.3m));
        Assert.Equal(["Preco", "Peso", "Pct", "OutraPct", "Arroba", "GanhoCom", "GanhoSal"],
            Servico.Validar(0, 10, 5, 9, -1, 4, -1).Keys);
        Assert.Empty(Servico.Validar(2.8m, 180, 0.3m, null, null, null, null));
    }
}
