using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Tests;

/// <summary>"Mercado do boi": o preço de um mês atrás, o histórico de 12 meses, o menor e o maior do ano e o boi magro.</summary>
public sealed class MercadoTestes
{
    private static readonly DateOnly Hoje = new(2026, 12, 8);
    private static readonly FrasesMercado T = Frases.Padrao.Mercado;

    private static PrecoDoDia Dia(int ano, int mes, int dia, decimal preco) => new(new DateOnly(ano, mes, dia), preco);

    private static PracaComPreco Gordo(decimal preco, int diasAtras = 1, bool velha = false, bool mesmaCidade = false, int? km = 35) =>
        new(new PrecoNaPraca("Feira de Santana", "feira de santana", "BA", Hoje.AddDays(-diasAtras), preco, km), diasAtras, velha, mesmaCidade);

    private static Cotacao Magro(decimal preco, int diasAtras = 2, string uf = "BA", OrigemCotacao origem = OrigemCotacao.Manual, Guid? fazenda = null,
        long id = 1, UnidadeCotacao unidade = UnidadeCotacao.Cabeca, DateTimeOffset? excluida = null) =>
        new(id, fazenda, CategoriaCotacao.BoiMagro, unidade, 375m, "Feira de Santana", "feira de santana", uf, Hoje.AddDays(-diasAtras), preco, origem,
            "Cooperfeira", null, null, DateTimeOffset.UnixEpoch, excluida);

    [Fact]
    public void Tendencia_ComparaComUmMesAntes_SubiuCaiuOuParecido()
    {
        var subiu = ServicoMercado.Tendencia([Dia(2026, 11, 5, 300m), Dia(2026, 12, 5, 312m)], Hoje);
        Assert.Equal((RumoDoPreco.Subiu, 12m), (subiu!.Rumo, subiu.Diferenca));
        Assert.Equal("R$ 12 acima de um mês atrás", ServicoMercado.Rumo(subiu, T));

        var caiu = ServicoMercado.Tendencia([Dia(2026, 11, 5, 320m), Dia(2026, 12, 5, 308m)], Hoje);
        Assert.Equal("R$ 12 abaixo de um mês atrás", ServicoMercado.Rumo(caiu!, T));

        // Menos de 1% do preço de antes some numa negociação: parecido
        var parecido = ServicoMercado.Tendencia([Dia(2026, 11, 5, 300m), Dia(2026, 12, 5, 302m)], Hoje);
        Assert.Equal(RumoDoPreco.Parecido, parecido!.Rumo);
        Assert.Equal("Parecido com um mês atrás", ServicoMercado.Rumo(parecido, T));
    }

    [Fact]
    public void Tendencia_UsaAMaisNovaAteUmMesAntes_ESemElaNaoCompara()
    {
        // A de 5/11 é a mais nova até 30 dias antes de 5/12; a de 20/11 é recente demais para "um mês atrás"
        var t = ServicoMercado.Tendencia([Dia(2026, 10, 1, 280m), Dia(2026, 11, 5, 300m), Dia(2026, 11, 20, 330m), Dia(2026, 12, 5, 310m)], Hoje);
        Assert.Equal(new DateOnly(2026, 11, 5), t!.Antes.Data);

        // Só a de três meses atrás: compararia com outra época, então não compara
        Assert.Null(ServicoMercado.Tendencia([Dia(2026, 9, 1, 280m), Dia(2026, 12, 5, 310m)], Hoje));
        Assert.Null(ServicoMercado.Tendencia([Dia(2026, 12, 5, 310m)], Hoje));
        Assert.Null(ServicoMercado.Tendencia([], Hoje));
    }

    [Fact]
    public void PorDia_DiaRepetidoFicaAPrimeira_DiaQueNaoChegouFicaDeFora()
    {
        var dias = ServicoMercado.PorDia([Dia(2026, 12, 5, 310m), Dia(2026, 12, 5, 999m), Dia(2026, 12, 9, 400m), Dia(2026, 12, 1, 0m)], Hoje);
        Assert.Equal([Dia(2026, 12, 5, 310m)], dias);
    }

