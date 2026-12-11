using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Tests;

/// <summary>Saúde do rebanho: calendário sanitário, validade dos remédios, lote perdendo peso, validação e custos no relatório.</summary>
public sealed class SaudeTestes
{
    private static readonly DateOnly Hoje = new(2026, 11, 18);
    private static readonly Guid Lote = Guid.NewGuid();

    private static EventoSaude Evento(long id, TipoSaude tipo, DateOnly data, string? produto, DateOnly? proxima = null, decimal? custo = null, Guid? lote = null) =>
        new(id, lote ?? Lote, "Garrotes", tipo, data, produto, null, null, custo, null, proxima);

    [Fact]
    public void Doses_AtrasadaDestaSemanaEMarcada_EADadaSaiDaLista()
    {
        IReadOnlyList<EventoSaude> eventos =
        [
            Evento(1, TipoSaude.Vacina, new(2026, 10, 1), "Aftosa", new(2026, 11, 10)),
            Evento(2, TipoSaude.Vermifugo, new(2026, 11, 1), "Ivermectina", new(2026, 11, 22)),
            Evento(3, TipoSaude.Vacina, new(2026, 11, 1), "Raiva", new(2027, 1, 10)),
            // A clostridiose foi repetida: a primeira sai da lista
            Evento(4, TipoSaude.Vacina, new(2026, 9, 1), "Clostridiose", new(2026, 10, 1)),
            Evento(5, TipoSaude.Vacina, new(2026, 10, 2), "clostridiose "),
        ];
        var doses = ServicoSaude.Doses(eventos, Hoje);
        Assert.Equal([1L, 2L, 3L], doses.Select(d => d.Evento.Id));
        Assert.Equal([SituacaoDose.Atrasada, SituacaoDose.EstaSemana, SituacaoDose.Agendada], doses.Select(d => d.Situacao));
    }

    [Fact]
    public void Validade_VencidoVencendoNoPrazoESem()
    {
        Assert.Equal(SituacaoValidade.Vencido, ServicoSaude.Validade(new Remedio(1, "A", null, new(2026, 11, 17)), Hoje));
        Assert.Equal(SituacaoValidade.Vencendo, ServicoSaude.Validade(new Remedio(1, "A", null, new(2026, 12, 18)), Hoje));
        Assert.Equal(SituacaoValidade.NoPrazo, ServicoSaude.Validade(new Remedio(1, "A", null, new(2026, 12, 19)), Hoje));
        Assert.Equal(SituacaoValidade.SemValidade, ServicoSaude.Validade(new Remedio(1, "A", null, null), Hoje));
    }

    [Fact]
    public void PerdendoPeso_SoComDuasQuedasSeguidas()
    {
        Pesagem P(int dia, decimal kg) => new(new DateOnly(2026, 11, dia), kg, 40);
        Assert.Equal(new DateOnly(2026, 11, 15), ServicoSaude.PerdendoPeso([P(1, 320), P(8, 315), P(15, 310)]));
        Assert.Null(ServicoSaude.PerdendoPeso([P(1, 320), P(8, 315), P(15, 316)]));
        Assert.Null(ServicoSaude.PerdendoPeso([P(8, 315), P(15, 310)]));
        // Só as três últimas contam
        Assert.Null(ServicoSaude.PerdendoPeso([P(1, 330), P(2, 320), P(8, 300), P(15, 310)]));
    }

    [Fact]
    public void Validar_CamposPorTipo()
    {
        var erros = ServicoSaude.Validar(TipoSaude.Vacina, " ", null, null, null, Hoje, null, null, 40, Hoje);
        Assert.Contains("Produto", erros.Keys);
        erros = ServicoSaude.Validar(TipoSaude.Morte, null, null, null, null, Hoje, null, null, 40, Hoje);
        Assert.Equal(["Animais"], erros.Keys);
        erros = ServicoSaude.Validar(TipoSaude.Morte, null, null, 41, null, Hoje, null, null, 40, Hoje);
        Assert.Contains("40", erros["Animais"]);
        erros = ServicoSaude.Validar(TipoSaude.Vermifugo, "Ivermectina", null, 2.5m, -1, Hoje.AddDays(1), Hoje, null, 40, Hoje);
        Assert.Equal(["Animais", "Custo", "Data", "ProximaDose"], erros.Keys.Order());
        Assert.Empty(ServicoSaude.Validar(TipoSaude.Veterinario, null, null, null, 300, Hoje, null, "Visita de rotina", 40, Hoje));
        Assert.Contains("Tipo", ServicoSaude.Validar(null, null, null, null, null, Hoje, null, null, 40, Hoje).Keys);
    }

    [Fact]
    public void Pontos_DoseRemedioEPeso()
    {
        var regra = new ServicoSaude();
        var pontos = regra.Pontos(
            [Evento(1, TipoSaude.Vacina, new(2026, 10, 1), "Aftosa", new(2026, 11, 10)), Evento(2, TipoSaude.Vacina, new(2026, 11, 1), "Raiva", new(2027, 1, 10))],
            [new Remedio(7, "Ivermectina", null, new(2026, 11, 1)), new Remedio(8, "Soro", null, new(2027, 6, 1))],
            [(Lote, "Garrotes", new DateOnly(2026, 11, 15))], Hoje);
        Assert.Equal([RecursoAtencao.Saude, RecursoAtencao.Saude, RecursoAtencao.Rebanho], pontos.Select(p => p.Recurso));
        Assert.Contains("Aftosa", pontos[0].OQueVimos);
        Assert.Contains("Ivermectina", pontos[1].OQueVimos);
        Assert.Equal(Lote, pontos[2].AreaId);
        Assert.All(pontos, p => Assert.False(string.IsNullOrWhiteSpace(p.PorQue)));
    }

    [Fact]
    public void ComoDespesas_SoComCusto_VeterinarioEhMaoDeObra()
    {
        var despesas = ServicoSaude.ComoDespesas(
        [
            Evento(1, TipoSaude.Vacina, Hoje, "Aftosa", custo: 180),
            Evento(2, TipoSaude.Veterinario, Hoje, "Rotina", custo: 300),
            Evento(3, TipoSaude.Doenca, Hoje, "Diarreia"),
        ]).ToList();
        Assert.Equal([(-1L, CategoriaDespesa.Medicamentos, 180m), (-2L, CategoriaDespesa.MaoDeObra, 300m)],
            despesas.Select(d => (d.Id, d.Categoria, d.Valor)));
        Assert.All(despesas, d => Assert.Equal(Lote, d.LoteId));
    }
}
