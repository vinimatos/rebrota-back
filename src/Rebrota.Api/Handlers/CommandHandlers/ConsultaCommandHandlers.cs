using MediatR;
using Rebrota.Api.Application;
using Rebrota.Api.Application.Commands;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Application.Servicos;
using Rebrota.Api.Infrastructure;
using Rebrota.Api.Shared;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Api.Handlers.CommandHandlers;

/// <summary>
/// Consultar pelo número do CAR (porta do OnPost do <c>Consulta/Index</c>; a regra fica em <see cref="ConsultaPorCar"/>):
/// feita ou reaproveitada (a das últimas horas), com o link do relatório; número errado, limite por hora, não achado ou
/// SICAR fora do ar voltam no campo <c>numero</c>, como a tela mostrava.
/// </summary>
public sealed class ConsultarCarCommandHandler(ConsultaPorCar consulta, ServicoConsultaCar regras, IUsuarioAtual usuario, Relogio relogio)
    : IRequestHandler<ConsultarCarCommand, BaseResult<AvisoDto>>
{
    public async Task<BaseResult<AvisoDto>> Handle(ConsultarCarCommand request, CancellationToken cancellationToken)
    {
        var t = regras.Textos;
        var r = await consulta.ConsultarAsync(usuario.Id, request.Numero, request.DeNovo, relogio.Agora, cancellationToken);
        return r.Desfecho switch
        {
            DesfechoConsulta.Feita => Aviso(t.Feita, false, r.Id!.Value),
            DesfechoConsulta.Reaproveitada => Aviso(Frases.Preencher(t.Reaproveitada,
                ("quando", "em " + Formatos.Quando(r.Quando!.Value, relogio.Fuso, relogio.Hoje))), true, r.Id!.Value),
            _ => Erros.Campo<AvisoDto>("numero", r.Mensagem ?? t.ErroFormato),
        };

        BaseResult<AvisoDto> Aviso(string titulo, bool reaproveitada, Guid id) => BaseResult<AvisoDto>.CreateSuccess(
            new AvisoDto(titulo, JaRegistrado: reaproveitada, Id: id.ToString(), Link: new LinkDoAvisoDto(t.Titulo, $"/consulta/{id}")), titulo);
    }
}

