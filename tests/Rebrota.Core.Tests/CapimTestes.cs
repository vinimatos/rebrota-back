using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Tests;

public class CapimTestes
{
    private static readonly DateOnly Hoje = new(2026, 11, 17);
    private static readonly ServicoCapim Servico = new(Frases.Padrao);

    private static MedidaCapim M(int mes, int dia, AlturaCapim altura = AlturaCapim.Joelho) => new(dia, new DateOnly(2026, mes, dia), altura, false);

    [Fact]
    public void Lembrete_LoteEntrouSemMedidaDesdeEntaoEstaNaHora()
    {
        var l = Servico.Lembrete([M(9, 1)], new DateOnly(2026, 11, 10), Hoje)!;

        Assert.True(l.NaHora);
        Assert.Equal("O lote entrou aqui em 10 de novembro. Meça a altura do capim agora, de preferência sempre do mesmo ponto.", l.Frase);
    }

    [Fact]
    public void Lembrete_AQuinzeDiasDaUltimaMedidaPedeDeNovo()
    {
        var naHora = Servico.Lembrete([M(11, 2)], new DateOnly(2026, 10, 20), Hoje)!;
        var cedo = Servico.Lembrete([M(11, 3, AlturaCapim.Canela)], new DateOnly(2026, 10, 20), Hoje)!;

        Assert.True(naHora.NaHora);
        Assert.StartsWith("A última medida foi em 2 de novembro. Meça de novo", naHora.Frase);
        Assert.False(cedo.NaHora);
        Assert.Equal("Última medida: até a canela, em 3 de novembro. Próxima a partir de 18 de novembro.", cedo.Frase);
    }

    [Fact]
    public void Lembrete_SemLoteSoLembraAUltimaESemNadaENulo()
    {
        Assert.Null(Servico.Lembrete([], null, Hoje));
        var l = Servico.Lembrete([M(8, 1, AlturaCapim.Cintura)], null, Hoje)!;
        Assert.False(l.NaHora);
        Assert.Equal("Última medida: até a cintura, em 1 de agosto.", l.Frase);
    }

    [Fact]
    public void ValidarCorte_ErroPorCampo()
    {
        Assert.Empty(ServicoCapim.ValidarCorte(1.2m, Hoje, null, Hoje));
        var erros = ServicoCapim.ValidarCorte(25m, Hoje.AddDays(1), new string('a', 301), Hoje);
        Assert.Equal("O corte não pode ser depois de hoje.", erros["Data"]);
        Assert.StartsWith("Confira o peso", erros["Peso"]);
        Assert.StartsWith("A observação pode ter até 300", erros["Observacao"]);
        Assert.Equal("Informe o peso do capim cortado, em kg, ex.: 1,2.", ServicoCapim.ValidarCorte(null, Hoje, null, Hoje)["Peso"]);
    }

    [Fact]
    public void CapimMedido_PorTarefaEHectare_SoCortesRecentes()
    {
        var hoje = new DateOnly(2026, 11, 20);
        List<CorteCapim> cortes = [
            new(1, hoje.AddDays(-2), 1.0m, null, false),
            new(2, hoje.AddDays(-10), 1.4m, null, false),
            new(3, hoje.AddDays(-60), 5m, null, false), // velho: fora
        ];
        var m = ServicoCapim.Medido(cortes, hoje)!;
        Assert.Equal((2, 1.2m, 1.0m, 1.4m), (m.Cortes, m.MediaKgM2, m.MenorKgM2, m.MaiorKgM2));
        Assert.Null(ServicoCapim.Medido([cortes[2]], hoje));
        var frases = new ServicoCapim(Frases.Padrao).Frases(m, [], hoje);
        // 1,2 kg/m² x 4.356 m² = 5,2 t por tarefa; x 10.000 = 12 t por hectare
        Assert.Contains("5,2 toneladas de capim verde por tarefa (12 por hectare)", frases[0]);
        Assert.Contains("de 4,4 a 6,1 por tarefa", frases[0]);
        Assert.Contains("ainda não diz quantos dias", frases[1]);
    }

    [Fact]
    public void PorAltura_SoComTresCortesJuntoDaMedida()
    {
        var d = new DateOnly(2026, 10, 1);
        List<MedidaCapim> medidas = [new(1, d, AlturaCapim.Joelho, false), new(2, d.AddDays(20), AlturaCapim.Joelho, false),
            new(3, d.AddDays(40), AlturaCapim.Joelho, false), new(4, d.AddDays(50), AlturaCapim.Canela, false)];
        List<CorteCapim> cortes = [new(1, d.AddDays(1), 1.0m, null, false), new(2, d.AddDays(20), 1.2m, null, false),
            new(3, d.AddDays(42), 1.4m, null, false), new(4, d.AddDays(50), 0.4m, null, false), new(5, d.AddDays(30), 9m, null, false)];
        // Joelho: 3 pares (o corte do dia 30 não tem medida perto); canela: só 1, não aparece
        var a = Assert.Single(ServicoCapim.PorAltura(medidas, cortes));
        Assert.Equal((AlturaCapim.Joelho, 3, 1.2m), (a.Altura, a.Cortes, a.MediaKgM2));
        Assert.Contains("no joelho, cerca de 1,2 kg", new ServicoCapim(Frases.Padrao).Frases(null, [a], d)[0]);
    }
}
