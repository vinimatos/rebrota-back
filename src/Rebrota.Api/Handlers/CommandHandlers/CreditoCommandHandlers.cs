using MediatR;
using Npgsql;
using Rebrota.Api.Application;
using Rebrota.Api.Application.Authorization;
using Rebrota.Api.Application.Commands;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Application.Servicos;
using Rebrota.Api.Handlers.QueryHandlers;
using Rebrota.Api.Infrastructure;
using Rebrota.Api.Shared;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Api.Handlers.CommandHandlers;

/// <summary>
/// O crédito da fazenda (porta dos POST de <c>Credito/Index</c> e de <c>OnPostTirar</c> de <c>Credito/Car</c>): marcar e
/// desmarcar um documento; o dono deixa um agente de crédito ver os dados (pelo celular dele, por 90 dias) e tira a
/// autorização; o dono tira o relatório do CAR da fazenda. Só o dono (ou o suporte por ele) autoriza e tira.
/// </summary>
public sealed class CreditoCommandHandlers(ContextoDaFazenda contexto, ServicoCredito regra, RepositorioCredito repositorio, RepositorioEnvioCar envios,
    RepositorioAutorizacaoDados autorizacoes, ServicoAutorizacaoDados regraDados, Frases frases, IUsuarioAtual usuario, Relogio relogio) :
    IRequestHandler<MarcarDocumentoCommand, BaseResult<AvisoDto>>,
    IRequestHandler<DesmarcarDocumentoCommand, BaseResult<AvisoDto>>,
    IRequestHandler<AutorizarAgenteCommand, BaseResult<AvisoDto>>,
    IRequestHandler<TirarAutorizacaoCommand, BaseResult<AvisoDto>>,
    IRequestHandler<TirarRelatorioCarCommand, BaseResult<AvisoDto>>
{
    private LinkDoAvisoDto Documentos(string chave) => new(frases.Credito.DocumentosTitulo, $"/fazenda/{contexto.Id}/credito/documentos#doc-{chave}");
    private LinkDoAvisoDto NoBanco => new(frases.Credito.PassosTitulo, $"/fazenda/{contexto.Id}/credito/no-banco#dados");

    public async Task<BaseResult<AvisoDto>> Handle(MarcarDocumentoCommand q, CancellationToken cancelamento)
    {
        var t = frases.Credito;
        if (regra.Documento(q.Documento) is not { } doc) return BaseResult<AvisoDto>.NaoEncontrado("Documento não encontrado.");
        SituacaoDocumento? marca = q.Situacao switch
        {
            "tenho" => SituacaoDocumento.Tenho,
            "nao_preciso" when ServicoCredito.PodeNaoPrecisar(doc) => SituacaoDocumento.NaoPreciso,
            _ => null,
        };
        if (marca is not { } m)
            return Erros.Campo<AvisoDto>("situacao", ServicoCredito.PodeNaoPrecisar(doc) ? "Use tenho ou nao_preciso." : "Use tenho: este documento toda linha pede.");
        await repositorio.MarcarAsync(contexto.Id, doc.Chave, m, relogio.Hoje, usuario.Id, cancelamento);
        var titulo = m == SituacaoDocumento.Tenho ? t.SalvoTenho : t.SalvoNaoPreciso;
        return BaseResult<AvisoDto>.CreateSuccess(new(titulo, doc.Nome, Link: Documentos(doc.Chave)), titulo);
    }

    public async Task<BaseResult<AvisoDto>> Handle(DesmarcarDocumentoCommand q, CancellationToken cancelamento)
    {
        var t = frases.Credito;
        if (regra.Documento(q.Documento) is not { } doc) return BaseResult<AvisoDto>.NaoEncontrado("Documento não encontrado.");
        await repositorio.DesmarcarAsync(contexto.Id, doc.Chave, cancelamento);
        return BaseResult<AvisoDto>.CreateSuccess(new(t.SalvoDesfeito, doc.Nome, Link: Documentos(doc.Chave)), t.SalvoDesfeito);
    }

    public async Task<BaseResult<AvisoDto>> Handle(AutorizarAgenteCommand q, CancellationToken cancelamento)
    {
        var t = regraDados.Textos;
        var erros = new Erros();
        (Guid Id, string Nome)? agente = null;
        if (RegrasUsuario.NormalizarLogin(q.CelularAgente) is not { } login || login.Contains('@', StringComparison.Ordinal))
            erros.Add("celularAgente", t.ErroCelular);
        else if ((agente = await autorizacoes.AgentePeloLoginAsync(login, cancelamento)) is null)
            erros.Add("celularAgente", t.ErroSemAgente);
        var partes = ServicoAutorizacaoDados.LerPartes(q.Partes);
        if (partes is null) erros.Add("partes", t.ErroPartes);
        if (erros.Algum || agente is not { } escolhido || partes is null) return erros.Falha<AvisoDto>();

        var hoje = relogio.Hoje;
        var validaAte = ServicoAutorizacaoDados.ValidaAte(hoje);
        long autorizacao;
        try
        {
            autorizacao = await autorizacoes.AutorizarAsync(contexto.Fazenda.UsuarioId, contexto.Id, escolhido.Id, partes, validaAte, q.Envio ?? Guid.NewGuid(),
                cancelamento);
        }
        catch (PostgresException e) when (e.SqlState == PostgresErrorCodes.CheckViolation)
        {
            // O agente perdeu o acesso entre digitar e gravar
            return Erros.Campo<AvisoDto>("celularAgente", t.ErroSemAgente);
        }
        var titulo = Frases.Preencher(t.Autorizado, ("nome", escolhido.Nome), ("data", Datas.PorExtenso(validaAte, hoje)));
        return BaseResult<AvisoDto>.CreateSuccess(new(titulo, Id: autorizacao.ToString(System.Globalization.CultureInfo.InvariantCulture), Link: NoBanco), titulo);
    }

    public async Task<BaseResult<AvisoDto>> Handle(TirarAutorizacaoCommand q, CancellationToken cancelamento)
    {
        var t = regraDados.Textos;
        if (await autorizacoes.ObterAsync(q.AutorizacaoId, cancelamento) is not { } a || a.FazendaId != contexto.Id)
            return BaseResult<AvisoDto>.NaoEncontrado("Autorização não encontrada.");
        if (!await autorizacoes.TirarDaFazendaAsync(a.Id, contexto.Id, usuario.Id, cancelamento))
            return BaseResult<AvisoDto>.CreateFailure(t.NaoTirado, TipoErro.Conflito);
        var titulo = Frases.Preencher(t.Tirado, ("nome", a.ProfissionalNome));
        return BaseResult<AvisoDto>.CreateSuccess(new(titulo, Link: NoBanco), titulo);
    }

    public async Task<BaseResult<AvisoDto>> Handle(TirarRelatorioCarCommand q, CancellationToken cancelamento)
    {
        var t = frases.CarNaFazenda;
        if (await envios.ObterAsync(q.EnvioId, cancelamento) is not { } envio || envio.FazendaId != contexto.Id || envio.Situacao != SituacaoEnvio.Aceito)
            return BaseResult<AvisoDto>.NaoEncontrado("Relatório do CAR não encontrado.");
        await envios.TirarDaFazendaAsync(envio.Id, contexto.Id, usuario.Id, cancelamento);
        return BaseResult<AvisoDto>.CreateSuccess(new(t.Tirado, Link: Documentos(IndiceDoCar)), t.Tirado);
    }

    /// <summary>Chave do "Recibo do CAR" na lista de documentos (credito.documentos no arquivo de frases).</summary>
    public const string IndiceDoCar = "car";
}

