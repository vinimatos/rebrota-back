using Rebrota.Core.Dominio;
using static Rebrota.Core.Servicos.Frases;

namespace Rebrota.Core.Servicos;

/// <summary>O preço da arroba guardado para o lote: o do último aviso (ou o do dia em que os avisos começaram) e quando.</summary>
public sealed record BaseDoLote(Guid LoteId, decimal Preco, DateOnly Desde, DateOnly? AvisadoEm);

/// <summary>Um lote de corte com a conta feita pela arroba de hoje (<see cref="ResultadoDoLote.Arroba"/>).</summary>
public sealed record LoteParaAviso(Guid LoteId, string Nome, ResultadoDoLote Conta);

/// <summary>Por que avisar: a conta do lote mudou de lado (lucro, empate, prejuízo) ou mudou muito no mesmo lado.</summary>
public enum MotivoAvisoDoLote { PassouALucro, PassouAEmpatar, PassouAPrejuizo, Subiu, Caiu }

/// <summary>Um lote para avisar: o preço de antes e o de agora, e quanto isso muda na conta do lote até a venda.</summary>
public sealed record AvisoDoLote(Guid LoteId, string Nome, MotivoAvisoDoLote Motivo, decimal PrecoAntes, decimal Preco, decimal Diferenca);

/// <summary>
/// O que fazer numa rodada: os lotes para avisar (a base deles passa a ser o preço de hoje, com a data do aviso) e os
/// lotes que ganham a primeira base (sem aviso).
/// </summary>
public sealed record RodadaDosAvisos(IReadOnlyList<AvisoDoLote> Avisos, IReadOnlyList<(Guid LoteId, decimal Preco)> Bases);

/// <summary>O boi magro mais em conta que a média: quantas arrobas de boi gordo pagam um boi magro hoje e na média.</summary>
public sealed record AvisoDaTroca(decimal Arrobas, decimal Media, int Meses);

/// <summary>Uma notificação pronta, sem a pessoa e sem a chave (o gerador põe as duas).</summary>
public sealed record TextoDoAviso(string Titulo, string Texto, string Link);

/// <summary>
/// Avisos do mercado (fase 1 do "Mercado do boi"), só para quem pediu. Regra pura: recebe as contas dos lotes pela
/// arroba de hoje, o preço guardado de cada lote e "hoje"; diz quem avisar.
/// <list type="bullet">
/// <item>Só o mercado dispara: a conta do lote é refeita com o preço guardado, então mudar a compra ou o peso do lote não
/// gera aviso.</item>
/// <item>Avisa quando a conta muda de lado (lucro, empate, prejuízo) ou quando o preço muda a conta em pelo menos
/// <c>aviso_mercado_mudanca_pct</c> do custo do lote; no máximo um aviso por lote a cada <c>aviso_mercado_dias</c>.</item>
/// <item>O boi magro: avisa quando um boi magro custa pelo menos <see cref="TrocaMelhorPct"/>% menos arrobas de boi gordo
/// que a média dos meses com preço dos dois (no mínimo <see cref="MinimoMesesTroca"/>), uma vez por mês.</item>
/// </list>
/// </summary>
public static class ServicoAvisosDoMercado
{
    public const decimal TrocaMelhorPct = 5m;
    public const int MinimoMesesTroca = 3;

    /// <summary>A rodada dos lotes. Lote sem preço não entra; lote sem base ganha a de hoje, sem aviso.</summary>
    public static RodadaDosAvisos Lotes(IEnumerable<LoteParaAviso> lotes, IReadOnlyDictionary<Guid, BaseDoLote> bases, DateOnly hoje,
        ParametrosConfinamento parametros)
    {
        var avisos = new List<AvisoDoLote>();
        var novas = new List<(Guid, decimal)>();
        var dias = (int)parametros.AvisoMercadoDias;
        foreach (var lote in lotes)
        {
            if (lote.Conta.Arroba is not { } preco || preco <= 0) continue;
            if (!bases.TryGetValue(lote.LoteId, out var b))
            {
                novas.Add((lote.LoteId, preco));
                continue;
            }
            if (b.AvisadoEm is { } avisado && hoje.DayNumber - avisado.DayNumber < dias) continue;
            if (Motivo(lote.Conta, b.Preco, parametros.AvisoMercadoMudancaPct) is not { } motivo) continue;
            avisos.Add(new(lote.LoteId, lote.Nome, motivo, b.Preco, preco, Diferenca(lote.Conta, b.Preco)));
        }
        return new(avisos, novas);
    }

    /// <summary>
    /// O motivo do aviso (nulo: nada que valha avisar). A situação de antes é a da mesma conta com o preço guardado.
    /// </summary>
    public static MotivoAvisoDoLote? Motivo(ResultadoDoLote agora, decimal precoAntes, decimal mudancaPct)
    {
        if (agora.Arroba is not { } preco) return null;
        var antes = (agora with { Arroba = precoAntes }).Situacao;
        if (antes != agora.Situacao)
            return agora.Situacao switch
            {
                SituacaoResultado.Lucro => MotivoAvisoDoLote.PassouALucro,
                SituacaoResultado.Empata => MotivoAvisoDoLote.PassouAEmpatar,
                _ => MotivoAvisoDoLote.PassouAPrejuizo,
            };
        var diferenca = Diferenca(agora, precoAntes);
        if (diferenca == 0 || Math.Abs(diferenca) < agora.CustoTotal * mudancaPct / 100m) return null;
        return preco > precoAntes ? MotivoAvisoDoLote.Subiu : MotivoAvisoDoLote.Caiu;
    }