/// <summary>
/// A consulta pela localização (porta dos POSTs do <c>Consulta/Local</c>, regra em <see cref="ConsultaPorLocal"/>): marcar o
/// ponto (grava sempre e busca o CAR; o mesmo <c>envio</c> de novo volta com <c>jaRegistrado</c>), buscar de novo e escolher
/// um dos CARs. O aviso leva ao relatório, quando a consulta saiu, ou ao ponto. Ponto de outra pessoa: 404 (o
/// administrador só vê).
/// </summary>
public sealed class ConsultaPeloLocalCommandHandlers(ConsultaPorLocal local, RepositorioConsultaLocal repositorio, ServicoConsultaLocal regras,
    IUsuarioAtual usuario, Relogio relogio) :
    IRequestHandler<MarcarPontoCommand, BaseResult<AvisoDto>>,
    IRequestHandler<BuscarPontoDeNovoCommand, BaseResult<AvisoDto>>,
    IRequestHandler<EscolherCarDoPontoCommand, BaseResult<AvisoDto>>
{
    public async Task<BaseResult<AvisoDto>> Handle(MarcarPontoCommand request, CancellationToken cancellationToken)
    {
        var (ponto, erros) = regras.Ler(request.Lat, request.Lon, request.Precisao, request.MarcadoEm, request.Nota, request.Envio, relogio.Agora);
        if (ponto is null) return new Erros().Juntar(erros).Falha<AvisoDto>();
        var r = await local.MarcarAsync(usuario.Id, ponto, relogio.Agora, cancellationToken);
        var t = regras.Textos;
        var titulo = !r.Novo ? t.AvisoRepetido : r.Situacao switch
        {
            SituacaoLocal.Consultado => t.AvisoConsultado,
            SituacaoLocal.Escolher => t.AvisoEscolher,
            SituacaoLocal.Nenhum => t.AvisoNenhum,
            _ => t.AvisoEsperando,
        };
        // A cor de cada desfecho: consultou em verde; mais de um CAR (escolher) e o ponto repetido em azul; o resto em amarelo
        var tipo = !r.Novo ? TipoDoAviso.Info : r.Situacao switch
        {
            SituacaoLocal.Consultado => TipoDoAviso.Sucesso,
            SituacaoLocal.Escolher => TipoDoAviso.Info,
            _ => TipoDoAviso.Aviso,
        };
        return Resposta(r, titulo, r.Novo && r.Situacao == SituacaoLocal.Esperando ? r.Motivo : null, tipo);
    }

    public async Task<BaseResult<AvisoDto>> Handle(BuscarPontoDeNovoCommand request, CancellationToken cancellationToken)
    {
        if (await DoUsuarioAsync(request.LocalId, cancellationToken) is not { } ponto) return NaoEncontrado();
        var r = await local.BuscarAsync(ponto, relogio.Agora, cancellationToken);
        var t = regras.Textos;
        // Escolher ou nenhum: azul (a tela já mostra o que fazer; o front não repete em aviso)
        return r.Situacao switch
        {
            SituacaoLocal.Consultado => Resposta(r, t.AvisoConsultado, null, TipoDoAviso.Sucesso),
            SituacaoLocal.Esperando => Resposta(r, t.AvisoEsperando, r.Motivo, TipoDoAviso.Aviso),
            _ => Resposta(r, regras.NomeSituacao(r.Situacao), null, TipoDoAviso.Info),
        };
    }

    public async Task<BaseResult<AvisoDto>> Handle(EscolherCarDoPontoCommand request, CancellationToken cancellationToken)
    {
        if (await DoUsuarioAsync(request.LocalId, cancellationToken) is not { } ponto) return NaoEncontrado();
        var t = regras.Textos;
        if (ponto.Situacao == SituacaoLocal.Consultado)
            return Resposta(new ResultadoLocal(ponto.Id, ponto.Situacao, ponto.ConsultaId, Novo: false), t.AvisoConsultado, null, TipoDoAviso.Info);
        if (await local.EscolherAsync(ponto, request.Codigo, relogio.Agora, cancellationToken) is not { } r)
            return Erros.Campo<AvisoDto>("codigo", t.ErroEscolha);
        return r.Situacao == SituacaoLocal.Consultado ? Resposta(r, t.AvisoConsultado, null, TipoDoAviso.Sucesso)
            : Resposta(r, t.AvisoEsperando, r.Motivo, TipoDoAviso.Aviso);
    }

    private async Task<ConsultaLocal?> DoUsuarioAsync(Guid id, CancellationToken cancelamento) =>
        await repositorio.ObterAsync(id, cancelamento) is { } p && p.UsuarioId == usuario.Id ? p : null;

    private static BaseResult<AvisoDto> NaoEncontrado() => BaseResult<AvisoDto>.NaoEncontrado("Ponto não encontrado.");

    private BaseResult<AvisoDto> Resposta(ResultadoLocal r, string titulo, string? detalhe, string tipo)
    {
        var consultou = r.Situacao == SituacaoLocal.Consultado && r.ConsultaId is not null;
        var link = consultou ? new LinkDoAvisoDto(regras.Textos.AvisoConsultado, $"/consulta/{r.ConsultaId}")
            : new LinkDoAvisoDto(regras.Textos.DetalheTitulo, PontoLink(r.LocalId));
        return BaseResult<AvisoDto>.CreateSuccess(new AvisoDto(titulo, detalhe, JaRegistrado: !r.Novo,
            Id: (consultou ? r.ConsultaId!.Value : r.LocalId).ToString(), Link: link) { Tipo = tipo }, titulo);
    }

    private static string PontoLink(Guid id) => $"/consulta/local/{id}";
}

