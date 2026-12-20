using System.Globalization;
using MediatR;
using Rebrota.Api.Application;
using Rebrota.Api.Application.Authorization;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Application.Queries;
using Rebrota.Api.Application.Servicos;
using Rebrota.Api.Infrastructure;
using Rebrota.Api.Shared;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Api.Handlers.QueryHandlers;

/// <summary>
/// O calendário da seca (porta de <c>Calendario/Index</c>): as etapas do ano com as datas da chuva da própria fazenda,
/// como a fazenda está em cada uma e a tela que a acompanha. Só leitura.
/// </summary>
public sealed class CalendarioQueryHandler(ContextoDaFazenda contexto, CalendarioDaFazenda calendario, RepositorioLotacao lotacao, Frases frases,
    Relogio relogio) : IRequestHandler<CalendarioQuery, BaseResult<CalendarioDto>>
{
    public async Task<BaseResult<CalendarioDto>> Handle(CalendarioQuery request, CancellationToken cancelamento)
    {
        var id = contexto.Id;
        var hoje = relogio.Hoje;
        var c = await calendario.MontarAsync(id, hoje, cancelamento);
        var s = frases.SugestoesSeca;
        var t = frases.Calendario;
        IReadOnlyList<string> Fontes(EtapaCalendario etapa) => [.. (etapa switch
        {
            EtapaCalendario.Palma => [s.PalmaFonte],
            EtapaCalendario.Silagem => [s.SilagemFonte, s.FenoFonte],
            EtapaCalendario.Vedar => [s.VedarFonte],
            EtapaCalendario.Vacinas => [t.VacinasFonte, t.BruceloseFonte, t.AftosaFonte],
            EtapaCalendario.Ureia => [t.UreiaFonte],
            _ => Array.Empty<string>(),
        }).Where(f => !string.IsNullOrWhiteSpace(f))];
        string Link(EtapaCalendario etapa) => etapa switch
        {
            EtapaCalendario.Palma => $"/fazenda/{id}/estoque/campo",
            EtapaCalendario.Plantio => $"/fazenda/{id}/chuva#inverno",
            EtapaCalendario.Silagem => $"/fazenda/{id}/estoque/calculadoras",
            EtapaCalendario.Vedar => $"/fazenda/{id}/pastos",
            EtapaCalendario.Conta => $"/fazenda/{id}/autonomia",
            EtapaCalendario.Vacinas => $"/fazenda/{id}/saude",
            _ => $"/fazenda/{id}/gado",
        };
        return BaseResult<CalendarioDto>.CreateSuccess(new(hoje, c.Origem,
            [.. c.Etapas.Select(e => new EtapaDoCalendarioDto(e.Etapa, e.Titulo, e.Quando, e.Texto, e.Situacao, e.Agora, e.Itens ?? [], Fontes(e.Etapa),
                Link(e.Etapa)))],
            await lotacao.AguaSalobraAsync(id, cancelamento)));
    }
}

