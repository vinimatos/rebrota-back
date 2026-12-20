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

/// <summary>O leite do dia do lote (porta do <c>OnGet</c> de <c>Gado/Leite</c>): só lote de leite. Sem dinheiro: o vaqueiro lança.</summary>
public sealed class LeiteDoLoteQueryHandler(ContextoDaFazenda contexto, ItensDaFazenda itens, RepositorioLeite leite, RepositorioAlteracoes alteracoes,
    Relogio relogio) : IRequestHandler<LeiteDoLoteQuery, BaseResult<LeiteDoLoteDto>>
{
    public async Task<BaseResult<LeiteDoLoteDto>> Handle(LeiteDoLoteQuery request, CancellationToken cancelamento)
    {
        if (await itens.LoteAsync(request.LoteId, cancelamento) is not { Finalidade: FinalidadeLote.Leite } lote)
            return BaseResult<LeiteDoLoteDto>.NaoEncontrado("Lote de leite não encontrado.");
        var hoje = relogio.Hoje;
        var ultimos = await leite.DoLoteAsync(lote.Id, 10, cancelamento);
        if (request.Lancamento is not { } numero)
        {
            // O de ontem ajuda: os mesmos animais costumam ser ordenhados
            var ultimo = ultimos.FirstOrDefault(u => !u.Rastro.Excluido)?.Producao;
            return BaseResult<LeiteDoLoteDto>.CreateSuccess(new(lote.Nome, lote.Quantidade, hoje, hoje, null,
                Numeros.Inteiro(Math.Min(ultimo?.Animais ?? lote.Quantidade, lote.Quantidade)), null, null, contexto.SoLeitura, [], ultimos, lote.Categoria,
                contexto.SoLeitura, contexto.EmNomeDe), lote.Nome);
        }
        if (await leite.ObterAsync(contexto.Id, numero, cancelamento) is not { } atual || atual.Producao.LoteId != lote.Id)
            return BaseResult<LeiteDoLoteDto>.NaoEncontrado("Lançamento não encontrado.");
        var historico = await alteracoes.ListarAsync(contexto.Id, [RegistroAlterado.LeiteProducao], numero, cancelamento: cancelamento);
        var p = atual.Producao;
        return BaseResult<LeiteDoLoteDto>.CreateSuccess(new(lote.Nome, lote.Quantidade, hoje, p.Data, Numeros.UmaCasa(p.Litros), Numeros.Inteiro(p.Animais),
            atual.Rastro.Versao, atual, contexto.SoLeitura || atual.Rastro.Excluido, HistoricoDeAlteracoes.Montar(historico, false, relogio.Fuso, hoje),
            ultimos, lote.Categoria, contexto.SoLeitura, contexto.EmNomeDe), lote.Nome);
    }
}

/// <summary>Uma venda do leite (porta do <c>OnGet</c> de <c>Gado/VendaLeite</c>). Tela de dinheiro.</summary>
public sealed class VendaLeiteQueryHandler(ContextoDaFazenda contexto, RepositorioLeite leite, RepositorioAlteracoes alteracoes, Frases frases,
    Relogio relogio) : IRequestHandler<VendaLeiteQuery, BaseResult<VendaLeiteDto>>
{
    public async Task<BaseResult<VendaLeiteDto>> Handle(VendaLeiteQuery request, CancellationToken cancelamento)
    {
        var hoje = relogio.Hoje;
        var t = frases.Leite;
        if (request.Venda is not { } numero)
        {
            // O comprador costuma ser o mesmo da última venda
            var vendas = await leite.VendasValendoAsync(contexto.Id, cancelamento);
            return BaseResult<VendaLeiteDto>.CreateSuccess(new(t.NovaVenda, hoje, hoje, null, null, vendas.Count > 0 ? vendas[0].Comprador : null, null, null,
                contexto.SoLeitura, [], contexto.Fazenda.Nome, contexto.SoLeitura, contexto.EmNomeDe), t.NovaVenda);
        }
        if (await leite.ObterVendaAsync(contexto.Id, numero, cancelamento) is not { } atual)
            return BaseResult<VendaLeiteDto>.NaoEncontrado("Venda não encontrada.");
        var soConsulta = contexto.SoLeitura || atual.Rastro.Excluido;
        var v = atual.Venda;
        var titulo = soConsulta ? v.NomeNaTela : t.CorrigirVenda;
        var historico = await alteracoes.ListarAsync(contexto.Id, [RegistroAlterado.LeiteVenda], numero, cancelamento: cancelamento);
        return BaseResult<VendaLeiteDto>.CreateSuccess(new(titulo, hoje, v.Data, Numeros.UmaCasa(v.Litros), v.Valor.ToString("#,##0.##", Numeros.PtBr),
            v.Comprador, atual.Rastro.Versao, atual, soConsulta, HistoricoDeAlteracoes.Montar(historico, false, relogio.Fuso, hoje), contexto.Fazenda.Nome,
            contexto.SoLeitura, contexto.EmNomeDe), titulo);
    }
}

/// <summary>O leite da fazenda e as vendas (porta de <c>Gado/VendasLeite</c>). Tela de dinheiro.</summary>
public sealed class VendasLeiteQueryHandler(ContextoDaFazenda contexto, RepositorioLeite leite, RepositorioAlteracoes alteracoes, Relogio relogio)
    : IRequestHandler<VendasLeiteQuery, BaseResult<VendasLeiteDto>>
{
    public async Task<BaseResult<VendasLeiteDto>> Handle(VendasLeiteQuery request, CancellationToken cancelamento)
    {
        var hoje = relogio.Hoje;
        var id = contexto.Id;
        var lotes = await leite.LotesAsync(id, cancelamento);
        // Seis meses de leite: o mês a mês e as médias da semana saem da mesma consulta
        var producoes = await leite.DaFazendaAsync(id, new DateOnly(hoje.Year, hoje.Month, 1).AddMonths(-5), cancelamento);
        var vendas = await leite.VendasAsync(id, cancelamento);
        var valendo = vendas.Where(v => !v.Rastro.Excluido).Select(v => v.Venda).ToList();
        var lista = await alteracoes.ListarAsync(id, [RegistroAlterado.LeiteVenda, RegistroAlterado.LeiteProducao], limite: 30, cancelamento: cancelamento);
        return BaseResult<VendasLeiteDto>.CreateSuccess(new(
            [.. lotes.Select(l => new LoteDoLeiteDto(l, ServicoLeite.Resumir(producoes.Where(p => p.LoteId == l.Id), hoje)))],
            ServicoLeite.LitrosDiaDaFazenda(lotes.Select(l => new LoteComLeite(l.Id, l.Nome, [.. producoes.Where(p => p.LoteId == l.Id)])), hoje),
            ServicoLeite.PrecoDoLitro(valendo, hoje), ServicoLeite.Meses(producoes, valendo, hoje), vendas,
            HistoricoDeAlteracoes.Montar(lista, true, relogio.Fuso, hoje), hoje, contexto.Fazenda.Nome, contexto.SoLeitura, contexto.EmNomeDe));
    }
}
