using Rebrota.Core.Dominio;
using static Rebrota.Core.Servicos.Frases;

namespace Rebrota.Core.Servicos;

/// <summary>Um lote que está numa área: quantos animais e o peso médio mais recente (nulo = sem peso).</summary>
public sealed record LoteParaLotacao(int Quantidade, decimal? PesoKg);

/// <summary>Gado numa área. <see cref="Ua"/> é nulo quando nenhum lote tem peso.</summary>
public sealed record LotacaoDaArea(int Animais, decimal? Ua, int Lotes, int LotesSemPeso)
{
    public bool TodosComPeso => LotesSemPeso == 0;
}

public enum TipoEventoLote { LoteCriado, MudouDeArea, Pesagem, MudouARacao, Alterado, Encerrado }

/// <summary>Um acontecimento na vida do lote, para o histórico (e, depois, a linha do tempo da fazenda).</summary>
public sealed record EventoLote(DateOnly Data, TipoEventoLote Tipo, string Texto)
{
    /// <summary>Na edição: o nome do campo que mudou ("Quantidade mudou") e os valores de antes e de depois.</summary>
    public string? Campo { get; init; }
    public string? Antes { get; init; }
    public string? Depois { get; init; }
}

/// <summary>
/// O que gravar ao mudar o lote de lugar: fechar o registro aberto e abrir um novo na mesma data, num pasto, num curral
/// do confinamento ou em "não sei" (os dois nulos).
/// </summary>
public sealed record MudancaDeArea(long? FecharLocalId, Guid? NovaAreaId, DateOnly Data, Guid? NovoCurralId = null);

/// <summary>
/// Regras do gado, sem banco e sem tela: UA por área, frases do gado na área, mudança de área e o
/// histórico do lote. O produtor é comparado só com os números dele mesmo.
/// </summary>
public sealed class ServicoGado(Frases frases, ConfiguracaoGado configuracao)
{
    private FrasesGado Textos => frases.Gado;

    /// <summary>
    /// Dados de gado e de custo são do produtor: só o dono da fazenda e o suporte do app veem.
    /// O administrador comum não vê (a área técnica do gado é do suporte).
    /// </summary>
    public static bool PodeVerDados(Guid donoDaFazenda, Guid usuarioId, bool suporte) => suporte || donoDaFazenda == usuarioId;

    /// <summary>
    /// UA = quantidade × peso médio ÷ <see cref="ConfiguracaoGado.KgPorUa"/>. Lote sem peso conta como
    /// animal, mas fica fora das UA.
    /// </summary>
    public LotacaoDaArea Lotacao(IEnumerable<LoteParaLotacao> lotes)
    {
        var lista = lotes.ToList();
        var comPeso = lista.Where(l => l.PesoKg is > 0).ToList();
        decimal? ua = comPeso.Count == 0
            ? null
            : Math.Round(comPeso.Sum(l => l.Quantidade * l.PesoKg!.Value) / configuracao.KgPorUa, 1, MidpointRounding.AwayFromZero);
        return new LotacaoDaArea(lista.Sum(l => l.Quantidade), ua, lista.Count, lista.Count - comPeso.Count);
    }

