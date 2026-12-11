using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;

namespace Rebrota.Core.Servicos;

/// <summary>O formulário do catálogo de protocolos, como chega da tela (tudo texto, para validar aqui).</summary>
public sealed record FormModeloProtocolo(string? Nome, string? Fase, IReadOnlyList<string> Para, string? ComoDar, string? Cuidados, string? AvisoRegiao,
    string? Fonte, string? FonteLink, bool AValidar, string? Nota, bool Publicado, string? Ordem, IReadOnlyList<(string? Min, string? Max)> Semanas);

/// <summary>O que a fazenda vê do catálogo: os modelos para copiar (os que ela ainda não tem) e as orientações.</summary>
public sealed record CatalogoDaFazenda(IReadOnlyList<ModeloProtocolo> Modelos, IReadOnlyList<ModeloProtocolo> Orientacoes);

/// <summary>
/// Regras do catálogo de protocolos da área técnica, sem banco: a validação do formulário e o recorte que cada
/// fazenda vê (pelo que o dono cria). Os textos de erro são da área técnica.
/// </summary>
public static class ServicoCatalogoProtocolos
{
    /// <summary>
    /// Só os publicados, para quem cria o que o modelo serve (sem resposta: todos). Modelos que a fazenda já tem
    /// (pelo nome) saem da lista para copiar; as orientações ficam sempre.
    /// </summary>
    public static CatalogoDaFazenda ParaFazenda(IEnumerable<ModeloProtocolo> catalogo, IReadOnlyCollection<Criacao> cria, IEnumerable<string> nomesDaFazenda)
    {
        var tem = nomesDaFazenda.Select(n => n.Trim()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var servem = catalogo.Where(m => m.Publicado && m.Serve(cria)).OrderBy(m => m.Ordem).ToList();
        return new([.. servem.Where(m => !m.Orientacao && !tem.Contains(m.Nome.Trim()))], [.. servem.Where(m => m.Orientacao)]);
    }

    /// <summary>
    /// O que a fazenda cria, pelos lotes ativos: bovino pela finalidade do lote (corte ou leite), cabras e ovelhas
    /// pela categoria. Lote misto ou "outros" não diz a espécie. Vale quando o dono não respondeu "o que você cria"
    /// (conta de antes da pergunta), para ele não ver protocolo de bicho que não tem.
    /// </summary>
    public static IReadOnlyList<Criacao> CriaDoRebanho(IEnumerable<(CategoriaLote Categoria, FinalidadeLote Finalidade)> lotes) =>
        [.. lotes.Select(l => l.Categoria.Especie() switch
            {
                Especie.Bovino => l.Finalidade == FinalidadeLote.Leite ? Criacao.Leite : Criacao.Corte,
                Especie.Caprino => Criacao.Caprinos,
                Especie.Ovino => Criacao.Ovinos,
                _ => (Criacao?)null,
            }).OfType<Criacao>().Distinct().Order()];

    /// <summary>
    /// Valida o formulário. As semanas seguem as regras do protocolo da fazenda (para a cópia sempre caber), mas
    /// podem ficar todas vazias: aí é uma orientação. Erros por campo ("Nome", "Para", "Semanas[i]"...).
    /// </summary>
    public static (DadosModeloProtocolo? Dados, IReadOnlyList<SemanaProtocolo> Semanas, Dictionary<string, string> Erros) Validar(FormModeloProtocolo f)
    {
        var (semanas, erros) = ServicoProtocolo.Validar(f.Nome, f.Semanas, []);
        // Sem nenhuma semana é orientação, não erro
        erros.Remove("Semanas");

        var fase = ValoresBanco.TentarDoBanco<FaseProtocolo>(f.Fase, out var faseLida) ? faseLida : (FaseProtocolo?)null;
        if (fase is null) erros["Fase"] = "Escolha a fase.";

        var para = new List<Criacao>();
        foreach (var p in f.Para)
            if (ValoresBanco.TentarDoBanco<Criacao>(p, out var c)) para.Add(c);
        if (para.Count == 0) erros["Para"] = "Marque para quem serve (pelo menos um).";

        Texto("ComoDar", f.ComoDar, obrigatorio: true, 3, 600, "Diga como dar, ex.: À vontade no cocho, no pasto.");
        Texto("Cuidados", f.Cuidados, obrigatorio: false, 3, 900, null);
        Texto("AvisoRegiao", f.AvisoRegiao, obrigatorio: false, 3, 300, null);
        Texto("Fonte", f.Fonte, obrigatorio: true, 3, 400, "Cite a publicação: autor ou unidade da Embrapa, título e ano.");
        Texto("Nota", f.Nota, obrigatorio: false, 1, 600, null);

        var link = f.FonteLink?.Trim();
        if (!string.IsNullOrEmpty(link) && (!Uri.TryCreate(link, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps || link.Any(char.IsWhiteSpace)))
            erros["FonteLink"] = "Use o endereço completo, começando com https://";

        var ordem = 100;
        if (!string.IsNullOrWhiteSpace(f.Ordem) && (!int.TryParse(f.Ordem.Trim(), out ordem) || ordem is < 0 or > 9999))
            erros["Ordem"] = "Use um número de 0 a 9999 (menor aparece primeiro).";

        if (erros.Count > 0) return (null, semanas, erros);
        return (new DadosModeloProtocolo(f.Nome!.Trim(), fase!.Value, para, f.ComoDar!.Trim(), Opcional(f.Cuidados), Opcional(f.AvisoRegiao),
            f.Fonte!.Trim(), string.IsNullOrEmpty(link) ? null : link, f.AValidar, Opcional(f.Nota), f.Publicado, ordem), semanas, erros);

        static string? Opcional(string? v) => string.IsNullOrWhiteSpace(v) ? null : v.Trim();

        void Texto(string campo, string? valor, bool obrigatorio, int minimo, int maximo, string? faltou)
        {
            var limpo = valor?.Trim() ?? "";
            if (limpo.Length == 0)
            {
                if (obrigatorio) erros[campo] = faltou!;
            }
            else if (limpo.Length < minimo) erros[campo] = $"Escreva pelo menos {minimo} letras.";
            else if (limpo.Length > maximo) erros[campo] = $"Use até {maximo} letras.";
        }
    }
}
