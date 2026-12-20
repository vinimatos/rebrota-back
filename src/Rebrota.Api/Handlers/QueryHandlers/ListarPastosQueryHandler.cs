using MediatR;
using Rebrota.Api.Application;
using Rebrota.Api.Application.Authorization;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Application.Queries;
using Rebrota.Api.Infrastructure;
using Rebrota.Api.Shared;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Api.Handlers.QueryHandlers;

/// <summary>
/// A tela "Meus pastos" do protótipo (Pages/Fazenda/Pastos), sem o HTML e sem o mapa (que terá rota própria): o resumo
/// e um cartão por área, com a situação, o que significa, o gado da área (só para quem vê os dados do produtor), o que
/// pode vir, a última resposta ao "Isso bate?" e o aviso da parte nova de divisão. Ao lado da data da foto, as passagens
/// do satélite depois dela que a nuvem cobriu ("Nublado em 10 e 13 dez", com a frase que explica ao tocar) e o dia em que
/// o Sentinel-2 volta ("Próxima passagem: 18 dez").
/// </summary>
public sealed class ListarPastosQueryHandler(ServicoPainel painel, LeituraDoPastoService regra, ServicoAtencao atencao,
    RepositorioGado gado, ServicoGado regraGado, RepositorioRetornos retornos, RepositorioAreas areas, RepositorioDivisao divisao,
    ServicoDivisao regraDivisao, RepositorioLeituras leituras, ContextoDaFazenda contexto, IUsuarioAtual usuario, Relogio relogio)
    : IRequestHandler<ListarPastosQuery, BaseResult<PastosDto>>
{
    public async Task<BaseResult<PastosDto>> Handle(ListarPastosQuery request, CancellationToken cancellationToken)
    {
        var fazendaId = contexto.Fazenda.Id;
        var hoje = relogio.Hoje;
        // As represas ficam na tela Água, não na lista dos pastos
        var dados = (await painel.DaFazendaAsync(fazendaId, hoje, cancellationToken)).Where(d => d.Area.Tipo != TipoArea.Represa).ToList();
        if (dados.Count == 0) return BaseResult<PastosDto>.CreateSuccess(new PastosDto(hoje, null, []), "Nenhuma área ainda.");

        var situacoes = dados.Select(d => d.Situacao).ToList();
        var passagens = situacoes.Max(s => s.DataUltimaFoto) is { } foto
            ? await leituras.PassagensAsync(fazendaId, foto, hoje, cancellationToken) : [];
        var sentinel2 = await leituras.PassagensDoSentinel2Async(fazendaId, hoje.AddDays(-LeituraDoPastoService.DiasParaPrever), hoje, cancellationToken);
        var resumo = regra.Resumir(situacoes, hoje, passagens, sentinel2);
        var porArea = dados.ToDictionary(d => d.Area.Id, d => d.Area);
        var lotes = contexto.Acesso.VeDadosDoProdutor ? await gado.NasAreasAsync(situacoes.Select(s => s.AreaId), cancellationToken) : null;
        var podeVir = await painel.OQuePodeVirAsync(fazendaId, [.. dados.Select(d => d.Area)], hoje, cancellationToken);
        var ultimos = await retornos.UltimosDoUsuarioAsync(usuario.Id, situacoes.Select(s => s.AreaId), cancellationToken);
        var antes = await AntesDaDivisaoAsync(fazendaId, hoje, cancellationToken);

        IReadOnlyList<CartaoAreaDto> cartoes = [.. situacoes.Select(s =>
        {
            var area = porArea[s.AreaId];
            return new CartaoAreaDto(
                s.AreaId, area.Numero, s.Nome, s.Tipo.Banco(), s.Tarefas, Selo(s.Selo), s.FrasePrincipal, [.. s.Frases],
                atencao.OQueSignifica(s), s.Acao, s.DataUltimaFoto, resumo.AvisoFoto.GetValueOrDefault(s.AreaId), area.ReservaLegal,
                lotes is null ? [] : regraGado.FrasesDaArea(regraGado.Lotacao(lotes[s.AreaId]), s.Tarefas, s.Selo, area.ReservaLegal, s.Tipo),
                podeVir.TryGetValue(s.AreaId, out var linha) ? new PrevisaoDaAreaDto(linha.Frase, linha.Fonte) : null,
                ultimos.TryGetValue(s.AreaId, out var r) ? new RetornoDto(r.Id, r.Data, r.Resposta.Banco()) : null,
                antes.GetValueOrDefault(s.AreaId), s.Regua);
        })];

        var dto = new PastosDto(hoje,
            new ResumoPastosDto(resumo.Frase, resumo.Acao, Selo(resumo.Selo), resumo.UltimaFoto, resumo.FraseFoto, resumo.AreaDaAcao,
                resumo.FraseNuvens, resumo.NuvensCurta, resumo.Contagem, resumo.MaisSecas ?? [], resumo.ProximaPassagem, resumo.ProximaPassagemCurta),
            cartoes);
        return BaseResult<PastosDto>.CreateSuccess(dto, "Pastos.");
    }

    public static SeloDto Selo(Selo selo) => new(selo.Banco(), selo.Nome());

    /// <summary>Partes novas de divisão ainda sem foto boa: o aviso e a última situação da área de onde vieram.</summary>
    private async Task<Dictionary<Guid, AntesDaDivisaoDto>> AntesDaDivisaoAsync(Guid fazendaId, DateOnly hoje, CancellationToken cancelamento)
    {
        var resultado = new Dictionary<Guid, AntesDaDivisaoDto>();
        var originais = new Dictionary<Guid, SituacaoArea>();
        foreach (var parte in await divisao.PartesAguardandoAsync(fazendaId, cancelamento))
        {
            if (!originais.TryGetValue(parte.OriginalId, out var situacao))
            {
                if (await areas.ObterAsync(parte.OriginalId, cancelamento) is not { } original) continue;
                situacao = originais[parte.OriginalId] = (await painel.DaAreaAsync(original, hoje, cancelamento)).Situacao;
            }
            resultado[parte.ParteId] = Antes(regraDivisao, parte, situacao, hoje);
        }
        return resultado;
    }

    /// <summary>O aviso da parte nova e a última situação da área original (<paramref name="original"/>).</summary>
    public static AntesDaDivisaoDto Antes(ServicoDivisao regraDivisao, ParteAguardando parte, SituacaoArea original, DateOnly hoje) =>
        new(regraDivisao.Selo, regraDivisao.FraseAguardando(parte, hoje), regraDivisao.FraseAntes(parte), Selo(original.Selo),
            original.FrasePrincipal, original.Acao, original.DataUltimaFoto);
}
