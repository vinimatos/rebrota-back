using System.Globalization;
using MediatR;
using Rebrota.Api.Application;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Application.Queries;
using Rebrota.Api.Application.Servicos;
using Rebrota.Api.Infrastructure;
using Rebrota.Api.Shared;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Api.Handlers.QueryHandlers;

/// <summary>Frases da consulta pela localização usadas na lista e no ponto (as do <c>Consulta/Local</c> do protótipo).</summary>
public static class PontosDaConsulta
{
    /// <summary>"Marcado 3 de dezembro, às 10:42 · precisão de 8 m", e quando chegou, se foi mais de 5 minutos depois (marcado sem sinal).</summary>
    public static string Quando(ConsultaLocal p, FrasesConsultaLocal t, Relogio relogio)
    {
        var texto = Frases.Preencher(t.Marcado, ("quando", Formatos.Quando(p.MarcadoEm, relogio.Fuso, relogio.Hoje))) + " · "
            + Frases.Preencher(t.PrecisaoDe, ("metros", p.PrecisaoM.ToString("#,##0", Formatos.PtBr)));
        return ChegouDepois(p.MarcadoEm, p.RecebidoEm)
            ? texto + " · " + Frases.Preencher(t.RecebidoDepois, ("quando", Formatos.Quando(p.RecebidoEm, relogio.Fuso, relogio.Hoje)))
            : texto;
    }

    public static bool ChegouDepois(DateTimeOffset marcado, DateTimeOffset recebido) => recebido - marcado > TimeSpan.FromMinutes(5);

    public static string Link(Guid localId) => $"/consulta/local/{localId}";
}

/// <summary>
/// A consulta por CAR (porta do OnGet do <c>Consulta/Index</c>): o que o relatório traz, os pontos marcados à espera, as
/// respostas dos produtores dos últimos 7 dias (só o profissional) e "Minhas consultas" (50, com a busca e o filtro), com
/// o desmatamento antes e depois do marco de cada uma.
/// </summary>
public sealed class ConsultasQueryHandler(RepositorioConsultaCar repositorio, ServicoConsultaCar regras, RepositorioAutorizacaoDados autorizacoes,
    RepositorioConsultaLocal locais, ServicoConsultaLocal regrasLocal, ServicoNotaVisita regrasNotas, IUsuarioAtual usuario, Relogio relogio)
    : IRequestHandler<ConsultasQuery, BaseResult<ConsultasDto>>
{
    /// <summary>Quantas consultas a lista mostra; a busca acha as outras.</summary>
    public const int Limite = 50;
    public const int DiasDeRespostas = 7;

    public async Task<BaseResult<ConsultasDto>> Handle(ConsultasQuery request, CancellationToken cancellationToken)
    {
        var t = regras.Textos;
        var tl = regrasLocal.Textos;
        IReadOnlyList<RespostaDoProdutor> respostas = usuario.Profissional
            ? await autorizacoes.RespostasAsync(usuario.Id, relogio.Agora.AddDays(-DiasDeRespostas), cancellationToken)
            : [];
        var pontos = await locais.PendentesAsync(usuario.Id, 20, cancellationToken);
        var noLocal = await locais.ConsultasNoLocalAsync(usuario.Id, cancellationToken);
        var busca = BuscaConsultas.Ler(request.Busca, request.Filtro);
        var (consultas, ocorrencias, total) = await repositorio.ListarAsync(usuario.Id, Limite, busca, cancellationToken);

        var linhas = consultas.Select(c => Linha(c, ocorrencias[c.Id].ToList(), noLocal.Contains(c.Id), t, tl)).ToList();
        var filtros = Enum.GetValues<FiltroConsultas>().Select(f => new FiltroDaConsultaDto(BuscaConsultas.Chaves[f], NomeFiltro(f, t.Busca), f == busca.Filtro)).ToList();
        return BaseResult<ConsultasDto>.CreateSuccess(new ConsultasDto(t,
            [t.SumarioCar, t.SumarioProdes, t.SumarioEmbargos, t.SumarioAutos, t.SumarioUnidades, t.SumarioTerras], usuario.AgenteDeCredito, usuario.Admin,
            [.. pontos.Select(p => new PontoNaListaDto(p.Id, PontosDaConsulta.Quando(p, tl, relogio), p.Situacao, regrasLocal.NomeSituacao(p.Situacao), p.Nota,
                PontosDaConsulta.Link(p.Id)))],
            [.. respostas.Select(r => new RespostaNaListaDto(Resposta(r, t.Dados), Frases.Preencher(t.Dados.RespostaDe,
                ("celular", RegrasUsuario.FormatarLogin(r.ProdutorLogin)), ("quando", Formatos.Quando(r.Quando, relogio.Fuso, relogio.Hoje))), r.Aceito, r.Link))],
            busca.Texto, filtros, total, total > linhas.Count ? Frases.Preencher(t.Busca.Mostrando, ("n", linhas.Count), ("total", total)) : null, linhas));
    }

    private ConsultaNaListaDto Linha(ResumoConsultaCar c, IReadOnlyList<OcorrenciaCar> ocorrencias, bool noLocal, FrasesConsultaCar t, FrasesConsultaLocal tl)
    {
        var (antes, depois) = ServicoConsultaCar.Separar(ocorrencias);
        // O selo "depois de 31/07/2019" olha o PRODES e os alertas do MapBiomas
        var alertasDepois = ocorrencias.Count(o => o.Fonte == FonteOcorrencia.AlertaMapbiomas && ServicoConsultaCar.DepoisDoMarco(o));
        var poligonos = antes.Count + depois.Count;
        var area = antes.Sum(o => o.AreaDentroHa) + depois.Sum(o => o.AreaDentroHa);
        var nDepois = depois.Count + alertasDepois;
        var embargos = ocorrencias.Count(o => ServicoConsultaCar.Embargo(o.Fonte));

        var selos = new List<SeloDto>();
        if (noLocal) selos.Add(new SeloDto("local", tl.SeloNoLocal));
        if (c.Notas > 0) selos.Add(new SeloDto("nota", regrasNotas.NaLista(c.Notas)));
        if (embargos > 0) selos.Add(new SeloDto("alerta", t.ListaEmbargo));
        if (!c.ProdesVeio) selos.Add(new SeloDto("faltou", t.ListaProdesFaltou));
        else if (poligonos == 0) selos.Add(new SeloDto("ok", t.ListaSemDesmatamento));
        else
        {
            selos.Add(new SeloDto("atencao", Frases.Preencher(t.ListaDesmatamento, ("area", area.ToString("#,##0.00", Formatos.PtBr) + " ha"))));
            if (nDepois > 0) selos.Add(new SeloDto("alerta", t.ListaDepois));
        }
        var marca = embargos > 0 || nDepois > 0 ? "alerta" : !c.ProdesVeio ? "faltou" : poligonos > 0 ? "atencao" : "ok";
        return new ConsultaNaListaDto(c.Id, $"{c.Municipio ?? "—"}/{c.Uf} · {ServicoConsultaCar.Hectares(c.AreaHa)}", c.Codigo,
            Formatos.Quando(c.ConsultadoEm, relogio.Fuso, relogio.Hoje), marca, selos, $"/consulta/{c.Id}");
    }

    private static string NomeFiltro(FiltroConsultas filtro, FrasesBuscaConsultas tb) => filtro switch
    {
        FiltroConsultas.ComOcorrencia => tb.ComOcorrencia,
        FiltroConsultas.SemOcorrencia => tb.SemOcorrencia,
        FiltroConsultas.NoLocal => tb.NoLocal,
        FiltroConsultas.ComAnotacao => tb.ComAnotacao,
        _ => tb.Todas,
    };

    /// <summary>"Aceitou o relatório do CAR de Camamu", "Deixou ver os dados da fazenda Boa Vista".</summary>
    private static string Resposta(RespostaDoProdutor r, FrasesDadosDaFazenda d) => (r.PedidoDeDados, r.Aceito) switch
    {
        (true, true) => Frases.Preencher(d.RespostaDadosAceito, ("fazenda", r.FazendaNome ?? "")),
        (true, false) => d.RespostaDadosRecusado,
        (false, true) => Frases.Preencher(d.RespostaCarAceito, ("municipio", r.Municipio ?? "")),
        _ => Frases.Preencher(d.RespostaCarRecusado, ("municipio", r.Municipio ?? "")),
    };
}