/// <summary>
/// As respostas pelo sino (porta dos POST de <c>Notificacoes/Car</c> e <c>Notificacoes/Dados</c>): aceitar o relatório do
/// CAR guardando numa fazenda da pessoa, ou recusar; aceitar o pedido de dados escolhendo a fazenda e as partes (por 90
/// dias), ou recusar. De outra pessoa: 404; já respondido (ou retirado) entre abrir e responder: 409.
/// </summary>
public sealed class RespostasDoSinoCommandHandlers(RepositorioEnvioCar envios, RepositorioAutorizacaoDados autorizacoes, RepositorioFazendas fazendas,
    ServicoAutorizacaoDados regraDados, Frases frases, IUsuarioAtual usuario, Relogio relogio) :
    IRequestHandler<AceitarRelatorioCarCommand, BaseResult<AvisoDto>>,
    IRequestHandler<RecusarRelatorioCarCommand, BaseResult<AvisoDto>>,
    IRequestHandler<AceitarPedidoDeDadosCommand, BaseResult<AvisoDto>>,
    IRequestHandler<RecusarPedidoDeDadosCommand, BaseResult<AvisoDto>>
{
    private static readonly LinkDoAvisoDto Sino = new("Notificações", "/notificacoes");

    private async Task<(EnvioCar? Envio, BaseResult<AvisoDto>? Falha)> EnvioAsync(long id, CancellationToken cancelamento)
    {
        if (await envios.ObterAsync(id, cancelamento) is not { } envio || envio.DestinatarioId != usuario.Id)
            return (null, BaseResult<AvisoDto>.NaoEncontrado("Relatório do CAR não encontrado."));
        if (envio.Situacao != SituacaoEnvio.Aguardando) return (null, BaseResult<AvisoDto>.CreateFailure(frases.CarNaFazenda.JaRespondido, TipoErro.Conflito));
        return (envio, null);
    }

    public async Task<BaseResult<AvisoDto>> Handle(AceitarRelatorioCarCommand q, CancellationToken cancelamento)
    {
        var t = frases.CarNaFazenda;
        var (envio, falha) = await EnvioAsync(q.EnvioId, cancelamento);
        if (envio is null) return falha!;
        var dele = await RelatorioCarParaResponderQueryHandler.FazendasAsync(envios, envio, usuario.Id, cancelamento);
        var escolhida = envio.FazendaId ?? q.FazendaId;
        if (escolhida is not { } fazendaId || dele.All(f => f.Id != fazendaId)) return Erros.Campo<AvisoDto>("fazendaId", t.ErroFazenda);
        if (!await envios.AceitarAsync(envio.Id, usuario.Id, fazendaId, cancelamento))
            return BaseResult<AvisoDto>.CreateFailure(t.JaRespondido, TipoErro.Conflito);
        var titulo = Frases.Preencher(t.Aceito, ("fazenda", dele.First(f => f.Id == fazendaId).Nome));
        return BaseResult<AvisoDto>.CreateSuccess(new(titulo, Link: new(t.DocumentoVer, $"/fazenda/{fazendaId}/credito/car/{envio.Id}")), titulo);
    }

    public async Task<BaseResult<AvisoDto>> Handle(RecusarRelatorioCarCommand q, CancellationToken cancelamento)
    {
        var t = frases.CarNaFazenda;
        var (envio, falha) = await EnvioAsync(q.EnvioId, cancelamento);
        if (envio is null) return falha!;
        if (!await envios.RecusarAsync(envio.Id, usuario.Id, cancelamento)) return BaseResult<AvisoDto>.CreateFailure(t.JaRespondido, TipoErro.Conflito);
        return BaseResult<AvisoDto>.CreateSuccess(new(t.Recusado, Link: Sino), t.Recusado);
    }

    private async Task<(AutorizacaoDados? Pedido, BaseResult<AvisoDto>? Falha)> PedidoAsync(long id, CancellationToken cancelamento)
    {
        if (await autorizacoes.ObterAsync(id, cancelamento) is not { } pedido || pedido.ProdutorId != usuario.Id)
            return (null, BaseResult<AvisoDto>.NaoEncontrado("Pedido não encontrado."));
        if (!pedido.Aguardando) return (null, BaseResult<AvisoDto>.CreateFailure(regraDados.Textos.JaRespondido, TipoErro.Conflito));
        return (pedido, null);
    }

    public async Task<BaseResult<AvisoDto>> Handle(AceitarPedidoDeDadosCommand q, CancellationToken cancelamento)
    {
        var t = regraDados.Textos;
        var (pedido, falha) = await PedidoAsync(q.PedidoId, cancelamento);
        if (pedido is null) return falha!;
        var dele = await PedidoDeDadosParaResponderQueryHandler.FazendasAsync(envios, fazendas, pedido, usuario.Id, cancelamento);
        var escolhida = pedido.FazendaId ?? q.FazendaId;
        var partes = ServicoAutorizacaoDados.LerPartes(q.Partes);
        var erros = new Erros()
            .Se(escolhida is not { } f || dele.All(x => x.Id != f), "fazendaId", t.ErroFazenda)
            .Se(partes is null, "partes", t.ErroPartes);
        if (erros.Algum || escolhida is not { } fazendaId || partes is null) return erros.Falha<AvisoDto>();

        var hoje = relogio.Hoje;
        var validaAte = ServicoAutorizacaoDados.ValidaAte(hoje);
        if (!await autorizacoes.AceitarAsync(pedido.Id, usuario.Id, fazendaId, partes, validaAte, cancelamento))
            return BaseResult<AvisoDto>.CreateFailure(t.JaRespondido, TipoErro.Conflito);
        var titulo = Frases.Preencher(t.Aceito, ("nome", pedido.ProfissionalNome), ("fazenda", dele.First(x => x.Id == fazendaId).Nome),
            ("data", Datas.PorExtenso(validaAte, hoje)));
        return BaseResult<AvisoDto>.CreateSuccess(new(titulo, Link: new(frases.Credito.PassosTitulo, $"/fazenda/{fazendaId}/credito/no-banco#dados")), titulo);
    }

    public async Task<BaseResult<AvisoDto>> Handle(RecusarPedidoDeDadosCommand q, CancellationToken cancelamento)
    {
        var t = regraDados.Textos;
        var (pedido, falha) = await PedidoAsync(q.PedidoId, cancelamento);
        if (pedido is null) return falha!;
        if (!await autorizacoes.RecusarAsync(pedido.Id, usuario.Id, cancelamento)) return BaseResult<AvisoDto>.CreateFailure(t.JaRespondido, TipoErro.Conflito);
        return BaseResult<AvisoDto>.CreateSuccess(new(t.Recusado, Link: Sino), t.Recusado);
    }
}
