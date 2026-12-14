using MediatR;
using Rebrota.Api.Application;
using Rebrota.Api.Application.Authorization;
using Rebrota.Api.Application.Commands;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Application.Servicos;
using Rebrota.Api.Handlers.QueryHandlers;
using Rebrota.Api.Infrastructure;
using Rebrota.Api.Shared;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Api.Handlers.CommandHandlers;

/// <summary>
/// Os lançamentos do estoque (porta dos POST de <c>Estoque/Movimento</c>): compra, saída e contagem. O reenvio não grava
/// de novo; a correção é no lugar (o saldo é refeito e o antes fica no histórico), recusada com 409 se outra pessoa
/// corrigiu antes; o excluído sai da conta e fica guardado.
/// </summary>
public sealed class MovimentoEstoqueCommandHandlers(ContextoDaFazenda contexto, RepositorioEstoque estoque, EstoqueDaFazenda estoqueDaFazenda,
    RepositorioAlteracoes alteracoes, IUsuarioAtual usuario, Frases frases, Relogio relogio) :
    IRequestHandler<MovimentoEstoqueCommand, BaseResult<AvisoDto>>,
    IRequestHandler<ExcluirMovimentoEstoqueCommand, BaseResult<AvisoDto>>
{
    private FrasesEstoque T => frases.Estoque;

    public async Task<BaseResult<AvisoDto>> Handle(MovimentoEstoqueCommand q, CancellationToken cancelamento)
    {
        var id = contexto.Id;
        var hoje = relogio.Hoje;
        MovimentoEstoque? atual = null;
        if (q.Movimento is { } numero && ((atual = await estoque.ObterAsync(id, q.Tipo, numero, cancelamento)) is null || atual.Rastro.Excluido))
            return BaseResult<AvisoDto>.NaoEncontrado("Lançamento não encontrado.");
        var kg = Numeros.Ler(q.Kg);
        var erros = new Erros();
        ProdutoRacao? produto;
        decimal? kgSaco = null;
        if (q.Tipo == TipoMovimento.Compra)
        {
            erros.Se(q.TipoProduto is null, "tipoProduto", "Escolha o que foi comprado.");
            produto = q.TipoProduto is { } t ? new ProdutoRacao(t, q.Nome) : null;
            var emSacos = !string.IsNullOrWhiteSpace(q.Sacos);
            if (emSacos) (kg, kgSaco) = Sacos(q.Sacos, q.KgSaco, erros);
            var errosDaCompra = ServicoEstoque.ValidarCompra(q.Nome, kg, Numeros.Ler(q.Valor), q.Data, hoje, q.TipoProduto);
            // Em sacos, o total é conta: o erro de quantidade vai para o campo dos sacos (e some se o saco já tem erro)
            if (emSacos && errosDaCompra.Remove("Kg", out var erroKg) && kgSaco is not null) erros.Add("sacos", erroKg);
            erros.Juntar(errosDaCompra);
            if (ServicoEstoque.ErroDaValidade(q.VenceEm, q.Data, T) is { } erroValidade) erros.Add("venceEm", erroValidade);
        }
        else
        {
            produto = ProdutosDoEstoque.Escolher(
                await MovimentoEstoqueQueryHandler.ProdutosAsync(estoqueDaFazenda, id, q.Tipo, atual, hoje, cancelamento), q.Produto);
            erros.Se(produto is null, "produto", q.Tipo == TipoMovimento.Saida ? "Escolha qual produto saiu." : "Escolha qual produto você contou.");
            erros.Juntar(q.Tipo == TipoMovimento.Saida
                ? ServicoEstoque.ValidarSaida(kg, q.Motivo, q.Descricao, q.Data, hoje)
                : ServicoEstoque.ValidarContagem(null, kg, q.Data, hoje));
        }
        if (erros.Algum) return erros.Falha<AvisoDto>();

        var valor = q.Tipo == TipoMovimento.Compra ? Numeros.Ler(q.Valor) : null;
        if (atual is not null)
        {
            var ultima = await alteracoes.UltimaAsync(id, atual.Registro, atual.Id, cancelamento);
            switch (await estoque.CorrigirAsync(id, q.Tipo, atual.Id, produto!, kg!.Value, valor, q.Motivo, q.Descricao, q.Data!.Value, usuario.Id, q.Versao,
                        new DetalhesDaCompra(kgSaco, q.VenceEm), cancelamento))
            {
                case ResultadoCorrecao.NaoEncontrado: return BaseResult<AvisoDto>.NaoEncontrado("Lançamento não encontrado.");
                case ResultadoCorrecao.AlteradoPorOutro: return BaseResult<AvisoDto>.CreateFailure(frases.Custos.AlteradoPorOutro, TipoErro.Conflito);
            }
            return BaseResult<AvisoDto>.CreateSuccess(new(T.Corrigido, ServicoAlteracoes.AvisoDaCorrecao(ultima,
                await alteracoes.UltimaAsync(id, atual.Registro, atual.Id, cancelamento), hoje)), T.Corrigido);
        }
        var gravou = q.Tipo switch
        {
            TipoMovimento.Compra => await estoque.RegistrarCompraAsync(id, produto!, kg!.Value, valor!.Value, q.Data!.Value, usuario.Id, q.Envio,
                new DetalhesDaCompra(kgSaco, q.VenceEm), cancelamento),
            TipoMovimento.Saida => await estoque.RegistrarSaidaAsync(id, produto!, kg!.Value, q.Motivo!.Value, q.Descricao, q.Data!.Value, usuario.Id, q.Envio,
                cancelamento),
            _ => await estoque.RegistrarContagemAsync(id, produto!, kg!.Value, q.Data!.Value, usuario.Id, q.Envio, cancelamento),
        };
        if (!gravou) return BaseResult<AvisoDto>.CreateSuccess(new(T.Duplicado, JaRegistrado: true), T.Duplicado);
        if (q.Tipo == TipoMovimento.Compra)
            return BaseResult<AvisoDto>.CreateSuccess(new(T.CompraSalva,
                (kgSaco is { } saco ? $"{QuantidadeDaComida.Sacos(kg!.Value / saco, saco, frases.Gado)} ({Numeros.Kg(kg.Value)})" : Numeros.Kg(kg!.Value))
                + $" por {Numeros.Reais(valor!.Value)}: {Numeros.Reais(kg.Value > 0 ? valor.Value / kg.Value : 0)} por kg.",
                Destaque: T.CompraSalva.TrimEnd('.')), T.CompraSalva);
        var salvo = q.Tipo == TipoMovimento.Saida ? T.SaidaSalva : T.ContagemSalva;
        return BaseResult<AvisoDto>.CreateSuccess(new(salvo, Destaque: salvo.Split('.')[0]), salvo);
    }

    /// <summary>A compra em sacos: os sacos vezes o peso de cada um. Os erros vão nos dois campos.</summary>
    private (decimal? Kg, decimal? KgSaco) Sacos(string? sacos, string? kgSaco, Erros erros)
    {
        var quantos = Numeros.Ler(sacos);
        var peso = Numeros.Ler(kgSaco);
        erros.Se(quantos is not (> 0 and <= 100_000), "sacos", T.ErroSacos).Se(peso is not (> 0 and <= 2000), "kgSaco", T.ErroKgSaco);
        return quantos is > 0 and <= 100_000 && peso is > 0 and <= 2000 ? (Math.Round(quantos.Value * peso.Value, 3), Math.Round(peso.Value, 2)) : (null, null);
    }

    public async Task<BaseResult<AvisoDto>> Handle(ExcluirMovimentoEstoqueCommand q, CancellationToken cancelamento)
    {
        var id = contexto.Id;
        if (await estoque.ObterAsync(id, q.Tipo, q.Movimento, cancelamento) is not { } atual || atual.Rastro.Excluido
            || !await estoque.ExcluirAsync(id, q.Tipo, atual.Id, usuario.Id, cancelamento))
            return BaseResult<AvisoDto>.NaoEncontrado("Lançamento não encontrado.");
        return BaseResult<AvisoDto>.CreateSuccess(new(T.Excluido,
            $"{q.Tipo.Nome()} de {atual.Produto.NomeNaTela}, {Numeros.Kg(atual.Kg)}, {Formatos.Data(atual.Data, relogio.Hoje)}."), T.Excluido);
    }
}

