using Rebrota.Core.Dominio;

namespace Rebrota.Core.Servicos;

/// <summary>Quem é a fazenda no topo do relatório: nome, município e UF, tamanho, o dia de hoje e a hora em que foi feito.</summary>
public sealed record CabecalhoDoRelatorio(string Fazenda, string? Lugar, string? Tamanho, DateOnly Hoje, DateTime Agora);

/// <summary>
/// O relatório de gastos do ano em PDF, para o produtor guardar, imprimir ou mandar ao contador e ao banco: a marca do
/// Rebrota, a fazenda, os totais, o que se destaca (em frases), o gráfico do gasto por mês, a tabela mês a mês, para
/// onde foi o dinheiro (por tipo, com a parte de cada um no total), as despesas por lote e como as contas são feitas.
/// Mesma conta da tela (<see cref="RelatorioFinanceiro"/>); o texto vem das frases.
/// </summary>
public sealed class PdfDoRelatorioFinanceiro
{
    private const double Margem = 42;
    private const double Direita = DocumentoPdf.Largura - Margem;
    private const double LarguraUtil = DocumentoPdf.Largura - 2 * Margem;
    private const double Fim = 794;

    private static readonly CorPdf Texto1 = CorPdf.Hex("#1c1917");
    private static readonly CorPdf Texto2 = CorPdf.Hex("#57534e");
    private static readonly CorPdf Texto3 = CorPdf.Hex("#a8a29e");
    private static readonly CorPdf Linha = CorPdf.Hex("#e7e5e4");
    private static readonly CorPdf Fundo = CorPdf.Hex("#faf8f4");
    private static readonly CorPdf Branco = CorPdf.Hex("#ffffff");
    private static readonly CorPdf Verde700 = CorPdf.Hex("#335e26");
    private static readonly CorPdf Verde600 = CorPdf.Hex("#3f772d");
    private static readonly CorPdf Verde100 = CorPdf.Hex("#e1efd9");
    private static readonly CorPdf Verde50 = CorPdf.Hex("#f2f8ef");

    // As quatro partes do gasto, sempre na mesma ordem e cor (conferidas para daltonismo; a tabela repete os números)
    private static readonly CorPdf CorFixos = CorPdf.Hex("#257de0");
    private static readonly CorPdf CorDespesas = CorPdf.Hex("#3f772d");
    private static readonly CorPdf CorRacao = CorPdf.Hex("#f2a600");
    private static readonly CorPdf CorIdas = CorPdf.Hex("#6a4ce2");

    private readonly DocumentoPdf _documento = new();
    private readonly RelatorioAnual _r;
    private readonly IReadOnlyList<string> _destaques;
    private readonly CabecalhoDoRelatorio _c;
    private readonly FrasesRelatorioGastos _t;
    private readonly FrasesCustos _tc;
    private readonly bool _comIdas;
    private PaginaPdf _p;
    private double _y;

    private PdfDoRelatorioFinanceiro(RelatorioAnual r, IReadOnlyList<string> destaques, CabecalhoDoRelatorio c, FrasesRelatorioGastos t, FrasesCustos tc)
    {
        (_r, _destaques, _c, _t, _tc) = (r, destaques, c, t, tc);
        _comIdas = r.Deslocamento > 0;
        _p = _documento.NovaPagina();
    }

    /// <summary>O arquivo PDF do relatório do ano.</summary>
    public static byte[] Gerar(RelatorioAnual r, IReadOnlyList<string> destaques, CabecalhoDoRelatorio c, FrasesRelatorioGastos t, FrasesCustos tc)
    {
        var pdf = new PdfDoRelatorioFinanceiro(r, destaques, c, t, tc);
        pdf.Montar();
        return pdf._documento.Gerar(Frases.Preencher(t.Rodape, ("fazenda", c.Fazenda), ("ano", r.Ano)), "Rebrota", c.Agora);
    }

    private void Montar()
    {
        CabecalhoGrande();
        Totais();
        Destaques();
        if (_r.Total > 0)
        {
            Grafico();
            TabelaDosMeses();
            PorTipo();
            PorLote();
        }
        ComoFunciona();
        Rodapes();
    }