    /// <summary>Quanto o preço de hoje muda a receita do lote até a venda, contra o preço guardado (o resto da conta é o mesmo).</summary>
    public static decimal Diferenca(ResultadoDoLote agora, decimal precoAntes) =>
        agora.Arroba is { } preco ? Math.Round((preco - precoAntes) * agora.ArrobasDoLote, 2, MidpointRounding.AwayFromZero) : 0;

    /// <summary>
    /// O boi magro mais em conta que a média (nulo: não está, ou meses de menos para a média). Cada mês entra com a
    /// média do boi magro dividida pela média do boi gordo; o mês de hoje fica fora da média.
    /// </summary>
    public static AvisoDaTroca? Troca(TrocaDoMagro? hoje, IEnumerable<(int Ano, int Mes, decimal Media)> magroPorMes, IEnumerable<MesDoPreco> gordoPorMes,
        DateOnly dia)
    {
        if (hoje is null) return null;
        var gordos = gordoPorMes.Where(m => m.Media is > 0).ToDictionary(m => (m.Ano, m.Mes), m => m.Media!.Value);
        var relacoes = magroPorMes
            .Where(m => m.Media > 0 && (m.Ano, m.Mes) != (dia.Year, dia.Month) && gordos.ContainsKey((m.Ano, m.Mes)))
            .Select(m => m.Media / gordos[(m.Ano, m.Mes)])
            .ToList();
        if (relacoes.Count < MinimoMesesTroca) return null;
        var media = Math.Round(relacoes.Average(), 1, MidpointRounding.AwayFromZero);
        return hoje.Arrobas <= media * (1 - TrocaMelhorPct / 100m) ? new(hoje.Arrobas, media, relacoes.Count) : null;
    }

    // ---------------------------------------------------------------------------------------------------- chaves

    /// <summary>A chave do aviso de um lote: uma por pessoa, lote e dia.</summary>
    public static string ChaveDoLote(Guid usuarioId, Guid loteId, DateOnly hoje) => $"mercado:{usuarioId:N}:lote:{loteId:N}:{hoje:yyyy-MM-dd}";

    /// <summary>A chave do aviso de vários lotes juntos: um por pessoa e dia.</summary>
    public static string ChaveDosLotes(Guid usuarioId, DateOnly hoje) => $"mercado:{usuarioId:N}:lotes:{hoje:yyyy-MM-dd}";

    /// <summary>A chave do aviso do boi magro: um por pessoa e mês.</summary>
    public static string ChaveDaTroca(Guid usuarioId, DateOnly hoje) => $"mercado:{usuarioId:N}:troca:{hoje:yyyy-MM}";

    // ---------------------------------------------------------------------------------------------------- frases

    /// <summary>
    /// O aviso dos lotes da rodada: um lote, com o título dele e o link para a conta; vários, um só aviso com os nomes e o
    /// link para a tela do mercado (o mesmo aviso repetido lote a lote vira um bloco só). Nulo: nada para avisar.
    /// </summary>
    public static TextoDoAviso? TextoDosLotes(IReadOnlyList<AvisoDoLote> avisos, Guid fazendaId, FrasesAvisosMercado t)
    {
        if (avisos.Count == 0) return null;
        if (avisos.Count > 1)
            return new(Preencher(t.TituloVarios, ("n", avisos.Count)),
                Preencher(t.TextoVarios, ("lotes", Lista(avisos.Select(a => a.Nome)))),
                $"/fazenda/{fazendaId}/mercado");
        var a = avisos[0];
        var titulo = a.Motivo switch
        {
            MotivoAvisoDoLote.PassouALucro => t.TituloLucro,
            MotivoAvisoDoLote.PassouAEmpatar => t.TituloEmpata,
            MotivoAvisoDoLote.PassouAPrejuizo => t.TituloPrejuizo,
            MotivoAvisoDoLote.Subiu => t.TituloSubiu,
            _ => t.TituloCaiu,
        };
        var texto = Preencher(a.Diferenca >= 0 ? t.TextoAMais : t.TextoAMenos, ("antes", Numeros.Reais(a.PrecoAntes)),
            ("agora", Numeros.Reais(a.Preco)), ("valor", Numeros.ReaisRedondo(Math.Abs(a.Diferenca))));
        return new(Preencher(titulo, ("lote", a.Nome)), texto, $"/lote/{a.LoteId}#conta");
    }

    /// <summary>O aviso do boi magro mais em conta, com o link para o bloco do boi magro na tela do mercado.</summary>
    public static TextoDoAviso TextoDaTroca(AvisoDaTroca troca, Guid fazendaId, FrasesAvisosMercado t) =>
        new(t.TituloTroca, Preencher(t.TextoTroca, ("arrobas", Numeros.UmaCasa(troca.Arrobas)), ("media", Numeros.UmaCasa(troca.Media)),
            ("meses", troca.Meses)), $"/fazenda/{fazendaId}/mercado#boi-magro");

    /// <summary>"Represa", "Represa e Baixada", "Represa, Baixada e Cerca nova".</summary>
    internal static string Lista(IEnumerable<string> nomes)
    {
        var lista = nomes.ToList();
        return lista.Count <= 1 ? string.Concat(lista) : string.Join(", ", lista.Take(lista.Count - 1)) + " e " + lista[^1];
    }
}