/// <summary>
/// O estoque mínimo (porta dos POST de <c>Estoque/Minimo</c>): mudar troca no lugar; tirar guarda com <c>cancelado_em</c>.
/// Só produto que está no estoque (o do pedido pode ser qualquer coisa: 404).
/// </summary>
public sealed class MinimoEstoqueCommandHandlers(ContextoDaFazenda contexto, RepositorioEstoque estoque, EstoqueDaFazenda estoqueDaFazenda,
    IUsuarioAtual usuario, Frases frases, Relogio relogio) :
    IRequestHandler<DefinirMinimoCommand, BaseResult<AvisoDto>>,
    IRequestHandler<TirarMinimoCommand, BaseResult<AvisoDto>>
{
    private async Task<ProdutoRacao?> ProdutoAsync(string? valor, CancellationToken cancelamento) =>
        ProdutosDoEstoque.Escolher((await estoqueDaFazenda.SituacaoAsync(contexto.Id, relogio.Hoje, cancelamento)).Select(s => s.Produto), valor);

    public async Task<BaseResult<AvisoDto>> Handle(DefinirMinimoCommand q, CancellationToken cancelamento)
    {
        if (await ProdutoAsync(q.Produto, cancelamento) is not { } produto) return BaseResult<AvisoDto>.NaoEncontrado("Produto não encontrado no estoque.");
        var kg = Numeros.Ler(q.Kg);
        var erros = ServicoEstoque.ValidarMinimo(kg);
        if (erros.Count > 0) return new Erros().Juntar(erros).Falha<AvisoDto>();
        await estoque.DefinirMinimoAsync(contexto.Id, produto, kg!.Value, usuario.Id, cancelamento);
        var t = frases.Estoque;
        return BaseResult<AvisoDto>.CreateSuccess(new(t.MinimoSalvo,
            $"{produto.NomeNaTela}: {Frases.Preencher(t.MinimoNaTela, ("minimo", Numeros.Kg(kg.Value))).ToLowerInvariant()}"), t.MinimoSalvo);
    }

    public async Task<BaseResult<AvisoDto>> Handle(TirarMinimoCommand q, CancellationToken cancelamento)
    {
        if (await ProdutoAsync(q.Produto, cancelamento) is not { } produto || !await estoque.TirarMinimoAsync(contexto.Id, produto, usuario.Id, cancelamento))
            return BaseResult<AvisoDto>.NaoEncontrado("Esse produto não tem estoque mínimo.");
        return BaseResult<AvisoDto>.CreateSuccess(new(frases.Estoque.MinimoTirado, produto.NomeNaTela), frases.Estoque.MinimoTirado);
    }
}