    // ------------------------------------------------------------------ topo

    private void CabecalhoGrande()
    {
        _p.Marca(Margem, 32, 36);
        _p.Texto(Margem + 46, 57, "Rebrota", FontePdf.Negrito, 19, Verde700);
        _p.TextoADireita(Direita, 47, _t.Titulo, FontePdf.Negrito, 10.5, Texto1);
        _p.TextoADireita(Direita, 61, Frases.Preencher(_t.FeitoEm, ("data", Datas.PorExtenso(_c.Hoje, new DateOnly(1, 1, 1)))), FontePdf.Normal, 8.5, Texto2);
        _p.Linha(Margem, 82, Direita, 82, Verde100, 1.5);

        _y = 116;
        foreach (var linha in DocumentoPdf.Quebrar(_c.Fazenda, FontePdf.Negrito, 22, LarguraUtil))
        {
            _p.Texto(Margem, _y, linha, FontePdf.Negrito, 22, Texto1);
            _y += 26;
        }
        var sobre = string.Join(" · ", new[] { _c.Lugar, _c.Tamanho }.Where(s => !string.IsNullOrWhiteSpace(s)));
        if (sobre.Length > 0)
        {
            _p.Texto(Margem, _y - 6, sobre, FontePdf.Normal, 10, Texto2);
            _y += 12;
        }

        _y += 8;
        _p.Retangulo(Margem, _y, LarguraUtil, 44, Verde50, raio: 8);
        _p.Texto(Margem + 14, _y + 19, Frases.Preencher(_t.TituloAno, ("ano", _r.Ano)), FontePdf.Negrito, 14, Verde700);
        var periodo = _r.Ano < _c.Hoje.Year
            ? Frases.Preencher(_t.PeriodoAnoTodo, ("ano", _r.Ano))
            : Frases.Preencher(_t.PeriodoAteHoje, ("data", Datas.PorExtenso(_c.Hoje, new DateOnly(1, 1, 1))));
        _p.Texto(Margem + 14, _y + 34, periodo, FontePdf.Normal, 9.5, Texto2);
        _y += 58;
    }

    private void Totais()
    {
        var cartoes = new List<(string Rotulo, decimal Valor, CorPdf? Cor)>
        {
            (_r.Ano < _c.Hoje.Year ? _t.TotalDoAno : _t.TotalAteAgora, _r.Total, null),
            (_t.Fixos, _r.Fixos, CorFixos),
            (_t.Despesas, _r.Despesas, CorDespesas),
            (_t.Racao, _r.Racao, CorRacao),
        };
        if (_comIdas) cartoes.Add((_tc.IdasAFazenda, _r.Deslocamento, CorIdas));
        const double espaco = 8, altura = 56;
        var largura = (LarguraUtil - espaco * (cartoes.Count - 1)) / cartoes.Count;
        for (var i = 0; i < cartoes.Count; i++)
        {
            var (rotulo, valor, cor) = cartoes[i];
            var x = Margem + i * (largura + espaco);
            var principal = i == 0;
            _p.Retangulo(x, _y, largura, altura, principal ? Verde700 : Fundo, principal ? null : Linha, 0.75, 7);
            var rotuloX = x + 11;
            if (cor is { } c)
            {
                _p.Retangulo(x + 11, _y + 13, 7, 7, c, raio: 1.5);
                rotuloX += 11;
            }
            _p.Texto(rotuloX, _y + 19.5, Cortar(rotulo, FontePdf.Normal, 8.5, x + largura - 8 - rotuloX), FontePdf.Normal, 8.5, principal ? Verde100 : Texto2);
            var texto = Numeros.Reais(valor);
            var tamanho = 14.0;
            while (tamanho > 8 && DocumentoPdf.Medir(texto, FontePdf.Negrito, tamanho) > largura - 22) tamanho -= 0.5;
            _p.Texto(x + 11, _y + 41, texto, FontePdf.Negrito, tamanho, principal ? Branco : Texto1);
        }
        _y += altura + 14;
    }