/// <summary>
/// Um ponto da consulta pela localização (porta do OnGet do <c>Consulta/Local</c>): só quem marcou abre (o administrador
/// também, só para ver); de outro, 404. O ponto que já virou consulta vem com o link dela em <c>consulta</c> (o protótipo ia direto).
/// </summary>
public sealed class PontoDaConsultaQueryHandler(RepositorioConsultaLocal repositorio, ServicoConsultaLocal regras, ServicoConsultaCar regrasCar,
    IUsuarioAtual usuario, Relogio relogio) : IRequestHandler<PontoDaConsultaQuery, BaseResult<PontoDaConsultaDto>>
{
    public async Task<BaseResult<PontoDaConsultaDto>> Handle(PontoDaConsultaQuery request, CancellationToken cancellationToken)
    {
        var p = await repositorio.ObterAsync(request.LocalId, cancellationToken);
        if (p is null || (p.UsuarioId != usuario.Id && !usuario.Admin)) return BaseResult<PontoDaConsultaDto>.NaoEncontrado("Ponto não encontrado.");
        var t = regras.Textos;
        var coordenadas = ServicoConsultaLocal.Coordenadas(p.Lat, p.Lon);
        var escolher = p.Situacao == SituacaoLocal.Escolher
            ? p.Candidatos.Select(c => new CarParaEscolherDto(c.Codigo, $"{c.Municipio ?? "—"} · {ServicoConsultaCar.Hectares(c.AreaHa ?? 0)} · {regras.Distancia(c)}",
                c.Status is { } status && status != "AT" ? regrasCar.NomeStatus(status) : null, c.Dentro)).ToList()
            : [];
        var nenhum = p.Situacao == SituacaoLocal.Nenhum
            ? Frases.Preencher(t.NenhumTexto, ("metros", ServicoConsultaLocal.Raio(p.PrecisaoM).ToString(CultureInfo.InvariantCulture)))
            : null;
        return BaseResult<PontoDaConsultaDto>.CreateSuccess(new PontoDaConsultaDto(p.Id, PontosDaConsulta.Quando(p, t, relogio), p.Situacao,
            regras.NomeSituacao(p.Situacao), p.Nota, p.Lat, p.Lon, coordenadas,
            $"https://www.google.com/maps/search/?api=1&query={coordenadas.Replace(" ", "", StringComparison.Ordinal)}",
            p.Situacao == SituacaoLocal.Esperando ? p.Motivo : null, escolher, nenhum,
            p.Situacao == SituacaoLocal.Consultado && p.ConsultaId is { } c ? $"/consulta/{c}" : null, p.UsuarioId == usuario.Id));
    }
}
