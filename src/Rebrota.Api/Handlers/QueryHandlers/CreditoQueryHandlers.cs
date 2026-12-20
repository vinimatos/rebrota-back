using System.Text.Json.Nodes;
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

/// <summary>O que as telas do crédito e do sino repetem: as partes dos dados, o relatório do CAR na tela e as fazendas para responder.</summary>
public static class CreditoNaTela
{
    /// <summary>A chave do perfil ou objetivo no arquivo de frases e no endereço (<c>familiar</c>, <c>agua</c>).</summary>
    public static string Chave(Enum valor) => valor.ToString().ToLowerInvariant();

    public static IReadOnlyList<ParteDosDadosDto> Partes(ServicoAutorizacaoDados regra, IEnumerable<ParteRetrato> marcadas)
    {
        var lista = marcadas.ToHashSet();
        return [.. Enum.GetValues<ParteRetrato>().Select(p => new ParteDosDadosDto(ServicoAutorizacaoDados.Chave(p), regra.Parte(p).Nome,
            regra.Parte(p).Texto, lista.Contains(p)))];
    }

    public static RelatorioCarNaTelaDto Tela(TelaCarNaFazenda tela) =>
        new(tela.Relatorio, tela.Base, string.IsNullOrWhiteSpace(tela.Mapa) ? null : JsonNode.Parse(tela.Mapa), tela.EnviadoPor);

    /// <summary>"Já tem este CAR" ou "O desenho dela cruza o deste CAR".</summary>
    public static FazendaParaResponderDto Fazenda(FazendaParaCar f, FrasesCarNaFazenda t) =>
        new(f.Id, f.Nome, f.Reconhecida, f.MesmoCar ? t.ReconhecidaMesmoCar : f.AreaEmComumHa > 0 ? t.ReconhecidaDesenho : "");

    /// <summary>A fazenda que vem marcada: a escolhida por quem mandou, a reconhecida ou a única.</summary>
    public static Guid? Sugerida(Guid? fixa, IReadOnlyList<FazendaParaCar> fazendas) =>
        fixa ?? fazendas.FirstOrDefault(f => f.Reconhecida)?.Id ?? (fazendas.Count == 1 ? fazendas[0].Id : null);
}

