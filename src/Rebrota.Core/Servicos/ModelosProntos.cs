using System.Text.Json;
using Rebrota.Core.Dominio;

namespace Rebrota.Core.Servicos;

/// <summary>O tamanho do curral de manejo pronto: até 50, 150 ou 300 cabeças.</summary>
public enum TamanhoCurral { Pequeno, Medio, Grande }

/// <summary>
/// Uma peça do modelo pronto, em metros, com o meio do modelo no zero (x para o leste, y para o norte). Peça de ponto:
/// um ponto só (o meio dela), com largura, comprimento e giro (0° = comprimento para o norte).
/// </summary>
public sealed record PecaDoModelo(ModeloPeca Modelo, string? Rotulo, IReadOnlyList<(double X, double Y)> Pontos,
    decimal? Largura = null, decimal? Comprimento = null, decimal? Rotacao = null);

/// <summary>
/// O curral de manejo pronto para pôr no mapa e ajustar: curral de espera (cerca de 2,5 m² por cabeça), seringa, brete,
/// tronco, balança, apartação e embarcadouro, em fila de oeste para leste, com as porteiras que fazem o gado passar de
/// um para o outro, cocho e bebedouro. O produtor põe onde quiser, gira e muda cada peça depois, como se tivesse
/// desenhado.
/// </summary>
public static class ModelosProntos
{
    // As medidas de cada tamanho: o curral de espera (W × D), a seringa (comprimento e boca), o brete e a apartação
    private sealed record Medidas(double W, double D, double Seringa, double Boca, double Brete, int Currais, double CurralX, double CurralY,
        int Cabecas);

    private static Medidas Do(TamanhoCurral tamanho) => tamanho switch
    {
        TamanhoCurral.Pequeno => new(12, 10, 4, 4, 6, 2, 6, 5, 50),
        TamanhoCurral.Medio => new(24, 16, 6, 6, 10, 2, 12, 8, 150),
        _ => new(32, 24, 7, 8, 12, 3, 12, 8, 300),
    };

    /// <summary>Quantas cabeças o tamanho manda.</summary>
    public static int Cabecas(TamanhoCurral tamanho) => Do(tamanho).Cabecas;

    /// <summary>A área do curral de espera, em m².</summary>
    public static double AreaEspera(TamanhoCurral tamanho) => Do(tamanho).W * Do(tamanho).D;

    public static IReadOnlyList<PecaDoModelo> Curral(TamanhoCurral tamanho, FrasesMelhorias t)
    {
        var m = Do(tamanho);
        var pecas = new List<PecaDoModelo>();
        var meio = m.D / 2;
        (double, double)[] Retangulo(double x0, double y0, double x1, double y1) => [(x0, y0), (x1, y0), (x1, y1), (x0, y1)];
        void Ponto(ModeloPeca modelo, double x, double y, decimal largura, decimal comprimento, decimal giro, string? rotulo = null) =>
            pecas.Add(new(modelo, rotulo, [(x, y)], largura, comprimento, giro));

        // Curral de espera, com a porteira de entrada no meio do lado oeste
        pecas.Add(new(ModeloPeca.Curral, t.ModeloEspera, Retangulo(0, 0, m.W, m.D)));
        Ponto(ModeloPeca.Porteira, 0, meio, 0.15m, 3m, 0);
        Ponto(ModeloPeca.Cocho, m.W * 0.3, m.D - 1, 0.6m, (decimal)Math.Min(5, m.W / 3), 90);
        Ponto(ModeloPeca.Bebedouro, m.W * 0.75, m.D * 0.25, 1m, 2m, 90);

        // Seringa (afunila até a largura do brete), aberta para o curral de espera por uma porteira da largura da boca
        var x = m.W;
        pecas.Add(new(ModeloPeca.Curral, t.ModeloSeringa, [(x, meio - m.Boca / 2), (x + m.Seringa, meio - 0.4), (x + m.Seringa, meio + 0.4), (x, meio + m.Boca / 2)]));
        Ponto(ModeloPeca.Porteira, x, meio, 0.15m, (decimal)m.Boca, 0);
        x += m.Seringa;
        // A porteira de guilhotina entre a seringa e o brete
        Ponto(ModeloPeca.Porteira, x, meio, 0.15m, 0.8m, 0);

        // Brete, tronco e balança em fila
        Ponto(ModeloPeca.Brete, x + m.Brete / 2, meio, 0.8m, (decimal)m.Brete, 90);
        x += m.Brete;
        Ponto(ModeloPeca.Tronco, x + 1.2, meio, 0.8m, 2.4m, 90);
        x += 2.4;
        Ponto(ModeloPeca.Balanca, x + 1.3, meio, 1m, 2.6m, 90);
        x += 2.6;

        // Apartação: os currais um do lado do outro, a porteira de apartar na saída da balança
        var baixo = meio - m.Currais * m.CurralY / 2;
        for (var i = 0; i < m.Currais; i++)
        {
            var y0 = baixo + i * m.CurralY;
            pecas.Add(new(ModeloPeca.Curral, Frases.Preencher(t.ModeloApartacao, ("n", i + 1)), Retangulo(x, y0, x + m.CurralX, y0 + m.CurralY)));
        }
        Ponto(ModeloPeca.Porteira, x, meio, 0.15m, 2m, 0);

        // Embarcadouro no curral de cima, com a porteira para a rampa
        var cima = baixo + (m.Currais - 0.5) * m.CurralY;
        Ponto(ModeloPeca.Porteira, x + m.CurralX, cima, 0.15m, 1m, 0);
        Ponto(ModeloPeca.Embarcadouro, x + m.CurralX + 3, cima, 1m, 6m, 90);

        // O meio do modelo no zero
        var todos = pecas.SelectMany(p => p.Pontos).ToList();
        var (cx, cy) = ((todos.Min(p => p.X) + todos.Max(p => p.X)) / 2, (todos.Min(p => p.Y) + todos.Max(p => p.Y)) / 2);
        return [.. pecas.Select(p => p with { Pontos = [.. p.Pontos.Select(q => (Math.Round(q.X - cx, 2), Math.Round(q.Y - cy, 2)))] })];
    }

    /// <summary>Os modelos prontos para o editor (só na obra de curral), com o nome, quantas cabeças e as peças.</summary>
    public static string ParaOEditor(TipoMelhoria tipo, FrasesMelhorias t)
    {
        if (tipo != TipoMelhoria.Curral) return "[]";
        return JsonSerializer.Serialize(Enum.GetValues<TamanhoCurral>().Select(tamanho => new
        {
            valor = tamanho.Banco(),
            nome = tamanho switch { TamanhoCurral.Pequeno => t.ModeloPequeno, TamanhoCurral.Medio => t.ModeloMedio, _ => t.ModeloGrande },
            detalhe = Frases.Preencher(t.ModeloDetalhe, ("n", Cabecas(tamanho)), ("area", ServicoMelhorias.AreaEmPalavras((decimal)AreaEspera(tamanho)))),
            pecas = Curral(tamanho, t).Select(p => new
            {
                modelo = p.Modelo.Banco(),
                rotulo = p.Rotulo,
                pontos = p.Pontos.Select(q => new[] { q.X, q.Y }),
                largura = p.Largura,
                comprimento = p.Comprimento,
                rotacao = p.Rotacao,
            }),
        }));
    }
}
