using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Tests;

/// <summary>O solo de cada pasto e o exame de solo: "não sei" é resposta, a unidade do laudo não se adivinha e o app não receita nada.</summary>
public sealed class SoloTestes
{
    private static readonly ServicoSolo Servico = new(Frases.Padrao);
    private static readonly FrasesSolo Textos = Frases.Padrao.Solo;
    private static readonly DateOnly Hoje = new(2026, 12, 28);

    private static SoloDigitado Digitado(string? terra = null, string? pedra = null, string? rasa = null, string? empoca = null, string? partes = null,
        string? capim = null, string? outro = null) => new(terra, pedra, rasa, empoca, partes, capim, outro);

    private static ExameDigitado Laudo(string? areia = null, string? argila = null, string? textura = null, string? ph = null, string? phEm = null,
        string? fosforo = null, string? potassio = null, string? potassioEm = null, string? aluminio = null, string? aluminioEm = null, string? v = null,
        string? laboratorio = null) => new(laboratorio, areia, argila, textura, ph, phEm, fosforo, potassio, potassioEm, aluminio, aluminioEm, v, null);

    private static Dictionary<string, string> Erros(SoloDigitado d)
    {
        var erros = new Dictionary<string, string>();
        Servico.Ler(d, erros);
        return erros;
    }

    private static (NumerosDoExame Numeros, Dictionary<string, string> Erros) Ler(ExameDigitado d, DateOnly? data, bool temArquivo = false)
    {
        var erros = new Dictionary<string, string>();
        return (Servico.LerExame(d, data, temArquivo, Hoje, erros), erros);
    }

    [Fact]
    public void ArquivoDeFrases_PreencheTodasAsFrasesDoSolo()
    {
        var vazias = typeof(FrasesSolo).GetProperties().Where(p => p.PropertyType == typeof(string) && string.IsNullOrWhiteSpace((string)p.GetValue(Textos)!));
        Assert.Empty(vazias.Select(p => p.Name));
        Assert.NotEmpty(Textos.ExamePassos);
    }

    [Fact]
    public void Ler_GuardaOQueSabe_ENaoSeiFicaNulo()
    {
        var erros = new Dictionary<string, string>();
        var r = Servico.Ler(Digitado("barro", "muita", "sim", "nao_sei", null, "outro", " Pangolão "), erros);
        Assert.Empty(erros);
        Assert.Equal(new RespostasDoSolo(TipoDeTerra.Barro, QuantaPedra.Muita, true, null, null, CapimDoPasto.Outro, "Pangolão"), r);
        // Volta para o formulário: o que não respondeu também é "não sei"
        Assert.Equal(Digitado("barro", "muita", "sim", "nao_sei", "nao_sei", "outro", "Pangolão"), ServicoSolo.ParaOFormulario(r));
    }

    [Fact]
    public void Ler_TudoNaoSei_Vale_EmBrancoNao()
    {
        Assert.Empty(Erros(Digitado("nao_sei", "nao_sei", "nao_sei", "nao_sei", "nao_sei", "nao_sei")));
        Assert.Equal(Textos.ErroNenhuma, Erros(Digitado())["Terra"]);
        // Só o nome do capim, sem escolher "outro", não é resposta
        Assert.Contains("Terra", Erros(Digitado(outro: "buffel")));
    }

    [Theory]
    [InlineData("Barro", null, null, "Terra")]
    [InlineData("argila", null, null, "Terra")]
    [InlineData(null, "3", null, "Pedra")]
    [InlineData(null, null, "talvez", "Rasa")]
    public void Ler_ValorForaDaLista_EErroNoCampo(string? terra, string? pedra, string? rasa, string campo) =>
        Assert.Equal(Textos.ErroOpcao, Assert.Single(Erros(Digitado(terra, pedra, rasa)), e => e.Key == campo).Value);

    [Fact]
    public void Ler_NomeDoCapimComprido_EErro_EForaDoOutroNaoFica()
    {
        Assert.Contains("CapimOutro", Erros(Digitado(capim: "outro", outro: new string('a', 41))));
        Assert.Null(Servico.Ler(Digitado(capim: "buffel", outro: "sobra"), new Dictionary<string, string>()).CapimOutro);
    }

    [Fact]
    public void Resumo_SoDizOQueSabe()
    {
        Assert.Equal("Barro, com muita pedra, terra rasa, empoça água",
            Servico.Resumo(new(TipoDeTerra.Barro, QuantaPedra.Muita, true, true, null, null, null)));
        Assert.Equal("Quase sem pedra, não empoça água", Servico.Resumo(new(null, QuantaPedra.QuaseNada, null, false, null, null, null)));
        Assert.Equal(Textos.ResumoNaoSabe, Servico.Resumo(new(null, null, null, null, true, CapimDoPasto.Buffel, null)));
    }