/// <summary>
/// Crédito rural (porta do <c>OnGet</c> de <c>Credito/Index</c>, as três partes juntas): o guia filtrado pelo perfil e pelo
/// objetivo, a lista "Já tenho" / "Não preciso", os relatórios do CAR aceitos e quem vê os dados da fazenda. Tela de dinheiro.
/// </summary>
public sealed class CreditoQueryHandler(ContextoDaFazenda contexto, ServicoCredito regra, RepositorioCredito repositorio, RepositorioEnvioCar envios,
    RepositorioAutorizacaoDados autorizacoes, ServicoAutorizacaoDados regraDados, IUsuarioAtual usuario, Frases frases, Relogio relogio)
    : IRequestHandler<CreditoQuery, BaseResult<CreditoDto>>
{
    public async Task<BaseResult<CreditoDto>> Handle(CreditoQuery request, CancellationToken cancelamento)
    {
        var id = contexto.Id;
        var hoje = relogio.Hoje;
        var t = frases.Credito;
        var guia = regra.Montar(ServicoCredito.LerPerfil(request.Perfil), ServicoCredito.LerObjetivo(request.Objetivo));
        var lista = ServicoCredito.Conferir(guia, await repositorio.MarcasAsync(id, cancelamento), hoje);
        var tc = frases.CarNaFazenda;
        var relatorios = (await envios.DaFazendaAsync(id, cancelamento)).Select(e => new RelatorioCarNoDocumentoDto(e.Id,
            Frases.Preencher(tc.Documento, ("data", Datas.PorExtenso(HorarioOficial.Dia(e.ConsultadoEm), hoje))),
            Frases.Preencher(tc.DocumentoDe, ("nome", e.EnviadoPorNome), ("perfil", e.EnviadoPorPerfil.Nome().ToLowerInvariant())),
            $"/fazenda/{id}/credito/car/{e.Id}", tc.DocumentoVer)).ToList();

        var podeAutorizar = contexto.Fazenda.UsuarioId == usuario.Id || contexto.EmNomeDe is not null;
        var td = regraDados.Textos;
        var autorizadas = (await autorizacoes.DaFazendaAsync(id, cancelamento)).Select(a => new AutorizacaoNaFazendaDto(a.Id,
            Frases.Preencher(td.Quem, ("nome", a.ProfissionalNome)), Frases.Preencher(td.QuemCelular, ("celular", RegrasUsuario.FormatarLogin(a.ProfissionalLogin))),
            ServicoAutorizacaoDados.Situacao(a, hoje), regraDados.AndamentoDoProdutor(a, hoje), Frases.Preencher(td.Ve, ("partes", regraDados.NomeDasPartes(a.Partes))),
            a.UltimaLeitura is { } lida ? Frases.Preencher(td.UltimaAbertura, ("data", Datas.PorExtenso(HorarioOficial.Dia(lida), hoje))) : td.NuncaAbriu,
            podeAutorizar && ServicoAutorizacaoDados.PodeTirar(a, hoje), $"/fazenda/{id}/credito/dados/{a.Id}")).ToList();
        IReadOnlyList<PedidoDeDadosDto> pedidos = contexto.Fazenda.UsuarioId == usuario.Id
            ? [.. (await autorizacoes.AguardandoAsync(usuario.Id, cancelamento)).Where(a => a.FazendaId is null || a.FazendaId == id)
                .Select(p => new PedidoDeDadosDto(p.Id, p.PelaFazenda
                    ? Frases.Preencher(td.AvisoFazenda, ("nome", p.ProfissionalNome), ("fazenda", p.FazendaNome ?? ""))
                    : Frases.Preencher(td.AvisoTexto, ("nome", p.ProfissionalNome)), $"/notificacoes/dados/{p.Id}"))]
            : [];

        string Endereco(string trecho)
        {
            var filtro = new List<string>();
            if (guia.Perfil is { } p) filtro.Add($"perfil={CreditoNaTela.Chave(p)}");
            if (guia.Objetivo is { } o) filtro.Add($"objetivo={CreditoNaTela.Chave(o)}");
            return $"/fazenda/{id}/credito{trecho}{(filtro.Count > 0 ? "?" + string.Join('&', filtro) : "")}";
        }
        var escolha = $"{(guia.Perfil is { } pe ? t.Perfis[CreditoNaTela.Chave(pe)].Nome : t.QualquerPerfil)} · "
            + $"{(guia.Objetivo is { } ob ? t.Objetivos[CreditoNaTela.Chave(ob)].Nome : t.QualquerObjetivo)}";

        return BaseResult<CreditoDto>.CreateSuccess(new(guia, lista, escolha, guia.Perfil is not null || guia.Objetivo is not null,
            new(Endereco(""), Endereco("/documentos"), Endereco("/no-banco")), relatorios, t, autorizadas, pedidos,
            CreditoNaTela.Partes(regraDados, ServicoAutorizacaoDados.PartesPadrao), Guid.NewGuid(), podeAutorizar, hoje, contexto.SoLeitura, contexto.EmNomeDe));
    }
}

/// <summary>
/// Um relatório do CAR aceito na fazenda (porta de <c>Credito/Car</c>), em linguagem de campo. O dono, ou o suporte por
/// ele, pode tirar da fazenda. Relatório de outra fazenda ou tirado responde 404. Tela de dinheiro.
/// </summary>
public sealed class RelatorioCarDaFazendaQueryHandler(ContextoDaFazenda contexto, RepositorioEnvioCar envios, CarNaFazendaWeb carNaFazenda,
    IUsuarioAtual usuario) : IRequestHandler<RelatorioCarDaFazendaQuery, BaseResult<RelatorioCarDaFazendaDto>>
{
    public async Task<BaseResult<RelatorioCarDaFazendaDto>> Handle(RelatorioCarDaFazendaQuery request, CancellationToken cancelamento)
    {
        var id = contexto.Id;
        if (await envios.ObterAsync(request.EnvioId, cancelamento) is not { } envio || envio.FazendaId != id || envio.Situacao != SituacaoEnvio.Aceito
            || await carNaFazenda.MontarAsync(envio, cancelamento) is not { } tela)
            return BaseResult<RelatorioCarDaFazendaDto>.NaoEncontrado("Relatório do CAR não encontrado.");
        return BaseResult<RelatorioCarDaFazendaDto>.CreateSuccess(new(envio.Id, envio.Codigo, CreditoNaTela.Tela(tela),
            contexto.Fazenda.UsuarioId == usuario.Id || contexto.EmNomeDe is not null, $"/fazenda/{id}/credito/documentos#doc-car", contexto.SoLeitura,
            contexto.EmNomeDe));
    }
}

