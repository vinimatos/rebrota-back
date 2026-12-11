using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Tests;

public class GuiaDeTransitoTestes
{
    private static readonly ServicoGuiaDeTransito Servico = new(Frases.Padrao);
    private static readonly FrasesGuiaDeTransito T = Frases.Padrao.GuiaDeTransito;
    private static readonly DateOnly Hoje = new(2026, 11, 10);
    private static readonly Fazenda Fazenda = new() { Id = Guid.NewGuid(), Nome = "Fazenda Boa Vista", Municipio = "Campo Formoso", Uf = "BA" };

    private static Lote Lote(CategoriaLote categoria, int quantidade = 40) =>
        new() { Id = Guid.NewGuid(), FazendaId = Fazenda.Id, Nome = "Lote 1", Categoria = categoria, Quantidade = quantidade, Ativo = true };

    private static EventoSaude Ev(Lote l, TipoSaude tipo, DateOnly data, string produto, int? carencia = null) =>
        new(1, l.Id, l.Nome, tipo, data, produto, null, null, null, null, null) { CarenciaDias = carencia };

    [Fact]
    public void Folha_DadosDoLoteEVacinasDoAno()
    {
        var vacas = Lote(CategoriaLote.Vaca);
        var f = Servico.Montar(Fazenda, vacas, 100, FinalidadeGuia.Engorda,
            [Ev(vacas, TipoSaude.Vacina, Hoje.AddDays(-30), "Brucelose B19"), Ev(vacas, TipoSaude.Vacina, Hoje.AddDays(-400), "Raiva")], Hoje);

        Assert.Contains(f.Dados, d => d.Valor == "Fazenda Boa Vista, Campo Formoso (BA)");
        // Nunca mais animais que os do lote
        Assert.Contains(f.Dados, d => d.Valor.StartsWith("40 (vacas)", StringComparison.Ordinal));
        Assert.Contains(f.Dados, d => d.Rotulo == T.Sexo && d.Valor == T.Femeas && !d.Levar);
        Assert.Equal(["Brucelose B19, em 11 de outubro"], f.Vacinas);
        Assert.Empty(f.Avisos);
        Assert.NotEmpty(f.Passos);
    }

    [Fact]
    public void Folha_CarenciaSoNoAbate_EBruceloseSemAcento()
    {
        var novilhas = Lote(CategoriaLote.Novilha);
        EventoSaude[] eventos = [Ev(novilhas, TipoSaude.Tratamento, Hoje.AddDays(-5), "Antibiótico", carencia: 28),
            Ev(novilhas, TipoSaude.Vacina, Hoje.AddDays(-60), "vacina BRUCELOSE")];

        var abate = Servico.Montar(Fazenda, novilhas, 10, FinalidadeGuia.Abate, eventos, Hoje);
        Assert.Equal(["Carência de Antibiótico até 3 de dezembro: o animal não pode ir para o abate antes disso."], abate.Avisos);
        Assert.Empty(Servico.Montar(Fazenda, novilhas, 10, FinalidadeGuia.Engorda, eventos, Hoje).Avisos);
    }

    [Fact]
    public void Folha_FemeaSemBrucelose_EMachoNao()
    {
        var bezerros = Lote(CategoriaLote.Bezerro);
        var f = Servico.Montar(Fazenda, bezerros, 5, FinalidadeGuia.Engorda, [], Hoje);
        Assert.Equal([T.SemBrucelose, T.SemVacina], f.Avisos);
        Assert.Contains(f.Dados, d => d.Rotulo == T.Sexo && d.Levar);

        var bois = Lote(CategoriaLote.Boi);
        Assert.Equal([T.SemVacina], Servico.Montar(Fazenda, bois, 5, FinalidadeGuia.Abate, [], Hoje).Avisos);
        // Cabras: a brucelose do gado não se aplica
        Assert.DoesNotContain(T.SemBrucelose, Servico.Montar(Fazenda, Lote(CategoriaLote.Cabra), 5, FinalidadeGuia.Abate, [], Hoje).Avisos);
    }

    [Fact]
    public void Folha_SemSigla()
    {
        var todas = typeof(FrasesGuiaDeTransito).GetProperties().Where(p => p.PropertyType == typeof(string)).Select(p => (string)p.GetValue(T)!)
            .Concat(T.Passos);
        foreach (var frase in todas)
            foreach (var sigla in new[] { "GTA", "ADAB", "DAE" })
                Assert.DoesNotContain(sigla, frase, StringComparison.Ordinal);
    }
}