    private void Destaques()
    {
        const double tamanho = 10, entre = 14.5;
        var linhas = _destaques.Select(d => DocumentoPdf.Quebrar(d, FontePdf.Normal, tamanho, LarguraUtil - 44)).ToList();
        var altura = 34 + linhas.Sum(l => l.Count * entre) + 6;
        _p.Retangulo(Margem, _y, LarguraUtil, altura, Branco, Linha, 0.75, 8);
        _p.Retangulo(Margem, _y, 4, altura, Verde600, raio: 2);
        _p.Texto(Margem + 18, _y + 21, _t.Destaques, FontePdf.Negrito, 11.5, Verde700);
        var y = _y + 40;
        foreach (var frase in linhas)
        {
            _p.Bolinha(Margem + 22, y - 3.4, 2.2, Verde600);
            foreach (var linha in frase)
            {
                _p.Texto(Margem + 32, y, linha, FontePdf.Normal, tamanho, Texto1);
                y += entre;
            }
        }
        _y += altura + 18;
    }

    // ------------------------------------------------------------------ gráfico

    private void Grafico()
    {
        const double alturaPlot = 150, eixo = 54;
        Garantir(32 + 20 + alturaPlot + 26);
        TituloDaSecao(_t.PorMes);

        // Legenda: só as partes que tiveram gasto
        var partes = new List<(string Nome, CorPdf Cor, Func<MesFinanceiro, decimal> Valor)>();
        if (_r.Fixos > 0) partes.Add((_t.Fixos, CorFixos, m => m.Fixos));
        if (_r.Despesas > 0) partes.Add((_t.Despesas, CorDespesas, m => m.Despesas));
        if (_r.Racao > 0) partes.Add((_t.Racao, CorRacao, m => m.Racao));
        if (_comIdas) partes.Add((_tc.IdasAFazenda, CorIdas, m => m.Deslocamento));
        var x = Margem;
        foreach (var (nome, cor, _) in partes)
        {
            _p.Retangulo(x, _y - 7, 8, 8, cor, raio: 1.5);
            _p.Texto(x + 12, _y, nome, FontePdf.Normal, 8.5, Texto2);
            x += 12 + DocumentoPdf.Medir(nome, FontePdf.Normal, 8.5) + 16;
        }
        _y += 18;

        var topo = _y;
        var baseDoPlot = topo + alturaPlot;
        var passo = Passo(_r.Meses.Max(m => m.Total));
        var faixas = Math.Max(1, (int)Math.Ceiling(_r.Meses.Max(m => m.Total) / passo));
        var maximo = passo * faixas;
        var inicio = Margem + eixo;
        var largura = Direita - inicio;
        for (var i = 0; i <= faixas; i++)
        {
            var valor = passo * i;
            var yl = baseDoPlot - alturaPlot * i / faixas;
            _p.Linha(inicio, yl, Direita, yl, i == 0 ? Texto3 : Linha, i == 0 ? 0.75 : 0.5);
            _p.TextoADireita(inicio - 6, yl + 2.5, Curto(valor), FontePdf.Normal, 7, Texto2);
        }

        var vaga = largura / 12;
        var barra = vaga * 0.58;
        for (var mes = 1; mes <= 12; mes++)
        {
            var centro = inicio + vaga * (mes - 0.5);
            var m = _r.Meses.FirstOrDefault(x => x.Mes == mes);
            _p.TextoCentrado(centro, baseDoPlot + 12, Datas.MesesCurtos[mes - 1], FontePdf.Normal, 7.5, m is null ? Texto3 : Texto2);
            if (m is null || m.Total <= 0 || maximo <= 0) continue;
            var empilhado = 0.0;
            var comValor = partes.Where(p => p.Valor(m) > 0).ToList();
            for (var i = 0; i < comValor.Count; i++)
            {
                var altura = (double)(comValor[i].Valor(m) / maximo) * alturaPlot;
                var yTopo = baseDoPlot - empilhado - altura;
                if (i == comValor.Count - 1) _p.BarraArredondadaEmCima(centro - barra / 2, yTopo, barra, altura, comValor[i].Cor, 3);
                else _p.Retangulo(centro - barra / 2, yTopo, barra, altura, comValor[i].Cor);
                // Um fio branco entre as partes, para separar uma da outra
                if (i > 0) _p.Linha(centro - barra / 2, baseDoPlot - empilhado, centro + barra / 2, baseDoPlot - empilhado, Branco, 1);
                empilhado += altura;
            }
            _p.TextoCentrado(centro, baseDoPlot - empilhado - 4, Curto(m.Total), FontePdf.Negrito, 6.5, Texto1);
        }
        _y = baseDoPlot + 30;
    }

