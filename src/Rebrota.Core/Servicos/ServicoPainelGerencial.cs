using Rebrota.Core.Dominio;
using static Rebrota.Core.Servicos.Frases;

namespace Rebrota.Core.Servicos;

/// <summary>Os cinco grupos do painel do Início, na ordem de quando nenhum pede atenção.</summary>
public enum GrupoPainel { Pastagens, Agua, Rebanho, Financeiro, Planejamento }

/// <summary>A tela que cada indicador abre (o endereço é da web).</summary>
public enum DestinoPainel { Pastos, Agua, Autonomia, Gado, PesoDoGado, NovoLote, Relatorio, Vendas, Atencao, Calendario, Chuva, Simulador, NovaDespesa, NovaRepresa }

/// <summary>Uma linha do grupo: o rótulo (nulo quando a frase já diz o que é), o valor e a tela que abre.</summary>
public sealed record IndicadorPainel(string? Rotulo, string Valor, DestinoPainel Destino);

/// <summary>
/// Um grupo do painel: o título, quantos pontos de "O que merece sua atenção" são dele (o selo) e as linhas, as
/// <see cref="ServicoPainelGerencial.Visiveis"/> primeiras à vista e o resto em "Ver mais".
/// </summary>
public sealed record GrupoNoPainel(GrupoPainel Grupo, string Titulo, int Atencao, string? SeloAtencao, IReadOnlyList<IndicadorPainel> Indicadores)
{
    public IReadOnlyList<IndicadorPainel> AVista => [.. Indicadores.Take(ServicoPainelGerencial.Visiveis)];
    public IReadOnlyList<IndicadorPainel> Recolhidos => [.. Indicadores.Skip(ServicoPainelGerencial.Visiveis)];
}

/// <summary>A represa que mais pede atenção, com o selo dela ("Seca", "Boa"...) e se pede atenção.</summary>
public sealed record RepresaNoPainel(string Nome, string Selo, bool PedeAtencao);

/// <summary>
/// O que o painel mostra, já calculado pelas regras de cada tela. Grupo nulo não aparece: rebanho e planejamento só
/// para quem vê o gado; financeiro só para quem vê dinheiro (o vaqueiro não).
/// </summary>
public sealed record EntradasPainel(
    DateOnly Hoje,
    EntradasPastagens Pastagens,
    EntradasAgua Agua,
    EntradasRebanho? Rebanho,
    EntradasFinanceiro? Financeiro,
    EntradasPlanejamento? Planejamento,
    IReadOnlyList<PontoDeAtencao> Pontos);

/// <param name="ComLeitura">O resumo dos pastos tem leitura (sem ela, "sem leitura recente").</param>
/// <param name="ComGado">Pastos com lote agora (nulo: quem não vê o gado).</param>
/// <param name="SemGado">Pastos sem lote agora, descansando.</param>
/// <param name="Vedados">Pastos vedados, guardados para a seca.</param>
public sealed record EntradasPastagens(int Areas, int AreasEmAtencao, bool ComLeitura, int? ComGado, int? SemGado, int Vedados);

/// <param name="Disponibilidade">A frase da conta da seca para a água ("A água dá...").</param>
public sealed record EntradasAgua(int Represas, RepresaNoPainel? Pior, DateOnly? Foto, string? Disponibilidade);

/// <param name="TarefasComGado">Tarefas dos pastos com gado.</param>
/// <param name="LeiteDia">Leite da fazenda por dia na última semana (nulo sem leite).</param>
/// <param name="Lugares">Onde está o gado: os animais de cada pasto, do confinamento (os currais juntos) e dos lotes sem lugar.</param>
public sealed record EntradasRebanho(LotacaoDaArea Lotacao, int PastosComGado, decimal TarefasComGado, DateOnly? UltimaPesagem, decimal? LeiteDia,
    IReadOnlyList<GadoNoLugar>? Lugares = null);

public enum LugarDoGado { Pasto, Confinamento, SemLugar }

/// <summary>Os animais num lugar: um pasto (com o nome), o confinamento ou "sem pasto marcado".</summary>
public sealed record GadoNoLugar(LugarDoGado Tipo, string? Nome, int Animais)
{
    /// <summary>Os lotes ativos agrupados por lugar: um por pasto, os currais juntos no confinamento, e os sem lugar.</summary>
    public static IReadOnlyList<GadoNoLugar> DosLotes(IEnumerable<LoteResumo> lotes) =>
        [.. lotes.Where(l => l.Quantidade > 0)
            .GroupBy(l => l.AreaId is { } area ? (LugarDoGado.Pasto, (Guid?)area) : l.CurralId is not null ? (LugarDoGado.Confinamento, null) : (LugarDoGado.SemLugar, null))
            .Select(g => new GadoNoLugar(g.Key.Item1, g.Key.Item1 == LugarDoGado.Pasto ? g.First().AreaNome : null, g.Sum(l => l.Quantidade)))];
}

