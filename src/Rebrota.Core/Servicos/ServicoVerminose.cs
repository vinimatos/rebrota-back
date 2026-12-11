using Rebrota.Core.Dominio;
using static Rebrota.Core.Servicos.Frases;

namespace Rebrota.Core.Servicos;

/// <summary>Um lote ativo, com a categoria (de onde sai a espécie), para o risco de verme.</summary>
public sealed record LoteParaVerme(Guid Id, string Nome, CategoriaLote Categoria);

/// <summary>
/// Época de verme, sem banco e sem tela (entrega 5; é regra, não modelo). Depois de chuva que molhou o chão, com o
/// calor do sertão, as larvas do verme sobrevivem e se espalham no pasto. A regra lembra; não diagnostica nem indica
/// remédio: o que fazer é combinado com o veterinário.
/// <list type="bullet">
/// <item>Risco quando a chuva que molhou o chão (dias de <see cref="ServicoChuva.ChuvaQueMolha"/> mm ou mais) somou
/// <see cref="ChuvaDeRisco"/> mm ou mais nos últimos <see cref="DiasDeChuva"/> dias.</item>
/// <item>Lote vermifugado nos últimos <see cref="DiasProtegido"/> dias, ou com vermífugo já marcado para os próximos
/// <see cref="DiasDaDoseMarcada"/> dias (o calendário sanitário já lembra), fica de fora.</item>
/// <item>Cabras e ovelhas sentem mais (ponto mais alto, com o exame da pálpebra); gado e lotes sem espécie, outro ponto.</item>
/// </list>
/// Os números são ponto de partida para o profissional da área que acompanha a fazenda aprovar ou ajustar.
/// </summary>
public sealed class ServicoVerminose(Frases frases)
{
    public const double ChuvaDeRisco = 50;
    public const int DiasDeChuva = 30;
    public const int DiasProtegido = 30;
    public const int DiasDaDoseMarcada = 14;

    private FrasesVerminose Textos => frases.Verminose;

    /// <summary>A chuva que molhou o chão nos últimos 30 dias, até hoje.</summary>
    public static double ChuvaRecente(IEnumerable<ChuvaDia> chuva, DateOnly hoje) =>
        ServicoChuva.Separar(chuva.Where(c => c.Data <= hoje && hoje.DayNumber - c.Data.DayNumber < DiasDeChuva)).Molhou;

    /// <summary>Lotes sem proteção recente: sem vermífugo nos últimos 30 dias nem dose marcada para logo.</summary>
    public static IReadOnlyList<LoteParaVerme> SemProtecao(IEnumerable<LoteParaVerme> lotes, IReadOnlyList<EventoSaude> eventos, DateOnly hoje)
    {
        var vermifugos = eventos.Where(e => e.Tipo == TipoSaude.Vermifugo).ToList();
        return [.. lotes.Where(l => !vermifugos.Any(e => e.LoteId == l.Id
            && ((e.Data <= hoje && hoje.DayNumber - e.Data.DayNumber < DiasProtegido)
                || (e.ProximaDose is { } p && p >= hoje && p.DayNumber - hoje.DayNumber <= DiasDaDoseMarcada))))];
    }

    public IReadOnlyList<PontoDeAtencao> Pontos(IReadOnlyList<LoteParaVerme> lotes, IReadOnlyList<EventoSaude> eventos, IEnumerable<ChuvaDia> chuva,
        DateOnly hoje)
    {
        var mm = ChuvaRecente(chuva, hoje);
        if (mm < ChuvaDeRisco) return [];
        var expostos = SemProtecao(lotes, eventos, hoje);
        var pequenos = expostos.Where(l => l.Categoria.Especie() is Especie.Caprino or Especie.Ovino).ToList();
        var gado = expostos.Except(pequenos).ToList();
        var chuvaTexto = Numeros.UmaCasa((decimal)Math.Round(mm, 0));
        var pontos = new List<PontoDeAtencao>();
        if (pequenos.Count > 0)
            pontos.Add(new(RecursoAtencao.Saude, 2, Guid.Empty, Textos.OndePequenos, Textos.Rotulo,
                Preencher(Textos.Vimos, ("mm", chuvaTexto), ("dias", DiasDeChuva), ("lotes", Nomes(pequenos))),
                Textos.PorQuePequenos, Textos.ConferirPequenos, hoje, OrigemDado.Estimativa));
        if (gado.Count > 0)
            pontos.Add(new(RecursoAtencao.Saude, 1, Guid.Empty, Textos.OndeGado, Textos.Rotulo,
                Preencher(Textos.Vimos, ("mm", chuvaTexto), ("dias", DiasDeChuva), ("lotes", Nomes(gado))),
                Textos.PorQueGado, Textos.ConferirGado, hoje, OrigemDado.Estimativa));
        return pontos;
    }

    /// <summary>"Cabras do alto, Ovelhas e Borregos": até três nomes e "mais N".</summary>
    private string Nomes(List<LoteParaVerme> lotes) =>
        lotes.Count <= 3
            ? string.Join(", ", lotes.Select(l => l.Nome))
            : Preencher(Textos.MaisLotes, ("lotes", string.Join(", ", lotes.Take(3).Select(l => l.Nome))), ("n", lotes.Count - 3));
}
