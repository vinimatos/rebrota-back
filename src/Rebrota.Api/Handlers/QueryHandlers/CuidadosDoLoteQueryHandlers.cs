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

/// <summary>"O que ele come" (porta do <c>OnGet</c> de <c>Gado/Racao</c>).</summary>
public sealed class RacaoQueryHandler(ItensDaFazenda itens, CuidadosDoLote cuidados, RepositorioParametros parametros, Frases frases, Relogio relogio)
    : IRequestHandler<RacaoQuery, BaseResult<RacaoDto>>
{
    public async Task<BaseResult<RacaoDto>> Handle(RacaoQuery request, CancellationToken cancelamento)
    {
        var hoje = relogio.Hoje;
        if (await itens.LoteAsync(request.LoteId, cancelamento) is not { } lote
            || await cuidados.RacaoAsync(lote, request.Trocar, request.Corrigir, hoje, cancelamento) is not { } racao)
            return BaseResult<RacaoDto>.NaoEncontrado("Lote ou registro não encontrado.");
        var c = racao.Corrigindo;
        var tipos = c is not null ? [c.Tipo] : Enum.GetValues<TipoSuplemento>();
        static string Digitado(decimal valor) => valor.ToString("0.###", Numeros.PtBr);
        var preenchido = c is null ? null
            : new ItemDaRacaoDto(c.Tipo, c.Nome, Digitado(c.KgDiaPorAnimal), c.PrecoKg?.ToString("0.00", Numeros.PtBr), c.ProtocoloId, c.PeloLote,
                c.KgDiaDoLote is { } doLote ? Digitado(c.KgSaco is { } saco ? doLote / saco : doLote) : null,
                c.KgSaco is { } kgSaco ? Digitado(kgSaco) : null, c.TemUreia);
        // No "Outro" cada insumo é um item (milho, caroço, ureia): o tipo nunca fica todo em uso, só os nomes que ele já come
        bool TodoEmUso(TipoSuplemento t) => t != TipoSuplemento.Outro && racao.JaEmUso.Any(p => p.Tipo == t);
        var insumos = Insumos.Sugestoes(racao.Estoque.Select(s => s.Produto).Concat(racao.DoLote.Select(s => new ProdutoRacao(s.Tipo, s.Nome)))
            .Where(p => p.Tipo == TipoSuplemento.Outro).Select(p => p.Nome));
        var ureia = UreiaNoLote.Cuidado(racao.PesoKg, await parametros.ParametrosAsync(lote.FazendaId, cancelamento), frases.Gado);
        return BaseResult<RacaoDto>.CreateSuccess(new(lote.Nome, hoje, c?.Desde ?? hoje, racao.Trocando, c, preenchido,
            [.. tipos.Select(t => new TipoDeRacaoDto(t, t.Nome(), TodoEmUso(t), racao.Referencias.GetValueOrDefault(t),
                [.. racao.Estoque.Where(s => s.Produto.Tipo == t).OrderBy(s => s.Produto.NomeNaTela, StringComparer.CurrentCultureIgnoreCase)
                    .Select(s => new ProdutoDoEstoqueNaRacaoDto(s.Produto.Nome?.Trim(), s.Produto.NomeNaTela, s.PrecoKg, Numeros.Kg(s.SaldoKg), s.KgSaco))],
                [.. racao.JaEmUso.Where(p => p.Tipo == t).Select(p => p.NomeNaTela)]))],
            [.. racao.Protocolos.Select(p => new ProtocoloNaEscolhaDto(p.Id, p.Nome, p.Fase, p.Fase.Nome()))], frases.Gado.Referencia.Nota, lote.Quantidade, lote.Categoria,
            insumos, ureia), lote.Nome);
    }
}

/// <summary>A nota do corpo (porta do <c>OnGet</c> de <c>Gado/Escore</c>).</summary>
public sealed class EscoreQueryHandler(ItensDaFazenda itens, ServicoEscore regra, Relogio relogio) : IRequestHandler<EscoreQuery, BaseResult<EscoreDto>>
{
    public async Task<BaseResult<EscoreDto>> Handle(EscoreQuery request, CancellationToken cancelamento) =>
        await itens.LoteAsync(request.LoteId, cancelamento) is not { } lote
            ? BaseResult<EscoreDto>.NaoEncontrado("Lote não encontrado.")
            : BaseResult<EscoreDto>.CreateSuccess(new(lote.Nome, lote.Quantidade, relogio.Hoje, regra.Opcoes()), lote.Nome);
}

