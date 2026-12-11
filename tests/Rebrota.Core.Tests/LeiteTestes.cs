using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Tests;

/// <summary>
/// O lote de leite: média da semana e variação, custo da comida por litro, preço do litro, o ponto "o leite caiu",
/// as validações, o mês a mês e o que o leite muda na água, no calor, nos primeiros passos e na edição do lote.
/// </summary>
public class LeiteTestes
{
    private static readonly DateOnly Hoje = new(2026, 11, 30);
    private static readonly ServicoLeite Servico = new(Frases.Padrao, new ConfiguracaoLeite());
    private static readonly Guid Lote = Guid.NewGuid();

    /// <summary>Um lançamento por dia, do mais antigo (<paramref name="primeiro"/> dias atrás) até ontem ou hoje.</summary>
    private static List<ProducaoLeite> Dias(int primeiro, int ultimo, decimal litros, int animais = 10) =>
        [.. Enumerable.Range(ultimo, primeiro - ultimo + 1).Select(d => new ProducaoLeite(d, Lote, Hoje.AddDays(-d), litros, animais))];

    [Fact]
    public void Resumir_MediaDaSemanaPorAnimalEVariacao()
    {
        // Semana anterior a 120 por dia, esta semana a 96: caiu 20%
        var producoes = Dias(13, 7, 120).Concat(Dias(6, 0, 96)).ToList();

        var r = ServicoLeite.Resumir(producoes, Hoje);

        Assert.Equal((7, 96m, 9.6m, 120m, -20m), (r.Dias, r.LitrosDia, r.PorAnimal, r.LitrosDiaAntes, r.VariacaoPct));
        Assert.Equal(Hoje, r.Ultimo!.Data);
    }

    [Fact]
    public void Resumir_SemDiasSuficientesNaoCalculaVariacao_ESemLeiteFicaVazio()
    {
        // Só 2 dias na semana anterior: a variação não sai
        var r = ServicoLeite.Resumir(Dias(8, 7, 120).Concat(Dias(3, 0, 100)), Hoje);
        Assert.Equal((4, 100m), (r.Dias, r.LitrosDia));
        Assert.Null(r.VariacaoPct);

        // Dia que falta não puxa a média para baixo: a média é dos dias lançados
        Assert.Equal(100m, ServicoLeite.Resumir([new(1, Lote, Hoje, 100, 10), new(2, Lote, Hoje.AddDays(-5), 100, 10)], Hoje).LitrosDia);

        var vazio = ServicoLeite.Resumir([], Hoje);
        Assert.True(vazio.SemLeite);
        Assert.Null(vazio.LitrosDia);
        // Lançamento só depois de hoje não conta
        Assert.True(ServicoLeite.Resumir([new(1, Lote, Hoje.AddDays(1), 100, 10)], Hoje).SemLeite);
    }

    [Fact]
    public void FrasesDoLeite_SemNumeroTecnico_ComLembreteQuandoParouDeLancar()
    {
        var caiu = Servico.FrasesDoLeite(ServicoLeite.Resumir(Dias(13, 7, 120).Concat(Dias(6, 0, 96)), Hoje), Hoje);
        var frase = Assert.Single(caiu);
        Assert.Contains("96 litros", frase);
        Assert.Contains("20% a menos", frase, StringComparison.Ordinal);

        // Último lançamento há 10 dias: só o antigo e o lembrete de lançar
        var antigo = Servico.FrasesDoLeite(ServicoLeite.Resumir(Dias(12, 10, 80), Hoje), Hoje);
        Assert.Equal(2, antigo.Count);
        Assert.Contains("20 de novembro", antigo[1]);

        Assert.Equal([Frases.Padrao.Leite.SemLancamento], Servico.FrasesDoLeite(ServicoLeite.Resumir([], Hoje), Hoje));
    }

