using MediatR;
using Rebrota.Api.Application;
using Rebrota.Api.Application.Authorization;
using Rebrota.Api.Application.Commands;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Handlers.QueryHandlers;
using Rebrota.Api.Infrastructure;
using Rebrota.Api.Shared;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Api.Handlers.CommandHandlers;

/// <summary>A foto opcional de um formulário: arquivo que não é foto ou grande demais vira erro no campo <c>foto</c>.</summary>
public static class FotosEnviadas
{
    public static FotoRetorno? Ler(FotoEnviada? foto, Erros erros)
    {
        if (foto is not { Tamanho: > 0 }) return null;
        if (foto.Tipo is null || !RepositorioRetornos.TiposDeFoto.Contains(foto.Tipo))
            erros.Add("foto", "Esse arquivo não é uma foto. Escolha uma foto da câmera ou da galeria.");
        else if (foto.Tamanho > RepositorioRetornos.TamanhoMaximoFoto || foto.Conteudo is null)
            erros.Add("foto", "A foto é grande demais. Tire outra ou escolha uma menor.");
        else return new FotoRetorno(foto.Tipo, foto.Conteudo);
        return null;
    }
}

/// <summary>
/// As três respostas da medida do capim (a escala única das duas telas), como o banco grava ("rente_ao_chao", "metade",
/// "seco"). Faltando alguma, o erro vai no campo.
/// </summary>
public static class RespostasDoCapim
{
    public static (AlturaCapim Altura, CoberturaDoChao Cobertura, EstadoDoCapim Estado)? Ler(string? altura, string? cobertura, string? estado,
        FrasesCapim t, Erros erros)
    {
        // A fila do celular pode ter medidas feitas na tela antiga do pasto, com o nome da altura ("Joelho")
        if (altura is "Canela" or "Joelho" or "Cintura") altura = altura.ToLowerInvariant();
        var alturaOk = ValoresBanco.TentarDoBanco(altura, out AlturaCapim a);
        var coberturaOk = ValoresBanco.TentarDoBanco(cobertura, out CoberturaDoChao c);
        var estadoOk = ValoresBanco.TentarDoBanco(estado, out EstadoDoCapim e);
        erros.Se(!alturaOk, "altura", t.ErroAltura).Se(!coberturaOk, "cobertura", t.ErroCobertura).Se(!estadoOk, "estado", t.ErroEstado);
        return alturaOk && coberturaOk && estadoOk ? (a, c, e) : null;
    }
}

