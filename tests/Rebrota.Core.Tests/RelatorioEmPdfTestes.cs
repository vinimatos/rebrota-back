using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Tests;

/// <summary>O relatório de gastos em PDF: os destaques em frases, a comparação com o ano anterior e o arquivo.</summary>
public class RelatorioEmPdfTestes
{
    private static readonly DateOnly Hoje = new(2026, 11, 18);
    private static readonly FrasesRelatorioGastos T = Frases.Padrao.RelatorioGastos;
    private static readonly Guid Garrotes = Guid.NewGuid();
    private static readonly ProdutoRacao Engorda = new(TipoSuplemento.Racao, "Engorda");

    private static readonly CustoFixo[] Custos = [new(1, CategoriaCusto.MaoDeObra, "Vaqueiro", 1000, new DateOnly(2025, 1, 1), true, null)];

    private static readonly Despesa[] Despesas =
    [
        new(1, CategoriaDespesa.Medicamentos, "Vacina", 350, new DateOnly(2026, 11, 5), Garrotes, "Garrotes"),
        new(2, CategoriaDespesa.Compras, "Arame", 4000, new DateOnly(2026, 3, 10), null, null),
        new(3, CategoriaDespesa.Outros, null, 500, new DateOnly(2025, 3, 1), null, null),
        // Depois de 18 de novembro de 2025: fora do "mesmo período" de 2025
        new(4, CategoriaDespesa.Outros, null, 9000, new DateOnly(2025, 11, 25), null, null),
    ];

    private static readonly CompraRacao[] Compras = [new(1, Engorda, 1000, 2000, new DateOnly(2026, 11, 1))];

    [Fact]
    public void MesmoPeriodo_NoAnoEmCurso_VaiAteOMesmoDiaDoAnoPassado()
    {
        var anterior = RelatorioFinanceiro.MesmoPeriodoDoAnoAnterior(2026, Custos, Despesas, Compras, Hoje);
        Assert.NotNull(anterior);
        Assert.Equal(2025, anterior.Ano);
        // Janeiro a novembro de vaqueiro e a despesa de março; a de 25 de novembro ainda não tinha acontecido
        Assert.Equal(11 * 1000m + 500, anterior.Total);

        // Ano fechado: o ano anterior inteiro; sem nada lançado no anterior, nada a comparar
        Assert.Equal(12 * 1000m + 500 + 9000, RelatorioFinanceiro.MesmoPeriodoDoAnoAnterior(2025 + 1, Custos, Despesas, Compras, new DateOnly(2027, 2, 1))!.Total);
        Assert.Null(RelatorioFinanceiro.MesmoPeriodoDoAnoAnterior(2025, Custos, Despesas, Compras, Hoje));
    }

    [Fact]
    public void Destaques_ComparacaoMaiorMesMaiorParteMaiorTipoEMedia()
    {
        var r = RelatorioFinanceiro.Montar(2026, Custos, Despesas, Compras, Hoje);
        var anterior = RelatorioFinanceiro.MesmoPeriodoDoAnoAnterior(2026, Custos, Despesas, Compras, Hoje);
        var destaques = RelatorioFinanceiro.Destaques(r, anterior, T);

        // 2026: 11 mil de vaqueiro + 4.350 de despesas + 2 mil de ração = 17.350; 2025 no mesmo período: 11.500 (51% a mais)
        Assert.Equal(17_350m, r.Total);
        Assert.Equal(
        [
            "Gastou 51% a mais que no mesmo período de 2025, quando foram R$ 11.500,00.",
            "O mês de maior gasto foi março: R$ 5.000,00.",
            "A maior parte foi com os custos fixos: 63% do total.",
            "O que mais pesou: Mão de obra, com R$ 11.000,00.",
            "Em média, R$ 1.577,27 por mês.",
        ], destaques);
    }