/// <summary>
/// O que o agente de crédito abriu dos dados da fazenda (porta de <c>Credito/Dados</c>): cada abertura, com o dia, a hora
/// e as partes. Autorização de outra fazenda ou ainda não aceita responde 404. Só leitura; tela de dinheiro.
/// </summary>
public sealed class AberturasDosDadosQueryHandler(ContextoDaFazenda contexto, RepositorioAutorizacaoDados autorizacoes, ServicoAutorizacaoDados regra,
    Relogio relogio) : IRequestHandler<AberturasDosDadosQuery, BaseResult<AberturasDosDadosDto>>
{
    public async Task<BaseResult<AberturasDosDadosDto>> Handle(AberturasDosDadosQuery request, CancellationToken cancelamento)
    {
        var id = contexto.Id;
        var hoje = relogio.Hoje;
        if (await autorizacoes.ObterAsync(request.AutorizacaoId, cancelamento) is not { } a || a.FazendaId != id || a.AceitoEm is null)
            return BaseResult<AberturasDosDadosDto>.NaoEncontrado("Autorização não encontrada.");
        var t = regra.Textos;
        var aberturas = ServicoAutorizacaoDados.Aberturas(await autorizacoes.LeiturasAsync(a.Id, cancelamento)).Select(x =>
        {
            var local = TimeZoneInfo.ConvertTime(x.Quando, HorarioOficial.Fuso);
            return new AberturaDosDadosDto(x.Quando, Frases.Preencher(t.Abertura, ("data", Datas.PorExtenso(HorarioOficial.Dia(x.Quando), hoje)),
                ("hora", local.ToString("H'h'mm", Numeros.PtBr))), regra.NomeDasPartes(x.Partes));
        }).ToList();
        return BaseResult<AberturasDosDadosDto>.CreateSuccess(new(a.Id, Frases.Preencher(t.Quem, ("nome", a.ProfissionalNome)), a.ProfissionalNome,
            ServicoAutorizacaoDados.Situacao(a, hoje), regra.AndamentoDoProdutor(a, hoje),
            Frases.Preencher(t.AutorizacaoDe, ("data", Datas.PorExtenso(HorarioOficial.Dia(a.AceitoEm.Value), hoje)),
                ("fim", a.ValidaAte is { } fim ? Datas.PorExtenso(fim, hoje) : "")),
            Frases.Preencher(t.Ve, ("partes", regra.NomeDasPartes(a.Partes))), aberturas, $"/fazenda/{id}/credito/no-banco", contexto.SoLeitura,
            contexto.EmNomeDe));
    }
}

