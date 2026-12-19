using MediatR;
using Rebrota.Api.Application.Authorization;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Application.Queries;
using Rebrota.Api.Application.Servicos;
using Rebrota.Api.Application;
using Rebrota.Api.Infrastructure;
using Rebrota.Api.Infrastructure.Email;
using Rebrota.Api.Shared;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Api.Handlers.QueryHandlers;

/// <summary>
/// Alimentação e estoque (porta de <c>Estoque/Index</c>): a situação de cada produto e os lançamentos com o filtro por
/// produto e por tipo, para achar rápido o que precisa corrigir. A mesma tela serve ao lote ("Ver no estoque").
/// </summary>
public sealed class EstoqueQueryHandler(ContextoDaFazenda contexto, RepositorioEstoque estoque, EstoqueDaFazenda estoqueDaFazenda,
    RepositorioAlteracoes alteracoes, RepositorioGado gado, RepositorioAvisosDoEstoque avisos, RepositorioUsuarios usuarios, IUsuarioAtual usuario,
    IEnvioDeEmail email, Frases frases, Relogio relogio) : IRequestHandler<EstoqueQuery, BaseResult<EstoqueDto>>
{
    public const int PorPagina = 20;

    public static MovimentoNaListaDto Linha(Guid fazendaId, MovimentoEstoque m) => new(m.Tipo, m.Tipo.Nome(), m.Id, m.Produto.NomeNaTela,
        ProdutosDoEstoque.Quantidade(m), m.Kg, m.Valor, m.Motivo, m.Descricao, m.Data, m.Rastro, $"/fazenda/{fazendaId}/estoque/{m.Tipo.Rota()}/{m.Id}");

    public async Task<BaseResult<EstoqueDto>> Handle(EstoqueQuery q, CancellationToken cancelamento)
    {
        var id = contexto.Id;
        var hoje = relogio.Hoje;
        var soLeitura = contexto.SoLeitura;
        var (situacao, semEstoque) = await estoqueDaFazenda.CalcularAsync(id, hoje, cancelamento);
        var nomesDosLotes = semEstoque.Count == 0 ? []
            : (await gado.ListarDaFazendaAsync(id, cancelamento)).ToDictionary(l => l.Id, l => l.Nome);
        var todos = await estoque.MovimentosAsync(id, cancelamento);
        var produtos = todos.Select(m => m.Produto).GroupBy(p => p.Chave).Select(g => g.First())
            .OrderBy(p => p.NomeNaTela, StringComparer.CurrentCultureIgnoreCase).ToList();
        var escolhido = ProdutosDoEstoque.Escolher(produtos, q.Produto);
        var tipo = Enum.GetValues<TipoMovimento>().Cast<TipoMovimento?>().FirstOrDefault(t => t!.Value.Rota() == q.Tipo);
        var maisAntigos = q.Ordem == "antigos";
        var lista = todos.Where(m => (escolhido is null || m.Produto.Chave == escolhido.Chave) && (tipo is null || m.Tipo == tipo)
            && m.Rastro.Excluido == q.Excluidos);
        List<MovimentoEstoque> filtrados = [.. maisAntigos ? lista.Reverse() : lista];
        var validos = filtrados.Where(m => !m.Rastro.Excluido).ToList();
        var totalPaginas = Math.Max(1, (filtrados.Count + PorPagina - 1) / PorPagina);
        var pagina = Math.Clamp(q.Pagina ?? 1, 1, totalPaginas);
        var lista30 = await alteracoes.ListarAsync(id, [RegistroAlterado.RacaoCompra, RegistroAlterado.RacaoContagem, RegistroAlterado.RacaoSaida],
            limite: 30, cancelamento: cancelamento);
        var produtoFiltro = escolhido is null ? null : ProdutosDoEstoque.Valor(escolhido);
        AvisosPorEmailDto? porEmail = email.Ligado && !soLeitura && contexto.Fazenda.EhDaFazenda(usuario.Id)
            ? new(await avisos.PediuAsync(id, usuario.Id, cancelamento), (await usuarios.ObterAsync(usuario.Id, cancelamento))?.Email)
            : null;
        return BaseResult<EstoqueDto>.CreateSuccess(new(hoje, soLeitura,
            [.. situacao.Select(s => new SituacaoDoProdutoDto(s, ProdutosDoEstoque.Valor(s.Produto), ProdutosDoEstoque.Link(id, s.Produto),
                soLeitura ? null : $"/fazenda/{id}/estoque/minimo?produto={Uri.EscapeDataString(ProdutosDoEstoque.Valor(s.Produto))}"))],
            [.. produtos.Select(p => new ProdutoDoEstoqueDto(ProdutosDoEstoque.Valor(p), p.NomeNaTela, p.Tipo))],
            new(produtoFiltro, tipo, q.Excluidos, maisAntigos, produtoFiltro is not null || tipo is not null || q.Excluidos || maisAntigos),
            validos.Where(m => m.Tipo == TipoMovimento.Compra).Sum(m => m.Kg),
            contexto.SemDinheiro ? 0 : validos.Where(m => m.Tipo == TipoMovimento.Compra).Sum(m => m.Valor ?? 0),
            validos.Where(m => m.Tipo == TipoMovimento.Saida).Sum(m => m.Kg),
            filtrados.Count, pagina, totalPaginas, todos.Count > 0,
            [.. filtrados.Skip((pagina - 1) * PorPagina).Take(PorPagina).Select(m => Linha(id, m))],
            HistoricoDeAlteracoes.Montar(lista30, true, relogio.Fuso, hoje),
            [.. semEstoque.Where(c => nomesDosLotes.ContainsKey(c.LoteId)).Select(c => new LoteSemEstoqueDto(nomesDosLotes[c.LoteId], $"/lote/{c.LoteId}#come",
                ComidaForaDoEstoque.Aviso(c, id, soLeitura, frases.Estoque)))], porEmail));
    }
}

