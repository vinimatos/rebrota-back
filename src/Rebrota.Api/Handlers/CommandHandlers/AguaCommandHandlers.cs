using MediatR;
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

/// <summary>As gravações da tela Água (porta dos <c>OnPost*</c> do <c>Fazenda/Agua</c>).</summary>
public sealed class AguaCommandHandlers(ContextoDaFazenda contexto, ItensDaFazenda itens, RepositorioAgua agua, RepositorioLotacao lotacao,
    IUsuarioAtual usuario, Relogio relogio, Frases frases) :
    IRequestHandler<MarcarAguaSalobraCommand, BaseResult<AvisoDto>>,
    IRequestHandler<TirarRepresaCommand, BaseResult<AvisoDto>>,
    IRequestHandler<VoltarRepresaCommand, BaseResult<AvisoDto>>,
    IRequestHandler<ProfundidadeRepresaCommand, BaseResult<AvisoDto>>,
    IRequestHandler<LotesDaRepresaCommand, BaseResult<AvisoDto>>,
    IRequestHandler<NivelRepresaCommand, BaseResult<AvisoDto>>,
    IRequestHandler<CobertaRepresaCommand, BaseResult<AvisoDto>>,
    IRequestHandler<TamanhoRepresaCommand, BaseResult<AvisoDto>>
{
    private static BaseResult<AvisoDto> Ok(string titulo, string? detalhe = null) => BaseResult<AvisoDto>.CreateSuccess(new(titulo, detalhe), titulo);
    private static BaseResult<AvisoDto> NaoEncontrada() => BaseResult<AvisoDto>.NaoEncontrado("Represa não encontrada.");

    public async Task<BaseResult<AvisoDto>> Handle(MarcarAguaSalobraCommand request, CancellationToken cancelamento)
    {
        await lotacao.MarcarAguaSalobraAsync(contexto.Id, request.Salobra, cancelamento);
        return Ok(request.Salobra ? frases.SugestoesSeca.SalobraMarcada : frases.SugestoesSeca.SalobraDesmarcada);
    }

    public async Task<BaseResult<AvisoDto>> Handle(TirarRepresaCommand request, CancellationToken cancelamento)
    {
        if (await itens.RepresaAsync(request.RepresaId, cancelamento) is not { } represa
            || !await agua.TirarDaListaAsync(contexto.Id, represa.Id, usuario.Id, cancelamento))
            return NaoEncontrada();
        return Ok(Frases.Preencher(frases.Represas.Tirada, ("nome", represa.Nome)), frases.Represas.TiradaResto);
    }

    public async Task<BaseResult<AvisoDto>> Handle(VoltarRepresaCommand request, CancellationToken cancelamento)
    {
        if (await itens.AreaMesmoInativaAsync(request.RepresaId, cancelamento) is not { Tipo: TipoArea.Represa } represa
            || !await agua.VoltarParaListaAsync(contexto.Id, represa.Id, cancelamento))
            return NaoEncontrada();
        return Ok(Frases.Preencher(frases.Represas.Voltou, ("nome", represa.Nome)), frases.Represas.VoltouResto);
    }

    public async Task<BaseResult<AvisoDto>> Handle(ProfundidadeRepresaCommand request, CancellationToken cancelamento)
    {
        if (await itens.RepresaAsync(request.RepresaId, cancelamento) is not { } represa) return NaoEncontrada();
        if (Numeros.Ler(request.Profundidade) is not { } m || m < CadastroDeRepresa.ProfundidadeMinimaM || m > CadastroDeRepresa.ProfundidadeMaximaM)
            return Erros.Campo<AvisoDto>("profundidade", "Informe os metros no meio da represa cheia, de 0,3 a 30 (ex.: 2,5).");
        await agua.DefinirProfundidadeAsync(represa.Id, Math.Round(m, 1), cancelamento);
        return Ok("Profundidade salva.", $"{represa.Nome}: {Numeros.UmaCasa(Math.Round(m, 1))} m no meio quando cheia.");
    }

    public async Task<BaseResult<AvisoDto>> Handle(LotesDaRepresaCommand request, CancellationToken cancelamento)
    {
        if (await itens.RepresaAsync(request.RepresaId, cancelamento) is not { } represa) return NaoEncontrada();
        foreach (var lote in request.Lotes.Distinct())
            if (await itens.LoteAsync(lote, cancelamento) is null) return BaseResult<AvisoDto>.NaoEncontrado("Lote não encontrado.");
        await agua.DefinirLotesAsync(contexto.Id, represa.Id, [.. request.Lotes.Distinct()], cancelamento);
        return Ok("Lotes salvos.", request.Lotes.Count == 0 ? $"Nenhum lote bebe em {represa.Nome}." : $"A conta de {represa.Nome} já usa esses lotes.");
    }

    public async Task<BaseResult<AvisoDto>> Handle(NivelRepresaCommand request, CancellationToken cancelamento)
    {
        if (await itens.RepresaAsync(request.RepresaId, cancelamento) is not { } represa) return NaoEncontrada();
        if (request.Nivel is not { } pct || ServicoManutencao.Niveis.All(n => n.Pct != pct))
            return Erros.Campo<AvisoDto>("nivel", "Escolha como está a água.");
        if (!await agua.InformarNivelAsync(contexto.Id, represa.Id, pct, relogio.Hoje, usuario.Id, request.Envio, cancelamento))
            return BaseResult<AvisoDto>.CreateSuccess(new(frases.SemSinal.JaRegistrado, JaRegistrado: true), frases.SemSinal.JaRegistrado);
        return Ok("Nível salvo.", $"{represa.Nome}: {ServicoManutencao.NomeDoNivel(pct).ToLowerInvariant()}. A conta já usa o que você informou.");
    }

    public async Task<BaseResult<AvisoDto>> Handle(CobertaRepresaCommand request, CancellationToken cancelamento)
    {
        if (await itens.RepresaAsync(request.RepresaId, cancelamento) is not { Informada: false } represa) return NaoEncontrada();
        await agua.MarcarCobertaAsync(represa.Id, request.Coberta, cancelamento);
        return request.Coberta
            ? Ok($"{represa.Nome} marcada como coberta de plantas.", "Agora diga como está a água hoje: a conta usa o que você informa, e não a foto.")
            : Ok($"{represa.Nome} sem plantas por cima.", "A conta volta a usar as fotos do satélite.");
    }

    public async Task<BaseResult<AvisoDto>> Handle(TamanhoRepresaCommand request, CancellationToken cancelamento)
    {
        if (await itens.RepresaAsync(request.RepresaId, cancelamento) is not { Informada: true } represa) return NaoEncontrada();
        var (cheiaM2, erro) = CadastroDeRepresa.LerTamanho(request.Tamanho);
        if (erro is not null) return Erros.Campo<AvisoDto>("tamanho", erro);
        await agua.DefinirTamanhoAsync(represa.Id, cheiaM2, cancelamento);
        return Ok("Tamanho salvo.", cheiaM2 is { } m2
            ? $"{represa.Nome}: {Formatos.Tarefas(m2 / Tarefas.MetrosQuadrados)} de água quando cheia."
            : $"{represa.Nome} ficou sem tamanho: o cartão mostra só o nível.");
    }
}