/// <summary>
/// "Altura do capim" (porta dos POST de <c>Area/Capim</c>): a medida da altura, o corte de 1 m² (com o peso seco
/// opcional) e o "Usar como medida do pasto". Pasto ou piquete; quem vê o gado.
/// </summary>
public sealed class CapimCommandHandlers(ContextoDaFazenda contexto, ItensDaFazenda itens, RepositorioCapim capim, RepositorioHoraDeMudar mudanca,
    RepositorioLotacao lotacao, ServicoCapim regraCapim, Frases frases, IUsuarioAtual usuario, Relogio relogio, RepositorioParametrosPasto parametros) :
    IRequestHandler<RegistrarMedidaCapimCommand, BaseResult<AvisoDto>>,
    IRequestHandler<RegistrarCorteCapimCommand, BaseResult<AvisoDto>>,
    IRequestHandler<UsarCorteCommand, BaseResult<AvisoDto>>
{
    private async Task<Area?> PastoAsync(Guid areaId, CancellationToken cancelamento) =>
        await itens.AreaAsync(areaId, cancelamento) is { Tipo: TipoArea.Pasto or TipoArea.Piquete } area ? area : null;

    public async Task<BaseResult<AvisoDto>> Handle(RegistrarMedidaCapimCommand request, CancellationToken cancelamento)
    {
        if (await PastoAsync(request.AreaId, cancelamento) is not { } area) return BaseResult<AvisoDto>.NaoEncontrado("Pasto não encontrado.");
        var hoje = relogio.Hoje;
        var erros = new Erros();
        var foto = FotosEnviadas.Ler(request.Foto, erros);
        erros.Se(request.Data is null, "data", "Informe o dia da medida.")
            .Se(request.Data > hoje, "data", "A medida não pode ser depois de hoje.");
        var respostas = RespostasDoCapim.Ler(request.Altura, request.Cobertura, request.Estado, frases.Capim, erros);
        if (erros.Algum || respostas is not var (altura, cobertura, estado)) return erros.Falha<AvisoDto>();
        // A mesma medida vale para a lotação (a conta de quanto gado a comida aguenta)
        var lotes = await mudanca.LotesNoPastoAsync(area.Id, cancelamento);
        var gravou = await capim.RegistrarMedidaDoCapimAsync(contexto.Id, area.Id, request.Data!.Value, altura, cobertura, estado,
            ServicoCapimPelaAltura.Estimar(altura, cobertura, await parametros.ParametrosAsync(cancelamento)), lotes.Count > 0 ? lotes[0].Id : null,
            foto, null, usuario.Id, request.Envio, cancelamento);
        return gravou is null ? JaRegistrado() : Salvo(frases.Capim.Salvo, gravou);
    }

    public async Task<BaseResult<AvisoDto>> Handle(RegistrarCorteCapimCommand request, CancellationToken cancelamento)
    {
        if (await PastoAsync(request.AreaId, cancelamento) is not { } area) return BaseResult<AvisoDto>.NaoEncontrado("Pasto não encontrado.");
        var erros = new Erros();
        var foto = FotosEnviadas.Ler(request.Foto, erros);
        var peso = Numeros.Ler(request.Peso);
        var errosCorte = ServicoCapim.ValidarCorte(peso, request.Data, request.Observacao, relogio.Hoje);
        erros.Juntar(errosCorte);
        var (pesoSeco, errosSeco) = regraCapim.LerPesoSeco(errosCorte.ContainsKey("Peso") ? null : Math.Round(peso!.Value, 3), request.SecoM2,
            request.AmostraVerde, request.AmostraSeca);
        erros.Juntar(errosSeco);
        if (erros.Algum) return erros.Falha<AvisoDto>();
        var gravou = await capim.RegistrarCorteAsync(area.Id, request.Data!.Value, Math.Round(peso!.Value, 3), request.Observacao, foto, usuario.Id,
            request.Envio, pesoSeco.Informado ? pesoSeco : null, cancelamento);
        // Com o peso seco, a tela volta para o resultado (#capim-seco), que a pessoa confirma ou não
        return gravou is null ? JaRegistrado() : Salvo(pesoSeco.Informado ? frases.Capim.CorteSalvoSeco : frases.Capim.CorteSalvo, gravou);
    }

    /// <summary>
    /// A pessoa confirmou: o capim seco pelos cortes do dia vira a medida do pasto (origem "corte"). A conta é refeita aqui
    /// com os cortes gravados; não grava se já é a medida ou se a medida é mais nova.
    /// </summary>
    public async Task<BaseResult<AvisoDto>> Handle(UsarCorteCommand request, CancellationToken cancelamento)
    {
        if (await PastoAsync(request.AreaId, cancelamento) is not { } area) return BaseResult<AvisoDto>.NaoEncontrado("Pasto não encontrado.");
        var hoje = relogio.Hoje;
        var textos = frases.Capim;
        var seco = ServicoCapim.SecoDoCorte(await capim.CortesAsync(area.Id, 500, cancelamento), hoje, request.Dia);
        var emUso = await lotacao.UltimaMedidaAsync(area.Id, cancelamento);
        if (seco is null) return BaseResult<AvisoDto>.CreateFailure(textos.SecoMudou, TipoErro.Conflito);
        if (!regraCapim.Quadro(seco, emUso?.EmUso, hoje).PodeUsar
            || !await lotacao.RegistrarMedidaDoCorteAsync(contexto.Id, area.Id, seco.Data, seco.KgPorTarefa, seco.Cortes, usuario.Id, request.Envio,
                cancelamento))
            return BaseResult<AvisoDto>.CreateSuccess(new(textos.SecoJaUsado, JaRegistrado: true), textos.SecoJaUsado);
        return BaseResult<AvisoDto>.CreateSuccess(new(textos.SecoUsado, Destaque: textos.SecoUsado), textos.SecoUsado);
    }

    private BaseResult<AvisoDto> JaRegistrado() =>
        BaseResult<AvisoDto>.CreateSuccess(new(frases.SemSinal.JaRegistrado, JaRegistrado: true), frases.SemSinal.JaRegistrado);

    private static BaseResult<AvisoDto> Salvo(string texto, long? id) => BaseResult<AvisoDto>.CreateSuccess(new(texto, Id: id?.ToString(System.Globalization.CultureInfo.InvariantCulture)), texto);
}