    [Fact]
    public void Custo_ComidaDoTratoPorLitro_ComPrecoDoRegistroOuDaUltimaCompra()
    {
        // 10 vacas, 4 kg de ração por dia a R$ 2,00 (da última compra) e 0,1 kg de sal a R$ 3,00 (no registro): R$ 83 por dia
        var racao = new Suplemento(1, TipoSuplemento.Racao, "Leite 22", 4, null, Hoje.AddDays(-30), null);
        var sal = new Suplemento(2, TipoSuplemento.SalMineral, null, 0.1m, 3, Hoje.AddDays(-30), null);
        var compras = new List<CompraRacao>
        {
            new(1, new ProdutoRacao(TipoSuplemento.Racao, "Leite 22"), 1000, 1800, Hoje.AddDays(-60)),
            new(2, new ProdutoRacao(TipoSuplemento.Racao, "Leite 22"), 1000, 2000, Hoje.AddDays(-10)),
        };

        var custo = ServicoLeite.Custo([racao, sal], 10, compras, 100);

        Assert.Equal((83m, 0.83m), (custo.ComidaDia, custo.PorLitro));
        Assert.True(ServicoLeite.Custo([racao], 10, [], 100).FaltaPreco);
        Assert.True(ServicoLeite.Custo([], 10, compras, 100).SemComida);
        Assert.Null(ServicoLeite.Custo([sal], 10, [], null).PorLitro);
    }

    [Fact]
    public void PrecoDoLitro_MediaPelosLitrosDos90Dias_SenaoAUltima()
    {
        var vendas = new List<VendaLeite>
        {
            new(1, Hoje.AddDays(-200), 1000, 1500, null),
            new(2, Hoje.AddDays(-150), 1000, 2000, null),
            new(3, Hoje.AddDays(-40), 3000, 7500, "Laticínio"),
            new(4, Hoje.AddDays(-10), 1000, 2900, "Laticínio"),
        };

        Assert.Equal(2.6m, ServicoLeite.PrecoDoLitro(vendas, Hoje));
        Assert.Equal(2m, ServicoLeite.PrecoDoLitro(vendas.Take(2), Hoje));
        Assert.Null(ServicoLeite.PrecoDoLitro([], Hoje));
    }

    [Fact]
    public void FrasesDoDinheiro_SobraOuFaltaPorLitro()
    {
        var r = ServicoLeite.Resumir(Dias(6, 0, 100), Hoje);
        var sobra = Servico.FrasesDoDinheiro(r, new CustoDoLitro(80, 0.8m, false, false), 2.5m);
        Assert.Contains(sobra, f => f.Contains("R$ 1,70", StringComparison.Ordinal));
        Assert.Contains(sobra, f => f.Contains("R$ 250,00", StringComparison.Ordinal) && f.Contains("R$ 80,00", StringComparison.Ordinal));

        var falta = Servico.FrasesDoDinheiro(r, new CustoDoLitro(300, 3, false, false), 2.5m);
        Assert.Contains(falta, f => f.Contains("não está pagando", StringComparison.Ordinal));

        Assert.Equal([Frases.Padrao.Leite.SemPreco], Servico.FrasesDoDinheiro(r, new CustoDoLitro(null, null, false, true), null));
        Assert.Empty(Servico.FrasesDoDinheiro(ServicoLeite.Resumir([], Hoje), new CustoDoLitro(null, null, false, true), 2.5m));
    }

    [Fact]
    public void Pontos_OLeiteCaiu_GravidadePeloTamanhoDaQueda()
    {
        LoteComLeite Lote(string nome, decimal agora) => new(Guid.NewGuid(), nome, Dias(13, 7, 100).Concat(Dias(6, 0, agora)).ToList());

        var pontos = Servico.Pontos([Lote("Vacas A", 90), Lote("Vacas B", 80), Lote("Vacas C", 60)], Hoje);

        // 10% não chega a 15%; 20% é atenção; 40% (mais que o dobro) é grave
        Assert.Equal([("Vacas B", 2), ("Vacas C", 3)], pontos.Select(p => (p.Onde, p.Gravidade)));
        Assert.All(pontos, p => Assert.Equal(RecursoAtencao.Rebanho, p.Recurso));
        Assert.Equal("O leite do lote caiu 20% nesta semana: de 100 litros para 80 litros por dia, em média.", pontos[0].OQueVimos);
    }

