using Rebrota.Api.Application.Dto;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Api.Application.Servicos;

/// <summary>
/// O comparador pronto para a tela (porta dos partials <c>_Comparacao</c> e <c>_ComparacaoConta</c> do protótipo, que
/// montavam as frases e a conta do técnico na página): a API entrega tudo escrito, e o front só desenha.
/// </summary>
public static class ComparacaoParaTela
{
    public static ComparacaoDto Montar(ComparacaoNaTela m, Frases frases)
    {
        var t = frases.Confinamento;
        var (cmp, f) = (m.Cmp, m.F);
        var preco = m.Arroba is { } arroba
            ? Frases.Preencher(t.CompararPrecoUsado, ("preco", ServicoProjecao.Redondo(arroba.Preco, 1)), ("data", Formatos.Data(arroba.Cotacao.Data, m.Hoje)))
            : null;
        CaminhoDto Caminho(OpcaoComparada opcao, string titulo, IReadOnlyList<string> linhas) =>
            new(opcao, titulo, cmp.Melhor == opcao, linhas, opcao == OpcaoComparada.Confinar ? m.LinkConfinar : null);
        return new(f.Conclusao[0], f.Conclusao[^1], f.Conclusao.Count > 2 ? [.. f.Conclusao.Skip(1).SkipLast(1)] : [], preco, cmp.Melhor,
            [
                Caminho(OpcaoComparada.Vender, t.CompararCartaoVender, [f.Vender]),
                Caminho(OpcaoComparada.Segurar, t.CompararCartaoSegurar, f.Segurar),
                Caminho(OpcaoComparada.Confinar, t.CompararCartaoConfinar, f.Confinar),
            ],
            "A conta inteira (para o técnico)", Conta(m));
    }

    private static string R(decimal? valor) => valor is { } v ? Numeros.Reais(v) : "—";

    private static string N(decimal valor, int casas = 2) =>
        Math.Round(valor, casas, MidpointRounding.AwayFromZero).ToString(casas == 1 ? "#,##0.#" : "#,##0.##", Numeros.PtBr);

    private static List<SecaoDaContaDto> Conta(ComparacaoNaTela m)
    {
        var (cmp, p) = (m.Cmp, m.Numeros);
        var (v, s, pr) = (cmp.Vender, cmp.Segurar, cmp.Confinar.Projecao);
        string Data(DateOnly d) => Formatos.Data(d, m.Hoje);
        var secoes = new List<SecaoDaContaDto>
        {
            new("Lote",
            [
                new(m.Lote.Nome, $"{Numeros.Inteiro(m.Lote.Cabecas)} cab. · {N(m.Lote.PesoKg, 1)} kg hoje"),
                new("GMD no pasto", $"{N(s.GanhoKgDia)} kg/dia ({(s.GanhoMedido ? "pesagens" : "parâmetro gmd_pasto_seca")})"),
                new("Comida no pasto (preço do estoque)", $"{R(m.Lote.ComidaReaisDia)}/dia"),
                new("O que acaba primeiro", m.Lote.Acaba is { } ac ? $"{ac.OQue}, {Data(ac.Quando)}" : "nada no horizonte"),
            ]),
            new("Vender hoje",
            [
                new("Origem do preço", v.PelaCotacaoDoMagro ? $"cotação do boi magro ({R(v.PrecoUsado)})"
                    : $"@ do boi gordo ({R(v.PrecoUsado)}) × RC {CatalogoParametros.Formatar(p.RcEntradaPct)}%"),
                new($"Descontos (funrural {CatalogoParametros.Formatar(p.FunruralPct)}%, comissão {CatalogoParametros.Formatar(p.ComissaoPct)}%)",
                    ServicoDieta.Pct(p.FunruralPct + p.ComissaoPct)),
                new("Líquido por cabeça", R(v.ValorCabeca)),
                new("Lote", R(v.ValorLote), Destaque: true),
            ]),
        };
        var segurar = new List<LinhaDaContaDto>
        {
            new("Até", $"{Data(s.Ate)}, {s.Dias} dias"),
            new("Peso final", $"{N(s.PesoFinalKg, 1)} kg"),
            new("Lote no fim (líquido)", R(s.ValorLote)),
            new("Comida", R(s.Comida)),
            new($"Juros ({CatalogoParametros.Formatar(p.JurosMesPct)}% ao mês sobre o valor de hoje)", R(s.Juros)),
            new("Diferença para vender hoje", R(s.Resultado), Destaque: true, Positivo: s.Resultado >= 0),
        };
        if (s.AcabaAntes is { } antes) segurar.Add(new("Acaba antes", $"{antes.OQue}, {Data(antes.Quando)}"));
        secoes.Add(new("Segurar no pasto", segurar));

        const string confinar = "Confinar (reposição = valor de vender hoje)";
        if (cmp.Confinar.SemPlano) secoes.Add(new(confinar, [], "Sem engorda planejada: sem conta do curral."));
        else if (pr is null)
            secoes.Add(new(confinar, [],
                $"Peso de hoje {N(m.Lote.PesoKg, 1)} kg ≥ peso de saída do plano {(m.Plano?.PesoAlvoKg is { } alvo ? $"{N(alvo, 1)} kg" : "—")}."));
        else
            secoes.Add(new(confinar,
            [
                new("Saída", $"{Data(pr.DataSaida)}, {pr.Dias} dias, {N(pr.PesoFinalKg, 1)} kg"),
                new("Arrobas produzidas", $"{N(pr.ArrobasProduzidas)} @"),
                new("Custo por cabeça", R(pr.CustoCabeca)),
                new("Custo da @ produzida", R(pr.CustoArrobaProduzida)),
                new("Preço de equilíbrio", R(pr.PrecoEquilibrio)),
                new("Comida no curral", pr.AlimentacaoCabeca is { } com ? $"{R(com / pr.Dias)}/cab./dia" : "—"),
                new("Dias de comida que 1 @ paga", cmp.DiasQueUmaArrobaPaga is { } troca ? N(troca, 0) : "—"),
                new("Diferença para vender hoje", R(cmp.Confinar.Resultado), Destaque: true, Positivo: cmp.Confinar.Resultado is { } rc ? rc >= 0 : null),
            ],
            CenariosTitulo: pr.Cenarios.Count > 0 ? $"Cenários (±{CatalogoParametros.Formatar(p.CenarioPrecoPct)}%)" : null,
            Cenarios: [.. pr.Cenarios.Select(c => new CenarioDaContaDto(c.Nome, Numeros.Reais(c.PrecoArroba), Numeros.Reais(c.ResultadoCabeca),
                c.ResultadoCabeca >= 0, Numeros.Reais(c.ResultadoLote), c.ResultadoLote >= 0))],
            Avisos: pr.Avisos));
        return secoes;
    }
}