    /// <summary>
    /// O passo das linhas do gráfico: um número redondo (1, 2, 2,5 ou 5 vezes 10ⁿ) que divide o maior mês em até quatro
    /// faixas, para as marcas do eixo serem "R$ 2 mil, R$ 4 mil" e não "R$ 1,3 mil".
    /// </summary>
    internal static decimal Passo(decimal maior)
    {
        if (maior <= 0) return 1;
        var bruto = maior / 4;
        var potencia = (decimal)Math.Pow(10, Math.Floor(Math.Log10((double)bruto)));
        foreach (var multiplo in new[] { 1m, 2m, 2.5m, 5m })
            if (multiplo * potencia >= bruto) return multiplo * potencia;
        return 10 * potencia;
    }

    /// <summary>"R$ 850", "R$ 8,2 mil", "R$ 125 mil", "R$ 1,2 mi": o valor curto do gráfico.</summary>
    internal static string Curto(decimal valor) => valor switch
    {
        < 1000 => Numeros.ReaisRedondo(valor),
        < 100_000 => "R$ " + Numeros.UmaCasa(Math.Round(valor / 1000, 1, MidpointRounding.AwayFromZero)) + " mil",
        < 1_000_000 => "R$ " + Math.Round(valor / 1000, 0, MidpointRounding.AwayFromZero).ToString("0", Numeros.PtBr) + " mil",
        _ => "R$ " + Numeros.UmaCasa(Math.Round(valor / 1_000_000, 1, MidpointRounding.AwayFromZero)) + " mi",
    };

    // ------------------------------------------------------------------ tabela mês a mês

    private void TabelaDosMeses()
    {
        const double altura = 16.5;
        var colunas = new List<(string Nome, Func<MesFinanceiro, decimal> Valor, decimal Total)>
        {
            (_t.Fixos, m => m.Fixos, _r.Fixos),
            (_t.Despesas, m => m.Despesas, _r.Despesas),
            (_t.RacaoCurto, m => m.Racao, _r.Racao),
        };
        if (_comIdas) colunas.Add((_tc.IdasAFazenda, m => m.Deslocamento, _r.Deslocamento));
        colunas.Add((_t.Total, m => m.Total, _r.Total));
        Garantir(36 + altura * (_r.Meses.Count + 2) + 10);
        TituloDaSecao(_t.MesAMes);

        const double primeira = 96;
        var larguraColuna = (LarguraUtil - primeira) / colunas.Count;
        double FimDaColuna(int i) => Margem + primeira + larguraColuna * (i + 1) - 10;

        _p.Retangulo(Margem, _y, LarguraUtil, altura + 2, Verde700, raio: 4);
        _p.Texto(Margem + 10, _y + 13, _t.Mes, FontePdf.Negrito, 8.5, Branco);
        for (var i = 0; i < colunas.Count; i++)
            _p.TextoADireita(FimDaColuna(i), _y + 13, Cortar(colunas[i].Nome, FontePdf.Negrito, 8.5, larguraColuna - 12), FontePdf.Negrito, 8.5, Branco);
        _y += altura + 2;

        for (var linha = 0; linha < _r.Meses.Count; linha++)
        {
            var m = _r.Meses[linha];
            if (linha % 2 == 1) _p.Retangulo(Margem, _y, LarguraUtil, altura, Fundo);
            var vazio = m.Total <= 0;
            _p.Texto(Margem + 10, _y + 11.5, Datas.Maiuscula(Datas.NomeDoMes(m.Mes)), FontePdf.Normal, 9, vazio ? Texto3 : Texto1);
            for (var i = 0; i < colunas.Count; i++)
            {
                var valor = colunas[i].Valor(m);
                var ultima = i == colunas.Count - 1;
                _p.TextoADireita(FimDaColuna(i), _y + 11.5, valor > 0 ? Numeros.Reais(valor) : _t.NadaNoMes,
                    ultima && valor > 0 ? FontePdf.Negrito : FontePdf.Normal, 9, valor > 0 ? Texto1 : Texto3);
            }
            _y += altura;
        }

        _p.Linha(Margem, _y, Direita, _y, Verde700, 1);
        _p.Retangulo(Margem, _y + 0.5, LarguraUtil, altura + 2, Verde50);
        _p.Texto(Margem + 10, _y + 13, _t.Total, FontePdf.Negrito, 9, Texto1);
        for (var i = 0; i < colunas.Count; i++)
            _p.TextoADireita(FimDaColuna(i), _y + 13, Numeros.Reais(colunas[i].Total), FontePdf.Negrito, 9, Texto1);
        _y += altura + 24;
    }