/// <summary>
/// O histórico do clima (porta de <c>Historico/Index</c>): a chuva de cada ano e de cada mês (a que molhou e a garoa), a
/// média dos anos anteriores, os dias com chuva, o maior trecho sem chuva, as chuvas fortes e o pasto verdejando.
/// </summary>
public sealed class HistoricoClimaQueryHandler(ContextoDaFazenda contexto, HistoricoDaFazenda historico, RepositorioClima clima, ContextoClimatico notas,
    Relogio relogio) : IRequestHandler<HistoricoClimaQuery, BaseResult<HistoricoClimaDto>>
{
    public async Task<BaseResult<HistoricoClimaDto>> Handle(HistoricoClimaQuery q, CancellationToken cancelamento)
    {
        var fazenda = contexto.Fazenda;
        var id = fazenda.Id;
        var hoje = relogio.Hoje;
        string Link(int ano, int? mes = null) => $"/fazenda/{id}/historico?ano={ano}" + (mes is { } m ? $"&mes={m}" : "");
        var linkAtividades = $"/fazenda/{id}/historico/atividades";
        var (todos, serie) = await historico.MontarAsync(id, hoje, comClima: true, cancelamento);
        // Ano só com gado (sem nenhum dado de chuva) não tem nada a mostrar aqui: fica nas atividades
        var anos = todos.Where(a => a.Chuva.Any(c => c.Mm is not null) || a.Eventos.Any(e => e.Atividade is null)).ToList();
        var listaDeAnos = anos.Select(a => new AnoDoHistoricoDto(a.Ano, Link(a.Ano))).ToList();
        var ano = anos.FirstOrDefault(a => a.Ano == q.Ano) ?? (anos.Count > 0 ? anos[0] : null);
        if (ano is null)
            return BaseResult<HistoricoClimaDto>.CreateSuccess(new(hoje, [], null, null, "", false, null, [], null, [], null, [], [], linkAtividades));
        bool MesDisponivel(int mes) => new DateOnly(ano.Ano, mes, 1) <= hoje;
        // Mês fora de 1 a 12, ou que ainda não chegou: o ano inteiro
        int? mes = q.Mes is >= 1 and <= 12 && MesDisponivel(q.Mes.Value) ? q.Mes : null;
        var inicio = new DateOnly(ano.Ano, mes ?? 1, 1);
        var fim = mes is null ? new DateOnly(ano.Ano, 12, 31) : inicio.AddMonths(1).AddDays(-1);
        if (fim > hoje) fim = hoje;
        var anoAAno = anos.Select(a =>
        {
            var dezembro = new DateOnly(a.Ano, 12, 31);
            return new ChuvaDoAnoDto(a.Ano, ServicoChuva.Indicadores(serie, new DateOnly(a.Ano, 1, 1), dezembro > hoje ? hoje : dezembro));
        }).Where(a => a.Numeros.DiasComDado > 0).ToList();
        var fechados = anoAAno.Where(a => a.Ano < hoje.Year && a.Numeros.Completo).ToList();
        static double? Redondo(double? v) => v is { } x ? Math.Round(x) : null;
        var grafico = !ano.Chuva.Any(c => c.Mm is not null) ? null : new GraficoChuvaDto(ano.Ano, [.. Datas.MesesCurtos.Select(Datas.Maiuscula)],
            [.. ano.Chuva.Select(c => Redondo(c.Mm))], [.. ano.Chuva.Select(c => Redondo(c.Garoa))],
            [.. ano.Chuva.Select(c => c.Parcial || (ano.Ano == hoje.Year && c.Mes == hoje.Month))], [.. ano.Chuva.Select(c => Redondo(c.Media))], mes,
            [.. Enumerable.Range(1, 12).Select(m => MesDisponivel(m) ? Link(ano.Ano, m) : null)]);
        return BaseResult<HistoricoClimaDto>.CreateSuccess(new(hoje, listaDeAnos, ano.Ano, mes,
            mes is { } m ? $"{Datas.NomeDoMes(m)} de {ano.Ano}" : ano.Ano.ToString(CultureInfo.InvariantCulture),
            ano.Ano == hoje.Year && (mes is null || mes == hoje.Month), ServicoChuva.Indicadores(serie, inicio, fim),
            notas.Notas(await clima.DoPeriodoAsync(fazenda.Uf, inicio, fim, cancelamento), fazenda.Uf, inicio, fim), grafico, anoAAno,
            fechados.Count > 0 ? new MediaAnualDto(fechados.Average(a => a.Numeros.Chuva.Molhou), fechados.Count) : null,
            [.. ano.EventosDo(mes).Where(e => e.Atividade is null)], ano.ResumoClimaDo(mes), linkAtividades));
    }
}

