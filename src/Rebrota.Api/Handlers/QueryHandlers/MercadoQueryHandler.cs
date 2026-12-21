using System.Text.Json;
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

/// <summary>
/// "Mercado do boi" (porta do <c>OnGet</c> de <c>Mercado/Index</c>): a arroba na praça mais perto e como ela andou, os lotes
/// de corte com a conta pelo preço de hoje, o resumo, o boi na bolsa, o boi magro e as outras praças, e os avisos do
/// mercado da pessoa (só o dono e a equipe, cada um para si; o suporte não pede por eles).
/// </summary>
public sealed class MercadoQueryHandler(ContextoDaFazenda contexto, MercadoDaFazenda mercado, RepositorioCotacoes cotacoes, RepositorioParametros parametros,
    ContasDosLotes contas, ServicoResultadoDoLote regraConta, RepositorioAvisosDoMercado avisos, IUsuarioAtual usuario, Frases frases, Relogio relogio)
    : IRequestHandler<MercadoQuery, BaseResult<MercadoDto>>
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<BaseResult<MercadoDto>> Handle(MercadoQuery request, CancellationToken cancelamento)
    {
        var fazenda = contexto.Fazenda;
        var hoje = relogio.Hoje;
        var t = frases.Mercado;
        var lido = await mercado.CarregarAsync(fazenda, cancelamento);
        var praca = lido.Praca;

        var numeros = await parametros.ParametrosAsync(fazenda.Id, cancelamento);
        var validade = (int)numeros.CotacaoValidadeDias;
        AvisosDoMercadoDto? avisosDto = null;
        if (!contexto.SoLeitura && fazenda.EhDaFazenda(usuario.Id))
        {
            var dias = (int)numeros.AvisoMercadoDias;
            DateOnly? desde = await avisos.PedidoEmAsync(fazenda.Id, usuario.Id, cancelamento) is { } pedidoEm
                ? DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(pedidoEm, relogio.Fuso).DateTime) : null;
            avisosDto = new(desde is not null, desde,
                desde is { } d ? Frases.Preencher(t.Avisos.Recebendo, ("data", Datas.PorExtenso(d, hoje))) : Frases.Preencher(t.Avisos.Explica, ("dias", dias)),
                dias);
        }
        var magros = await cotacoes.ParaContasAsync(fazenda.Id, CategoriaCotacao.BoiMagro, UnidadeCotacao.Cabeca, cancelamento);
        var troca = ServicoMercado.Troca(magros, praca, fazenda.Uf, hoje, validade);

        var dosLotes = await contas.DaFazendaAsync(fazenda, cancelamento);
        var lotes = GadoQueDa.Montar(dosLotes, regraConta, frases.ResultadoLote);
        // Na tela, o preço já está no cartão de cima: o resumo mostra o que só aparece cruzando os números
        var resumo = lido.Resumo(dosLotes, hoje, t).Where(l => l.Assunto != AssuntoDoResumo.Preco)
            .Select(l => new LinhaDoMercadoDto(l, l.Assunto == AssuntoDoResumo.Bolsa ? "#bolsa" : l.Lote is { } lote ? $"/lote/{lote}#conta" : "#titulo-lotes")).ToList();
        var dosLotesDto = (lotes?.ComConta ?? []).Select(x =>
        {
            var r = x.Conta.Resultado;
            var naVenda = r is null ? null : ServicoBoiNaBolsa.DaVenda(lido.CurvaBolsa, lido.Diferenca, r.DataVenda);
            return new LoteNoMercadoDto(x.Conta.Lote.Id, r is null ? null : regraConta.Venda(r, hoje),
                naVenda is null ? null : ServicoBoiNaBolsa.DoLote(naVenda, hoje, t),
                x.Conta.Lote.CurralId is null && ServicoCotacao.CategoriaParaVenda(x.Conta.Lote.Categoria) is not null ? $"/lote/{x.Conta.Lote.Id}/comparar" : null);
        }).ToList();

        var curva = ServicoBoiNaBolsa.Curva(lido.CurvaBolsa, lido.Diferenca, hoje);
        BolsaDto? bolsa = null;
        if (curva.Count > 0)
        {
            var pregao = lido.CurvaBolsa[0].Pregao;
            bolsa = new(pregao, [.. curva.Select(m => new MesDaBolsaDto(m, Datas.Maiuscula(ServicoBoiNaBolsa.Mes(m.Mes, hoje)), Numeros.ReaisRedondo(m.Bolsa),
                    m.NaRegiao is { } regiao ? Numeros.ReaisRedondo(regiao) : null))],
                curva.Any(m => m.NaRegiao is not null), praca is null ? null : ServicoBoiNaBolsa.Regiao(lido.Diferenca, t),
                ServicoBoiNaBolsa.Fonte(pregao, hoje, t), ServicoBoiNaBolsa.Velho(pregao, hoje, t));
        }

        var meses = praca is null ? [] : ServicoMercado.Historico(lido.Historico, hoje);
        var ano = praca is null ? null : ServicoMercado.Ano(lido.Historico, hoje);
        var grafico = Grafico(meses);
        var historico = new HistoricoDoPrecoDto(grafico, grafico is null || praca is null ? null : Frases.Preencher(t.GraficoRotulo, ("praca", praca.Cotacao.Praca)),
            grafico is not null && ano is not null ? ServicoMercado.Ano(ano, hoje, t) : t.HistoricoPouco,
            grafico is null ? [] : [.. meses.Reverse().Select(m => new MesDoPrecoDto(m, ServicoMercado.Mes(m, hoje),
                m.Media is { } media ? Numeros.ReaisRedondo(media) : t.SemCotacaoNoMes))]);

        var historicoDoEstado = HistoricoDoEstado(await cotacoes.MediasDoEstadoAsync(fazenda.Uf, CategoriaCotacao.BoiGordo, hoje, cancelamento),
            fazenda.Uf, hoje, t.Estado);

        TrocaDoMercadoDto? trocaDto = null;
        if (troca is not null)
        {
            var (linha, fonte) = ServicoMercado.Troca(troca, hoje, t);
            trocaDto = new(troca, linha, fonte);
        }

        return BaseResult<MercadoDto>.CreateSuccess(new(hoje, lido.Preco(hoje, t, "#bolsa"), resumo, lotes,
            lotes is { SemCompra.Count: > 0 } ? Frases.Preencher(t.SemCompra, ("lotes", string.Join(", ", lotes.SemCompra.Select(c => c.Lote.Nome)))) : null,
            dosLotesDto, avisosDto, bolsa, historico, historicoDoEstado, trocaDto,
            [.. lido.OutrasPracas.Select(p => new OutraPracaDto(p, ServicoMercado.Onde(p, hoje, t), Numeros.ReaisRedondo(p.Preco), ServicoMercado.Velho(p, t)))],
            ServicoCotacao.Atribuicao(lido.OutrasPracas, fazenda.Uf, frases.Pracas), contexto.SoLeitura, contexto.EmNomeDe));
    }

    /// <summary>
    /// Vários anos pela média de cada mês no estado (<see cref="ServicoMediaDoEstado"/>). O gráfico leva, por mês, o rótulo
    /// da dica ("nov 2024"), o ano só em janeiro (o eixo mostra os anos) e o preço (nulo no mês que falta). Nulo com menos
    /// de <see cref="ServicoMediaDoEstado.MinimoMeses"/> meses.
    /// </summary>
    private static HistoricoDoEstadoDto? HistoricoDoEstado(IEnumerable<MediaDoMes> lidas, string uf, DateOnly hoje, FrasesEstadoMercado t)
    {
        var meses = ServicoMediaDoEstado.AteHoje(lidas, hoje);
        if (meses.Count < ServicoMediaDoEstado.MinimoMeses) return null;
        var serie = ServicoMediaDoEstado.Serie(meses);
        var grafico = JsonSerializer.SerializeToNode(new
        {
            rotulos = serie.Select(m => $"{Datas.MesesCurtos[m.Mes - 1]} {m.Ano}"),
            eixo = serie.Select(m => m.Mes == 1 ? m.Ano.ToString(Numeros.PtBr) : ""),
            precos = serie.Select(m => m.Preco),
        }, Json)!.AsObject();
        var epoca = ServicoMediaDoEstado.Epoca(meses);
        return new(ServicoMediaDoEstado.Titulo(uf, meses[0].Ano, t), grafico, ServicoMediaDoEstado.GraficoRotulo(uf, meses[0].Ano, meses[^1].Ano, t),
            epoca is null ? null : ServicoMediaDoEstado.Epoca(epoca, t),
            [.. ServicoMediaDoEstado.Anos(meses).Reverse().Select(a => new AnoDoEstadoDto(a, ServicoMediaDoEstado.Ano(a, t), Numeros.ReaisRedondo(a.Media)))],
            ServicoMediaDoEstado.Fonte(meses, t));
    }

    /// <summary>A média de cada mês (nula no mês sem cotação) e o nome curto do mês; nulo com menos de dois meses com preço.</summary>
    private static JsonObject? Grafico(IReadOnlyList<MesDoPreco> meses)
    {
        if (meses.Count(m => m.Media is not null) < 2) return null;
        return JsonSerializer.SerializeToNode(new
        {
            rotulos = meses.Select(m => m.Mes == 1 || m == meses[0] ? $"{Datas.MesesCurtos[m.Mes - 1]} {m.Ano % 100:00}" : Datas.MesesCurtos[m.Mes - 1]),
            precos = meses.Select(m => m.Media),
        }, Json)!.AsObject();
    }
}
