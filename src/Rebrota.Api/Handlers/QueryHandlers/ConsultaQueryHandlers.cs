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
                PontosDaConsulta.Link(p.Id), ServicoConsultaLocal.Coordenadas(p.Lat, p.Lon)))],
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

/// <summary>
/// O relatório de uma consulta por CAR (porta do OnGet do <c>Consulta/Relatorio</c>): só quem consultou abre (além do
/// administrador e do suporte); de outra pessoa, 404. Quem consultou vê os envios ao produtor, as fazendas da equipe e,
/// sendo agente de crédito, os pedidos para ver os dados que saíram desta consulta.
/// </summary>
public sealed class RelatorioDaConsultaQueryHandler(RepositorioConsultaCar repositorio, RepositorioEnvioCar envios, ServicoConsultaCar regras,
    RepositorioAutorizacaoDados autorizacoes, ServicoAutorizacaoDados regraDados, RepositorioConsultaLocal locais, ServicoConsultaLocal regrasLocal,
    RepositorioNotasVisita notas, IUsuarioAtual usuario, Relogio relogio) :
    IRequestHandler<RelatorioDaConsultaQuery, BaseResult<RelatorioDaConsultaDto>>,
    IRequestHandler<FotoDaNotaQuery, BaseResult<ArquivoDto>>
{
    public async Task<BaseResult<RelatorioDaConsultaDto>> Handle(RelatorioDaConsultaQuery request, CancellationToken cancellationToken)
    {
        var id = request.ConsultaId;
        var consulta = await repositorio.ObterAsync(id, cancellationToken);
        if (consulta is null || (consulta.UsuarioId != usuario.Id && !usuario.Admin))
            return BaseResult<RelatorioDaConsultaDto>.NaoEncontrado("Consulta não encontrada.");
        var t = regras.Textos;
        var tl = regrasLocal.Textos;
        var (fuso, hoje) = (relogio.Fuso, relogio.Hoje);
        var ocorrencias = await repositorio.OcorrenciasAsync(id, cancellationToken);
        var pontos = await repositorio.PontosAsync(id, cancellationToken);
        var camadas = await repositorio.CamadasAsync(id, cancelamento: cancellationToken);
        var relatorio = regras.Montar(consulta, ocorrencias, pontos, camadas);
        var doLocal = await locais.DaConsultaAsync(id, cancellationToken);
        var mapa = RelatorioDaConsulta.Mapa(consulta, ocorrencias, pontos, t,
            [.. doLocal.Select(l => (l.Lat, l.Lon, Frases.Preencher(tl.NoMapa, ("quando", Formatos.Quando(l.MarcadoEm, fuso, hoje)))))]);
        var mapaCar = relatorio.Declarado is { } declarado ? MapaConsultaCar.Classes(consulta, RelatorioDaConsulta.Pares(camadas, CamadaMapa.CarTema, declarado.Camadas)) : null;
        var mapaCobertura = relatorio.Cobertura is { } cobertura ? MapaConsultaCar.Classes(consulta, RelatorioDaConsulta.Pares(camadas, CamadaMapa.Cobertura, cobertura.Classes)) : null;
        var mapaRelevo = relatorio.Relevo is { } relevo ? MapaConsultaCar.Classes(consulta, RelatorioDaConsulta.Pares(camadas, CamadaMapa.Declividade, relevo.Classes)) : null;

        var podeEnviar = consulta.UsuarioId == usuario.Id;
        IReadOnlyList<EnvioDoRelatorioDto> listaEnvios = [];
        IReadOnlyList<FazendaDaEquipeDto> equipe = [];
        if (podeEnviar)
        {
            listaEnvios = [.. (await envios.DaConsultaAsync(id, cancellationToken)).Select(e => RelatorioDaConsulta.Envio(e, t, hoje))];
            equipe = [.. (await envios.FazendasDaEquipeAsync(usuario.Id, id, cancellationToken)).Select(f => new FazendaDaEquipeDto(f.Id, f.Nome, f.DonoNome,
                f.MesmoCar ? t.ReconhecidaMesmoCar : f.AreaEmComumHa > 0 ? t.ReconhecidaDesenho : null))];
        }
        var podePedir = podeEnviar && usuario.AgenteDeCredito;
        IReadOnlyList<PedidoDosDadosDto> pedidos = [];
        if (podePedir)
        {
            var td = regraDados.TextosDoAgente;
            pedidos = [.. (await autorizacoes.DoProfissionalAsync(usuario.Id, cancellationToken)).Where(a => a.ConsultaId == id)
                .Select(a => new PedidoDosDadosDto(a.Id, a.PelaFazenda ? Frases.Preencher(td.PelaFazenda, ("fazenda", a.FazendaNome ?? "—"))
                    : a.FazendaNome ?? Frases.Preencher(td.PeloCelular, ("celular", RegrasUsuario.FormatarLogin(a.ProdutorLogin))),
                    ServicoAutorizacaoDados.Situacao(a, hoje), regraDados.AndamentoDoAgente(a, hoje)))];
        }
        var lugares = relatorio.Autos.Concat(relatorio.Focos).GroupBy(p => p.IdExterno, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => RelatorioDaConsulta.Lugar(g.First(), t), StringComparer.Ordinal);

        return BaseResult<RelatorioDaConsultaDto>.CreateSuccess(new RelatorioDaConsultaDto(RelatorioDaConsulta.ParaATela(relatorio, t),
            System.Text.Json.Nodes.JsonNode.Parse(mapa), Json(mapaCar), Json(mapaCobertura), Json(mapaRelevo), lugares,
            [.. doLocal.Select(l => new LocalDaVisitaDto(Frases.Preencher(tl.RelatorioLinha,
                    ("quando", Formatos.Quando(l.MarcadoEm, fuso, hoje)),
                    ("onde", l.Dentro ? t.DentroDoImovel : Frases.Preencher(t.ADistancia, ("metros", l.DistanciaM.ToString("#,##0", Formatos.PtBr)))),
                    ("metros", l.PrecisaoM.ToString("#,##0", Formatos.PtBr))),
                PontosDaConsulta.ChegouDepois(l.MarcadoEm, l.RecebidoEm)
                    ? Frases.Preencher(tl.RelatorioDepois, ("quando", Formatos.Quando(l.RecebidoEm, fuso, hoje))) : null, l.Nota,
                ServicoConsultaLocal.Coordenadas(l.Lat, l.Lon)))],
            [.. (await notas.DaConsultaAsync(id, cancellationToken)).Select(n => new NotaDaVisitaDto(n.Id, Formatos.Quando(n.CriadoEm, fuso, hoje), n.Texto,
                n.TemFoto ? $"/api/v1/consulta/{id}/notas/{n.Id}/foto" : null))],
            podeEnviar, listaEnvios, equipe, podePedir, pedidos, "/consulta"));
    }

    public async Task<BaseResult<ArquivoDto>> Handle(FotoDaNotaQuery request, CancellationToken cancellationToken)
    {
        var consulta = await repositorio.ObterAsync(request.ConsultaId, cancellationToken);
        if (consulta is null || (consulta.UsuarioId != usuario.Id && !usuario.Admin)
            || await notas.FotoAsync(request.ConsultaId, request.NotaId, cancellationToken) is not { } foto)
            return BaseResult<ArquivoDto>.NaoEncontrado("Foto não encontrada.");
        return BaseResult<ArquivoDto>.CreateSuccess(new(foto.Conteudo, foto.Tipo));
    }

    private static System.Text.Json.Nodes.JsonNode? Json(string? texto) => texto is null ? null : System.Text.Json.Nodes.JsonNode.Parse(texto);
}

