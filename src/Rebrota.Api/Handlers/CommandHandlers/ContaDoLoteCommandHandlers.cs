using MediatR;
using Rebrota.Api.Application;
using Rebrota.Api.Application.Authorization;
using Rebrota.Api.Application.Commands;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Infrastructure;
using Rebrota.Api.Shared;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Api.Handlers.CommandHandlers;

/// <summary>
/// A compra e as metas do lote (porta do <c>OnPost</c> de <c>Gado/Conta</c>): a primeira vez grava (o reenvio não grava de
/// novo); depois corrige no lugar com a versão que abriu, e é recusada se outra pessoa corrigiu antes.
/// </summary>
public sealed class SalvarContaDoLoteCommandHandler(ItensDaFazenda itens, RepositorioContaDoLote contas, RepositorioAlteracoes alteracoes,
    ServicoResultadoDoLote regra, IUsuarioAtual usuario, Frases frases, Relogio relogio) : IRequestHandler<SalvarContaDoLoteCommand, BaseResult<AvisoDto>>
{
    public async Task<BaseResult<AvisoDto>> Handle(SalvarContaDoLoteCommand q, CancellationToken cancelamento)
    {
        if (await itens.LoteAsync(q.LoteId, cancelamento) is not { } lote || !ServicoResultadoDoLote.ServePara(lote))
            return BaseResult<AvisoDto>.NaoEncontrado("Lote não encontrado.");
        var hoje = relogio.Hoje;
        var t = frases.ResultadoLote;
        var (valor, animais, peso) = (Numeros.Ler(q.Valor), Numeros.Ler(q.Animais), Numeros.Ler(q.Peso));
        var (recria, venda, ganhoRecria, ganhoEngorda) = (Numeros.Ler(q.MetaRecria), Numeros.Ler(q.MetaVenda), Numeros.Ler(q.GanhoRecria), Numeros.Ler(q.GanhoEngorda));
        var (suplemento, custo) = (Numeros.Ler(q.Suplemento), Numeros.Ler(q.CustoMes));
        var erros = regra.Validar(animais, valor, peso, q.Data, recria, venda, ganhoRecria, ganhoEngorda, suplemento, custo, hoje);
        if (erros.Count > 0) return new Erros().Juntar(erros).Falha<AvisoDto>();

        var dados = new DadosDaConta(Math.Round(valor!.Value, 2), (int)animais!.Value, Math.Round(peso!.Value, 1), q.Data!.Value,
            recria is { } r ? Math.Round(r, 1) : null, Math.Round(venda!.Value, 1), ganhoRecria is { } gr ? Math.Round(gr, 2) : null,
            ganhoEngorda is { } ge ? Math.Round(ge, 2) : null, suplemento is { } s ? Math.Round(s, 2) : null, custo is { } c ? Math.Round(c, 2) : null);
        var atual = await contas.DoLoteAsync(lote.FazendaId, lote.Id, cancelamento);
        var ultima = atual is not null ? await alteracoes.UltimaAsync(lote.FazendaId, RegistroAlterado.LoteConta, atual.Conta.Id, cancelamento) : null;
        return await contas.SalvarAsync(lote.FazendaId, lote.Id, dados, usuario.Id, q.Envio, atual is null ? null : q.Versao, cancelamento) switch
        {
            ResultadoConta.Gravada => BaseResult<AvisoDto>.CreateSuccess(new(t.Salva, Destaque: t.Salva), t.Salva),
            ResultadoConta.Corrigida => BaseResult<AvisoDto>.CreateSuccess(new(t.Salva, ServicoAlteracoes.AvisoDaCorrecao(ultima,
                await alteracoes.UltimaAsync(lote.FazendaId, RegistroAlterado.LoteConta, atual!.Conta.Id, cancelamento), hoje)), t.Salva),
            ResultadoConta.JaRegistrada => BaseResult<AvisoDto>.CreateSuccess(new(frases.SemSinal.JaRegistrado, JaRegistrado: true), frases.SemSinal.JaRegistrado),
            ResultadoConta.AlteradaPorOutro => BaseResult<AvisoDto>.CreateFailure(t.AlteradoPorOutro, TipoErro.Conflito),
            _ => BaseResult<AvisoDto>.NaoEncontrado("Lote não encontrado."),
        };
    }
}
