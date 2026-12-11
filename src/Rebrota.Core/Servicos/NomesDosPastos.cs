namespace Rebrota.Core.Servicos;

/// <summary>Um nome que já está tomado na fazenda e a área que o usa.</summary>
public sealed record NomeEmUso(Guid AreaId, string Nome);

/// <summary>
/// "Nomes dos pastos": o produtor troca o nome de uma ou de várias áreas de uma vez (o apelido que a fazenda usa).
/// Mesmas regras do nome da divisão (<see cref="ServicoDivisao.ValidarNome"/>): de 2 a 60 letras, sem repetir o nome
/// de outra área da fazenda, nem o de outra área renomeada junto.
/// </summary>
public static class NomesDosPastos
{
    /// <summary>
    /// Só o que mudou. <paramref name="atuais"/>: o nome de hoje de cada área da tela. Devolve o nome novo de cada
    /// área que mudou (sem espaços nas pontas) e o erro de cada área com problema.
    /// </summary>
    public static (Dictionary<Guid, string> Novos, Dictionary<Guid, string> Erros) Conferir(
        IReadOnlyDictionary<Guid, string?> digitados, IReadOnlyDictionary<Guid, string> atuais, IEnumerable<NomeEmUso> emUso)
    {
        var tomados = emUso.ToList();
        var novos = new Dictionary<Guid, string>();
        foreach (var (id, digitado) in digitados)
        {
            if (!atuais.TryGetValue(id, out var atual)) continue;
            var limpo = digitado?.Trim() ?? "";
            if (string.Equals(limpo, atual.Trim(), StringComparison.Ordinal)) continue;
            novos[id] = limpo;
        }

        var erros = new Dictionary<Guid, string>();
        foreach (var (id, nome) in novos)
        {
            var usados = new HashSet<string>(tomados.Where(t => t.AreaId != id).Select(t => t.Nome.Trim()), StringComparer.OrdinalIgnoreCase);
            usados.UnionWith(novos.Where(n => n.Key != id).Select(n => n.Value));
            if (ServicoDivisao.ValidarNome(nome, usados) is { } erro) erros[id] = erro;
        }
        foreach (var id in erros.Keys) novos.Remove(id);
        return (novos, erros);
    }
}