/// <summary>
/// As atividades da fazenda (porta de <c>Historico/Atividades</c>): tudo o que foi cadastrado e alterado no rebanho,
/// nos pastos e na gestão, do mais novo para o mais antigo, com filtros próprios (período, categoria, tipo).
/// </summary>
public sealed class AtividadesQueryHandler(ContextoDaFazenda contexto, HistoricoDaFazenda historico, Frases frases, Relogio relogio)
    : IRequestHandler<AtividadesQuery, BaseResult<AtividadesDto>>
{
    public const int PorPagina = 40;
    public const string Tudo = "tudo";

    public async Task<BaseResult<AtividadesDto>> Handle(AtividadesQuery q, CancellationToken cancelamento)
    {
        var id = contexto.Id;
        var hoje = relogio.Hoje;
        var textos = frases.LinhaDoTempo;
        var (anos, _) = await historico.MontarAsync(id, hoje, comClima: false, cancelamento);
        // O gado e os pastos vêm da linha do tempo; a gestão (estoque, custos, despesas, protocolos), dos lançamentos
        var todas = anos.SelectMany(a => a.Eventos).Where(e => e.Atividade is not null)
            .Concat((await historico.GestaoAsync(id, hoje, cancelamento)).Where(e => e.Data <= hoje))
            .OrderByDescending(e => e.Data).ToList();
        List<OpcaoDoFiltroDto> periodos = [new(Tudo, "Tudo"), new("30d", "Últimos 30 dias"), new("3m", "Últimos 3 meses"), new("12m", "Últimos 12 meses"),
            .. todas.Select(e => e.Data.Year).Distinct().OrderDescending()
                .Select(a => new OpcaoDoFiltroDto(a.ToString(CultureInfo.InvariantCulture), $"Ano de {a}"))];
        // Valor desconhecido no endereço: sem aquele filtro
        var periodo = periodos.Any(p => p.Valor == q.Periodo) ? q.Periodo! : Tudo;
        var categoria = Enum.GetValues<CategoriaAtividade>().Cast<CategoriaAtividade?>().FirstOrDefault(c => c!.Value.Banco() == q.Categoria);
        var tipo = Enum.GetValues<TipoAtividade>().Cast<TipoAtividade?>().FirstOrDefault(t => t!.Value.Banco() == q.Tipo);
        // Tipo de outra categoria: fica a categoria
        if (tipo is { } t && categoria is { } c && t.Categoria() != c) tipo = null;
        var tipos = todas.Select(e => e.Atividade!.Value).Where(a => categoria is null || a.Categoria() == categoria).Distinct().Order()
            .Select(a => new OpcaoDoFiltroDto(a.Banco(), textos.Nome(a))).ToList();
        var (inicio, fim) = periodo switch
        {
            "30d" => (hoje.AddDays(-29), hoje),
            "3m" => (hoje.AddMonths(-3).AddDays(1), hoje),
            "12m" => (hoje.AddYears(-1).AddDays(1), hoje),
            Tudo => (DateOnly.MinValue, hoje),
            _ => (new DateOnly(int.Parse(periodo, CultureInfo.InvariantCulture), 1, 1), new DateOnly(int.Parse(periodo, CultureInfo.InvariantCulture), 12, 31)),
        };
        var filtradas = todas.Where(e => e.Data >= inicio && e.Data <= fim && (categoria is null || e.Atividade!.Value.Categoria() == categoria)
            && (tipo is null || e.Atividade == tipo)).ToList();
        var totalPaginas = Math.Max(1, (filtradas.Count + PorPagina - 1) / PorPagina);
        var pagina = Math.Clamp(q.Pagina ?? 1, 1, totalPaginas);
        // O ganho de peso sai das pesagens: aparece com o rebanho e com as pesagens
        IReadOnlyList<GanhoNaLinha> ganhos = (categoria is null or CategoriaAtividade.Rebanho) && (tipo is null or TipoAtividade.Pesagem)
            ? [.. anos.SelectMany(a => a.Ganhos).Where(g => g.Inicio <= fim && g.Fim >= inicio).OrderByDescending(g => g.Fim)]
            : [];
        AtividadeDto Dto(EventoFazenda e) => new(e, e.Atividade?.Banco(), e.Atividade is { } a ? textos.Nome(a) : null, e.Atividade?.Categoria().Banco(),
            e.Atividade is { } b ? textos.Nome(b.Categoria()) : null);
        return BaseResult<AtividadesDto>.CreateSuccess(new(periodos,
            [.. Enum.GetValues<CategoriaAtividade>().Select(x => new OpcaoDoFiltroDto(x.Banco(), textos.Nome(x)))], tipos, periodo, categoria?.Banco(),
            tipo?.Banco(), periodo != Tudo || categoria is not null || tipo is not null,
            periodo switch { Tudo => "", "30d" => "nos últimos 30 dias", "3m" => "nos últimos 3 meses", "12m" => "nos últimos 12 meses", _ => $"em {periodo}" },
            filtradas.Count, pagina, totalPaginas, todas.Count > 0, [.. filtradas.Skip((pagina - 1) * PorPagina).Take(PorPagina).Select(Dto)], ganhos, hoje));
    }
}