    [Fact]
    public void Detalhes_DizemOCapimAsPartesEQuemRespondeu()
    {
        var solo = new SoloDoPasto(Guid.NewGuid(), new(TipoDeTerra.Areia, null, null, null, true, CapimDoPasto.Outro, "Pangolão"), "Cássio", new(2026, 12, 3));
        Assert.Equal([Textos.PartesDiferentesFrase, "Capim que mais tem: Pangolão.", "Respondido por Cássio em 3 de dezembro."], Servico.Detalhes(solo, Hoje));
    }

    [Fact]
    public void Andamento_ContaOsPastos()
    {
        Assert.Equal("3 de 8 pastos com a terra contada.", Servico.Andamento(3, 8));
        Assert.Equal(Textos.TodosRespondidos, Servico.Andamento(8, 8));
        Assert.NotEqual(Textos.TodosRespondidos, Servico.Andamento(0, 0));
    }

    [Fact]
    public void Exame_SoOLaudo_OuSoUmNumero_Basta_MasVazioNao()
    {
        Assert.Empty(Ler(Laudo(), Hoje, temArquivo: true).Erros);
        Assert.Empty(Ler(Laudo(fosforo: "3,5"), Hoje).Erros);
        Assert.Equal(Textos.ErroSemLaudo, Ler(Laudo(), Hoje).Erros["Arquivo"]);
    }

    [Fact]
    public void Exame_NumeroSemUnidade_NaoAdivinha()
    {
        var (_, erros) = Ler(Laudo(areia: "720", ph: "5,4", potassio: "60", aluminio: "0,3"), Hoje);
        Assert.Equal(["AluminioUnidade", "PhMedidoEm", "PotassioUnidade", "TexturaUnidade"], erros.Keys.Order());
        // Unidade sem número: não é erro e não fica
        Assert.Null(Ler(Laudo(fosforo: "2", textura: "g_por_kg"), Hoje).Numeros.TexturaUnidade);
        // O alumínio em mg por litro não existe em laudo
        Assert.Contains("AluminioUnidade", Ler(Laudo(aluminio: "3", aluminioEm: "mg_por_litro"), Hoje).Erros.Keys);
    }

    [Theory]
    [InlineData("72", "20", "por_cento", null)]
    [InlineData("720", "200", "g_por_kg", null)]
    [InlineData("720", "200", "por_cento", "Areia")]
    [InlineData("80", "30", "por_cento", "Argila")]
    [InlineData("800", "300", "g_por_kg", "Argila")]
    [InlineData("-1", null, "g_por_kg", "Areia")]
    [InlineData("muita", null, "g_por_kg", "Areia")]
    public void Exame_AreiaEArgila_CabemNoTotalDaUnidade(string areia, string? argila, string unidade, string? campo)
    {
        var (_, erros) = Ler(Laudo(areia, argila, unidade), Hoje);
        if (campo is null) Assert.Empty(erros);
        else Assert.Contains(campo, erros.Keys);
    }

    [Fact]
    public void Exame_DiaPhESaturacao_SaoConferidos()
    {
        Assert.Contains("Data", Ler(Laudo(fosforo: "2"), null).Erros.Keys);
        Assert.Equal(Textos.ErroDataFutura, Ler(Laudo(fosforo: "2"), Hoje.AddDays(1)).Erros["Data"]);
        Assert.Equal(Textos.ErroDataAntiga, Ler(Laudo(fosforo: "2"), new(1926, 1, 1)).Erros["Data"]);
        Assert.Equal(Textos.ErroPh, Ler(Laudo(ph: "54", phEm: "agua"), Hoje).Erros["Ph"]);
        Assert.Contains("SaturacaoBases", Ler(Laudo(v: "101"), Hoje).Erros.Keys);
        Assert.Contains("Laboratorio", Ler(Laudo(fosforo: "2", laboratorio: new string('a', 81)), Hoje).Erros.Keys);
    }

    [Fact]
    public void Linhas_SoOsInformados_ComAUnidadeDoLaudo()
    {
        var (n, erros) = Ler(Laudo("720", "180,5", "g_por_kg", "5,4", "cloreto", "3,25", "0,2", "cmolc_por_litro", "0", "mmolc_por_litro", "45"), Hoje);
        Assert.Empty(erros);
        Assert.Equal(["Areia: 720 g/kg", "Argila: 180,5 g/kg", "pH: 5,4 (em cloreto de cálcio)", "Fósforo: 3,25 mg/dm³", "Potássio: 0,2 cmolc/dm³",
            "Alumínio: 0 mmolc/dm³", "Saturação por bases: 45 %"], Servico.Linhas(n).Select(l => $"{l.Nome}: {l.Valor}"));
        Assert.Empty(Servico.Linhas(new()));
    }
}