/// <summary>
/// Cadastrar a represa que o satélite não vê (porta do <c>Fazenda/NovaRepresa</c>). O ponto é pedido: sem ele, só com
/// <c>semPonto</c>, e a marca fica no meio do pasto. O código do envio vira o id da represa: o reenvio não cadastra duas vezes.
/// </summary>
public sealed class CadastrarRepresaCommandHandler(ContextoDaFazenda contexto, RepositorioAreas areas, RepositorioAgua agua, IUsuarioAtual usuario,
    Relogio relogio, Frases frases) : IRequestHandler<CadastrarRepresaCommand, BaseResult<AvisoDto>>
{
    public async Task<BaseResult<AvisoDto>> Handle(CadastrarRepresaCommand request, CancellationToken cancelamento)
    {
        var id = contexto.Id;
        var envio = request.Envio ?? Guid.NewGuid();
        // Reenvio do celular: a represa deste envio já foi cadastrada
        if (await areas.ObterAsync(envio, cancelamento) is { } jaFeita)
            return jaFeita.FazendaId == id
                ? BaseResult<AvisoDto>.CreateSuccess(new(frases.SemSinal.JaRegistrado, JaRegistrado: true, Id: envio.ToString()), frases.SemSinal.JaRegistrado)
                : BaseResult<AvisoDto>.CreateFailure("Este envio já foi usado.", TipoErro.Conflito);
        var pastos = await NovaRepresaQueryHandler.PastosAsync(areas, id, cancelamento);
        var nomeEmUso = !string.IsNullOrWhiteSpace(request.Nome) && await areas.NomeEmUsoAsync(id, request.Nome, Guid.Empty, cancelamento);
        var (represa, erros) = CadastroDeRepresa.Conferir(request.Nome, request.Pasto, [.. pastos.Select(p => p.Id)], request.Tamanho,
            request.Profundidade, request.Nivel, nomeEmUso, request.Latitude, request.Longitude, request.SemPonto);
        if (represa is null) return new Erros().Juntar(erros).Falha<AvisoDto>();
        // O ponto tem de cair no pasto escolhido: se caiu em outro, diz qual
        if (represa.Ponto is { } ponto && await agua.PastoDoPontoAsync(id, ponto, cancelamento) is var noPasto && noPasto?.Id != represa.PastoId)
            return Erros.Campo<AvisoDto>("ponto", noPasto is { } outro
                ? Frases.Preencher(frases.Represas.PontoEmOutroPasto, ("pasto", outro.Nome))
                : frases.Represas.PontoForaDosPastos);

        await agua.CadastrarAsync(id, envio, represa.Nome, represa.PastoId, represa.CheiaM2, represa.ProfundidadeM, represa.NivelPct,
            relogio.Hoje, usuario.Id, represa.Ponto, cancelamento);
        var pasto = pastos.First(p => p.Id == represa.PastoId).Nome;
        var titulo = Frases.Preencher(frases.Represas.Cadastrada, ("nome", represa.Nome), ("pasto", pasto));
        return BaseResult<AvisoDto>.CreateSuccess(new(titulo, Destaque: frases.Represas.CadastradaTitulo,
            RestoOpcional: represa.NivelPct is null || represa.CheiaM2 is null || represa.ProfundidadeM is null, Id: envio.ToString()), titulo);
    }
}