/// <summary>
/// Palma e capineira no campo (porta dos POST de <c>Estoque/Campo</c>): guardar a reserva, o corte (entra no estoque sem
/// custo e baixa a reserva; o reenvio não lança duas vezes), a nova estimativa e tirar da lista.
/// </summary>
public sealed class CampoCommandHandlers(ContextoDaFazenda contexto, RepositorioVendaEComida campo, ItensDaFazenda itens, IUsuarioAtual usuario,
    Frases frases, Relogio relogio) :
    IRequestHandler<NovaReservaCommand, BaseResult<AvisoDto>>,
    IRequestHandler<CortarReservaCommand, BaseResult<AvisoDto>>,
    IRequestHandler<EstimarReservaCommand, BaseResult<AvisoDto>>,
    IRequestHandler<TirarReservaCommand, BaseResult<AvisoDto>>
{
    private async Task<ReservaNoCampo?> ReservaAsync(long id, CancellationToken cancelamento) =>
        (await campo.ReservasAsync(contexto.Id, cancelamento)).FirstOrDefault(r => r.Id == id);

    public async Task<BaseResult<AvisoDto>> Handle(NovaReservaCommand q, CancellationToken cancelamento)
    {
        var toneladas = Numeros.Ler(q.Toneladas);
        var erros = new Erros()
            .Se(q.Tipo is null, "tipo", "Escolha palma ou capineira.")
            .Se(string.IsNullOrWhiteSpace(q.Nome) || q.Nome.Trim().Length > 60, "nome", "Dê um nome de até 60 letras, ex.: palmal da sede.")
            .Se(toneladas is null or <= 0 or > 100_000, "toneladas", "Informe quantas toneladas acha que tem para cortar, ex.: 40.");
        if (q.Area is { } a && await itens.AreaAsync(a, cancelamento) is not { Tipo: not TipoArea.Represa }) erros.Add("area", "Escolha um pasto da lista.");
        if (erros.Algum) return erros.Falha<AvisoDto>();
        await campo.CriarReservaAsync(contexto.Id, q.Tipo!.Value, q.Nome!, q.Area, Math.Round(toneladas!.Value, 1), relogio.Hoje, usuario.Id, q.Envio,
            cancelamento);
        return BaseResult<AvisoDto>.CreateSuccess(new("Reserva no campo guardada.", "Ela já conta na autonomia da fazenda."), "Reserva no campo guardada.");
    }

    public async Task<BaseResult<AvisoDto>> Handle(CortarReservaCommand q, CancellationToken cancelamento)
    {
        if (await ReservaAsync(q.Reserva, cancelamento) is null) return BaseResult<AvisoDto>.NaoEncontrado("Reserva não encontrada.");
        var kg = Numeros.Ler(q.Kg);
        var erros = new Erros()
            .Se(kg is null or <= 0, "kg", "Informe quantos kg foram cortados, ex.: 800.")
            .Se(q.Data is null || q.Data > relogio.Hoje, "data", "Informe o dia do corte (até hoje).");
        if (erros.Algum) return erros.Falha<AvisoDto>();
        if (!await campo.CortarAsync(contexto.Id, q.Reserva, q.Data!.Value, Math.Round(kg!.Value, 1), usuario.Id, q.Envio, cancelamento))
            return BaseResult<AvisoDto>.CreateSuccess(new(frases.SemSinal.JaRegistrado, JaRegistrado: true), frases.SemSinal.JaRegistrado);
        return BaseResult<AvisoDto>.CreateSuccess(new("Corte registrado.", $"{Numeros.Kg(kg.Value)} saíram do campo e entraram no estoque.",
            Destaque: "Corte registrado"), "Corte registrado.");
    }

    public async Task<BaseResult<AvisoDto>> Handle(EstimarReservaCommand q, CancellationToken cancelamento)
    {
        if (await ReservaAsync(q.Reserva, cancelamento) is null) return BaseResult<AvisoDto>.NaoEncontrado("Reserva não encontrada.");
        if (Numeros.Ler(q.Toneladas) is not { } t || t is <= 0 or > 100_000) return Erros.Campo<AvisoDto>("toneladas", "Informe as toneladas, ex.: 40.");
        await campo.EstimarAsync(contexto.Id, q.Reserva, Math.Round(t, 1), relogio.Hoje, cancelamento);
        return BaseResult<AvisoDto>.CreateSuccess(new("Estimativa atualizada."), "Estimativa atualizada.");
    }

    public async Task<BaseResult<AvisoDto>> Handle(TirarReservaCommand q, CancellationToken cancelamento)
    {
        if (await ReservaAsync(q.Reserva, cancelamento) is null) return BaseResult<AvisoDto>.NaoEncontrado("Reserva não encontrada.");
        await campo.TirarReservaAsync(contexto.Id, q.Reserva, usuario.Id, cancelamento);
        return BaseResult<AvisoDto>.CreateSuccess(new("Reserva tirada da lista.", "O que já foi cortado continua no estoque."), "Reserva tirada da lista.");
    }
}