    [Fact]
    public void Historico_DozeMeses_MesSemCotacaoVemSemPreco()
    {
        var meses = ServicoMercado.Historico(
            [Dia(2025, 11, 30, 250m), Dia(2026, 1, 10, 290m), Dia(2026, 1, 20, 300m), Dia(2026, 12, 2, 320m)], Hoje);
        Assert.Equal(12, meses.Count);
        // De janeiro a dezembro de 2026: novembro de 2025 fica de fora
        Assert.Equal((2026, 1), (meses[0].Ano, meses[0].Mes));
        Assert.Equal((2026, 12), (meses[^1].Ano, meses[^1].Mes));
        Assert.Equal(new MesDoPreco(2026, 1, 295m, 290m, 300m, 2), meses[0]);
        Assert.Equal(new MesDoPreco(2026, 2, null, null, null, 0), meses[1]);
        Assert.Equal(320m, meses[^1].Media);
        Assert.Equal("Janeiro", ServicoMercado.Mes(meses[0], Hoje));
        Assert.Equal("Dezembro de 2025", ServicoMercado.Mes(new MesDoPreco(2025, 12, null, null, null, 0), Hoje));
    }

    [Fact]
    public void Ano_MenorEMaior_SoComTresMeses()
    {
        var faixa = ServicoMercado.Ano([Dia(2026, 3, 4, 290m), Dia(2026, 6, 1, 290m), Dia(2026, 10, 2, 335m), Dia(2026, 12, 5, 320m)], Hoje);
        // Empate no menor: vale o dia mais novo
        Assert.Equal((Dia(2026, 6, 1, 290m), Dia(2026, 10, 2, 335m)), (faixa!.Menor, faixa.Maior));
        Assert.Equal("Nos últimos 12 meses, foi de R$ 290 (1 de junho) a R$ 335 (2 de outubro).", ServicoMercado.Ano(faixa, Hoje, T));

        Assert.Null(ServicoMercado.Ano([Dia(2026, 11, 4, 290m), Dia(2026, 12, 5, 320m)], Hoje));
        // Antes dos meses do gráfico (janeiro a dezembro) não conta
        Assert.Null(ServicoMercado.Ano([Dia(2025, 12, 4, 250m), Dia(2026, 11, 4, 290m), Dia(2026, 12, 5, 320m)], Hoje));
        // Sem diferença, não há faixa
        Assert.Null(ServicoMercado.Ano([Dia(2026, 3, 4, 300m), Dia(2026, 6, 1, 300m), Dia(2026, 10, 2, 300m)], Hoje));
    }

    [Fact]
    public void Troca_ArrobasQuePagamUmBoiMagro()
    {
        var troca = ServicoMercado.Troca([Magro(5_000m, diasAtras: 10, id: 1), Magro(5_280m, id: 2)], Gordo(320m), "BA", Hoje, 15);
        Assert.Equal(16.5m, troca!.Arrobas);
        Assert.Equal(2, troca.Magro.Id);
        var (linha, fonte) = ServicoMercado.Troca(troca, Hoje, T);
        Assert.Equal("Hoje, 16,5 arrobas de boi gordo pagam um boi magro de 375 kg.", linha);
        Assert.Equal("Boi magro a R$ 5.280 a cabeça (Feira de Santana, 6 de dezembro).", fonte);
    }

