using System.Globalization;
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

/// <summary>
/// Melhorias e obras (porta dos POST de <c>Melhorias/Nova</c> e <c>Melhorias/Detalhe</c>): planejar, o desenho (com a
/// versão: 409 se outra pessoa gravou no meio), a situação, o orçamento (só quem vê dinheiro), as fotos, levar a obra
/// pronta para a manutenção e arquivar. A obra arquivada só volta para a lista (o resto responde 409).
/// </summary>
public sealed class MelhoriasCommandHandlers(ContextoDaFazenda contexto, RepositorioMelhorias melhorias, RepositorioAreas areas, Frases frases,
    IUsuarioAtual usuario, Relogio relogio) :
    IRequestHandler<NovaMelhoriaCommand, BaseResult<AvisoDto>>,
    IRequestHandler<DesenhoDaMelhoriaCommand, BaseResult<AvisoDto>>,
    IRequestHandler<SituacaoDaMelhoriaCommand, BaseResult<AvisoDto>>,
    IRequestHandler<ItemDaMelhoriaCommand, BaseResult<AvisoDto>>,
    IRequestHandler<TirarItemDaMelhoriaCommand, BaseResult<AvisoDto>>,
    IRequestHandler<FotoDaMelhoriaCommand, BaseResult<AvisoDto>>,
    IRequestHandler<TirarFotoDaMelhoriaCommand, BaseResult<AvisoDto>>,
    IRequestHandler<LevarMelhoriaCommand, BaseResult<AvisoDto>>,
    IRequestHandler<ArquivarMelhoriaCommand, BaseResult<AvisoDto>>
{
    private const string NaoEncontrada = "Obra não encontrada.";
    private const string Arquivada = "Esta obra está arquivada: volte ela para a lista antes de mudar.";
    private FrasesMelhorias T => frases.Melhorias;

    /// <summary>A obra que pode mudar; arquivada: o 409, na <paramref name="falha"/>.</summary>
    private async Task<(Melhoria? Obra, BaseResult<AvisoDto>? Falha)> ObraAsync(long melhoria, CancellationToken cancelamento) =>
        await melhorias.ObterAsync(contexto.Id, melhoria, cancelamento) switch
        {
            null => (null, BaseResult<AvisoDto>.NaoEncontrado(NaoEncontrada)),
            { Arquivada: true } => (null, BaseResult<AvisoDto>.CreateFailure(Arquivada, TipoErro.Conflito)),
            var obra => (obra, null),
        };

    public async Task<BaseResult<AvisoDto>> Handle(NovaMelhoriaCommand q, CancellationToken cancelamento)
    {
        var id = contexto.Id;
        var represas = await NovaMelhoriaQueryHandler.RepresasAsync(areas, id, cancelamento);
        var nome = q.Nome?.Trim();
        // A represa só conta na limpeza (escolhida antes de trocar o tipo, fica de fora)
        var represaId = q.Tipo == TipoMelhoria.LimpezaRepresa ? q.Represa : null;
        var erros = new Erros().Se(q.Tipo is null || !Enum.IsDefined(q.Tipo.Value), "tipo", T.ErroTipo)
            .Se(nome is { Length: > 0 and (< 2 or > 60) }, "nome", T.ErroNome)
            .Se(represaId is { } r && represas.All(a => a.Id != r), "represa", T.ErroRepresa);
        if (erros.Algum) return erros.Falha<AvisoDto>();
        var represa = represas.FirstOrDefault(a => a.Id == represaId);
        // Sem nome, a limpeza leva o nome da represa ("Limpeza da Represa do Brejo")
        if (string.IsNullOrEmpty(nome) && represa is not null) nome = ServicoMelhorias.NomeDaLimpeza(represa.Nome);
        var numero = await melhorias.CriarAsync(id, q.Tipo!.Value, ServicoMelhorias.NomeOuTipo(nome, q.Tipo.Value), usuario.Id, q.Envio, represaId, cancelamento);
        return BaseResult<AvisoDto>.CreateSuccess(new(T.CriadaAviso, Destaque: T.Criada, RestoOpcional: true, Id: numero.ToString(CultureInfo.InvariantCulture),
            Link: new("Marcar no mapa", $"/fazenda/{id}/melhorias/{numero}#mapa")), T.CriadaAviso);
    }

    public async Task<BaseResult<AvisoDto>> Handle(DesenhoDaMelhoriaCommand q, CancellationToken cancelamento)
    {
        var (obra, falha) = await ObraAsync(q.Melhoria, cancelamento);
        if (falha is not null) return falha;
        var (pecas, motivo) = ServicoMelhorias.LerDesenho(q.Desenho?.ToJsonString());
        if (motivo == ServicoMelhorias.ErroCruzada) return Erros.Campo<AvisoDto>("desenho", T.FormaCruzada);
        if (pecas is null || q.Versao is not { } versao) return Erros.Campo<AvisoDto>("desenho", T.ErroDesenho);
        return await melhorias.SalvarDesenhoAsync(contexto.Id, obra!.Id, pecas, versao, usuario.Id, cancelamento) switch
        {
            ResultadoDesenho.NaoEncontrado => BaseResult<AvisoDto>.NaoEncontrado(NaoEncontrada),
            ResultadoDesenho.AlteradoPorOutro => BaseResult<AvisoDto>.CreateFailure(T.DesenhoAlterado, TipoErro.Conflito),
            ResultadoDesenho.ForaDaFazenda => Erros.Campo<AvisoDto>("desenho", T.ForaDaFazenda),
            ResultadoDesenho.FormaInvalida => Erros.Campo<AvisoDto>("desenho", T.FormaCruzada),
            _ => BaseResult<AvisoDto>.CreateSuccess(new(T.DesenhoSalvo), T.DesenhoSalvo),
        };
    }

    public async Task<BaseResult<AvisoDto>> Handle(SituacaoDaMelhoriaCommand q, CancellationToken cancelamento)
    {
        var (obra, falha) = await ObraAsync(q.Melhoria, cancelamento);
        if (falha is not null) return falha;
        var limpeza = obra!.Tipo == TipoMelhoria.LimpezaRepresa;
        var represas = limpeza ? await NovaMelhoriaQueryHandler.RepresasAsync(areas, contexto.Id, cancelamento) : [];
        var nome = q.Nome?.Trim();
        var erros = new Erros().Se(nome is not { Length: >= 2 and <= 60 }, "nome", T.ErroNome)
            .Se(q.Situacao is null || !Enum.IsDefined(q.Situacao.Value), "situacao", T.ErroTipo);
        DateOnly? previsao = null;
        if (!string.IsNullOrWhiteSpace(q.Previsao))
        {
            if (DateOnly.TryParseExact(q.Previsao.Trim() + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var mes)
                && mes.Year is >= 2000 and <= 2100)
                previsao = mes;
            else erros.Add("previsao", T.ErroPrevisao);
        }
        erros.Se(q.Descricao is { Length: > 500 }, "descricao", T.ErroDescricao)
            .Se(limpeza && q.Represa is { } r && represas.All(a => a.Id != r), "represa", T.ErroRepresa);
        if (erros.Algum) return erros.Falha<AvisoDto>();
        // A represa tirada da lista não aparece para escolher: o formulário sem escolha não a desliga da obra
        var mudaRepresa = limpeza && !(q.Represa is null && obra.RepresaId is { } atual && represas.All(a => a.Id != atual));
        await melhorias.SalvarSituacaoAsync(contexto.Id, obra.Id, nome!, q.Situacao!.Value, previsao, q.Descricao, relogio.Hoje, usuario.Id,
            (q.Represa, mudaRepresa), cancelamento);
        return BaseResult<AvisoDto>.CreateSuccess(new(T.SituacaoSalva), T.SituacaoSalva);
    }

    public async Task<BaseResult<AvisoDto>> Handle(ItemDaMelhoriaCommand q, CancellationToken cancelamento)
    {
        var (obra, falha) = await ObraAsync(q.Melhoria, cancelamento);
        if (falha is not null) return falha;
        var (item, erros) = ServicoMelhorias.LerItem(q.Item, q.Quantidade, q.Unidade, q.ValorUnitario, T);
        var todos = new Erros().Juntar(erros);
        todos.Se(item is not null && (await melhorias.ItensAsync(contexto.Id, obra!.Id, cancelamento)).Count >= ServicoMelhorias.MaximoItens, "item",
            Frases.Preencher(T.ItensMaximo, ("n", ServicoMelhorias.MaximoItens)));
        if (todos.Algum || item is null) return todos.Falha<AvisoDto>();
        return await melhorias.AdicionarItemAsync(contexto.Id, obra!.Id, item, usuario.Id, q.Envio, cancelamento)
            ? BaseResult<AvisoDto>.CreateSuccess(new(T.ItemPosto, $"{item.Descricao}: {Numeros.Reais(item.Total)}."), T.ItemPosto)
            : BaseResult<AvisoDto>.CreateSuccess(new(frases.SemSinal.JaRegistrado, JaRegistrado: true), frases.SemSinal.JaRegistrado);
    }

    public async Task<BaseResult<AvisoDto>> Handle(TirarItemDaMelhoriaCommand q, CancellationToken cancelamento)
    {
        var (obra, falha) = await ObraAsync(q.Melhoria, cancelamento);
        if (falha is not null) return falha;
        return await melhorias.TirarItemAsync(contexto.Id, obra!.Id, q.Item, cancelamento)
            ? BaseResult<AvisoDto>.CreateSuccess(new(T.ItemTirado), T.ItemTirado)
            : BaseResult<AvisoDto>.NaoEncontrado("Item não encontrado.");
    }

    public async Task<BaseResult<AvisoDto>> Handle(FotoDaMelhoriaCommand q, CancellationToken cancelamento)
    {
        var (obra, falha) = await ObraAsync(q.Melhoria, cancelamento);
        if (falha is not null) return falha;
        var erros = new Erros();
        FotoRetorno? arquivo = null;
        if (q.Foto is not { Tamanho: > 0 } foto) erros.Add("foto", T.ErroFoto);
        else if (foto.Tipo is null || !RepositorioRetornos.TiposDeFoto.Contains(foto.Tipo)) erros.Add("foto", T.ErroFotoTipo);
        else if (foto.Tamanho > RepositorioRetornos.TamanhoMaximoFoto || foto.Conteudo is null) erros.Add("foto", T.ErroFotoGrande);
        else if ((await melhorias.FotosAsync(contexto.Id, obra!.Id, cancelamento)).Count >= ServicoMelhorias.MaximoFotos)
            erros.Add("foto", Frases.Preencher(T.FotosMaximo, ("n", ServicoMelhorias.MaximoFotos)));
        else arquivo = new FotoRetorno(foto.Tipo, foto.Conteudo);
        erros.Se(q.Legenda is { Length: > 80 }, "legenda", T.ErroNome);
        if (erros.Algum || arquivo is null) return erros.Falha<AvisoDto>();
        return await melhorias.GuardarFotoAsync(contexto.Id, obra!.Id, arquivo, q.Legenda, usuario.Id, q.Envio, cancelamento)
            ? BaseResult<AvisoDto>.CreateSuccess(new(T.FotoGuardada), T.FotoGuardada)
            : BaseResult<AvisoDto>.CreateSuccess(new(frases.SemSinal.JaRegistrado, JaRegistrado: true), frases.SemSinal.JaRegistrado);
    }

    public async Task<BaseResult<AvisoDto>> Handle(TirarFotoDaMelhoriaCommand q, CancellationToken cancelamento)
    {
        var (obra, falha) = await ObraAsync(q.Melhoria, cancelamento);
        if (falha is not null) return falha;
        return await melhorias.TirarFotoAsync(contexto.Id, obra!.Id, q.Foto, usuario.Id, cancelamento)
            ? BaseResult<AvisoDto>.CreateSuccess(new(T.FotoTirada), T.FotoTirada)
            : BaseResult<AvisoDto>.NaoEncontrado("Foto não encontrada.");
    }

    public async Task<BaseResult<AvisoDto>> Handle(LevarMelhoriaCommand q, CancellationToken cancelamento)
    {
        var (obra, falha) = await ObraAsync(q.Melhoria, cancelamento);
        if (falha is not null) return falha;
        if (!obra!.Tipo.VaiParaManutencao()) return BaseResult<AvisoDto>.CreateFailure("A limpeza de represa não vai para a manutenção.", TipoErro.Conflito);
        return await melhorias.LevarParaManutencaoAsync(contexto.Id, obra.Id, usuario.Id, cancelamento) is { } estrutura
            ? BaseResult<AvisoDto>.CreateSuccess(new(T.Levada, Id: estrutura.ToString(CultureInfo.InvariantCulture),
                Link: new("Ver na manutenção", $"/fazenda/{contexto.Id}/manutencao/{estrutura}")), T.Levada)
            : BaseResult<AvisoDto>.CreateFailure("Só a obra pronta vai para a manutenção.", TipoErro.Conflito);
    }

    public async Task<BaseResult<AvisoDto>> Handle(ArquivarMelhoriaCommand q, CancellationToken cancelamento)
    {
        if (await melhorias.ObterAsync(contexto.Id, q.Melhoria, cancelamento) is not { } obra) return BaseResult<AvisoDto>.NaoEncontrado(NaoEncontrada);
        var texto = q.Arquivar ? T.Arquivada : T.Desarquivada;
        return await melhorias.ArquivarAsync(contexto.Id, obra.Id, q.Arquivar, usuario.Id, cancelamento) || obra.Arquivada == q.Arquivar
            ? BaseResult<AvisoDto>.CreateSuccess(new(texto), texto)
            : BaseResult<AvisoDto>.NaoEncontrado(NaoEncontrada);
    }
}
