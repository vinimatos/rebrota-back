using System.Text.RegularExpressions;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Tests;

/// <summary>
/// Tela de entrar: é a primeira que o produtor vê, e a regra do produto vale nela também (sem sigla nem termo técnico).
/// Todas as frases vêm preenchidas do arquivo, e a recusa não diz qual campo errou.
/// </summary>
public sealed partial class FrasesEntrarTestes
{
    private static readonly FrasesEntrar Textos = Frases.Padrao.Entrar;

    private static IEnumerable<(string Nome, string Valor)> Todas() =>
        typeof(FrasesEntrar).GetProperties().Select(p => (p.Name, (string)p.GetValue(Textos)!));

    [Fact]
    public void ArquivoDeFrases_PreencheTodasAsFrasesDaTelaDeEntrar()
    {
        var vazias = Todas().Where(f => string.IsNullOrWhiteSpace(f.Valor)).Select(f => f.Nome).ToList();
        Assert.Empty(vazias);
        Assert.False(string.IsNullOrWhiteSpace(Frases.Padrao.SemSinal.EntrarSemSinal));
    }

    [Fact]
    public void TelaDeEntrar_NaoUsaSiglaNemTermoTecnico()
    {
        // WhatsApp é nome de aplicativo, não sigla; as demais palavras de duas ou mais maiúsculas seguidas são siglas.
        // O satélite pode aparecer (pedido do responsável, dezembro de 2026: a tela conta o que o Rebrota usa), mas em
        // palavras do produtor, sem o nome dos satélites nem a técnica da previsão.
        string[] termos = ["inteligência artificial", "aprendizado de máquina", "machine learning", "algoritmo", "índice",
            "GPS", "DDD", "NDVI", "CAR", "Sentinel", "Landsat"];
        foreach (var (nome, valor) in Todas())
        {
            foreach (var termo in termos)
                Assert.False(TemPalavra(valor, termo), $"{nome} usa \"{termo}\": {valor}");
            Assert.False(Sigla().IsMatch(valor), $"{nome} tem sigla: {valor}");
        }
    }

    [Fact]
    public void ComoEnxerga_NaoPrometeBiomassaNemQualidade()
    {
        // O satélite lê o verde e o capim seco em pé comparados com o próprio pasto; quilos de capim e qualidade
        // (proteína) a tela não mede, então a entrada não promete
        foreach (var (nome, valor) in Todas())
            foreach (var termo in new[] { "biomassa", "proteína", "qualidade", "kg" })
                Assert.False(TemPalavra(valor, termo), $"{nome} promete \"{termo}\": {valor}");
    }

    [Fact]
    public void Recusa_NaoDizQualCampoErrou()
    {
        Assert.Contains("Celular, e-mail ou senha", Textos.Recusado);
        Assert.DoesNotContain("não existe", Textos.Recusado, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("senha errada", Textos.Recusado, StringComparison.OrdinalIgnoreCase);
    }

    private static bool TemPalavra(string texto, string termo) =>
        Regex.IsMatch(texto, $@"(?<!\p{{L}}){Regex.Escape(termo)}(?!\p{{L}})", RegexOptions.IgnoreCase);

    [GeneratedRegex(@"\b\p{Lu}{2,}\b")]
    private static partial Regex Sigla();
}
