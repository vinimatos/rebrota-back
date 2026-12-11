namespace Rebrota.Core.Dados;

/// <summary>
/// "Represa do produtor": a represa que aparece e conta para ele em qualquer tela (Água, Início, seca, simulador, água do
/// lote, nomes, mapa, qualidade da água, primeiros passos, curral). É a represa ativa que toca o desenho da fazenda (dentro
/// dela, mesmo fora de um pasto); sem o desenho da fazenda, todas contam. A achada pelo satélite fora da cerca (a margem do
/// script pega a aguada do vizinho) não aparece, nem como opção de água do lote ou do curral (decisão de produto).
/// <para>
/// O lote (ou curral) ligado antes a uma represa que deixou de contar (de fora, ou tirada da lista pelo produtor) não some
/// em silêncio: a ligação fica no banco, mas a tela e a conta leem <see cref="SoSeConta"/>, e o lote aparece como "sem
/// água informada", pedindo para dizer onde bebe.
/// </para>
/// A área técnica continua vendo e administrando todas (<c>RepositorioAreas.ListarDaFazendaAsync</c>).
/// </summary>
public static class RepresaDoProdutor
{
    /// <summary>
    /// Condição SQL sobre a represa de apelido <paramref name="represa"/> (já filtrada como ativa e do tipo represa por quem
    /// usa): verdadeira para a represa do produtor.
    /// </summary>
    public static string Condicao(string represa = "a") => $"""
        EXISTS (SELECT 1 FROM fazenda fz WHERE fz.id = {represa}.fazenda_id AND (fz.geom IS NULL OR ST_Intersects({represa}.geom, fz.geom)))
        """;

    /// <summary>
    /// A represa da <paramref name="coluna"/> (ex.: <c>l.represa_id</c>) quando ela conta para o produtor (ativa e do produtor);
    /// nula quando não conta: o lote ou curral fica como sem represa na tela e na conta.
    /// </summary>
    public static string SoSeConta(string coluna) =>
        $"(SELECT rp.id FROM area rp WHERE rp.id = {coluna} AND rp.tipo = 'represa' AND rp.ativa AND {Condicao("rp")})";
}