/// <summary>"Marcar no mapa" da represa cadastrada pelo produtor (porta do <c>Fazenda/MarcarRepresa</c>).</summary>
public sealed class MarcarRepresaCommandHandler(ContextoDaFazenda contexto, RepositorioAgua agua, Frases frases)
    : IRequestHandler<MarcarRepresaCommand, BaseResult<AvisoDto>>
{
    public async Task<BaseResult<AvisoDto>> Handle(MarcarRepresaCommand request, CancellationToken cancelamento)
    {
        if (await agua.RepresaInformadaAsync(contexto.Id, request.RepresaId, cancelamento) is not { } informada)
            return BaseResult<AvisoDto>.NaoEncontrado("Represa não encontrada.");
        var (ponto, erro) = CadastroDeRepresa.LerPonto(request.Latitude, request.Longitude);
        if (erro is not null || ponto is null) return Erros.Campo<AvisoDto>("ponto", erro ?? frases.Represas.SemPonto);
        if (await agua.MarcarPontoAsync(contexto.Id, request.RepresaId, ponto.Value, cancelamento) is not { } pasto)
            return Erros.Campo<AvisoDto>("ponto", frases.Represas.PontoForaDosPastos);
        var titulo = Frases.Preencher(frases.Represas.PontoSalvo, ("nome", informada.Nome), ("pasto", pasto));
        return BaseResult<AvisoDto>.CreateSuccess(new(titulo), titulo);
    }
}