    /// <summary>
    /// Frases do gado no cartão e no detalhe da área: o fato (animais e tarefas, sem a sigla UA), o que falta para
    /// calcular, o limite (só se configurado) e o alerta de pasto seco com gado. Sem gado, nada.
    /// </summary>
    /// <param name="reservaLegal">A área está marcada como reserva legal: com gado, lembra do manejo aprovado.</param>
    /// <param name="tipo">Caatinga tem a sua frase de seca com gado; as outras áreas usam a do pasto.</param>
    public IReadOnlyList<string> FrasesDaArea(LotacaoDaArea lotacao, decimal tarefas, Selo selo, bool reservaLegal = false, TipoArea tipo = TipoArea.Pasto)
    {
        if (lotacao.Animais == 0) return [];

        var tarefasTexto = Numeros.UmaCasa(tarefas);
        var animais = Numeros.Inteiro(lotacao.Animais);
        var lista = new List<string>();
        if (lotacao is { TodosComPeso: true, Ua: { } ua })
            lista.Add(Preencher(lotacao.Animais == 1 ? Textos.UmAnimalNaArea : Textos.NaArea,
                ("animais", animais), ("ua", Numeros.UmaCasa(ua)), ("tarefas", tarefasTexto)));
        else
        {
            lista.Add(Preencher(lotacao.Animais == 1 ? Textos.UmAnimalNaAreaSemPeso : Textos.NaAreaSemPeso,
                ("animais", animais), ("tarefas", tarefasTexto)));
            lista.Add(lotacao.LotesSemPeso == lotacao.Lotes ? Textos.FaltaPeso
                : lotacao.LotesSemPeso == 1 ? Textos.FaltaPesoDeUmLote
                : Preencher(Textos.FaltaPesoDeLotes, ("lotes", lotacao.LotesSemPeso)));
        }

        if (configuracao.LimiteUaPorTarefa is { } limite && lotacao is { TodosComPeso: true, Ua: { } total } && tarefas > 0
            && total / tarefas > limite)
            lista.Add(Preencher(Textos.AcimaDoLimite, ("limite", Numeros.UmaCasa(limite))));

        if (selo is Selo.Atencao or Selo.Critico)
            lista.Add(tipo == TipoArea.Caatinga ? Textos.SecoComGadoCaatinga : Textos.SecoComGado);
        if (reservaLegal)
            lista.Add(Textos.ReservaLegalComGado);
        return lista;
    }

    /// <summary>
    /// Quanto da fazenda está marcado como reserva legal, em % (uma casa), e se chega ao mínimo
    /// configurado. Nulo sem a área da fazenda. Só para a área técnica: o app não dá parecer jurídico.
    /// </summary>
    public (decimal Percentual, bool AtingeMinimo)? ReservaLegalDaFazenda(decimal? tarefasFazenda, IEnumerable<(decimal Tarefas, bool ReservaLegal, bool Ativa)> areas)
    {
        if (tarefasFazenda is not > 0) return null;
        var reserva = areas.Where(a => a.ReservaLegal && a.Ativa).Sum(a => a.Tarefas);
        var percentual = Math.Round(reserva / tarefasFazenda.Value * 100, 1, MidpointRounding.AwayFromZero);
        return (percentual, percentual >= configuracao.PercentualReservaLegal);
    }

    /// <summary>
    /// Mudar o lote de área: fecha o registro aberto na data da mudança e abre outro a partir dela.
    /// Devolve a mudança a gravar, ou a mensagem de erro e se ela é da data (senão, é da área).
    /// </summary>
    public static (MudancaDeArea? Mudanca, string? Erro, bool ErroNaData) MudarDeArea(IReadOnlyList<LoteLocal> historico, Guid? novaArea,
        DateOnly data, DateOnly hoje, Guid? novoCurral = null)
    {
        if (novaArea is not null && novoCurral is not null) throw new ArgumentException("O lote vai para um pasto ou para um curral, não os dois.");
        if (data > hoje) return (null, "A data da mudança não pode ser depois de hoje.", true);
        var aberto = historico.FirstOrDefault(l => l.Aberto);
        if (aberto is not null)
        {
            if (aberto.AreaId == novaArea && aberto.CurralId == novoCurral)
                return (null, novoCurral is null ? "O lote já está nessa área." : "O lote já está nesse curral.", false);
            if (data < aberto.Desde) return (null, "A mudança não pode ser antes da data em que o lote chegou onde está.", true);
        }
        return (new MudancaDeArea(aberto?.Id, novaArea, data, novoCurral), null, false);
    }

    /// <summary>
    /// Histórico do lote, do mais novo para o mais antigo: criado (e onde), cada mudança de área. O
    /// primeiro lugar é o do cadastro; os seguintes são mudanças.
    /// </summary>
    public IReadOnlyList<EventoLote> Historico(DateOnly criadoEm, IReadOnlyList<LoteLocal> locais)
    {
        var h = Textos.Historico;
        var ordem = locais.OrderBy(l => l.Desde).ThenBy(l => l.Id).ToList();
        var eventos = new List<EventoLote>();
        if (ordem.Count == 0 || ordem[0].Lugar is null)
            eventos.Add(new EventoLote(criadoEm, TipoEventoLote.LoteCriado, h.Criado));
        else
            eventos.Add(new EventoLote(criadoEm, TipoEventoLote.LoteCriado, Preencher(h.CriadoEm, ("area", ordem[0].Lugar!))));
        foreach (var local in ordem.Skip(1))
            eventos.Add(new EventoLote(local.Desde, TipoEventoLote.MudouDeArea, local.CurralNome is { } curral
                ? Preencher(h.EntrouNoCurral, ("curral", curral))
                : Preencher(h.MudouDeArea, ("area", local.AreaNome ?? h.NaoSei))));
        return [.. eventos.OrderByDescending(e => e.Data).ThenByDescending(e => e.Tipo)];
    }