/// <summary>O que o relatório da consulta mostra além do <see cref="RelatorioCar"/> (as contas da tela do protótipo).</summary>
public static class RelatorioDaConsulta
{
    /// <summary>
    /// O relatório para a resposta: sem os desenhos das ocorrências (vão nos mapas) e com o titular do processo minerário
    /// só quando é de empresa ou órgão público (a segunda trava; a carga já não grava o de pessoa física).
    /// </summary>
    public static RelatorioCar ParaATela(RelatorioCar r, FrasesConsultaCar t)
    {
        static IReadOnlyList<OcorrenciaCar> Sem(IReadOnlyList<OcorrenciaCar> lista) => [.. lista.Select(o => o with { GeoJsonDentro = "" })];
        return r with
        {
            Desmatamento = Sem(r.Desmatamento), Unidades = Sem(r.Unidades), TerrasIndigenas = Sem(r.TerrasIndigenas), Embargos = Sem(r.Embargos),
            Alertas = Sem(r.Alertas), Certificadas = Sem(r.Certificadas),
            Mineracao = [.. r.Mineracao.Select(o => o with
            {
                GeoJsonDentro = "", Titular = o.Titular is { } titular && TitularMineracao.PessoaJuridica(titular) ? titular : t.TitularOculto,
            })],
        };
    }