    [Fact]
    public void ValidarProducao_PorCampo_ComLimitePorEspecie()
    {
        var erros = Servico.ValidarProducao(null, 0, Hoje.AddDays(1), CategoriaLote.Vaca, 10, Hoje);
        Assert.Equal(["Animais", "Data", "Litros"], erros.Keys.Order());

        Assert.Empty(Servico.ValidarProducao(120, 10, Hoje, CategoriaLote.Vaca, 10, Hoje));
        Assert.Contains("O lote tem 10", Servico.ValidarProducao(120, 11, Hoje, CategoriaLote.Vaca, 10, Hoje)["Animais"]);
        Assert.Contains("por animal", Servico.ValidarProducao(700, 10, Hoje, CategoriaLote.Vaca, 10, Hoje)["Litros"]);
        // Cabra: 30 litros de 10 cabras passa; 150 não
        Assert.Empty(Servico.ValidarProducao(30, 10, Hoje, CategoriaLote.Cabra, 10, Hoje));
        Assert.True(Servico.ValidarProducao(150, 10, Hoje, CategoriaLote.Cabra, 10, Hoje).ContainsKey("Litros"));
        Assert.True(Servico.ValidarProducao(120, 10, Hoje.AddYears(-2), CategoriaLote.Vaca, 10, Hoje).ContainsKey("Data"));
        Assert.True(Servico.ValidarProducao(120, 2.5m, Hoje, CategoriaLote.Vaca, 10, Hoje).ContainsKey("Animais"));
    }

    [Fact]
    public void ValidarVenda_PorCampo()
    {
        Assert.Equal(["Comprador", "Data", "Litros", "Valor"],
            ServicoLeite.ValidarVenda(0, null, Hoje.AddDays(1), new string('x', 81), Hoje).Keys.Order());
        Assert.Empty(ServicoLeite.ValidarVenda(3600, 8640, Hoje, null, Hoje));
    }

    [Fact]
    public void Meses_LancadoVendidoERecebido_OMaisNovoPrimeiro()
    {
        var producoes = new List<ProducaoLeite>
        {
            new(1, Lote, new(2026, 11, 2), 100, 10), new(2, Lote, new(2026, 11, 3), 110, 10), new(3, Lote, new(2026, 10, 31), 90, 10),
            new(4, Lote, new(2026, 3, 1), 999, 10),
        };
        var vendas = new List<VendaLeite> { new(1, new(2026, 11, 15), 3000, 7500, null), new(2, new(2026, 12, 1), 1, 1, null) };

        var meses = ServicoLeite.Meses(producoes, vendas, Hoje);

        Assert.Equal(6, meses.Count);
        Assert.Equal((2026, 11, 210m, 3000m, 7500m, (decimal?)2.5m), (meses[0].Ano, meses[0].Mes, meses[0].Produzido, meses[0].Vendido, meses[0].Valor, meses[0].PrecoLitro));
        Assert.Equal((10, 90m, (decimal?)null), (meses[1].Mes, meses[1].Produzido, meses[1].PrecoLitro));
        Assert.Equal(6, meses[^1].Mes);
    }

    [Fact]
    public void LitrosDiaDaFazenda_SomaAMediaDeCadaLote()
    {
        var a = new LoteComLeite(Guid.NewGuid(), "A", Dias(6, 0, 100));
        var b = new LoteComLeite(Guid.NewGuid(), "B", [new(1, Lote, Hoje.AddDays(-1), 40, 4)]);
        var parado = new LoteComLeite(Guid.NewGuid(), "C", [new(1, Lote, Hoje.AddDays(-30), 40, 4)]);

        Assert.Equal(140m, ServicoLeite.LitrosDiaDaFazenda([a, b, parado], Hoje));
        Assert.Null(ServicoLeite.LitrosDiaDaFazenda([parado], Hoje));
    }

    [Fact]
    public void Finalidade_SoBichoQuePodeDarLeite()
    {
        Assert.Equal(FinalidadeLote.Leite, FinalidadeLote.Leite.Ajustar(CategoriaLote.Vaca));
        Assert.Equal(FinalidadeLote.Leite, FinalidadeLote.Leite.Ajustar(CategoriaLote.Cabra));
        Assert.Equal(FinalidadeLote.Corte, FinalidadeLote.Leite.Ajustar(CategoriaLote.Garrote));
        Assert.Equal(("12,5 litros", "1 litro"), (RotulosLeite.Litros(12.5m), RotulosLeite.Litros(1)));
    }

