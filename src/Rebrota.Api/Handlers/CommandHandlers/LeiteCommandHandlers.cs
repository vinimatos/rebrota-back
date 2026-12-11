using MediatR;
using Rebrota.Api.Application;
using Rebrota.Api.Application.Authorization;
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
/// O leite do dia (porta dos POST de <c>Gado/Leite</c>): um leite por lote e por dia; o reenvio não grava de novo; a
/// correção é recusada se outra pessoa corrigiu antes (409); o excluído sai das contas e fica guardado.
/// </summary>
public sealed class LeiteCommandHandlers(ItensDaFazenda itens, RepositorioLeite leite, RepositorioAlteracoes alteracoes, ServicoLeite regra,
    IUsuarioAtual usuario, Frases frases, Relogio relogio) :
    IRequestHandler<LeiteCommand, BaseResult<AvisoDto>>,
    IRequestHandler<ExcluirLeiteCommand, BaseResult<AvisoDto>>
{
    private FrasesLeite T => frases.Leite;

    public async Task<BaseResult<AvisoDto>> Handle(LeiteCommand q, CancellationToken cancelamento)
    {
        if (await itens.LoteAsync(q.LoteId, cancelamento) is not { Finalidade: FinalidadeLote.Leite } lote)
            return BaseResult<AvisoDto>.NaoEncontrado("Lote de leite não encontrado.");
        ProducaoLancada? atual = null;
        if (q.Lancamento is { } numero
            && ((atual = await leite.ObterAsync(lote.FazendaId, numero, cancelamento)) is null || atual.Producao.LoteId != lote.Id || atual.Rastro.Excluido))
            return BaseResult<AvisoDto>.NaoEncontrado("Lançamento não encontrado.");
        var hoje = relogio.Hoje;
        var (litros, animais) = (Numeros.Ler(q.Litros), Numeros.Ler(q.Animais));
        var erros = new Erros().Juntar(regra.ValidarProducao(litros, animais, q.Data, lote.Categoria, lote.Quantidade, hoje));
        if (!erros.Algum && await leite.DoDiaAsync(lote.Id, q.Data!.Value, cancelamento) is { } doDia && doDia.Id != atual?.Producao.Id)
        {
            // O mesmo envio que já gravou o dia: é o reenvio do celular, não outro leite
            if (atual is null && q.Envio is not null
                && await leite.LancarAsync(lote.FazendaId, lote.Id, q.Data.Value, doDia.Litros, doDia.Animais, usuario.Id, q.Envio, cancelamento) == ResultadoLeite.JaRegistrado)
                return BaseResult<AvisoDto>.CreateSuccess(new(T.Duplicado, JaRegistrado: true), T.Duplicado);
            erros.Add("data", Frases.Preencher(T.JaTemNoDia, ("litros", RotulosLeite.Litros(doDia.Litros))));
        }
        if (erros.Algum) return erros.Falha<AvisoDto>();
        var litrosDia = Math.Round(litros!.Value, 1, MidpointRounding.AwayFromZero);

        if (atual is not null)
        {
            var ultima = await alteracoes.UltimaAsync(lote.FazendaId, RegistroAlterado.LeiteProducao, atual.Producao.Id, cancelamento);
            switch (await leite.CorrigirAsync(lote.FazendaId, atual.Producao.Id, q.Data!.Value, litrosDia, (int)animais!.Value, usuario.Id, q.Versao, cancelamento))
            {
                case ResultadoCorrecao.NaoEncontrado: return BaseResult<AvisoDto>.NaoEncontrado("Lançamento não encontrado.");
                case ResultadoCorrecao.AlteradoPorOutro: return BaseResult<AvisoDto>.CreateFailure(T.AlteradoPorOutro, TipoErro.Conflito);
            }
            return BaseResult<AvisoDto>.CreateSuccess(new(T.Corrigido, ServicoAlteracoes.AvisoDaCorrecao(ultima,
                await alteracoes.UltimaAsync(lote.FazendaId, RegistroAlterado.LeiteProducao, atual.Producao.Id, cancelamento), hoje)), T.Corrigido);
        }
        switch (await leite.LancarAsync(lote.FazendaId, lote.Id, q.Data!.Value, litrosDia, (int)animais!.Value, usuario.Id, q.Envio, cancelamento))
        {
            case ResultadoLeite.JaRegistrado:
                return BaseResult<AvisoDto>.CreateSuccess(new(T.Duplicado, JaRegistrado: true), T.Duplicado);
            case ResultadoLeite.DiaOcupado:
                // Outra pessoa lançou o mesmo dia entre a conferência e a gravação
                var outro = await leite.DoDiaAsync(lote.Id, q.Data.Value, cancelamento);
                return Erros.Campo<AvisoDto>("data", Frases.Preencher(T.JaTemNoDia, ("litros", RotulosLeite.Litros(outro?.Litros ?? litrosDia))));
        }
        var n = (int)animais.Value;
        return BaseResult<AvisoDto>.CreateSuccess(new(T.Salvo,
            $"{RotulosLeite.Litros(litrosDia)} de {Numeros.Inteiro(n)} {(n == 1 ? "animal" : "animais")}, {Formatos.Data(q.Data.Value, hoje)}.",
            Destaque: T.Salvo.TrimEnd('.')), T.Salvo);
    }

    public async Task<BaseResult<AvisoDto>> Handle(ExcluirLeiteCommand q, CancellationToken cancelamento)
    {
        if (await itens.LoteAsync(q.LoteId, cancelamento) is not { Finalidade: FinalidadeLote.Leite } lote
            || await leite.ObterAsync(lote.FazendaId, q.Lancamento, cancelamento) is not { } atual || atual.Producao.LoteId != lote.Id
            || !await leite.ExcluirAsync(lote.FazendaId, atual.Producao.Id, usuario.Id, cancelamento))
            return BaseResult<AvisoDto>.NaoEncontrado("Lançamento não encontrado.");
        return BaseResult<AvisoDto>.CreateSuccess(new(T.Excluido,
            $"{RotulosLeite.Litros(atual.Producao.Litros)}, {Formatos.Data(atual.Producao.Data, relogio.Hoje)}."), T.Excluido);
    }
}

