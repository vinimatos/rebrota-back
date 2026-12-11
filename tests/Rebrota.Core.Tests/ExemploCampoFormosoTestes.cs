using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;
using static Rebrota.Core.Tests.Montagem;

namespace Rebrota.Core.Tests;

/// <summary>
/// Reproduz o exemplo real da especificação: Fazenda Campo Formoso, 15/11/2026, foto de 8 de novembro.
/// O cartão mostra as frases na ordem fixa: como está, desde quando, ano passado, ritmo, significado e ação.
/// </summary>
public class ExemploCampoFormosoTestes
{
    private readonly LeituraDoPastoService _servico = new();

    [Fact]
    public void AreaAberta_CriticoComAsFrasesDoExemplo()
    {
        // Novembro: sete anos (2019–2025); o menor foi 0,24 e este ano está em 0,18
        var faixas = new List<FaixaMes>
        {
            Faixa(Indice.Ndvi, 11, new Dictionary<int, double>
            {
                [2019] = 0.30, [2020] = 0.28, [2021] = 0.33, [2022] = 0.26, [2023] = 0.24, [2024] = 0.31, [2025] = 0.29,
            }),
            FaixaEmVolta(Indice.Ndti, 11, 0.12),
            FaixaEmVolta(Indice.Ndvi, 7, 0.50),
            FaixaEmVolta(Indice.Ndvi, 8, 0.45),
            FaixaEmVolta(Indice.Ndvi, 9, 0.40),
            FaixaEmVolta(Indice.Ndvi, 10, 0.35),
        };
        var leituras = new List<LeituraPonto>
        {
            L(2026, 7, 12, 0.50),
            // Desde agosto abaixo do normal
            L(2026, 8, 10, 0.38), L(2026, 8, 26, 0.37),
            L(2026, 9, 14, 0.31),
            // Foto com nuvem: gravada, mas fora do que o produtor vê
            L(2026, 10, 2, 0.60, valida: false),
            L(2026, 10, 19, 0.26),
            // Capim seco em pé abaixo do normal (0,06 contra 0,12)
            L(2026, 11, 3, 0.19, ndti: 0.07), L(2026, 11, 8, 0.18, ndti: 0.06),
        };

        var situacao = _servico.Avaliar(AreaAberta, leituras, faixas, Hoje);

        Assert.Equal(Selo.Critico, situacao.Selo);
        Assert.Equal(Situacao.MuitoAbaixo, situacao.Situacao);
        Assert.Equal("O pasto está mais seco do que em qualquer novembro desde 2019.", situacao.FrasePrincipal);
        Assert.Equal("Secou cedo este ano: desde agosto está abaixo do normal.", situacao.DesdeQuando);
        // Novembro de 2025: 0,29 contra 0,18 agora
        Assert.Equal("No ano passado, nesta época, o pasto estava bem melhor.", situacao.AnoPassado);
        Assert.Equal("Tem pouco capim em pé e mais chão aparecendo.", situacao.Significado);
        Assert.Equal("Confira se o pasto está rapado e quanto gado está nele.", situacao.Acao);
        Assert.Equal(new DateOnly(2026, 11, 8), situacao.DataUltimaFoto);
        Assert.Equal(0, situacao.PosicaoEntreAnos);
        Assert.Equal(7, situacao.AnosComparados);
        Assert.Equal(0, situacao.Regua!.PosicaoAtual);
        Assert.Equal("2026 está mais seco que todos os 7 anos anteriores em novembro.", situacao.Regua.TextoAlternativo);
    }

    [Fact]
    public void Caatinga_AtencaoSoEm2023MaisSeca()
    {
        var faixas = new List<FaixaMes>
        {
            Faixa(Indice.Ndvi, 11, new Dictionary<int, double>
            {
                [2019] = 0.40, [2020] = 0.42, [2021] = 0.45, [2022] = 0.38, [2023] = 0.30, [2024] = 0.44, [2025] = 0.41,
            }),
            FaixaEmVolta(Indice.Ndvi, 10, 0.45),
        };
        var leituras = new List<LeituraPonto>
        {
            L(2026, 10, 20, 0.46),
            L(2026, 11, 2, 0.34), L(2026, 11, 8, 0.33),
        };

        var situacao = _servico.Avaliar(Caatinga, leituras, faixas, Hoje);

        Assert.Equal(Selo.Atencao, situacao.Selo);
        Assert.Equal("A caatinga perdeu folha mais cedo que o normal. Nesta época, só em 2023 ela estava mais seca.", situacao.FrasePrincipal);
        Assert.Null(situacao.DesdeQuando);
        Assert.Null(situacao.Significado);
        Assert.Equal("Fique de olho: a reserva de folha para a seca está menor este ano.", situacao.Acao);
        Assert.Equal(1, situacao.PosicaoEntreAnos);
    }
}