    // ------------------------------------------------------------------ por tipo e por lote

    private void PorTipo()
    {
        if (_r.PorTipo.Count == 0) return;
        Garantir(36 + 20 + 16 * 3);
        TituloDaSecao(_t.PorTipo);
        var maior = _r.PorTipo.Max(x => x.Valor);
        var inicioBarra = Margem + 196;
        const double larguraBarra = 150;
        var fimDaParte = inicioBarra + larguraBarra + 62;
        foreach (var grupo in _r.PorTipo.GroupBy(x => x.Grupo))
        {
            Garantir(20 + 16);
            _p.Texto(Margem, _y + 8, grupo.Key.ToUpperInvariant(), FontePdf.Negrito, 7.5, Texto2);
            _y += 14;
            var cor = grupo.Key switch
            {
                RelatorioFinanceiro.GrupoFixos => CorFixos,
                RelatorioFinanceiro.GrupoDespesas => CorDespesas,
                RelatorioFinanceiro.GrupoDeslocamento => CorIdas,
                _ => CorRacao,
            };
            foreach (var tipo in grupo)
            {
                Garantir(16);
                _p.Texto(Margem, _y + 11, Cortar(tipo.Tipo, FontePdf.Normal, 9.5, 188), FontePdf.Normal, 9.5, Texto1);
                _p.Retangulo(inicioBarra, _y + 4, larguraBarra, 8, Fundo, raio: 2);
                _p.Retangulo(inicioBarra, _y + 4, Math.Max(2, larguraBarra * (double)(tipo.Valor / maior)), 8, cor, raio: 2);
                _p.TextoADireita(fimDaParte, _y + 11, RelatorioFinanceiro.Porcento(tipo.Valor / _r.Total, _t), FontePdf.Normal, 8.5, Texto2);
                _p.TextoADireita(Direita, _y + 11, Numeros.Reais(tipo.Valor), FontePdf.Normal, 9.5, Texto1);
                _y += 16;
            }
            _y += 3;
        }
        _p.Texto(fimDaParte - DocumentoPdf.Medir(_t.ParteDoTotal, FontePdf.Normal, 7.5), _y + 4, _t.ParteDoTotal, FontePdf.Normal, 7.5, Texto3);
        _y += 20;
    }