/// <summary>
/// Um lançamento do estoque (porta do <c>OnGet</c> de <c>Estoque/Movimento</c>): novo ou aberto para corrigir; excluído
/// abre só para consulta. Saída e contagem precisam de um produto no estoque (sem nenhum, <c>produtos</c> vem vazio: comece pela compra).
/// </summary>
public sealed class MovimentoEstoqueQueryHandler(ContextoDaFazenda contexto, RepositorioEstoque estoque, EstoqueDaFazenda estoqueDaFazenda,
    RepositorioAlteracoes alteracoes, Frases frases, Relogio relogio) : IRequestHandler<MovimentoEstoqueQuery, BaseResult<MovimentoEstoqueDto>>
{
    /// <summary>Os produtos para a saída e a contagem: os do estoque (e o do lançamento corrigido, mesmo se não estiver mais).</summary>
    public static async Task<List<ProdutoRacao>> ProdutosAsync(EstoqueDaFazenda estoqueDaFazenda, Guid fazendaId, TipoMovimento tipo,
        MovimentoEstoque? atual, DateOnly hoje, CancellationToken cancelamento)
    {
        if (tipo == TipoMovimento.Compra) return [];
        return Produtos(await estoqueDaFazenda.SituacaoAsync(fazendaId, hoje, cancelamento), atual);
    }

    private static List<ProdutoRacao> Produtos(IEnumerable<SituacaoEstoque> situacao, MovimentoEstoque? atual)
    {
        var produtos = situacao.Select(s => s.Produto).ToList();
        if (atual is { } a && !produtos.Any(p => p.Chave == a.Produto.Chave)) produtos.Add(a.Produto);
        return produtos;
    }

    public async Task<BaseResult<MovimentoEstoqueDto>> Handle(MovimentoEstoqueQuery q, CancellationToken cancelamento)
    {
        var id = contexto.Id;
        var hoje = relogio.Hoje;
        var t = frases.Estoque;
        MovimentoEstoque? atual = null;
        if (q.Movimento is { } numero && (atual = await estoque.ObterAsync(id, q.Tipo, numero, cancelamento)) is null)
            return BaseResult<MovimentoEstoqueDto>.NaoEncontrado("Lançamento não encontrado.");
        var situacao = await estoqueDaFazenda.SituacaoAsync(id, hoje, cancelamento);
        var produtos = q.Tipo == TipoMovimento.Compra ? [] : Produtos(situacao, atual);
        var soConsulta = contexto.SoLeitura || atual?.Rastro.Excluido == true;
        var titulo = (q.Tipo, atual is not null) switch
        {
            (TipoMovimento.Compra, false) => t.Compra,
            (TipoMovimento.Saida, false) => t.Saida,
            (TipoMovimento.Contagem, false) => t.Contagem,
            (_, true) when soConsulta => $"{q.Tipo.Nome()} de {atual!.Produto.NomeNaTela}",
            _ => $"Corrigir {q.Tipo.Nome().ToLowerInvariant()}",
        };
        // O que a conta diz de cada produto, ao lado da escolha (saída e contagem novas)
        var saldos = atual is null ? situacao.DistinctBy(s => s.Produto.Chave).ToDictionary(s => s.Produto.Chave, s => s.SaldoKg) : [];
        var escolhas = produtos.Select(p => new ProdutoDoEstoqueDto(ProdutosDoEstoque.Valor(p), p.NomeNaTela, p.Tipo,
            saldos.TryGetValue(p.Chave, out var saldo) ? saldo : null)).ToList();
        var tipos = q.Tipo == TipoMovimento.Compra ? Enum.GetValues<TipoSuplemento>().Select(x => new TipoProdutoDto(x, x.Nome())).ToList() : [];
        // Na compra, o "Outro" pede o nome: os que a fazenda já tem no estoque e os mais comuns, para tocar em vez de digitar
        IReadOnlyList<string> insumos = q.Tipo == TipoMovimento.Compra
            ? Insumos.Sugestoes(situacao.Where(s => s.Produto.Tipo == TipoSuplemento.Outro).Select(s => s.Produto.Nome))
            : [];
        var motivos = q.Tipo == TipoMovimento.Saida ? Enum.GetValues<MotivoSaida>().Select(x => new MotivoSaidaDto(x, x.Nome())).ToList() : [];
        if (atual is { } m)
        {
            var historico = await alteracoes.ListarAsync(id, [m.Registro], m.Id, cancelamento: cancelamento);
            return BaseResult<MovimentoEstoqueDto>.CreateSuccess(new(q.Tipo, titulo, hoje, m.Produto.Tipo, m.Produto.Nome, ProdutosDoEstoque.Valor(m.Produto),
                ProdutosDoEstoque.Numero(m.Kg), m.Valor is { } v ? ProdutosDoEstoque.Numero(v) : null, m.Motivo, m.Descricao, m.Data, m.Rastro.Versao,
                EstoqueQueryHandler.Linha(id, m), soConsulta, escolhas, tipos, motivos, HistoricoDeAlteracoes.Montar(historico, false, relogio.Fuso, hoje),
                $"/fazenda/{id}/estoque", null,
                m.KgSaco is { } saco ? ProdutosDoEstoque.Numero(Math.Round(m.Kg / saco, 3)) : null,
                m.KgSaco is { } peso ? ProdutosDoEstoque.Numero(peso) : null, m.VenceEm, insumos), titulo);
        }
        // Compra vinda do simulador ("Fiz isso"): os números chegam com ponto (o do endereço), não como o produtor digita
        static decimal? Ler(string? texto) =>
            decimal.TryParse(texto, System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : null;
        var doSimulador = q.Tipo == TipoMovimento.Compra && q.TipoProduto is not null;
        var semSinal = q.Tipo switch
        {
            TipoMovimento.Compra => frases.SemSinal.DescricaoCompra,
            TipoMovimento.Saida => frases.SemSinal.DescricaoSaida,
            _ => frases.SemSinal.DescricaoContagem,
        };
        return BaseResult<MovimentoEstoqueDto>.CreateSuccess(new(q.Tipo, titulo, hoje, doSimulador ? q.TipoProduto : null,
            doSimulador && !string.IsNullOrWhiteSpace(q.Nome) ? q.Nome : null,
            ProdutosDoEstoque.Escolher(produtos, q.Produto) is { } escolhido ? ProdutosDoEstoque.Valor(escolhido) : null,
            doSimulador && Ler(q.Kg) is { } k ? ProdutosDoEstoque.Numero(k) : null, doSimulador && Ler(q.Valor) is { } val ? ProdutosDoEstoque.Numero(val) : null,
            null, null, hoje, null, null, soConsulta, escolhas, tipos, motivos, [], $"/fazenda/{id}/estoque", semSinal, Insumos: insumos), titulo);
    }
}

/// <summary>O estoque mínimo (porta do <c>OnGet</c> de <c>Estoque/Minimo</c>): o produto pedido vem primeiro.</summary>
public sealed class MinimoEstoqueQueryHandler(ContextoDaFazenda contexto, EstoqueDaFazenda estoqueDaFazenda, Relogio relogio)
    : IRequestHandler<MinimoEstoqueQuery, BaseResult<MinimoEstoqueDto>>
{
    public async Task<BaseResult<MinimoEstoqueDto>> Handle(MinimoEstoqueQuery q, CancellationToken cancelamento)
    {
        var id = contexto.Id;
        var situacao = await estoqueDaFazenda.SituacaoAsync(id, relogio.Hoje, cancelamento);
        var escolhido = ProdutosDoEstoque.Escolher(situacao.Select(s => s.Produto), q.Produto) is { } p ? ProdutosDoEstoque.Valor(p) : null;
        return BaseResult<MinimoEstoqueDto>.CreateSuccess(new(contexto.SoLeitura,
            [.. situacao.OrderBy(s => ProdutosDoEstoque.Valor(s.Produto) == escolhido ? 0 : 1)
                .Select(s => new MinimoDoProdutoDto(ProdutosDoEstoque.Valor(s.Produto), s.Produto.NomeNaTela,
                    s.MinimoKg is { } kg ? ProdutosDoEstoque.Numero(kg) : null, s))],
            escolhido, $"/fazenda/{id}/estoque", $"/fazenda/{id}/estoque/compra"));
    }
}

/// <summary>Palma e capineira no campo (porta do <c>OnGet</c> de <c>Estoque/Campo</c>).</summary>
public sealed class CampoQueryHandler(ContextoDaFazenda contexto, RepositorioVendaEComida campo, RepositorioAreas repositorioAreas, Frases frases, Relogio relogio)
    : IRequestHandler<CampoQuery, BaseResult<CampoDto>>
{
    public async Task<BaseResult<CampoDto>> Handle(CampoQuery request, CancellationToken cancelamento)
    {
        var id = contexto.Id;
        var reservas = await campo.ReservasAsync(id, cancelamento);
        var areas = (await repositorioAreas.ListarDoProdutorAsync(id, cancelamento)).Where(a => a.Tipo != TipoArea.Represa);
        var s = frases.SemSinal;
        return BaseResult<CampoDto>.CreateSuccess(new(relogio.Hoje, contexto.SoLeitura,
            [.. reservas.Select(r => new ReservaDto(r, r.Tipo.Nome(), r.RestaKg, Frases.Preencher(s.DescricaoCorteCampo, ("nome", r.Nome))))],
            [.. areas.Select(a => new LoteNaEscolhaDto(a.Id, a.Nome))], s.DescricaoReservaCampo));
    }
}

/// <summary>
/// As calculadoras de comida (porta de <c>Estoque/Calculadoras</c>): silagem, palma e comprar ou produzir. O app sugere o
/// consumo e o preço já lançados e a referência pública de consumo de palma. Nada é gravado. Tela de dinheiro.
/// </summary>
public sealed class CalculadorasQueryHandler(ContextoDaFazenda contexto, EstoqueDaFazenda estoque, RepositorioGado gado, ServicoPalma palma, Relogio relogio)
    : IRequestHandler<CalculadorasQuery, BaseResult<CalculadorasDto>>
{
    public async Task<BaseResult<CalculadorasDto>> Handle(CalculadorasQuery q, CancellationToken cancelamento)
    {
        var id = contexto.Id;
        var situacao = await estoque.SituacaoAsync(id, relogio.Hoje, cancelamento);
        var silagem = situacao.Where(s => s.Produto.Tipo == TipoSuplemento.Silagem).ToList();
        var lotes = await gado.ListarDaFazendaAsync(id, cancelamento);
        var n = q with
        {
            SilagemKgDia = q.SilagemKgDia ?? (silagem.Sum(s => s.ConsumoKgDia) is > 0 and var kg ? Math.Round(kg).ToString(Numeros.PtBr) : null),
            PalmaAnimais = q.PalmaAnimais ?? (lotes.Sum(l => l.Quantidade) is > 0 and var a ? a.ToString(Numeros.PtBr) : null),
            PalmaDias = q.PalmaDias ?? "90",
            ComprarPrecoKg = q.ComprarPrecoKg ?? silagem.Select(s => s.PrecoKg).FirstOrDefault(p => p > 0)?.ToString("0.00", Numeros.PtBr),
        };
        ResultadoSilagem? resultadoSilagem = null;
        ResultadoPalma? resultadoPalma = null;
        ComprarProduzirDto? comprarProduzir = null;
        if (Numeros.Ler(n.SilagemTarefas) is { } tarefas and > 0 && Numeros.Ler(n.SilagemPorTarefa) is { } porTarefa and > 0)
            resultadoSilagem = ServicoVendaEComida.Silagem(tarefas, porTarefa, Numeros.Ler(n.SilagemPerdas) ?? 0, Numeros.Ler(n.SilagemKgDia));
        if (Numeros.Ler(n.PalmaKgAnimal) is { } kgAnimal and > 0 && Numeros.Ler(n.PalmaAnimais) is { } animais and >= 1 && Numeros.Ler(n.PalmaDias) is { } dias and >= 1)
            resultadoPalma = ServicoVendaEComida.Palma(kgAnimal, (int)animais, (int)dias, Numeros.Ler(n.PalmaPorTarefa));
        if (Numeros.Ler(n.ProduzirCusto) is { } custo and > 0 && Numeros.Ler(n.ProduzirToneladas) is { } t and > 0 && Numeros.Ler(n.ComprarPrecoKg) is { } preco and > 0
            && ServicoVendaEComida.ComprarOuProduzir(custo, t, preco) is { } r)
            comprarProduzir = new(r.ProduzirKg, r.ComprarKg, r.DiferencaKg);
        return BaseResult<CalculadorasDto>.CreateSuccess(new(new(n.SilagemTarefas, n.SilagemPorTarefa, n.SilagemPerdas, n.SilagemKgDia, n.PalmaKgAnimal,
                n.PalmaAnimais, n.PalmaDias, n.PalmaPorTarefa, n.ProduzirCusto, n.ProduzirToneladas, n.ComprarPrecoKg),
            resultadoSilagem, resultadoPalma, comprarProduzir, palma.Sugestoes(lotes.Select(l => l.Categoria.Especie())), palma.Fonte, palma.SoPalma));
    }
}