    /// <summary>"Esperando a resposta desde 3 de dezembro", o selo e para quem foi.</summary>
    public static EnvioDoRelatorioDto Envio(EnvioCar e, FrasesConsultaCar t, DateOnly hoje)
    {
        var (modelo, quando) = e.Situacao switch
        {
            SituacaoEnvio.Aceito => (t.EnvioAceito, e.AceitoEm!.Value),
            SituacaoEnvio.Recusado => (t.EnvioRecusado, e.RecusadoEm!.Value),
            SituacaoEnvio.Retirado => (t.EnvioRetirado, e.RetiradoEm!.Value),
            _ => (t.EnvioAguardando, e.EnviadoEm),
        };
        var selo = e.Situacao switch
        {
            SituacaoEnvio.Aceito => t.SeloAceito,
            SituacaoEnvio.Recusado => t.SeloRecusado,
            SituacaoEnvio.Retirado => t.SeloRetirado,
            _ => t.SeloAguardando,
        };
        var para = e.PelaFazenda ? Frases.Preencher(t.EnvioFazenda, ("fazenda", e.FazendaNome ?? "—"))
            : Frases.Preencher(t.EnvioCelular, ("celular", RegrasUsuario.FormatarLogin(e.DestinatarioLogin)));
        return new EnvioDoRelatorioDto(e.Id, para, new SeloDto(e.Situacao.ToString().ToLowerInvariant(), selo),
            Frases.Preencher(modelo, ("data", Datas.PorExtenso(HorarioOficial.Dia(quando), hoje))), e.Vivo);
    }

    /// <summary>"dentro do imóvel", "na divisa do imóvel" (a menos de 1 m) ou "a 430 m do imóvel".</summary>
    public static string Lugar(PontoCar ponto, FrasesConsultaCar t) =>
        ponto.Dentro ? t.DentroDoImovel
        : ponto.DistanciaM < 1 ? t.NaDivisa
        : Frases.Preencher(t.ADistancia, ("metros", ponto.DistanciaM.ToString("#,##0", Formatos.PtBr)));

    /// <summary>Cada classe da seção com o desenho dela (a reserva legal sem vegetação já está dentro da reserva legal: fica só na legenda).</summary>
    public static IEnumerable<(CamadaCar, ClasseArea)> Pares(IReadOnlyList<CamadaCar> camadas, CamadaMapa camada, IReadOnlyList<ClasseArea> classes) =>
        from c in camadas
        where c.Camada == camada
        join classe in classes on c.Classe equals classe.Classe
        where c.Classe != "rl_sem_vegetacao"
        orderby classes.ToList().IndexOf(classe) descending
        select (c, classe);