/// <summary>
/// O que quem fez a consulta faz no relatório (porta dos POSTs do <c>Consulta/Relatorio</c>): enviar ao produtor (pelo
/// celular ou por uma fazenda da equipe), pedir para ver os dados (só o agente de crédito), anotar a visita (texto e foto,
/// com o <c>envio</c> do celular sem sinal) e retirar um envio. Envios e pedidos somados têm limite por hora. O banco
/// confere as regras de novo. Consulta de outra pessoa: 404 (o administrador abre, mas não age).
/// </summary>
public sealed class RelatorioDaConsultaCommandHandlers(RepositorioConsultaCar repositorio, RepositorioEnvioCar envios, RepositorioFazendas fazendas,
    RepositorioAutorizacaoDados autorizacoes, ServicoAutorizacaoDados regraDados, RepositorioNotasVisita notas, ServicoNotaVisita regrasNotas,
    ServicoConsultaCar regras, ConfiguracaoConsultaCar configuracao, IUsuarioAtual usuario, Relogio relogio) :
    IRequestHandler<EnviarRelatorioCommand, BaseResult<AvisoDto>>,
    IRequestHandler<PedirDadosCommand, BaseResult<AvisoDto>>,
    IRequestHandler<AnotarVisitaCommand, BaseResult<AvisoDto>>,
    IRequestHandler<RetirarEnvioCommand, BaseResult<AvisoDto>>
{
    private FrasesConsultaCar Textos => regras.Textos;

    public async Task<BaseResult<AvisoDto>> Handle(EnviarRelatorioCommand request, CancellationToken cancellationToken)
    {
        if (!await DeQuemConsultouAsync(request.ConsultaId, cancellationToken)) return NaoEncontrado();
        var campo = request.FazendaId is null ? "celular" : "fazendaId";
        if (await PassouDoLimiteAsync(cancellationToken)) return Erros.Campo<AvisoDto>(campo, Limite);
        var (destinatario, fazenda, erro) = await ParaQuemAsync(request.ConsultaId, request.Celular, request.FazendaId, cancellationToken);
        if (erro is not null) return Erros.Campo<AvisoDto>(campo, erro);

        var resultado = await envios.EnviarAsync(request.ConsultaId, usuario.Id, request.Envio ?? Guid.NewGuid(), destinatario, fazenda, cancellationToken);
        var jaEsta = resultado == ResultadoEnvioCar.JaEstaComEle;
        // Já estava com ele: amarelo, como no monólito (não o azul do reenvio)
        return Aviso(jaEsta ? Textos.JaEstaComEle : Textos.Enviado, jaEsta, request.ConsultaId, jaEsta ? TipoDoAviso.Aviso : null);
    }

    public async Task<BaseResult<AvisoDto>> Handle(PedirDadosCommand request, CancellationToken cancellationToken)
    {
        if (!usuario.AgenteDeCredito || !await DeQuemConsultouAsync(request.ConsultaId, cancellationToken)) return NaoEncontrado();
        var campo = request.FazendaId is null ? "celular" : "fazendaId";
        if (await PassouDoLimiteAsync(cancellationToken)) return Erros.Campo<AvisoDto>(campo, Limite);
        var (produtor, _, erro) = await ParaQuemAsync(request.ConsultaId, request.Celular, request.FazendaId, cancellationToken);
        if (erro is not null) return Erros.Campo<AvisoDto>(campo, erro);

        var td = regraDados.TextosDoAgente;
        ResultadoPedidoDados resultado;
        try
        {
            resultado = await autorizacoes.PedirAsync(usuario.Id, produtor, request.FazendaId, request.ConsultaId, request.Envio ?? Guid.NewGuid(),
                ServicoAutorizacaoDados.PartesPadrao, cancellationToken);
        }
        catch (Npgsql.PostgresException e) when (e.SqlState == Npgsql.PostgresErrorCodes.CheckViolation)
        {
            // O banco confere de novo (produtor ativo, dono da fazenda, agente na equipe): a mensagem vai no campo
            return Erros.Campo<AvisoDto>(campo, td.NaoPediu);
        }
        var jaPediu = resultado == ResultadoPedidoDados.JaPediu;
        return Aviso(jaPediu ? td.JaPediu : td.Pedido, jaPediu, request.ConsultaId, jaPediu ? TipoDoAviso.Aviso : null);
    }

    public async Task<BaseResult<AvisoDto>> Handle(AnotarVisitaCommand request, CancellationToken cancellationToken)
    {
        if (!await DeQuemConsultouAsync(request.ConsultaId, cancellationToken)) return NaoEncontrado();
        var tn = regrasNotas.Textos;
        var erros = new Erros();
        FotoRetorno? foto = null;
        if (request.Foto is { Tamanho: > 0 } f)
        {
            if (f.Tipo is null || !RepositorioRetornos.TiposDeFoto.Contains(f.Tipo)) erros.Add("foto", tn.ErroFotoTipo);
            else if (f.Tamanho > RepositorioRetornos.TamanhoMaximoFoto || f.Conteudo is null) erros.Add("foto", tn.ErroFotoGrande);
            else foto = new FotoRetorno(f.Tipo, f.Conteudo);
        }
        var (texto, errosTexto) = regrasNotas.Ler(request.Texto, request.Foto is { Tamanho: > 0 });
        erros.Juntar(errosTexto);
        if (erros.Algum) return erros.Falha<AvisoDto>();
        var gravou = await notas.GravarAsync(request.ConsultaId, usuario.Id, request.Envio ?? Guid.NewGuid(), texto, foto, cancellationToken);
        return Aviso(gravou is null ? tn.Repetida : tn.Salva, gravou is null, request.ConsultaId);
    }

    public async Task<BaseResult<AvisoDto>> Handle(RetirarEnvioCommand request, CancellationToken cancellationToken)
    {
        if (!await DeQuemConsultouAsync(request.ConsultaId, cancellationToken)
            || (await envios.DaConsultaAsync(request.ConsultaId, cancellationToken)).All(e => e.Id != request.EnvioId))
            return NaoEncontrado();
        return await envios.RetirarAsync(request.EnvioId, usuario.Id, cancellationToken)
            ? Aviso(Textos.Retirado, false, request.ConsultaId)
            : BaseResult<AvisoDto>.CreateFailure(Textos.NaoRetirado, TipoErro.Conflito);
    }

    private async Task<bool> DeQuemConsultouAsync(Guid consultaId, CancellationToken cancelamento) =>
        await repositorio.ObterAsync(consultaId, cancelamento) is { } c && c.UsuarioId == usuario.Id;

    /// <summary>Envios do relatório e pedidos para ver os dados, somados, na última hora (o limite por pessoa).</summary>
    private async Task<bool> PassouDoLimiteAsync(CancellationToken cancelamento) =>
        await autorizacoes.EnviosDesdeAsync(usuario.Id, relogio.Agora.AddHours(-1), cancelamento) >= configuracao.LimiteEnviosPorHora;

    private string Limite => Frases.Preencher(Textos.LimiteEnvios, ("limite", configuracao.LimiteEnviosPorHora));

    /// <summary>O produtor pelo celular (o login dele) ou o dono de uma fazenda em que quem consultou está na equipe.</summary>
    private async Task<(Guid Produtor, Guid? Fazenda, string? Erro)> ParaQuemAsync(Guid consultaId, string? celular, Guid? fazendaId,
        CancellationToken cancelamento)
    {
        if (fazendaId is { } escolhida)
        {
            var daEquipe = await envios.FazendasDaEquipeAsync(usuario.Id, consultaId, cancelamento);
            if (daEquipe.All(f => f.Id != escolhida) || (await fazendas.ObterAsync(escolhida, cancelamento))?.UsuarioId is not { } dono)
                return (Guid.Empty, null, Textos.ErroFazenda);
            return (dono, escolhida, null);
        }
        if (RegrasUsuario.NormalizarLogin(celular) is not { } login || login.Contains('@', StringComparison.Ordinal))
            return (Guid.Empty, null, Textos.ErroCelular);
        return await envios.ProdutorPeloLoginAsync(login, cancelamento) is { } produtor
            ? (produtor, null, null)
            : (Guid.Empty, null, Textos.ErroSemProdutor);
    }

    private static BaseResult<AvisoDto> NaoEncontrado() => BaseResult<AvisoDto>.NaoEncontrado("Consulta não encontrada.");

    private BaseResult<AvisoDto> Aviso(string titulo, bool jaRegistrado, Guid consultaId, string? tipo = null)
    {
        var aviso = new AvisoDto(titulo, JaRegistrado: jaRegistrado, Link: new LinkDoAvisoDto(Textos.Titulo, $"/consulta/{consultaId}"));
        return BaseResult<AvisoDto>.CreateSuccess(tipo is null ? aviso : aviso with { Tipo = tipo }, titulo);
    }
}