/// <summary>A água do lote (porta do <c>OnGet</c> de <c>Gado/Agua</c>).</summary>
public sealed class AguaDoLoteQueryHandler(ContextoDaFazenda contexto, ItensDaFazenda itens, CuidadosDoLote cuidados, RepositorioAgua agua)
    : IRequestHandler<AguaDoLoteQuery, BaseResult<AguaDoLoteDto>>
{
    public async Task<BaseResult<AguaDoLoteDto>> Handle(AguaDoLoteQuery request, CancellationToken cancelamento)
    {
        if (await itens.LoteAsync(request.LoteId, cancelamento) is not { } lote
            || await agua.AguaDoLoteAsync(contexto.Id, lote.Id, cancelamento) is not { } atual)
            return BaseResult<AguaDoLoteDto>.NaoEncontrado("Lote não encontrado.");
        var opcoes = await cuidados.AguasAsync(contexto.Id, cancelamento);
        var cadastrada = request.Nova is { } n && opcoes.Any(o => o.Fonte.Represa == n) ? new FonteDoLote(n, null) : (FonteDoLote?)null;
        IReadOnlyList<string> fontes = atual.Fontes.Count > 0 ? [.. atual.Fontes.Select(f => f.Valor)] : cadastrada is { } c ? [c.Valor] : [];
        // Reserva sem a água de hoje não entra na conta: a tela começa sem ela, para a pessoa escolher as duas
        var reserva = atual.Fontes.Count == 0 ? FonteDoLote.ValorNenhuma : atual.Reserva.Valor;
        var voltar = Uri.EscapeDataString($"/lote/{lote.Id}/agua");
        return BaseResult<AguaDoLoteDto>.CreateSuccess(new(lote.Nome, [.. opcoes.Select(o => new FonteNaEscolhaDto(o.Fonte.Valor, o.Nome, o.Tipo))],
            fontes, reserva, $"/fazenda/{contexto.Id}/agua/nova-represa?voltar={voltar}", contexto.SoLeitura, contexto.EmNomeDe), lote.Nome);
    }
}

/// <summary>
/// A cor do olho (porta do <c>OnGet</c> de <c>Gado/Famacha</c>): o encerrado abre só para consulta. No protótipo, lote de
/// outra espécie respondia 404; aqui a tela abre com <c>TemFamacha</c> falso e a gravação continua recusando.
/// </summary>
public sealed class FamachaQueryHandler(ContextoDaFazenda contexto, ItensDaFazenda itens, RepositorioLotacao repositorio, ServicoDetalheLote regra,
    Relogio relogio) : IRequestHandler<FamachaQuery, BaseResult<FamachaDto>>
{
    public async Task<BaseResult<FamachaDto>> Handle(FamachaQuery request, CancellationToken cancelamento)
    {
        if (await itens.LoteAsync(request.LoteId, cancelamento, incluirEncerrados: true) is not { } lote)
            return BaseResult<FamachaDto>.NaoEncontrado("Lote não encontrado.");
        var hoje = relogio.Hoje;
        var tem = ServicoDetalheLote.TemFamacha(lote.Categoria);
        var historico = tem ? await repositorio.FamachaAsync(lote.Id, cancelamento) : [];
        return BaseResult<FamachaDto>.CreateSuccess(new(lote.Nome, lote.Quantidade, lote.Ativo, tem, hoje,
            [.. historico.Select(f => new ConferenciaFamachaDto(f.Id, f.Data, f.Notas, f.Animais, f.Claros, f.Observacao, f.Usuario, regra.Linha(f, hoje)))],
            contexto.SoLeitura, contexto.EmNomeDe), lote.Nome);
    }
}