    [Fact]
    public void Troca_SoComPrecosQueValemEDaRegiao()
    {
        // O gordo velho, o magro velho, de outro estado, do documento técnico, por arroba ou excluído: sem conta
        Assert.Null(ServicoMercado.Troca([Magro(5_280m)], Gordo(320m, diasAtras: 20, velha: true), "BA", Hoje, 15));
        Assert.Null(ServicoMercado.Troca([Magro(5_280m, diasAtras: 20)], Gordo(320m), "BA", Hoje, 15));
        Assert.Null(ServicoMercado.Troca([Magro(5_280m, uf: "SP")], Gordo(320m), "BA", Hoje, 15));
        Assert.Null(ServicoMercado.Troca([Magro(5_280m, origem: OrigemCotacao.Documento)], Gordo(320m), "BA", Hoje, 15));
        Assert.Null(ServicoMercado.Troca([Magro(5_280m, unidade: UnidadeCotacao.Arroba)], Gordo(320m), "BA", Hoje, 15));
        Assert.Null(ServicoMercado.Troca([Magro(5_280m, excluida: DateTimeOffset.UnixEpoch)], Gordo(320m), "BA", Hoje, 15));
        Assert.Null(ServicoMercado.Troca([Magro(5_280m)], null, "BA", Hoje, 15));

        // O oferecido ao produtor vale, de onde for, e a tela diz que foi oferta
        var oferta = ServicoMercado.Troca([Magro(4_800m, uf: "SP", fazenda: Guid.NewGuid())], Gordo(320m), "ba", Hoje, 15);
        Assert.Equal(15m, oferta!.Arrobas);
        Assert.Contains("oferecido à fazenda", ServicoMercado.Troca(oferta, Hoje, T).Fonte);
    }

    [Fact]
    public void Onde_DizAPracaADistanciaEODia()
    {
        Assert.Equal("Feira de Santana, a 35 km · 7 de dezembro", ServicoMercado.Onde(Gordo(320m), Hoje, T));
        Assert.Equal("Feira de Santana, na sua cidade · 7 de dezembro", ServicoMercado.Onde(Gordo(320m, mesmaCidade: true), Hoje, T));
        Assert.Equal("Feira de Santana · 7 de dezembro", ServicoMercado.Onde(Gordo(320m, km: null), Hoje, T));
        Assert.Null(ServicoMercado.Velho(Gordo(320m), T));
        Assert.Equal("Preço de 20 dias atrás. Confira o de hoje com quem compra.", ServicoMercado.Velho(Gordo(320m, diasAtras: 20, velha: true), T));
    }

    [Fact]
    public void PracasDaRegiao_SoAsDoRaioOuDoEstado_APrincipalComPrecoQueVale()
    {
        PracaComPreco Praca(string nome, string uf, int? km, bool velha = false, bool mesmaCidade = false) =>
            new(new PrecoNaPraca(nome, nome.ToLowerInvariant(), uf, Hoje, 320m, km), velha ? 20 : 1, velha, mesmaCidade);
        PrecosNasPracas Lista(params PracaComPreco[] pracas) => new(CategoriaCotacao.BoiGordo, pracas, null);

        // A mais perto está velha: vale a seguinte da região; a de 250 km fica de fora
        var velha = Praca("Anguera", "BA", 10, velha: true);
        var feira = Praca("Feira", "BA", 33);
        var (principal, outras) = ServicoMercado.PracasDaRegiao(Lista(velha, feira, Praca("Jequie", "BA", 250)), "BA");
        Assert.Equal(feira, principal);
        Assert.Equal([velha], outras);

        // Todas velhas: a mais perto, e a tela avisa a idade
        Assert.Equal(velha, ServicoMercado.PracasDaRegiao(Lista(velha), "BA").Principal);

        // Fazenda sem desenho (sem distância): só as do mesmo estado; a da cidade dela sempre vale
        Assert.Null(ServicoMercado.PracasDaRegiao(Lista(Praca("Alagoinhas", "BA", null)), "PI").Principal);
        Assert.NotNull(ServicoMercado.PracasDaRegiao(Lista(Praca("Picos", "PI", null)), "pi").Principal);
        Assert.NotNull(ServicoMercado.PracasDaRegiao(Lista(Praca("Picos", "PI", null, mesmaCidade: true)), "BA").Principal);
        Assert.Null(ServicoMercado.PracasDaRegiao(null, "BA").Principal);
    }

    [Fact]
    public void Frases_TodasPreenchidas()
    {
        foreach (var propriedade in typeof(FrasesMercado).GetProperties().Where(p => p.PropertyType == typeof(string)))
            Assert.False(string.IsNullOrWhiteSpace((string?)propriedade.GetValue(T)), $"Falta a frase mercado.{propriedade.Name}.");
    }
}
