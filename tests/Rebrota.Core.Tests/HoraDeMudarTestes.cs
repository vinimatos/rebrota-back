using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Tests;

public class HoraDeMudarTestes
{
    private static readonly DateOnly Hoje = new(2026, 11, 17);
    private static readonly ServicoHoraDeMudar Servico = new(Frases.Padrao);

    /// <summary>
    /// Histórico de 2019 a 2024 entre seco (verde 0,2; capim seco 0,05) e cheio (0,7; 0,20); duas saídas em 2025
    /// com o pasto baixo; e o lote atual, desde 20/10/2026, com o pasto caindo a cada foto.
    /// </summary>
    private static List<LeituraPonto> Leituras(params (int Mes, int Dia, double Ndvi, double Ndti)[] agora)
    {
        var lista = new List<LeituraPonto>();
        for (var i = 0; i < 60; i++)
        {
            var cheio = i % 2 == 0;
            lista.Add(new(new DateOnly(2019, 1, 10).AddDays(35 * i), cheio ? 0.7 : 0.2, cheio ? 0.20 : 0.05));
        }
        lista.Add(new(new DateOnly(2025, 8, 14), 0.33, 0.09));
        lista.Add(new(new DateOnly(2025, 10, 24), 0.30, 0.085));
        lista.AddRange(agora.Select(a => new LeituraPonto(new DateOnly(2026, a.Mes, a.Dia), a.Ndvi, a.Ndti)));
        return lista;
    }

    private static readonly (int, int, double, double)[] Caindo = [(10, 22, 0.62, 0.18), (11, 1, 0.58, 0.17), (11, 8, 0.55, 0.16), (11, 14, 0.52, 0.155)];

    private static readonly SaidaDoPasto[] DuasContadas =
        [new(new SaidaInformada(new DateOnly(2025, 8, 1), ParteDoMes.Meio).Dia, true), new(new SaidaInformada(new DateOnly(2025, 10, 1), ParteDoMes.Fim).Dia, true)];

    private static LoteNoPasto Lote(decimal? ganho = null) => new(Guid.NewGuid(), "Garrotes", 40, new DateOnly(2026, 10, 20), 312m, ganho);

    [Fact]
    public void Calcular_ComDuasSaidasEPastoCaindoDaUmaFaixaDeDatas()
    {
        var hora = Servico.Calcular(Leituras(Caindo), DuasContadas, [Lote()], Hoje);

        Assert.Equal(ResultadoHoraDeMudar.Previsao, hora.Resultado);
        Assert.True(hora.De >= Hoje && hora.Ate >= hora.De);
        Assert.Equal(2, hora.SaidasUsadas);
        Assert.True(hora.Aproximada);
        Assert.StartsWith("No ritmo de agora, a comida deste pasto", hora.Frases[0]);
        Assert.Equal("Estimativa a partir de 2 vezes em que o gado saiu daqui, algumas com data aproximada. Fica mais certa a cada troca de pasto. Confira no campo.", hora.Frases[1]);
        Assert.StartsWith("entre ", Servico.Faixa(hora, Hoje));
    }

    [Fact]
    public void Calcular_ComGanhoDePesoADataMaisCedoVemAntes()
    {
        var sem = Servico.Calcular(Leituras(Caindo), DuasContadas, [Lote()], Hoje);
        var com = Servico.Calcular(Leituras(Caindo), DuasContadas, [Lote(ganho: 1.5m)], Hoje);

        Assert.True(com.De < sem.De);
        Assert.Equal(sem.Ate, com.Ate);
        Assert.EndsWith("Conta também o gado ganhando peso, que come mais a cada dia.", com.Frases[0]);
    }

    [Fact]
    public void Calcular_SemSaidasOuComUmaSoESemDado()
    {
        var nenhuma = Servico.Calcular(Leituras(Caindo), [], [Lote()], Hoje);
        var uma = Servico.Calcular(Leituras(Caindo), [DuasContadas[0]], [Lote()], Hoje);

        Assert.Equal(ResultadoHoraDeMudar.SemSaidas, nenhuma.Resultado);
        Assert.Null(nenhuma.De);
        Assert.StartsWith("Sem dado por enquanto. Para avisar a hora de mudar", nenhuma.Frases[0]);
        Assert.StartsWith("Sem dado por enquanto: o app conhece só uma vez", uma.Frases[0]);
    }