/// <summary>A folha da guia de trânsito (porta de <c>Gado/Guia</c>): só leitura.</summary>
public sealed class GuiaQueryHandler(ContextoDaFazenda contexto, ItensDaFazenda itens, RepositorioSaude saude, ServicoGuiaDeTransito regra, Relogio relogio)
    : IRequestHandler<GuiaQuery, BaseResult<GuiaDto>>
{
    public async Task<BaseResult<GuiaDto>> Handle(GuiaQuery request, CancellationToken cancelamento)
    {
        if (await itens.LoteAsync(request.LoteId, cancelamento) is not { } lote) return BaseResult<GuiaDto>.NaoEncontrado("Lote não encontrado.");
        var fazenda = contexto.Fazenda;
        var animais = Math.Clamp(request.Animais ?? lote.Quantidade, 1, Math.Max(1, lote.Quantidade));
        var folha = regra.Montar(fazenda, lote, animais, request.Finalidade, await saude.EventosAsync(fazenda.Id, cancelamento), relogio.Hoje);
        return BaseResult<GuiaDto>.CreateSuccess(new(fazenda.Nome, lote.Nome, lote.Quantidade, animais, request.Finalidade, folha, contexto.SoLeitura,
            contexto.EmNomeDe), lote.Nome);
    }
}

/// <summary>Raça, fase das fêmeas e descarte (porta do <c>OnGet</c> de <c>Gado/Detalhe</c>): o encerrado abre só para consulta.</summary>
public sealed class DetalheDoLoteQueryHandler(ContextoDaFazenda contexto, ItensDaFazenda itens, RepositorioLotacao repositorio, ServicoDetalheLote regra)
    : IRequestHandler<DetalheDoLoteQuery, BaseResult<DetalheDoLoteDto>>
{
    public async Task<BaseResult<DetalheDoLoteDto>> Handle(DetalheDoLoteQuery request, CancellationToken cancelamento)
    {
        if (await itens.LoteAsync(request.LoteId, cancelamento, incluirEncerrados: true) is not { } lote)
            return BaseResult<DetalheDoLoteDto>.NaoEncontrado("Lote não encontrado.");
        var atual = await repositorio.DetalheAsync(lote.Id, cancelamento) ?? DetalheLote.Vazio(lote.Id);
        static string? Texto(int? n) => n?.ToString(Numeros.PtBr);
        return BaseResult<DetalheDoLoteDto>.CreateSuccess(new(lote.Nome, lote.Quantidade, lote.Ativo, ServicoDetalheLote.TemFemeas(lote.Categoria),
            regra.Sugestoes(lote.Categoria.Especie()), atual.Raca, Texto(atual.Prenhes), Texto(atual.Paridas), Texto(atual.Vazias), Texto(atual.Improdutivos),
            Texto(atual.PesoAbate), regra.PassouDaQuantidade(atual, lote.Quantidade), atual.AtualizadoEm, atual.AtualizadoPor, contexto.SoLeitura,
            contexto.EmNomeDe), lote.Nome);
    }
}

/// <summary>Os animais do lote (porta do <c>OnGet</c> de <c>Gado/Animais</c>).</summary>
public sealed class AnimaisDoLoteQueryHandler(ContextoDaFazenda contexto, ItensDaFazenda itens, RepositorioAnimais animais, CuidadosDoLote cuidados,
    Relogio relogio) : IRequestHandler<AnimaisDoLoteQuery, BaseResult<AnimaisDoLoteDto>>
{
    public async Task<BaseResult<AnimaisDoLoteDto>> Handle(AnimaisDoLoteQuery request, CancellationToken cancelamento)
    {
        if (await itens.LoteAsync(request.LoteId, cancelamento) is not { } lote) return BaseResult<AnimaisDoLoteDto>.NaoEncontrado("Lote não encontrado.");
        var hoje = relogio.Hoje;
        var medias = await cuidados.MediasAsync(lote.Id, hoje, cancelamento);
        return BaseResult<AnimaisDoLoteDto>.CreateSuccess(new(lote.Nome, lote.Quantidade, hoje, await animais.DoLoteAsync(lote.Id, cancelamento),
            [.. medias.Select(m => new MediaDoDiaDto(m.Dia, m.Peso, m.Animais, Frase(m.Dia, m.Peso, m.Animais, hoje)))], contexto.SoLeitura, contexto.EmNomeDe),
            lote.Nome);
    }

    /// <summary>"280 kg em média, 12 animais pesados em 8 de novembro."</summary>
    public static string Frase(DateOnly dia, decimal peso, int animais, DateOnly hoje) =>
        $"{Numeros.Kg(peso)} em média, {animais} {(animais == 1 ? "animal pesado" : "animais pesados")} em {Formatos.Data(dia, hoje)}.";
}