/// <summary>
/// Um relatório do CAR mandado à pessoa (porta do <c>OnGet</c> de <c>Notificacoes/Car</c>): o relatório e as fazendas
/// dela para guardar. Só o destinatário abre, e só enquanto espera a resposta (os outros recebem 404).
/// </summary>
public sealed class RelatorioCarParaResponderQueryHandler(RepositorioEnvioCar envios, CarNaFazendaWeb carNaFazenda, IUsuarioAtual usuario)
    : IRequestHandler<RelatorioCarParaResponderQuery, BaseResult<RelatorioCarParaResponderDto>>
{
    public async Task<BaseResult<RelatorioCarParaResponderDto>> Handle(RelatorioCarParaResponderQuery request, CancellationToken cancelamento)
    {
        if (await envios.ObterAsync(request.EnvioId, cancelamento) is not { } envio || envio.DestinatarioId != usuario.Id
            || envio.Situacao != SituacaoEnvio.Aguardando || await carNaFazenda.MontarAsync(envio, cancelamento) is not { } tela)
            return BaseResult<RelatorioCarParaResponderDto>.NaoEncontrado("Relatório do CAR não encontrado.");
        var fazendas = await FazendasAsync(envios, envio, usuario.Id, cancelamento);
        return BaseResult<RelatorioCarParaResponderDto>.CreateSuccess(new(envio.Id, envio.Codigo, CreditoNaTela.Tela(tela),
            [.. fazendas.Select(f => CreditoNaTela.Fazenda(f, carNaFazenda.Textos))], CreditoNaTela.Sugerida(envio.FazendaId, fazendas), envio.FazendaId is not null,
            envio.EnviadoPorNome));
    }

    /// <summary>As fazendas do produtor com o reconhecimento pelo CAR; pela fazenda, só a escolhida por quem mandou.</summary>
    public static async Task<IReadOnlyList<FazendaParaCar>> FazendasAsync(RepositorioEnvioCar envios, EnvioCar envio, Guid usuarioId,
        CancellationToken cancelamento)
    {
        var dele = await envios.FazendasDoProdutorAsync(usuarioId, envio.ConsultaId, cancelamento);
        return envio.FazendaId is { } fixa ? [.. dele.Where(f => f.Id == fixa)] : dele;
    }
}

/// <summary>
/// Um pedido de dados do agente de crédito (porta do <c>OnGet</c> de <c>Notificacoes/Dados</c>): as fazendas do produtor
/// (só as em que é dono), a sugerida e as partes (todas marcadas, menos os gastos). Só o produtor do pedido abre, e só
/// enquanto ele espera a resposta.
/// </summary>
public sealed class PedidoDeDadosParaResponderQueryHandler(RepositorioAutorizacaoDados autorizacoes, RepositorioEnvioCar envios, RepositorioFazendas fazendas,
    ServicoAutorizacaoDados regra, Frases frases, IUsuarioAtual usuario, Relogio relogio) : IRequestHandler<PedidoDeDadosParaResponderQuery, BaseResult<PedidoDeDadosParaResponderDto>>
{
    public async Task<BaseResult<PedidoDeDadosParaResponderDto>> Handle(PedidoDeDadosParaResponderQuery request, CancellationToken cancelamento)
    {
        if (await autorizacoes.ObterAsync(request.PedidoId, cancelamento) is not { } pedido || pedido.ProdutorId != usuario.Id || !pedido.Aguardando)
            return BaseResult<PedidoDeDadosParaResponderDto>.NaoEncontrado("Pedido não encontrado.");
        var dele = await FazendasAsync(envios, fazendas, pedido, usuario.Id, cancelamento);
        return BaseResult<PedidoDeDadosParaResponderDto>.CreateSuccess(new(pedido.Id, Frases.Preencher(regra.Textos.Quem, ("nome", pedido.ProfissionalNome)),
            RegrasUsuario.FormatarLogin(pedido.ProfissionalLogin), [.. dele.Select(f => CreditoNaTela.Fazenda(f, frases.CarNaFazenda))],
            CreditoNaTela.Sugerida(pedido.FazendaId, dele), pedido.FazendaId is not null, CreditoNaTela.Partes(regra, ServicoAutorizacaoDados.PartesPadrao),
            ServicoAutorizacaoDados.DiasDeValidade, HorarioOficial.Dia(pedido.PedidoEm), relogio.Hoje));
    }

    /// <summary>As fazendas do produtor (só as em que é dono), com o reconhecimento pelo CAR quando o pedido saiu de uma consulta; pela fazenda, só ela.</summary>
    public static async Task<IReadOnlyList<FazendaParaCar>> FazendasAsync(RepositorioEnvioCar envios, RepositorioFazendas fazendas, AutorizacaoDados pedido,
        Guid usuarioId, CancellationToken cancelamento)
    {
        var dele = pedido.ConsultaId is { } consulta
            ? await envios.FazendasDoProdutorAsync(usuarioId, consulta, cancelamento)
            : [.. (await fazendas.ListarAsync(usuarioId, cancelamento)).Where(f => f.UsuarioId == usuarioId)
                .Select(f => new FazendaParaCar(f.Id, f.Nome, f.DonoNome, false, 0))];
        return pedido.FazendaId is { } fixa ? [.. dele.Where(f => f.Id == fixa)] : dele;
    }
}