/// <summary>Qualidade da água: o que o laboratório mediu e concluiu, guardado como veio no laudo (porta do <c>Fazenda/QualidadeAgua</c>).</summary>
public sealed class QualidadeAguaCommandHandlers(ContextoDaFazenda contexto, RepositorioVendaEComida analises, RepositorioAreas areas,
    RepositorioManutencao manutencao, RepositorioQualidadeAgua qualidade, IUsuarioAtual usuario, Relogio relogio, Frases frases) :
    IRequestHandler<RegistrarAnaliseAguaCommand, BaseResult<AvisoDto>>,
    IRequestHandler<ExcluirAnaliseAguaCommand, BaseResult<AvisoDto>>,
    IRequestHandler<SalvarFichaFonteCommand, BaseResult<AvisoDto>>,
    IRequestHandler<RegistrarMedidaSalCommand, BaseResult<AvisoDto>>,
    IRequestHandler<ExcluirMedidaSalCommand, BaseResult<AvisoDto>>
{
    /// <summary>A ficha lançada sem sinal pode chegar dias depois; mais antiga que isto é engano na data.</summary>
    private const int DiasParaTras = 60;

    public async Task<BaseResult<AvisoDto>> Handle(SalvarFichaFonteCommand request, CancellationToken cancelamento)
    {
        var hoje = relogio.Hoje;
        var data = request.Data ?? hoje;
        var fonte = await FonteAsync(request.Fonte, cancelamento);
        var erros = new Erros()
            .Se(fonte is null, "fonte", "Escolha de qual água é a ficha.")
            .Se(data > hoje || data < hoje.AddDays(-DiasParaTras), "data", "Informe o dia em que viu a água (até hoje).");
        if (erros.Algum) return erros.Falha<AvisoDto>();
        var f = frases.QualidadeAgua;
        var represa = fonte!.Value.Represa is not null;
        var (ficha, errosFicha) = RegraQualidadeAgua.Ler(data, request.Respostas, represa, f);
        foreach (var (chave, mensagem) in errosFicha) erros.Add(chave == "respostas" ? chave : $"respostas.{chave}", mensagem);
        if (erros.Algum) return erros.Falha<AvisoDto>();
        await qualidade.SalvarFichaAsync(contexto.Id, fonte.Value.Represa, fonte.Value.Estrutura, ficha!, usuario.Id, cancelamento);
        var avisos = RegraQualidadeAgua.Avisos(ficha!, represa, f.Avisos).Count;
        var titulo = avisos switch
        {
            0 => f.FichaGuardada,
            1 => f.FichaGuardadaUmAviso,
            _ => Frases.Preencher(f.FichaGuardadaAvisos, ("n", avisos)),
        };
        return BaseResult<AvisoDto>.CreateSuccess(new(titulo), titulo);
    }

    public async Task<BaseResult<AvisoDto>> Handle(RegistrarMedidaSalCommand request, CancellationToken cancelamento)
    {
        var hoje = relogio.Hoje;
        var fonte = await FonteAsync(request.Fonte, cancelamento);
        var valor = Numeros.Ler(request.Valor);
        var unidade = ValoresBanco.TentarDoBanco<UnidadeSal>(request.Unidade, out var u) ? u : (UnidadeSal?)null;
        var limite = unidade switch { UnidadeSal.UsCm => 120000m, UnidadeSal.MsCm => 120m, _ => 80000m };
        var erros = new Erros()
            .Se(fonte is null, "fonte", "Escolha de qual água é a medida.")
            .Se(request.Data is null || request.Data > hoje || request.Data < hoje.AddDays(-DiasParaTras), "data", "Informe o dia da medida (até hoje).")
            .Se(unidade is null, "unidade", "Escolha a unidade que aparece no medidor.")
            .Se(valor is null or < 0, "valor", "Informe o número que aparece no medidor.")
            .Se(valor > limite, "valor", "Número alto demais para água: confira a leitura e a unidade.");
        if (erros.Algum) return erros.Falha<AvisoDto>();
        var lida = fonte!.Value;
        if (!await qualidade.RegistrarMedidaAsync(contexto.Id, lida.Represa, lida.Estrutura, request.Data!.Value, Math.Round(valor!.Value, 2),
                unidade!.Value, usuario.Id, request.Envio, cancelamento))
            return BaseResult<AvisoDto>.CreateSuccess(new(frases.SemSinal.JaRegistrado, JaRegistrado: true), frases.SemSinal.JaRegistrado);
        var f = frases.QualidadeAgua;
        var faixa = RegraQualidadeAgua.Faixa(valor.Value, unidade.Value);
        var titulo = $"{f.SalGuardada} {f.Faixas.Da(faixa)}.";
        return BaseResult<AvisoDto>.CreateSuccess(new(titulo, RegraQualidadeAgua.Texto(faixa, unidade.Value, f), Destaque: f.Faixas.Da(faixa)), titulo);
    }

    public async Task<BaseResult<AvisoDto>> Handle(ExcluirMedidaSalCommand request, CancellationToken cancelamento) =>
        await qualidade.ExcluirMedidaAsync(contexto.Id, request.MedidaId, usuario.Id, cancelamento)
            ? BaseResult<AvisoDto>.CreateSuccess(new(frases.QualidadeAgua.SalExcluida), frases.QualidadeAgua.SalExcluida)
            : BaseResult<AvisoDto>.NaoEncontrado("Medida não encontrada.");

    /// <summary>A fonte escolhida, se é desta fazenda (represa ativa ou fonte da manutenção); nula: não é.</summary>
    private async Task<FonteDoLote?> FonteAsync(string? valor, CancellationToken cancelamento)
    {
        if (string.IsNullOrEmpty(valor)) return null;
        var fontes = await QualidadeAguaQueryHandler.FontesAsync(areas, manutencao, contexto.Id, cancelamento);
        return fontes.Any(f => f.Valor == valor) ? FonteDoLote.Ler(valor) : null;
    }

    public async Task<BaseResult<AvisoDto>> Handle(RegistrarAnaliseAguaCommand request, CancellationToken cancelamento)
    {
        var hoje = relogio.Hoje;
        var fontes = await QualidadeAguaQueryHandler.FontesAsync(areas, manutencao, contexto.Id, cancelamento);
        var (ph, solidos) = (Numeros.Ler(request.Ph), Numeros.Ler(request.Solidos));
        var erros = new Erros()
            .Se(fontes.All(f => f.Valor != request.Fonte), "fonte", "Escolha de qual água é a análise.")
            .Se(request.Data is null || request.Data > hoje, "data", "Informe o dia da coleta (até hoje).")
            .Se(!string.IsNullOrWhiteSpace(request.Ph) && ph is null or < 0 or > 14, "ph", "O pH vai de 0 a 14, como está no laudo.")
            .Se(!string.IsNullOrWhiteSpace(request.Solidos) && solidos is null or < 0, "solidos", "Informe como está no laudo, em mg por litro.")
            .Se(request.Conclusao is null, "conclusao", "Escolha o que o laudo concluiu (ou \"sem conclusão\").")
            .Se(request.Salinidade?.Trim().Length > 40, "salinidade", "Use até 40 letras.")
            .Se(request.Laboratorio?.Trim().Length > 80, "laboratorio", "Use até 80 letras.")
            .Se(request.Observacao?.Length > 500, "observacao", "Use até 500 letras.");
        if (erros.Algum) return erros.Falha<AvisoDto>();
        var fonte = request.Fonte!;
        Guid? area = fonte.StartsWith("r:", StringComparison.Ordinal) ? Guid.Parse(fonte[2..]) : null;
        long? estrutura = fonte.StartsWith("e:", StringComparison.Ordinal) ? long.Parse(fonte[2..], System.Globalization.CultureInfo.InvariantCulture) : null;
        if (!await analises.RegistrarAnaliseAsync(contexto.Id, area, estrutura, request.Data!.Value, request.Laboratorio, request.Salinidade, ph, solidos,
                request.Conclusao!.Value, request.Observacao, usuario.Id, request.Envio, cancelamento))
            return BaseResult<AvisoDto>.CreateSuccess(new(frases.SemSinal.JaRegistrado, JaRegistrado: true), frases.SemSinal.JaRegistrado);
        return BaseResult<AvisoDto>.CreateSuccess(new("Análise guardada.", Destaque: "Análise guardada"), "Análise guardada.");
    }

    public async Task<BaseResult<AvisoDto>> Handle(ExcluirAnaliseAguaCommand request, CancellationToken cancelamento) =>
        await analises.ExcluirAnaliseAsync(contexto.Id, request.AnaliseId, usuario.Id, cancelamento)
            ? BaseResult<AvisoDto>.CreateSuccess(new("Análise excluída."), "Análise excluída.")
            : BaseResult<AvisoDto>.NaoEncontrado("Análise não encontrada.");
}