    [Fact]
    public void Destaques_SemGasto_SoAFraseDeVazio_EQuaseIgualAoAnoPassado()
    {
        Assert.Equal([T.SemGastos], RelatorioFinanceiro.Destaques(RelatorioFinanceiro.Montar(2026, [], [], [], Hoje), null, T));

        Despesa[] parecidas = [new(1, CategoriaDespesa.Outros, null, 1000, new DateOnly(2025, 2, 1), null, null),
            new(2, CategoriaDespesa.Outros, null, 1010, new DateOnly(2026, 2, 1), null, null)];
        var r = RelatorioFinanceiro.Montar(2026, [], parecidas, [], Hoje);
        var destaques = RelatorioFinanceiro.Destaques(r, RelatorioFinanceiro.MesmoPeriodoDoAnoAnterior(2026, [], parecidas, [], Hoje), T);
        Assert.Equal("Gastou quase o mesmo que no mesmo período de 2025 (R$ 1.000,00).", destaques[0]);
        // Uma parte só e um tipo só: sem "maior parte" nem "o que mais pesou"
        Assert.DoesNotContain(destaques, d => d.StartsWith("A maior parte", StringComparison.Ordinal) || d.StartsWith("O que mais", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(0.004, "menos de 1%")]
    [InlineData(0.005, "1%")]
    [InlineData(0.634, "63%")]
    [InlineData(1, "100%")]
    public void Porcento(double fracao, string esperado) => Assert.Equal(esperado, RelatorioFinanceiro.Porcento((decimal)fracao, T));

    [Theory]
    [InlineData(850, "R$ 850")]
    [InlineData(8_240, "R$ 8,2 mil")]
    [InlineData(12_000, "R$ 12 mil")]
    [InlineData(125_400, "R$ 125 mil")]
    [InlineData(1_250_000, "R$ 1,3 mi")]
    public void ValorCurtoDoGrafico(double valor, string esperado) => Assert.Equal(esperado, PdfDoRelatorioFinanceiro.Curto((decimal)valor));

    [Theory]
    [InlineData(4159, 2000)]
    [InlineData(8119, 2500)]
    [InlineData(1000, 250)]
    [InlineData(37, 10)]
    public void PassoDoEixo_NumeroRedondoEmAteQuatroFaixas(double maior, double passo)
    {
        Assert.Equal((decimal)passo, PdfDoRelatorioFinanceiro.Passo((decimal)maior));
        Assert.True(Math.Ceiling(maior / passo) <= 4);
    }

    [Fact]
    public void Letras_MedidasDaHelveticaEAcentosDoPortugues()
    {
        // "Ração": R 722 + a 556 + ç (c) 500 + ã (a) 556 + o 556 = 2890 milésimos
        Assert.Equal(28.9, DocumentoPdf.Medir("Ração", FontePdf.Normal, 10), 3);
        Assert.Equal(DocumentoPdf.Medir("1.234,56", FontePdf.Negrito, 9), DocumentoPdf.Medir("9.999,99", FontePdf.Negrito, 9), 3);
        Assert.Equal(0xE7, DocumentoPdf.WinAnsi('ç'));
        Assert.Equal(0x96, DocumentoPdf.WinAnsi('–'));
        Assert.Equal((byte)'-', DocumentoPdf.WinAnsi('−'));

        var linhas = DocumentoPdf.Quebrar("Tudo o que a fazenda gastou no ano, mês a mês.", FontePdf.Normal, 10, 120);
        Assert.True(linhas.Count > 1);
        Assert.All(linhas, l => Assert.True(DocumentoPdf.Medir(l, FontePdf.Normal, 10) <= 120));
        Assert.Equal("Tudo o que a fazenda gastou no ano, mês a mês.", string.Join(" ", linhas));
    }

    [Fact]
    public void Pdf_ArquivoValido_ComAMarcaOsNumerosEAsPaginasNumeradas()
    {
        var r = RelatorioFinanceiro.Montar(2026, Custos, Despesas, Compras, Hoje);
        var destaques = RelatorioFinanceiro.Destaques(r, RelatorioFinanceiro.MesmoPeriodoDoAnoAnterior(2026, Custos, Despesas, Compras, Hoje), T);
        var pdf = PdfDoRelatorioFinanceiro.Gerar(r, destaques,
            new CabecalhoDoRelatorio("Fazenda São João", "Itapetinga - BA", "300 tarefas (130,7 ha)", Hoje, new DateTime(2026, 11, 18, 15, 0, 0, DateTimeKind.Utc)),
            T, Frases.Padrao.Custos);

        var texto = Encoding.Latin1.GetString(pdf);
        Assert.StartsWith("%PDF-1.4", texto, StringComparison.Ordinal);
        Assert.EndsWith("%%EOF\n", texto, StringComparison.Ordinal);

        // Cada entrada da tabela de posições aponta para o começo do seu objeto
        var inicioXref = int.Parse(Regex.Match(texto, @"startxref\n(\d+)").Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
        var entradas = Regex.Matches(texto[inicioXref..], @"(\d{10}) 00000 n").Select(m => int.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture)).ToList();
        for (var i = 0; i < entradas.Count; i++)
            Assert.StartsWith($"{i + 1} 0 obj", texto[entradas[i]..], StringComparison.Ordinal);

        var paginas = int.Parse(Regex.Match(texto, @"/Type /Pages .*?/Count (\d+)").Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
        Assert.True(paginas >= 2, $"{paginas} página(s)");

        // O conteúdo das páginas (comprimido): a marca (o degradê), a fazenda, o total e a numeração
        var conteudo = string.Concat(Regex.Matches(texto, @"stream\n(.*?)\nendstream", RegexOptions.Singleline)
            .Select(m => Descomprimir(Encoding.Latin1.GetBytes(m.Groups[1].Value))));
        Assert.Contains("/Sh1 sh", conteudo, StringComparison.Ordinal);
        Assert.Contains(Hex("Fazenda São João"), conteudo, StringComparison.Ordinal);
        Assert.Contains(Hex(Numeros.Reais(r.Total)), conteudo, StringComparison.Ordinal);
        Assert.Contains(Hex($"Página {paginas} de {paginas}"), conteudo, StringComparison.Ordinal);
        Assert.Contains(Hex(destaques[0]), conteudo, StringComparison.Ordinal);
    }

    [Fact]
    public void Pdf_SemGasto_UmaPaginaComOAviso()
    {
        var r = RelatorioFinanceiro.Montar(2026, [], [], [], Hoje);
        var pdf = PdfDoRelatorioFinanceiro.Gerar(r, RelatorioFinanceiro.Destaques(r, null, T),
            new CabecalhoDoRelatorio("Sítio", null, null, Hoje, DateTime.UtcNow), T, Frases.Padrao.Custos);
        var texto = Encoding.Latin1.GetString(pdf);
        Assert.Contains("/Count 1", texto, StringComparison.Ordinal);
    }

    private static string Hex(string texto) => string.Concat(texto.Select(c => DocumentoPdf.WinAnsi(c).ToString("X2", System.Globalization.CultureInfo.InvariantCulture)));

    private static string Descomprimir(byte[] dados)
    {
        using var entrada = new ZLibStream(new MemoryStream(dados), CompressionMode.Decompress);
        using var saida = new MemoryStream();
        entrada.CopyTo(saida);
        return Encoding.Latin1.GetString(saida.ToArray());
    }
}