/// <summary>
/// Os avisos do estoque por e-mail: cada pessoa da fazenda pede para si (o suporte não pede em nome de ninguém: 404).
/// Sem e-mail na conta, não há para onde mandar.
/// </summary>
public sealed class AvisosDoEstoqueCommandHandlers(ContextoDaFazenda contexto, RepositorioAvisosDoEstoque avisos, RepositorioUsuarios usuarios,
    IUsuarioAtual usuario, Frases frases) :
    IRequestHandler<PedirAvisosDoEstoqueCommand, BaseResult<AvisoDto>>,
    IRequestHandler<PararAvisosDoEstoqueCommand, BaseResult<AvisoDto>>
{
    private const string NaoEncontrada = "Fazenda não encontrada.";
    private FrasesEstoque T => frases.Estoque;

    public async Task<BaseResult<AvisoDto>> Handle(PedirAvisosDoEstoqueCommand request, CancellationToken cancelamento)
    {
        if (!contexto.Fazenda.EhDaFazenda(usuario.Id)) return BaseResult<AvisoDto>.NaoEncontrado(NaoEncontrada);
        if (string.IsNullOrWhiteSpace((await usuarios.ObterAsync(usuario.Id, cancelamento))?.Email))
            return BaseResult<AvisoDto>.CreateFailure(T.AvisosEmailSemEmail);
        return await avisos.PedirAsync(contexto.Id, usuario.Id, cancelamento)
            ? BaseResult<AvisoDto>.CreateSuccess(new(T.AvisosEmailPedido), T.AvisosEmailPedido)
            : BaseResult<AvisoDto>.CreateSuccess(new(T.AvisosEmailJaPedido, JaRegistrado: true), T.AvisosEmailJaPedido);
    }

    public async Task<BaseResult<AvisoDto>> Handle(PararAvisosDoEstoqueCommand request, CancellationToken cancelamento)
    {
        if (!contexto.Fazenda.EhDaFazenda(usuario.Id)) return BaseResult<AvisoDto>.NaoEncontrado(NaoEncontrada);
        await avisos.PararAsync(contexto.Id, usuario.Id, cancelamento);
        return BaseResult<AvisoDto>.CreateSuccess(new(T.AvisosEmailParado), T.AvisosEmailParado);
    }
}
