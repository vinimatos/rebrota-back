using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Tests;

/// <summary>Nota do corpo: opções, validação, frases do cartão e pontos de atenção (alvo da Embrapa para vaca e novilha, queda).</summary>
public sealed class EscoreTestes
{
    private static readonly ServicoEscore Servico = new(Frases.Padrao);
    private static readonly DateOnly Hoje = new(2026, 11, 21);
    private static readonly Guid Lote = Guid.NewGuid();

    private static EscoreCorporal Nota(decimal nota, DateOnly data) => new(1, Lote, data, nota, null, null);

    [Fact]
    public void Opcoes_DeUmACinco_DeMeiaEmMeia_ComDescricao()
    {
        var opcoes = Servico.Opcoes();
        Assert.Equal(["1", "1,5", "2", "2,5", "3", "3,5", "4", "4,5", "5"], opcoes.Select(o => o.Texto));
        Assert.StartsWith("No ponto", opcoes[4].Descricao);
        Assert.Equal("Entre 2 e 3.", opcoes[3].Descricao);
        Assert.True(ServicoEscore.NotaValida(2.5m));
        Assert.False(ServicoEscore.NotaValida(2.25m));
        Assert.False(ServicoEscore.NotaValida(5.5m));
    }

    [Fact]
    public void Validar_NotaDataAnimaisEObservacao()
    {
        Assert.Empty(ServicoEscore.Validar(3, Hoje, null, false, null, 40, Hoje));
        Assert.Empty(ServicoEscore.Validar(2.5m, Hoje, 12, false, "ok", 40, Hoje));
        Assert.Contains("Nota", ServicoEscore.Validar(null, Hoje, null, false, null, 40, Hoje).Keys);
        Assert.Contains("Nota", ServicoEscore.Validar(3.2m, Hoje, null, false, null, 40, Hoje).Keys);
        Assert.Contains("Data", ServicoEscore.Validar(3, Hoje.AddDays(1), null, false, null, 40, Hoje).Keys);
        Assert.Contains("Animais", ServicoEscore.Validar(3, Hoje, null, true, null, 40, Hoje).Keys);
        Assert.Contains("Animais", ServicoEscore.Validar(3, Hoje, 41, false, null, 40, Hoje).Keys);
        Assert.Contains("Observacao", ServicoEscore.Validar(3, Hoje, null, false, new string('a', 301), 40, Hoje).Keys);
    }

    [Fact]
    public void Frases_UltimaComparacaoAlvoELembrete()
    {
        Assert.Equal([Frases.Padrao.Escore.Nenhuma], Servico.Frases([], CategoriaLote.Vaca, Hoje));

        var vacas = Servico.Frases([Nota(2.5m, new(2026, 10, 1)), Nota(3, new(2026, 9, 1))], CategoriaLote.Vaca, Hoje);
        Assert.Equal("Nota 2,5 em 1 de outubro.", vacas[0]);
        Assert.Equal("Caiu de 3 para 2,5 desde 1 de setembro.", vacas[1]);
        Assert.Equal(Frases.Padrao.Escore.Alvo, vacas[2]);
        Assert.Equal("A última nota foi há 51 dias. Vale olhar o lote de novo.", vacas[3]);

        // Garrote: sem a frase do alvo; nota recente: sem lembrete
        var garrotes = Servico.Frases([Nota(3.5m, new(2026, 11, 10)), Nota(3, new(2026, 10, 10))], CategoriaLote.Garrote, Hoje);
        Assert.Equal(["Nota 3,5 em 10 de novembro.", "Subiu de 3 para 3,5 desde 10 de outubro."], garrotes);
    }

    [Fact]
    public void Pontos_VacaAbaixoDoAlvo_QuedaEmQualquerLote_ENotaAntigaNaoConta()
    {
        LoteComEscore Lote_(CategoriaLote c, params EscoreCorporal[] notas) => new(Guid.NewGuid(), "Lote " + c, c, notas);
        var pontos = Servico.Pontos([
            Lote_(CategoriaLote.Vaca, Nota(2.5m, new(2026, 11, 1))),                                  // abaixo do alvo
            Lote_(CategoriaLote.Garrote, Nota(2.5m, new(2026, 11, 1))),                               // garrote: sem alvo
            Lote_(CategoriaLote.Garrote, Nota(2.5m, new(2026, 11, 1)), Nota(3.5m, new(2026, 9, 1))),  // caiu 1 ponto
            Lote_(CategoriaLote.Novilha, Nota(2, new(2026, 8, 1))),                                   // nota antiga
            Lote_(CategoriaLote.Cabra, Nota(3, new(2026, 11, 1)), Nota(3.5m, new(2026, 3, 1))),       // notas muito longe uma da outra
            Lote_(CategoriaLote.Vaca, Nota(3, new(2026, 11, 1)), Nota(3, new(2026, 10, 1))),          // tudo bem
        ], Hoje);

        Assert.Equal(2, pontos.Count);
        Assert.Equal((Frases.Padrao.Escore.AbaixoRotulo, "O lote Lote Vaca ficou com nota 2,5 em 1 de novembro."), (pontos[0].Rotulo, pontos[0].OQueVimos));
        Assert.Equal((Frases.Padrao.Escore.QuedaRotulo, "A nota do lote Lote Garrote caiu de 3,5 para 2,5 entre 1 de setembro e 1 de novembro."),
            (pontos[1].Rotulo, pontos[1].OQueVimos));
        Assert.All(pontos, p => Assert.Equal(RecursoAtencao.Rebanho, p.Recurso));
    }
}