/// <summary>
/// As vendas do leite (porta dos POST de <c>Gado/VendaLeite</c>): lança (o reenvio não grava de novo), corrige no lugar
/// com a versão (409 se outra pessoa corrigiu antes) e exclui (sai das contas, fica guardada).
/// </summary>
public sealed class VendaLeiteCommandHandlers(ContextoDaFazenda contexto, RepositorioLeite leite, RepositorioAlteracoes alteracoes, IUsuarioAtual usuario,
    Frases frases, Relogio relogio) :
    IRequestHandler<VendaLeiteCommand, BaseResult<AvisoDto>>,
    IRequestHandler<ExcluirVendaLeiteCommand, BaseResult<AvisoDto>>
{
    private FrasesLeite T => frases.Leite;

    /// <summary>O preço do litro que sai dos números ("R$ 2,50").</summary>
    public static string? Preco(decimal? litros, decimal? valor) => litros is > 0 && valor is > 0 ? Numeros.Reais(valor.Value / litros.Value) : null;

    public async Task<BaseResult<AvisoDto>> Handle(VendaLeiteCommand q, CancellationToken cancelamento)
    {
        var id = contexto.Id;
        VendaLeiteLancada? atual = null;
        if (q.Venda is { } numero && ((atual = await leite.ObterVendaAsync(id, numero, cancelamento)) is null || atual.Rastro.Excluido))
            return BaseResult<AvisoDto>.NaoEncontrado("Venda não encontrada.");
        var hoje = relogio.Hoje;
        var (litros, valor) = (Numeros.Ler(q.Litros), Numeros.Ler(q.Valor));
        var erros = ServicoLeite.ValidarVenda(litros, valor, q.Data, q.Comprador, hoje);
        if (erros.Count > 0) return new Erros().Juntar(erros).Falha<AvisoDto>();
        var entregues = Math.Round(litros!.Value, 1, MidpointRounding.AwayFromZero);
        var recebido = Math.Round(valor!.Value, 2, MidpointRounding.AwayFromZero);

        if (atual is not null)
        {
            var ultima = await alteracoes.UltimaAsync(id, RegistroAlterado.LeiteVenda, atual.Venda.Id, cancelamento);
            switch (await leite.CorrigirVendaAsync(id, atual.Venda.Id, q.Data!.Value, entregues, recebido, q.Comprador, usuario.Id, q.Versao, cancelamento))
            {
                case ResultadoCorrecao.NaoEncontrado: return BaseResult<AvisoDto>.NaoEncontrado("Venda não encontrada.");
                case ResultadoCorrecao.AlteradoPorOutro: return BaseResult<AvisoDto>.CreateFailure(T.AlteradoPorOutro, TipoErro.Conflito);
            }
            return BaseResult<AvisoDto>.CreateSuccess(new(T.VendaCorrigida, ServicoAlteracoes.AvisoDaCorrecao(ultima,
                await alteracoes.UltimaAsync(id, RegistroAlterado.LeiteVenda, atual.Venda.Id, cancelamento), hoje)), T.VendaCorrigida);
        }
        if (!await leite.LancarVendaAsync(id, q.Data!.Value, entregues, recebido, q.Comprador, usuario.Id, q.Envio, cancelamento))
            return BaseResult<AvisoDto>.CreateSuccess(new(T.Duplicado, JaRegistrado: true), T.Duplicado);
        return BaseResult<AvisoDto>.CreateSuccess(new(T.VendaSalva,
            $"{RotulosLeite.Litros(entregues)} por {Numeros.Reais(recebido)}: {Preco(entregues, recebido)} o litro.", Destaque: T.VendaSalva.TrimEnd('.')),
            T.VendaSalva);
    }

    public async Task<BaseResult<AvisoDto>> Handle(ExcluirVendaLeiteCommand q, CancellationToken cancelamento)
    {
        if (await leite.ObterVendaAsync(contexto.Id, q.Venda, cancelamento) is not { } atual
            || !await leite.ExcluirVendaAsync(contexto.Id, atual.Venda.Id, usuario.Id, cancelamento))
            return BaseResult<AvisoDto>.NaoEncontrado("Venda não encontrada.");
        return BaseResult<AvisoDto>.CreateSuccess(new(T.VendaExcluida, $"{RotulosLeite.Litros(atual.Venda.Litros)}, {Numeros.Reais(atual.Venda.Valor)}."),
            T.VendaExcluida);
    }
}