    /// <summary>Mapa com os rótulos do profissional: siglas, número do auto e hectares.</summary>
    public static string Mapa(ConsultaCar consulta, IEnumerable<OcorrenciaCar> ocorrencias, IEnumerable<PontoCar> pontos, FrasesConsultaCar t,
        IEnumerable<(double Lat, double Lon, string Rotulo)> locaisNoMapa) =>
        MapaConsultaCar.Montar(consulta, ocorrencias, pontos,
            o => o.Fonte switch
            {
                FonteOcorrencia.Prodes => $"Desmatamento {o.Ano} · {Ha(o.AreaDentroHa)}",
                FonteOcorrencia.EmbargoIbama => $"Embargo IBAMA {o.Numero} · {Ha(o.AreaDentroHa)}",
                FonteOcorrencia.EmbargoIcmbio => $"Embargo ICMBio {o.Numero} · {Ha(o.AreaDentroHa)}",
                FonteOcorrencia.AlertaMapbiomas => $"Alerta MapBiomas {o.Numero} · {Dia(o.DataEvento)} · {Ha(o.AreaDentroHa)}",
                FonteOcorrencia.Mineracao => $"Processo ANM {o.Numero} · {o.Substancia} · {Ha(o.AreaDentroHa)}",
                FonteOcorrencia.Sigef => $"SIGEF {o.Numero} · {Ha(o.AreaDentroHa)}",
                FonteOcorrencia.Snci => $"SNCI {o.Numero} · {Ha(o.AreaDentroHa)}",
                _ => o.Nome,
            },
            p =>
            {
                var onde = Lugar(p, t);
                var dia = p.Data?.ToString("dd/MM/yyyy", Formatos.PtBr) ?? "—";
                return p.Fonte == FontePonto.AutoInfracao ? $"Auto de infração {p.Numero} · {dia} · {onde}" : $"Foco de queimada · {dia} · {onde}";
            }, locaisNoMapa);

    private static string Ha(decimal hectares) => $"{hectares.ToString("#,##0.00", Formatos.PtBr)} ha";

    private static string Dia(DateOnly? dia) => dia?.ToString("dd/MM/yyyy", Formatos.PtBr) ?? "—";
}

/// <summary>
/// "Fazendas que autorizaram" (porta do OnGet do <c>Consulta/Fazendas</c>): as que valem, pela data de vencer, e os
/// outros pedidos (esperando, recusados e encerrados). Só o agente de crédito; os outros perfis recebem 404.
/// </summary>
public sealed class FazendasQueAutorizaramQueryHandler(RepositorioAutorizacaoDados autorizacoes, ServicoAutorizacaoDados regra, IUsuarioAtual usuario,
    Relogio relogio) : IRequestHandler<FazendasQueAutorizaramQuery, BaseResult<FazendasQueAutorizaramDto>>
{
    public async Task<BaseResult<FazendasQueAutorizaramDto>> Handle(FazendasQueAutorizaramQuery request, CancellationToken cancellationToken)
    {
        if (!usuario.AgenteDeCredito) return BaseResult<FazendasQueAutorizaramDto>.NaoEncontrado("Só o agente de crédito vê as fazendas que autorizaram.");
        var hoje = relogio.Hoje;
        var td = regra.TextosDoAgente;
        var todas = await autorizacoes.DoProfissionalAsync(usuario.Id, cancellationToken);
        AutorizacaoDoAgenteDto Linha(AutorizacaoDados a, bool valendo) => new(a.Id, a.FazendaNome, a.FazendaMunicipio, a.ProdutorNome,
            ServicoAutorizacaoDados.Situacao(a, hoje), regra.AndamentoDoAgente(a, hoje), Frases.Preencher(td.Partes, ("partes", regra.NomeDasPartes(a.Partes))),
            Origem(a, td), valendo ? regra.AvisoDePrazo(a, hoje) : null, valendo ? $"/consulta/fazenda/{a.Id}" : null,
            valendo || ServicoAutorizacaoDados.PodeDesistir(a, hoje), ServicoAutorizacaoDados.PodePedirDeNovo(a, hoje));
        return BaseResult<FazendasQueAutorizaramDto>.CreateSuccess(new FazendasQueAutorizaramDto(td,
            [.. todas.Where(a => ServicoAutorizacaoDados.Valendo(a, hoje)).OrderBy(a => a.ValidaAte).Select(a => Linha(a, true))],
            [.. todas.Where(a => !ServicoAutorizacaoDados.Valendo(a, hoje)).Select(a => Linha(a, false))]));
    }

    /// <summary>
    /// De onde veio: o produtor autorizou direto, ou o pedido pela fazenda ou pelo celular (este só antes do aceite;
    /// aceito, o pedido pelo celular ganha a fazenda e a linha some). Nulo quando não se sabe.
    /// </summary>
    private static string? Origem(AutorizacaoDados a, FrasesDadosDaFazenda td) =>
        a.PedidoPor == PedidoPor.Produtor ? td.PeloProdutor
        : a.PelaFazenda ? Frases.Preencher(td.PelaFazenda, ("fazenda", a.FazendaNome ?? "—"))
        : a.FazendaId is null ? Frases.Preencher(td.PeloCelular, ("celular", RegrasUsuario.FormatarLogin(a.ProdutorLogin)))
        : null;
}