    [Fact]
    public void Calcular_SaidaExataUsaAFotoDeAntesDaSaida()
    {
        // Saídas do histórico do app: 16/8 e 26/10 de 2025, com as fotos de 14/8 e 24/10 antes delas
        SaidaDoPasto[] exatas = [new(new DateOnly(2025, 8, 16), false), new(new DateOnly(2025, 10, 26), false)];

        var hora = Servico.Calcular(Leituras(Caindo), exatas, [Lote()], Hoje);

        Assert.Equal(ResultadoHoraDeMudar.Previsao, hora.Resultado);
        Assert.False(hora.Aproximada);
        Assert.StartsWith("Estimativa a partir de 2 vezes em que o gado saiu daqui. Fica", hora.Frases[1]);
    }

    [Fact]
    public void Calcular_SaidasSemFotoPertoESemDado()
    {
        SaidaDoPasto[] semFoto = [new(new DateOnly(2026, 3, 15), true), new(new DateOnly(2026, 5, 15), true)];

        Assert.Equal(ResultadoHoraDeMudar.SaidasSemFoto, Servico.Calcular(Leituras(Caindo), semFoto, [Lote()], Hoje).Resultado);
    }

    [Fact]
    public void Calcular_PastoParadoNaoTemData()
    {
        var parado = Servico.Calcular(Leituras((10, 22, 0.6, 0.17), (11, 1, 0.6, 0.17), (11, 8, 0.61, 0.17), (11, 14, 0.6, 0.17)), DuasContadas, [Lote()], Hoje);

        Assert.Equal(ResultadoHoraDeMudar.NaoEstaCaindo, parado.Resultado);
        Assert.Null(parado.De);
    }

    [Fact]
    public void Calcular_PastoJaBaixoEstaNoPonto()
    {
        var baixo = Servico.Calcular(Leituras((10, 22, 0.34, 0.095), (11, 1, 0.32, 0.09), (11, 8, 0.31, 0.088), (11, 14, 0.30, 0.085)), DuasContadas, [Lote()], Hoje);

        Assert.Equal(ResultadoHoraDeMudar.JaNoPonto, baixo.Resultado);
        Assert.StartsWith("A comida deste pasto já está no ponto", baixo.Frases[0]);
    }

    [Fact]
    public void Calcular_PoucasFotosDesdeQueOLoteEntrou()
    {
        var pouca = Servico.Calcular(Leituras((11, 14, 0.52, 0.155)), DuasContadas, [Lote()], Hoje);

        Assert.Equal(ResultadoHoraDeMudar.PoucasFotos, pouca.Resultado);
    }

    [Fact]
    public void ValidarSaidas_FuturaAntesDasFotosERepetida()
    {
        var erros = ServicoHoraDeMudar.ValidarSaidas(
        [
            new SaidaInformada(new DateOnly(2026, 11, 1), ParteDoMes.Fim),
            new SaidaInformada(new DateOnly(2017, 5, 1), ParteDoMes.Meio),
            new SaidaInformada(new DateOnly(2025, 8, 1), ParteDoMes.Meio),
            new SaidaInformada(new DateOnly(2025, 8, 1), ParteDoMes.Meio),
            null,
        ], Hoje);

        Assert.StartsWith("Essa data ainda não chegou", erros[0]);
        Assert.StartsWith("As fotos do satélite começam em 2018", erros[1]);
        Assert.False(erros.ContainsKey(2));
        Assert.Equal("Essa vez já foi contada acima.", erros[3]);
        Assert.False(erros.ContainsKey(4));
        // Meio de novembro (dia 15) já passou em 17/11
        Assert.Empty(ServicoHoraDeMudar.ValidarSaidas([new SaidaInformada(new DateOnly(2026, 11, 1), ParteDoMes.Meio)], Hoje));
    }

    [Fact]
    public void FatorDoGanho_UmSemGanho()
    {
        Assert.Equal(1, ServicoHoraDeMudar.FatorDoGanho([Lote()], 30));
        // 40 × 1 kg/dia × 30 dias ÷ 2 ÷ (40 × 312 kg)
        Assert.Equal(1 + 15.0 / 312, ServicoHoraDeMudar.FatorDoGanho([Lote(1m)], 30), 6);
    }
}