    // ------------------------------------------------------------------ edição e encerramento

    public const int TamanhoMaximoNome = 60;
    public const int QuantidadeMaxima = 100000;

    /// <summary>Nome do lote: obrigatório e curto. Devolve o erro do campo, ou nulo.</summary>
    public static string? ValidarNome(string? nome) =>
        string.IsNullOrWhiteSpace(nome) ? "Dê um nome ao lote, ex.: Vacas paridas."
        : nome.Trim().Length > TamanhoMaximoNome ? $"Use um nome mais curto (até {TamanhoMaximoNome} letras)." : null;

    /// <summary>Quantos animais: número inteiro de 1 a 100.000.</summary>
    public static (int? Quantidade, string? Erro) LerQuantidade(string? texto)
    {
        var valor = Numeros.Ler(texto);
        return valor is null || valor != Math.Floor(valor.Value) || valor < 1 || valor > QuantidadeMaxima
            ? (null, "Informe quantos animais tem o lote, só com números, ex.: 40.")
            : ((int)valor.Value, null);
    }

    /// <summary>O que mudou no lote, campo a campo (vazio se nada mudou). Os valores vão como o produtor lê.</summary>
    public static IReadOnlyList<(string Campo, string Antes, string Depois)> Alteracoes(Lote atual, string nome, CategoriaLote categoria, int quantidade,
        FinalidadeLote? finalidade = null)
    {
        var lista = new List<(string, string, string)>();
        var nova = (finalidade ?? atual.Finalidade).Ajustar(categoria);
        if (atual.Finalidade != nova) lista.Add(("finalidade", atual.Finalidade.Nome(), nova.Nome()));
        if (!string.Equals(atual.Nome.Trim(), nome.Trim(), StringComparison.Ordinal)) lista.Add(("nome", atual.Nome, nome.Trim()));
        if (atual.Categoria != categoria) lista.Add(("categoria", atual.Categoria.Nome(), categoria.Nome()));
        if (atual.Quantidade != quantidade) lista.Add(("quantidade", Numeros.Inteiro(atual.Quantidade), Numeros.Inteiro(quantidade)));
        return lista;
    }

    /// <summary>Data do encerramento: até hoje e não antes de o lote chegar onde está.</summary>
    public static string? ValidarEncerramento(DateOnly? data, DateOnly hoje, DateOnly? chegouOndeEsta) =>
        data is null ? "Informe a data."
        : data > hoje ? "A data não pode ser depois de hoje."
        : chegouOndeEsta is { } desde && data < desde ? $"A data não pode ser antes de {Datas.PorExtenso(desde, hoje)}, quando o lote chegou onde está."
        : null;

    /// <summary>Eventos de edição e de encerramento para o histórico do lote.</summary>
    public IReadOnlyList<EventoLote> HistoricoDeEdicoes(IEnumerable<AlteracaoLote> alteracoes, Lote lote)
    {
        var h = Textos.Historico;
        var eventos = alteracoes.Select(a => new EventoLote(a.Data, TipoEventoLote.Alterado,
            Preencher(h.Alterado, ("campo", h.Campos.GetValueOrDefault(a.Campo, a.Campo)), ("antes", a.Antes), ("depois", a.Depois)))
        {
            Campo = h.Campos.GetValueOrDefault(a.Campo, a.Campo), Antes = a.Antes, Depois = a.Depois,
        }).ToList();
        if (lote is { EncerradoEm: { } data, MotivoEncerramento: { } motivo })
            eventos.Add(new EventoLote(data, TipoEventoLote.Encerrado, Preencher(h.Encerrado, ("motivo", motivo.Nome().ToLowerInvariant()))));
        return eventos;
    }
}