    [Fact]
    public void EdicaoDoLote_GuardaAMudancaDaFinalidade_EGarroteVoltaParaCorte()
    {
        var vacas = new Lote { Id = Guid.NewGuid(), Nome = "Vacas", Categoria = CategoriaLote.Vaca, Quantidade = 10, Ativo = true };

        Assert.Equal([("finalidade", "Carne ou cria", "Leite")], ServicoGado.Alteracoes(vacas, "Vacas", CategoriaLote.Vaca, 10, FinalidadeLote.Leite));
        Assert.Empty(ServicoGado.Alteracoes(vacas, "Vacas", CategoriaLote.Vaca, 10));
        var deLeite = new Lote { Id = vacas.Id, Nome = "Vacas", Categoria = CategoriaLote.Vaca, Quantidade = 10, Ativo = true, Finalidade = FinalidadeLote.Leite };
        Assert.Contains(("finalidade", "Leite", "Carne ou cria"), ServicoGado.Alteracoes(deLeite, "Vacas", CategoriaLote.Garrote, 10));
    }

    [Fact]
    public void Agua_VacaDeLeiteBebeMaisPeloLeite()
    {
        var represa = new ServicoRepresa(Frases.Padrao, new ConfiguracaoRepresa(), new ConfiguracaoGado());
        var seco = new LoteBebendo(Guid.NewGuid(), "Vacas", 10, null);
        var leite = seco with { LeiteLitrosDia = 100 };

        // 100 litros de leite por dia: 150 litros a mais de água
        Assert.Equal(0.15, represa.ConsumoM3Dia([leite]) - represa.ConsumoM3Dia([seco]), 6);
    }

    [Fact]
    public void Calor_ComLoteDeLeiteAvisaMaisCedo()
    {
        // 30 °C com 50% de umidade dá perto de 78: abaixo do perigo do gado de corte, acima do da vaca de leite
        var previsao = new Previsao(Hoje, [new PrevisaoDia(Hoje.AddDays(1), 0, null, 30, 50)]);

        Assert.Empty(ServicoCalor.DiasQuentes(previsao, Hoje));
        var quentes = ServicoCalor.DiasQuentes(previsao, Hoje, comLeite: true);
        Assert.Single(quentes);
        var ponto = Assert.Single(new ServicoCalor(Frases.Padrao).Pontos(quentes, Hoje, Hoje, comLeite: true));
        Assert.Equal(Frases.Padrao.Calor.PorQueLeite, ponto.PorQue);
    }

    [Fact]
    public void PrimeirosPassos_LoteDeLeitePedeOLeiteDepoisDaPesagem()
    {
        var vacas = new ItemPendente("1", "Vacas");
        var semLeite = new ServicoPrimeirosPassos(Frases.Padrao).Montar(new RetratoDaFazenda { TemDesenho = true, Lotes = [vacas], LotesDeLeite = [vacas], LotesDeLeiteSemLeite = [vacas] });

        var tipos = semLeite.Passos.Select(p => p.Tipo).ToList();
        Assert.Equal(tipos.IndexOf(PassoInicial.Pesagem) + 1, tipos.IndexOf(PassoInicial.Leite));
        var passo = semLeite.Passos.Single(p => p.Tipo == PassoInicial.Leite);
        Assert.Equal((EtapaPasso.Essencial, SituacaoPasso.Falta), (passo.Etapa, passo.Situacao));

        var comLeite = new ServicoPrimeirosPassos(Frases.Padrao).Montar(new RetratoDaFazenda { TemDesenho = true, Lotes = [vacas], LotesDeLeite = [vacas] });
        Assert.Equal(SituacaoPasso.Feito, comLeite.Passos.Single(p => p.Tipo == PassoInicial.Leite).Situacao);
        // Sem lote de leite, o passo não aparece
        Assert.DoesNotContain(new ServicoPrimeirosPassos(Frases.Padrao).Montar(new RetratoDaFazenda { TemDesenho = true, Lotes = [vacas] }).Passos,
            p => p.Tipo == PassoInicial.Leite);
    }
}