/// <summary>O número do sino e a notificação mais nova da pessoa (<see cref="RepositorioNotificacoes.SinoAsync"/>), sem a lista.</summary>
public sealed class SinoQueryHandler(RepositorioNotificacoes notificacoes, IUsuarioAtual usuario) : IRequestHandler<SinoQuery, BaseResult<SinoDto>>
{
    public async Task<BaseResult<SinoDto>> Handle(SinoQuery request, CancellationToken cancelamento)
    {
        var sino = await notificacoes.SinoAsync(usuario.Id, cancelamento);
        return BaseResult<SinoDto>.CreateSuccess(new(sino.NaoLidas, sino.Ultima));
    }
}

/// <summary>
/// O sino (porta do <c>OnGet</c> de <c>Notificacoes/Index</c>): as novidades das fazendas da pessoa (dono ou equipe) dos
/// últimos 30 dias, as novas primeiro, e no alto o que espera a resposta dela (relatório do CAR, pedido de dados).
/// </summary>
public sealed class NotificacoesQueryHandler(RepositorioNotificacoes notificacoes, RepositorioFazendas fazendas, RepositorioEnvioCar envios,
    RepositorioAutorizacaoDados autorizacoes, CarNaFazendaWeb carNaFazenda, ServicoAutorizacaoDados regraDados, IUsuarioAtual usuario, Relogio relogio)
    : IRequestHandler<NotificacoesQuery, BaseResult<NotificacoesDto>>
{
    public static string Icone(TipoNotificacao tipo) => tipo switch
    {
        TipoNotificacao.FotoNova or TipoNotificacao.DoisSatelites => "satelite",
        TipoNotificacao.DescansoRespondeu => "folha",
        TipoNotificacao.NaoRespondeu or TipoNotificacao.Ureia => "alerta",
        TipoNotificacao.Mercado => "mercado",
        TipoNotificacao.Estoque => "saco",
        TipoNotificacao.DoseAtrasada or TipoNotificacao.SemVacina => "saude",
        TipoNotificacao.PastoSeco => "folha",
        TipoNotificacao.RepresaBaixa => "gota",
        _ => "chuva",
    };

    public async Task<BaseResult<NotificacoesDto>> Handle(NotificacoesQuery request, CancellationToken cancelamento)
    {
        var lista = await notificacoes.DoUsuarioAsync(usuario.Id, cancelamento: cancelamento);
        static NotificacaoDto Dto(Notificacao n) => new(n.Id, n.FazendaId, n.FazendaNome, n.Tipo, n.Data, n.Titulo, n.Texto, n.Lida, Icone(n.Tipo));
        var tc = carNaFazenda.Textos;
        var td = regraDados.Textos;
        var car = (await envios.AguardandoAsync(usuario.Id, cancelamento)).Select(e => new RelatorioCarAguardandoDto(e.Id,
            Frases.Preencher(tc.AvisoTexto, ("nome", e.EnviadoPorNome), ("perfil", e.EnviadoPorPerfil.Nome().ToLowerInvariant()), ("municipio", e.Municipio ?? e.Uf)),
            e.EnviadoEm, $"/notificacoes/car/{e.Id}")).ToList();
        var dados = (await autorizacoes.AguardandoAsync(usuario.Id, cancelamento)).Select(p => new PedidoDadosAguardandoDto(p.Id,
            p.PelaFazenda
                ? Frases.Preencher(td.AvisoFazenda, ("nome", p.ProfissionalNome), ("fazenda", p.FazendaNome ?? ""))
                : Frases.Preencher(td.AvisoTexto, ("nome", p.ProfissionalNome)),
            p.PedidoEm, $"/notificacoes/dados/{p.Id}")).ToList();
        // O menu da fazenda de quem tem uma só; o administrador vai à área técnica pelo início
        Guid? doMenu = null;
        if (!usuario.Admin && await fazendas.ListarAsync(usuario.Id, cancelamento) is [var unica]) doMenu = unica.Id;
        return BaseResult<NotificacoesDto>.CreateSuccess(new(relogio.Hoje, car, dados, [.. lista.Where(n => !n.Lida).Select(Dto)],
            [.. lista.Where(n => n.Lida).Select(Dto)], lista.Select(n => n.FazendaId).Distinct().Count() > 1, doMenu));
    }
}