/// <summary>
/// O agente de crédito nas "Fazendas que autorizaram" (porta dos POSTs do <c>Consulta/Fazendas</c>): desistir de um pedido
/// ou autorização (não deu: 409) e pedir de novo pela mesma fazenda (renovação: vai para o dono e pede aceite novo; o
/// limite por hora é o mesmo dos envios). Só o agente; pedido de outro agente ou que não dá para renovar: 404.
/// </summary>
public sealed class AutorizacoesDoAgenteCommandHandlers(RepositorioAutorizacaoDados autorizacoes, ServicoAutorizacaoDados regra,
    ConfiguracaoConsultaCar configuracao, Frases frases, IUsuarioAtual usuario, Relogio relogio) :
    IRequestHandler<DesistirDaAutorizacaoCommand, BaseResult<AvisoDto>>,
    IRequestHandler<PedirDeNovoCommand, BaseResult<AvisoDto>>
{
    private const string Lista = "/consulta/fazendas";

    public async Task<BaseResult<AvisoDto>> Handle(DesistirDaAutorizacaoCommand request, CancellationToken cancellationToken)
    {
        if (!usuario.AgenteDeCredito) return NaoEncontrado();
        var td = regra.TextosDoAgente;
        return await autorizacoes.DesistirAsync(request.AutorizacaoId, usuario.Id, cancellationToken)
            ? Aviso(td.Desistido, false)
            : BaseResult<AvisoDto>.CreateFailure(td.NaoDesistido, TipoErro.Conflito);
    }

    public async Task<BaseResult<AvisoDto>> Handle(PedirDeNovoCommand request, CancellationToken cancellationToken)
    {
        if (!usuario.AgenteDeCredito || await autorizacoes.ObterAsync(request.AutorizacaoId, cancellationToken) is not { } a
            || a.ProfissionalId != usuario.Id || !ServicoAutorizacaoDados.PodePedirDeNovo(a, relogio.Hoje))
            return NaoEncontrado();
        var td = regra.TextosDoAgente;
        if (await autorizacoes.EnviosDesdeAsync(usuario.Id, relogio.Agora.AddHours(-1), cancellationToken) >= configuracao.LimiteEnviosPorHora)
            return BaseResult<AvisoDto>.CreateFailure(Frases.Preencher(frases.ConsultaCar.LimiteEnvios, ("limite", configuracao.LimiteEnviosPorHora)),
                TipoErro.Conflito);
        try
        {
            var resultado = await autorizacoes.PedirAsync(usuario.Id, a.ProdutorId, a.FazendaId, a.ConsultaId, request.Envio ?? Guid.NewGuid(),
                ServicoAutorizacaoDados.PartesPadrao, cancellationToken);
            var jaPediu = resultado == ResultadoPedidoDados.JaPediu;
            return Aviso(jaPediu ? td.JaPediu : td.Pedido, jaPediu, jaPediu ? TipoDoAviso.Aviso : null);
        }
        catch (Npgsql.PostgresException erro) when (erro.SqlState == Npgsql.PostgresErrorCodes.CheckViolation)
        {
            // O produtor saiu do sistema ou deixou de ser o dono: o banco recusa e a frase explica
            return BaseResult<AvisoDto>.CreateFailure(td.NaoPediu, TipoErro.Conflito);
        }
    }

    private static BaseResult<AvisoDto> NaoEncontrado() => BaseResult<AvisoDto>.NaoEncontrado("Autorização não encontrada.");

    private BaseResult<AvisoDto> Aviso(string titulo, bool jaRegistrado, string? tipo = null)
    {
        var aviso = new AvisoDto(titulo, JaRegistrado: jaRegistrado, Link: new LinkDoAvisoDto(regra.TextosDoAgente.VerTodos, Lista));
        return BaseResult<AvisoDto>.CreateSuccess(tipo is null ? aviso : aviso with { Tipo = tipo }, titulo);
    }
}