/// <param name="Vendas">Vendas de animais e de leite lançadas no ano de hoje.</param>
public sealed record EntradasFinanceiro(RelatorioAnual Gastos, decimal Vendas);

/// <param name="Comida">A frase da conta da seca para a comida (nula sem lote: vai o convite para cadastrar).</param>
/// <param name="Agora">O título da etapa de agora no calendário da seca.</param>
/// <param name="ChuvaMes">Chuva deste mês em mm (nula sem dado de chuva).</param>
/// <param name="FonteComida">A comida de volume que acaba primeiro, da conta da seca (nula sem a conta: falta lançar).</param>
public sealed record EntradasPlanejamento(string? Comida, string? Agora, double? ChuvaMes, bool PodeSimular, FonteDaFazenda? FonteComida = null);

/// <summary>
/// Painel do Início, sem banco e sem tela: junta, em cinco grupos, números que as telas do app já mostram. Não
/// calcula nada novo de dinheiro nem de gado: só conta e repete o que cada regra já deu (o saldo não entra, porque o
/// valor pago pelos animais não está no app). Cada grupo diz quantos pontos de atenção são dele, e os grupos que pedem
/// atenção vêm primeiro.
/// </summary>
public sealed partial class ServicoPainelGerencial(Frases frases)
{
    /// <summary>Linhas à vista em cada grupo; o resto vai para o "Ver mais".</summary>
    public const int Visiveis = 3;

    private FrasesPainel Textos => frases.Painel;

    /// <summary>O grupo de cada ponto de atenção (os pedidos de ajuda não são problema e ficam fora).</summary>
    public static GrupoPainel? GrupoDoRecurso(RecursoAtencao recurso) => recurso switch
    {
        RecursoAtencao.Pasto or RecursoAtencao.Imagem or RecursoAtencao.Vedacao => GrupoPainel.Pastagens,
        RecursoAtencao.Agua => GrupoPainel.Agua,
        RecursoAtencao.Rebanho or RecursoAtencao.Saude or RecursoAtencao.Calor or RecursoAtencao.Confinamento or RecursoAtencao.Reproducao => GrupoPainel.Rebanho,
        RecursoAtencao.Estoque or RecursoAtencao.Autonomia or RecursoAtencao.Clima or RecursoAtencao.Manutencao => GrupoPainel.Planejamento,
        _ => null,
    };

    public IReadOnlyList<GrupoNoPainel> Montar(EntradasPainel e)
    {
        var problemas = e.Pontos.Where(p => p.Gravidade > 0).ToList();
        int Atencao(GrupoPainel g) => problemas.Count(p => GrupoDoRecurso(p.Recurso) == g);
        GrupoNoPainel Grupo(GrupoPainel g, string titulo, List<IndicadorPainel> linhas)
        {
            var n = Atencao(g);
            return new(g, titulo, n, n == 0 ? null : n == 1 ? Textos.PedeAtencao : Preencher(Textos.PedemAtencao, ("n", n)), linhas);
        }

        var grupos = new List<GrupoNoPainel>
        {
            Grupo(GrupoPainel.Pastagens, Textos.Pastagens, Pastagens(e.Pastagens)),
            Grupo(GrupoPainel.Agua, Textos.Agua, Agua(e.Agua, e.Hoje)),
        };
        if (e.Rebanho is { } rebanho) grupos.Add(Grupo(GrupoPainel.Rebanho, Textos.Rebanho, Rebanho(rebanho, e.Hoje)));
        if (e.Financeiro is { } financeiro) grupos.Add(Grupo(GrupoPainel.Financeiro, Textos.Financeiro, Financeiro(financeiro, e.Hoje)));
        if (e.Planejamento is { } planejamento) grupos.Add(Grupo(GrupoPainel.Planejamento, Textos.Planejamento, Planejamento(planejamento, problemas.Count)));
        // Atenção primeiro: os grupos com pontos de atenção (mais pontos antes), depois os outros na ordem de sempre
        return [.. grupos.OrderByDescending(g => g.Atencao).ThenBy(g => g.Grupo)];
    }

    private List<IndicadorPainel> Pastagens(EntradasPastagens p)
    {
        var linhas = new List<IndicadorPainel>
        {
            new(Textos.Condicao, !p.ComLeitura ? Textos.SemLeitura : Textos.CondicaoDosPastos(p.AreasEmAtencao, p.Areas), DestinoPainel.Pastos),
        };
        if (p is { ComGado: { } com, SemGado: { } sem } && com + sem > 0)
            linhas.Add(new(Textos.Descanso, Preencher(Textos.DescansoValor, ("sem", Pastos(sem)), ("com", Pastos(com))), DestinoPainel.Pastos));
        if (p.Vedados > 0)
            linhas.Add(new(Textos.Vedados, Pastos(p.Vedados), DestinoPainel.Pastos));
        return linhas;
    }