/// <summary>
/// "Pasto vedado" (porta dos POST de <c>Area/Vedacao</c>): vedar, liberar e "lançado por engano". Pasto, piquete e
/// caatinga; quem vê o gado. Lote que entra no pasto libera a vedação sozinho (gatilho no banco).
/// </summary>
public sealed class VedacaoCommandHandlers(ContextoDaFazenda contexto, ItensDaFazenda itens, RepositorioVedacao vedacoes,
    RepositorioHoraDeMudar mudanca, ServicoVedacao regra, Frases frases, IUsuarioAtual usuario, Relogio relogio) :
    IRequestHandler<VedarCommand, BaseResult<AvisoDto>>,
    IRequestHandler<LiberarVedacaoCommand, BaseResult<AvisoDto>>,
    IRequestHandler<CancelarVedacaoCommand, BaseResult<AvisoDto>>
{
    private async Task<Area?> AreaAsync(Guid areaId, CancellationToken cancelamento) =>
        await itens.AreaAsync(areaId, cancelamento) is { Tipo: TipoArea.Pasto or TipoArea.Piquete or TipoArea.Caatinga } area ? area : null;

    public async Task<BaseResult<AvisoDto>> Handle(VedarCommand request, CancellationToken cancelamento)
    {
        if (await AreaAsync(request.AreaId, cancelamento) is not { } area) return BaseResult<AvisoDto>.NaoEncontrado("Área não encontrada.");
        var aberta = (await vedacoes.DaAreaAsync(area.Id, 1, cancelamento)).Any(v => v.Aberta);
        var comLote = (await mudanca.LotesNoPastoAsync(area.Id, cancelamento)).Count > 0;
        var erros = regra.Validar(request.Desde, request.Dias, aberta, comLote, relogio.Hoje, out var dias);
        if (erros.Count > 0) return new Erros().Juntar(erros).Falha<AvisoDto>();
        var gravou = await vedacoes.VedarAsync(contexto.Id, area.Id, request.Desde!.Value, dias, usuario.Id, request.Envio, cancelamento);
        if (gravou is null)
            return BaseResult<AvisoDto>.CreateSuccess(new(frases.SemSinal.JaRegistrado, JaRegistrado: true), frases.SemSinal.JaRegistrado);
        return BaseResult<AvisoDto>.CreateSuccess(new(frases.Vedacao.Salvo, Id: gravou.Value.ToString(System.Globalization.CultureInfo.InvariantCulture)), frases.Vedacao.Salvo);
    }

    public async Task<BaseResult<AvisoDto>> Handle(LiberarVedacaoCommand request, CancellationToken cancelamento)
    {
        if (await AreaAsync(request.AreaId, cancelamento) is not { } area
            || !await vedacoes.LiberarAsync(area.Id, request.VedacaoId, relogio.Hoje, cancelamento))
            return BaseResult<AvisoDto>.NaoEncontrado("Vedação não encontrada.");
        return BaseResult<AvisoDto>.CreateSuccess(new(frases.Vedacao.LiberadoSalvo), frases.Vedacao.LiberadoSalvo);
    }

    public async Task<BaseResult<AvisoDto>> Handle(CancelarVedacaoCommand request, CancellationToken cancelamento)
    {
        if (await AreaAsync(request.AreaId, cancelamento) is not { } area
            || !await vedacoes.CancelarAsync(area.Id, request.VedacaoId, usuario.Id, cancelamento))
            return BaseResult<AvisoDto>.NaoEncontrado("Vedação não encontrada.");
        return BaseResult<AvisoDto>.CreateSuccess(new(frases.Vedacao.CanceladoSalvo), frases.Vedacao.CanceladoSalvo);
    }
}

/// <summary>
/// "Quando você tirou o gado deste pasto?" (porta do <c>OnPost</c> de <c>Area/Saidas</c>): as últimas três vezes, com
/// data aproximada. Erro de cada resposta em <c>respostas.{i}</c>.
/// </summary>
public sealed class SalvarSaidasCommandHandler(ItensDaFazenda itens, RepositorioHoraDeMudar mudanca, Frases frases, IUsuarioAtual usuario,
    Relogio relogio) : IRequestHandler<SalvarSaidasCommand, BaseResult<AvisoDto>>
{
    public async Task<BaseResult<AvisoDto>> Handle(SalvarSaidasCommand request, CancellationToken cancelamento)
    {
        if (await itens.AreaAsync(request.AreaId, cancelamento) is not { Tipo: TipoArea.Pasto or TipoArea.Piquete } area)
            return BaseResult<AvisoDto>.NaoEncontrado("Pasto não encontrado.");
        var hoje = relogio.Hoje;
        var respostas = request.Respostas.Take(SaidasQueryHandler.Vezes).ToList();
        while (respostas.Count < SaidasQueryHandler.Vezes) respostas.Add(new SaidaContadaDto(null, null, null, false));

        var erros = new Erros();
        var lidas = new List<SaidaInformada?>();
        for (var i = 0; i < respostas.Count; i++)
        {
            var r = respostas[i];
            if (r.NaoLembro || r is { Mes: null, Ano: null, Parte: null }) { lidas.Add(null); continue; }
            if (r is { Mes: >= 1 and <= 12, Ano: { } ano, Parte: { } parte } && ano >= 2000 && ano <= hoje.Year)
                lidas.Add(new SaidaInformada(new DateOnly(ano, r.Mes.Value, 1), parte));
            else
            {
                lidas.Add(null);
                erros.Add($"respostas.{i}", "Escolha o mês, o ano e se foi no começo, meio ou fim. Ou marque \"Não lembro desta\".");
            }
        }
        foreach (var (i, erro) in ServicoHoraDeMudar.ValidarSaidas(lidas, hoje)) erros.Add($"respostas.{i}", erro);
        if (erros.Algum) return erros.Falha<AvisoDto>();

        await mudanca.SalvarInformadasAsync(area.Id, usuario.Id, [.. lidas.OfType<SaidaInformada>()], cancelamento);
        return BaseResult<AvisoDto>.CreateSuccess(new(frases.HoraDeMudar.Salvo), frases.HoraDeMudar.Salvo);
    }
}