/// <summary>
/// O retrato da fazenda para o agente de crédito (porta do <c>Consulta/Fazenda</c>): só as partes que o produtor
/// autorizou, ao vivo enquanto a autorização vale. Cada abertura do agente grava uma leitura por parte (o produtor vê a
/// lista na fazenda). Sem autorização valendo, ou de outro agente, 404. O administrador abre qualquer retrato aceito, sem
/// gravar leitura. O agente nunca entra pelas rotas da fazenda: isto não muda o acesso a elas.
/// </summary>
public sealed class RetratoDaFazendaQueryHandler(RepositorioAutorizacaoDados autorizacoes, RetratoDaFazendaWeb retrato, ServicoAutorizacaoDados regra,
    ServicoRelatorioSeca seca, IUsuarioAtual usuario, Relogio relogio) : IRequestHandler<RetratoDaFazendaQuery, BaseResult<RetratoDaFazendaDto>>
{
    public async Task<BaseResult<RetratoDaFazendaDto>> Handle(RetratoDaFazendaQuery request, CancellationToken cancellationToken)
    {
        var hoje = relogio.Hoje;
        if (await autorizacoes.ObterAsync(request.AutorizacaoId, cancellationToken) is not { } a) return NaoEncontrado();
        var doAgente = usuario.AgenteDeCredito && a.ProfissionalId == usuario.Id && ServicoAutorizacaoDados.Valendo(a, hoje);
        var peloAdministrador = !doAgente && usuario.Admin && a.AceitoEm is not null;
        if (!doAgente && !peloAdministrador) return NaoEncontrado();
        if (await retrato.MontarAsync(a, cancellationToken) is not { } r) return NaoEncontrado();
        if (doAgente)
        {
            try
            {
                await autorizacoes.RegistrarLeituraAsync(a.Id, a.Partes, cancellationToken);
            }
            catch (Npgsql.PostgresException erro) when (erro.SqlState == Npgsql.PostgresErrorCodes.CheckViolation)
            {
                // Venceu ou foi tirada entre a conferência e a gravação: sem registro, sem retrato
                return NaoEncontrado();
            }
        }
        var td = regra.TextosDoAgente;
        var chuva = r.Chuva is { } c
            ? new ChuvaDoRetratoDto(c.AnoInicio, c.MesInicio, c.AnoFim, c.MesFim, c.Areas,
                [.. c.Meses.Select(m => new MesDoRelatorioDto(m.Ano, m.Mes, m.ChuvaMm, m.ChuvaNormalMm, m.Chuva, seca.NomeDo(m.Chuva),
                    [.. m.Pastos.Select(p => new PastoNoMesDto(p, seca.NomeDo(p)))]))], c.Resumo)
            : null;
        var rebanho = r.Rebanho is { } g
            ? new RebanhoDoRetratoDto(g.Cabecas, g.Corte, g.Leite, [.. g.PorTipo.Select(p => new CabecasPorTipoDto(p.Tipo, p.Cabecas))], g.Pesagens, g.Vendas,
                g.TotalVendas)
            : null;
        return BaseResult<RetratoDaFazendaDto>.CreateSuccess(new RetratoDaFazendaDto(
            Frases.Preencher(td.RetratoAutorizado, ("produtor", a.ProdutorNome), ("data", Datas.PorExtenso(a.ValidaAte!.Value, hoje))),
            Frases.Preencher(td.RetratoAoVivo, ("data", Datas.PorExtenso(hoje, new DateOnly(1, 1, 1)))), peloAdministrador, r.Fazenda,
            [.. r.Partes.Select(p => new ParteDoRetratoDto(p, regra.Parte(p).Nome))], r.Identificacao, chuva, rebanho, r.Pasto, r.Dinheiro, td,
            peloAdministrador ? "/consulta" : "/consulta/fazendas", hoje));
    }

    private static BaseResult<RetratoDaFazendaDto> NaoEncontrado() => BaseResult<RetratoDaFazendaDto>.NaoEncontrado("Retrato não encontrado.");
}