    private List<IndicadorPainel> Agua(EntradasAgua a, DateOnly hoje)
    {
        var linhas = new List<IndicadorPainel>
        {
            new(Textos.Represas, a.Pior is not { } pior ? Textos.SemRepresa
                : a.Represas == 1 ? Preencher(Textos.RepresaUma, ("nome", pior.Nome), ("selo", pior.Selo))
                : Preencher(Textos.RepresasVarias, ("n", a.Represas), ("nome", pior.Nome), ("selo", pior.Selo)), DestinoPainel.Agua),
        };
        if (a.Disponibilidade is { } disponibilidade) linhas.Add(new(null, disponibilidade, DestinoPainel.Autonomia));
        if (a.Foto is { } foto) linhas.Add(new(Textos.FotoAgua, Datas.PorExtenso(foto, hoje), DestinoPainel.Agua));
        return linhas;
    }

    private List<IndicadorPainel> Rebanho(EntradasRebanho r, DateOnly hoje)
    {
        var l = r.Lotacao;
        if (l.Animais == 0) return [new(null, Textos.SemLote, DestinoPainel.NovoLote)];
        var linhas = new List<IndicadorPainel>
        {
            new(Textos.Animais, Preencher(Textos.AnimaisValor,
                ("animais", l.Animais == 1 ? Textos.UmAnimal : Preencher(Textos.VariosAnimais, ("n", Numeros.Inteiro(l.Animais)))),
                ("lotes", l.Lotes == 1 ? Textos.UmLote : Preencher(Textos.VariosLotes, ("n", l.Lotes)))), DestinoPainel.Gado),
        };
        if (r.PastosComGado > 0)
            linhas.Add(new(Textos.Lotacao, Preencher(Textos.LotacaoValor, ("pastos", Pastos(r.PastosComGado)), ("tarefas", Numeros.UmaCasa(r.TarefasComGado))),
                DestinoPainel.Pastos));
        if (l.LotesSemPeso > 0)
            linhas.Add(new(Textos.Peso, l.LotesSemPeso == 1 ? Textos.SemPesoUm : Preencher(Textos.SemPesoVarios, ("n", l.LotesSemPeso)), DestinoPainel.PesoDoGado));
        else if (r.UltimaPesagem is { } pesagem)
            linhas.Add(new(Textos.Peso, Preencher(Textos.UltimaPesagem, ("data", Datas.PorExtenso(pesagem, hoje))), DestinoPainel.PesoDoGado));
        if (r.LeiteDia is { } leite) linhas.Add(new(Textos.Leite, Preencher(Textos.LeiteValor, ("litros", RotulosLeite.Litros(leite))), DestinoPainel.Gado));
        return linhas;
    }

    private List<IndicadorPainel> Financeiro(EntradasFinanceiro f, DateOnly hoje)
    {
        var ano = hoje.Year.ToString(System.Globalization.CultureInfo.InvariantCulture);
        var linhas = new List<IndicadorPainel>
        {
            new(Textos.GastosMes, Numeros.Reais(f.Gastos.Meses.Count == 0 ? 0 : f.Gastos.Meses[^1].Total), DestinoPainel.Relatorio),
            new(Preencher(Textos.GastosAno, ("ano", ano)), Numeros.Reais(f.Gastos.Total), DestinoPainel.Relatorio),
            new(Preencher(Textos.VendasAno, ("ano", ano)), Numeros.Reais(f.Vendas), DestinoPainel.Vendas),
        };
        if (f.Gastos.PorLote.Where(g => g.LoteId is not null).MaxBy(g => g.Valor) is { } lote)
            linhas.Add(new(Textos.LoteMaisGastou, Preencher(Textos.LoteValor, ("nome", lote.Nome), ("valor", Numeros.Reais(lote.Valor))), DestinoPainel.Relatorio));
        return linhas;
    }

    private List<IndicadorPainel> Planejamento(EntradasPlanejamento p, int alertas)
    {
        var linhas = new List<IndicadorPainel>
        {
            p.Comida is { } comida ? new(null, comida, DestinoPainel.Autonomia) : new(null, frases.Autonomia.SemRebanho, DestinoPainel.NovoLote),
            new(Textos.Alertas, alertas switch
            {
                0 => Textos.AlertasNenhum,
                1 => Textos.AlertasUm,
                var n => Preencher(Textos.AlertasVarios, ("n", n)),
            }, DestinoPainel.Atencao),
        };
        if (p.Agora is { } agora) linhas.Add(new(Textos.Agora, agora, DestinoPainel.Calendario));
        linhas.Add(new(Textos.Chuva, p.ChuvaMes is { } mm ? Preencher(Textos.ChuvaValor, ("mm", Numeros.UmaCasa((decimal)mm))) : Textos.SemChuva,
            DestinoPainel.Chuva));
        if (p.PodeSimular && p.Comida is not null) linhas.Add(new(null, Textos.Simular, DestinoPainel.Simulador));
        return linhas;
    }

    private string Pastos(int n) => n == 1 ? Textos.UmPasto : Preencher(Textos.VariosPastos, ("n", n));
}
