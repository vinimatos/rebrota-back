using MediatR;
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
/// A aba Chuva (porta do <c>OnGet</c> de <c>Chuva/Index</c>): quanto choveu (pluviômetro; nos dias sem lançamento, o
/// satélite), a previsão, o começo do inverno e os lançamentos.
/// </summary>
public sealed class ChuvaQueryHandler(ContextoDaFazenda contexto, RepositorioChuva chuva, ServicoChuva regra, ServicoInverno inverno,
    PrevisaoTrimestre trimestre, ServicoPrevisaoDoTempo previsaoDoTempo, Frases frases, Relogio relogio) : IRequestHandler<ChuvaQuery, BaseResult<ChuvaDto>>
{
    public async Task<BaseResult<ChuvaDto>> Handle(ChuvaQuery request, CancellationToken cancelamento)
    {
        var id = contexto.Id;
        var hoje = relogio.Hoje;
        var serie = await chuva.ChuvaAsync(id, hoje.AddDays(-400), hoje, cancelamento);
        var (mes, ultimos30, ultima) = ServicoChuva.Resumo(serie, hoje);
        var acumulados = ServicoChuva.Acumulados(await chuva.GravadasAsync(id, hoje.AddDays(-ServicoChuva.Janelas.Max()), hoje, cancelamento), hoje);
        var resumoAcumulado = acumulados.Where(a => a.Origem != OrigemChuva.SemDado && a.Dias >= 30).MinBy(a => a.Dias) is { } a
            ? Frases.Preencher(frases.Chuva.ResumoAcumulado, ("mm", Numeros.UmaCasa((decimal)a.Mm)), ("dias", a.Dias))
            : null;
        var (satelite, previsao) = await chuva.AtualizacaoAsync(id, cancelamento);
        var combinada = await chuva.PrevisaoCombinadaAsync(id, hoje, cancelamento);
        var partes = new List<string>();
        if (satelite is { } s) partes.Add($"satélite gravado em {Formatos.Quando(s, relogio.Fuso, hoje)}");
        if (previsao is { } p) partes.Add($"previsão buscada em {Formatos.Quando(p, relogio.Fuso, hoje)}");
        var atualizacao = partes.Count == 0 ? null : char.ToUpperInvariant(partes[0][0]) + string.Join(" · ", partes)[1..] + ".";
        var frasesTrimestre = trimestre.Frase(await chuva.SazonalAsync(id, cancelamento), hoje);
        // Começo do inverno: a série inteira (desde 2018), para o deste ano e os anteriores
        var historico = await chuva.ChuvaAsync(id, new DateOnly(2018, 1, 1), hoje, cancelamento);
        var epoca = EpocaDasChuvas.Da(historico, hoje);
        var anos = ServicoInverno.AnoAAno(historico, epoca, hoje);
        var anoAtual = epoca.AnoDe(hoje);
        var atual = anos.FirstOrDefault(i => i.Ano == anoAtual);
        return BaseResult<ChuvaDto>.CreateSuccess(new(
            hoje, mes, ServicoChuva.TemDadoNoMes(serie, hoje), ultimos30, ultima, acumulados, resumoAcumulado, atualizacao,
            regra.FrasesResumo(serie, hoje),
            combinada is null ? [] : previsaoDoTempo.ProximosDias(combinada.Previsao, hoje),
            combinada is null ? null : previsaoDoTempo.Fontes(combinada, hoje),
            combinada is null ? null : previsaoDoTempo.FraseNaoBatem(combinada, hoje),
            combinada is null ? null : previsaoDoTempo.ComoEscolhe(combinada),
            combinada is null ? null : previsaoDoTempo.Creditos(combinada),
            regra.FraseEvaporacao(combinada?.Previsao, hoje),
            frasesTrimestre is { } t ? new FraseComFonteDto(t.Frase, t.Fonte) : null,
            inverno.Cartao(atual, ServicoInverno.Veranico(combinada?.Previsao, hoje), epoca, hoje),
            inverno.LinhaDoTempo(anos, epoca),
            [.. ServicoInverno.MesesDaEpoca(epoca, anoAtual).Select(m => new MesDaEpocaDto(m.Mes, m.Posicao))],
            inverno.ResumoDosAnos(anos, epoca, hoje),
            epoca.Rotulo(anoAtual),
            inverno.Regra, inverno.ComoDecide, inverno.LegendaPegou, inverno.LegendaEsperando,
            await chuva.PluviometroAsync(id, hoje.AddDays(-90), cancelamento),
            contexto.SoLeitura,
            $"/fazenda/{id}/chuva/relatorio-seca",
            new(epoca.Resumo(frases.Inverno), epoca.Explicacao(frases.Inverno))), frases.Chuva.QuantoChoveu);
    }
}

/// <summary>O relatório de seca (porta de <c>Chuva/RelatorioSeca</c>): chuva e pasto mês a mês contra os anos anteriores. Tela de dinheiro.</summary>
public sealed class RelatorioSecaQueryHandler(ContextoDaFazenda contexto, RelatoriosDaFazenda relatorios, ServicoRelatorioSeca regra, Frases frases,
    Relogio relogio) : IRequestHandler<RelatorioSecaQuery, BaseResult<RelatorioSecaDto>>
{
    public async Task<BaseResult<RelatorioSecaDto>> Handle(RelatorioSecaQuery request, CancellationToken cancelamento)
    {
        var fazenda = contexto.Fazenda;
        var hoje = relogio.Hoje;
        var seca = await relatorios.SecaAsync(fazenda.Id, hoje, cancelamento);
        var r = regra.Montar(seca.Chuva, seca.Areas, hoje);
        return BaseResult<RelatorioSecaDto>.CreateSuccess(new(fazenda.Nome, fazenda.Municipio, fazenda.Uf,
            Formatos.TarefasEHectares(fazenda.TarefasNaTela, fazenda.AreaHa), hoje, r.AnoInicio, r.MesInicio, r.AnoFim, r.MesFim, r.Areas,
            [.. r.Meses.Select(m => new MesDoRelatorioDto(m.Ano, m.Mes, m.ChuvaMm, m.ChuvaNormalMm, m.Chuva, regra.NomeDo(m.Chuva),
                [.. m.Pastos.Select(p => new PastoNoMesDto(p, regra.NomeDo(p)))]))], r.Resumo), frases.RelatorioSeca.Titulo);
    }
}