    private void PorLote()
    {
        if (_r.PorLote.Count == 0) return;
        Garantir(36 + 18 * Math.Min(3, _r.PorLote.Count) + 30);
        TituloDaSecao(_t.PorLote);
        foreach (var lote in _r.PorLote)
        {
            Garantir(18);
            _p.Texto(Margem, _y + 12, Cortar(lote.Nome, FontePdf.Normal, 9.5, 300), FontePdf.Normal, 9.5, Texto1);
            if (_r.Despesas > 0)
                _p.TextoADireita(Direita - 100, _y + 12, RelatorioFinanceiro.Porcento(lote.Valor / _r.Despesas, _t), FontePdf.Normal, 8.5, Texto2);
            _p.TextoADireita(Direita, _y + 12, Numeros.Reais(lote.Valor), FontePdf.Normal, 9.5, Texto1);
            _p.Linha(Margem, _y + 17, Direita, _y + 17, Linha, 0.5);
            _y += 18;
        }
        _y += 6;
        Paragrafo(_tc.RelatorioNotaLotes, 8.5, Texto2);
        _y += 10;
    }

    private void ComoFunciona()
    {
        var paragrafos = new List<string> { _tc.RelatorioExplicacao };
        if (_comIdas) paragrafos.Add(_tc.IdasNota);
        // O título não fica sozinho no pé da página: vai com as duas primeiras linhas
        Garantir(22 + 12 * 2);
        _p.Texto(Margem, _y + 10, _t.ComoFunciona, FontePdf.Negrito, 10, Texto1);
        _y += 22;
        foreach (var p in paragrafos)
        {
            Paragrafo(p, 8.5, Texto2);
            _y += 4;
        }
    }

    // ------------------------------------------------------------------ páginas

    private void TituloDaSecao(string titulo)
    {
        _p.Texto(Margem, _y + 12, titulo, FontePdf.Negrito, 13, Texto1);
        _y += 26;
    }

    private void Paragrafo(string texto, double tamanho, CorPdf cor)
    {
        foreach (var linha in DocumentoPdf.Quebrar(texto, FontePdf.Normal, tamanho, LarguraUtil))
        {
            Garantir(tamanho + 4);
            _p.Texto(Margem, _y + tamanho, linha, FontePdf.Normal, tamanho, cor);
            _y += tamanho + 3.5;
        }
    }

    /// <summary>Se o que vem não cabe no resto da página, começa outra (com o topo pequeno).</summary>
    private void Garantir(double altura)
    {
        if (_y + altura <= Fim) return;
        _p = _documento.NovaPagina();
        _p.Marca(Margem, 30, 20);
        _p.Texto(Margem + 27, 45, "Rebrota", FontePdf.Negrito, 12, Verde700);
        _p.TextoADireita(Direita, 44, Cortar($"{_c.Fazenda} · {Frases.Preencher(_t.TituloAno, ("ano", _r.Ano))}", FontePdf.Normal, 8.5, LarguraUtil - 90),
            FontePdf.Normal, 8.5, Texto2);
        _p.Linha(Margem, 60, Direita, 60, Verde100, 1);
        _y = 80;
    }

    private void Rodapes()
    {
        var rodape = Frases.Preencher(_t.Rodape, ("fazenda", _c.Fazenda), ("ano", _r.Ano));
        var total = _documento.Paginas.Count;
        for (var i = 0; i < total; i++)
        {
            var p = _documento.Paginas[i];
            p.Linha(Margem, 806, Direita, 806, Linha, 0.5);
            p.Texto(Margem, 819, Cortar(rodape, FontePdf.Normal, 7.5, LarguraUtil - 80), FontePdf.Normal, 7.5, Texto3);
            p.TextoADireita(Direita, 819, Frases.Preencher(_t.Pagina, ("n", i + 1), ("total", total)), FontePdf.Normal, 7.5, Texto3);
        }
    }

    /// <summary>O texto cortado com reticências se não cabe em <paramref name="largura"/>.</summary>
    private static string Cortar(string texto, FontePdf fonte, double tamanho, double largura)
    {
        if (DocumentoPdf.Medir(texto, fonte, tamanho) <= largura) return texto;
        var cortado = texto;
        while (cortado.Length > 1 && DocumentoPdf.Medir(cortado + "…", fonte, tamanho) > largura) cortado = cortado[..^1];
        return cortado.TrimEnd() + "…";
    }
}
