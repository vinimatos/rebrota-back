using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

using Rebrota.Api.Infrastructure;

namespace Rebrota.Api.Application.Servicos;

/// <summary>
/// Monta o retrato da fazenda para o agente de crédito (fase 3 da consulta por CAR): lê do banco só as partes que o
/// produtor autorizou e passa para o <see cref="ServicoRetratoCredito"/>, que usa as mesmas regras das telas do produtor
/// (painel, relatório de seca e relatório financeiro).
/// </summary>
public sealed class RetratoDaFazendaWeb(RepositorioFazendas fazendas, RepositorioEnvioCar envios, RepositorioConsultaCar consultas,
    ServicoConsultaCar regrasCar, RelatoriosDaFazenda relatorios, RepositorioGado gado, RepositorioVendaEComida vendas, ServicoPainel painel,
    ServicoRetratoCredito retrato, Relogio relogio)
{
    public FrasesDadosDaFazenda Textos => retrato.Textos;

    /// <summary>Nulo quando a autorização ainda não tem fazenda (pedido esperando o aceite) ou a fazenda não existe mais.</summary>
    public async Task<RetratoCredito?> MontarAsync(AutorizacaoDados autorizacao, CancellationToken cancelamento)
    {
        if (autorizacao.FazendaId is not { } id || await fazendas.ObterAsync(id, cancelamento) is not { } fazenda) return null;
        var hoje = relogio.Hoje;
        var partes = autorizacao.Partes;
        var dados = new DadosDoRetrato(new FazendaDoRetrato(fazenda.Nome, fazenda.Municipio, fazenda.Uf, fazenda.TarefasNaTela, fazenda.AreaHa,
            fazenda.DonoNome), partes);

        if (partes.Contains(ParteRetrato.Identificacao)) dados = dados with { Car = await CarAsync(id, cancelamento) };
        if (partes.Contains(ParteRetrato.Chuva))
        {
            var seca = await relatorios.SecaAsync(id, hoje, cancelamento);
            dados = dados with { Chuva = seca.Chuva, AreasDaSeca = seca.Areas };
        }
        if (partes.Contains(ParteRetrato.Rebanho))
        {
            var lotes = await gado.ListarDaFazendaAsync(id, cancelamento);
            dados = dados with
            {
                Lotes = lotes,
                Pesagens = await gado.PesagensDosLotesAsync(lotes.Select(l => l.Id), cancelamento),
                Vendas = await vendas.VendasAsync(id, cancelamento),
            };
        }
        if (partes.Contains(ParteRetrato.Pasto))
            dados = dados with { Pastos = [.. (await painel.DaFazendaAsync(id, hoje, cancelamento)).Select(d => d.Situacao)] };
        if (partes.Contains(ParteRetrato.Dinheiro))
        {
            var gastos = await relatorios.GastosAsync(id, cancelamento);
            dados = dados with { Fixos = gastos.Fixos, Gastos = gastos.Gastos, Compras = gastos.Compras };
        }
        return retrato.Montar(dados, hoje);
    }

    /// <summary>Os relatórios do CAR aceitos na fazenda, resumidos para o agente (mata tirada depois do marco e embargos).</summary>
    private async Task<IReadOnlyList<CarDoRetrato>> CarAsync(Guid fazendaId, CancellationToken cancelamento)
    {
        var lista = new List<CarDoRetrato>();
        foreach (var envio in await envios.DaFazendaAsync(fazendaId, cancelamento))
        {
            if (await consultas.ObterAsync(envio.ConsultaId, cancelamento) is not { } consulta) continue;
            var r = regrasCar.Montar(consulta, await consultas.OcorrenciasAsync(consulta.Id, cancelamento));
            lista.Add(new(consulta.Codigo, HorarioOficial.Dia(consulta.ConsultadoEm), envio.EnviadoPorNome,
                consulta.SituacaoProdes == SituacaoFonte.Ok ? r.AreaDepoisDoMarcoHa : null, r.Embargos.Count));
        }
        return lista;
    }
}
