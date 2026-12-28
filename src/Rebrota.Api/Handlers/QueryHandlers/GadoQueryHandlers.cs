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

/// <summary>"Rebanho" (porta do <c>Gado/Index</c>): os lotes, o leite da semana, o gráfico do peso e, para quem vê dinheiro, as contas.</summary>
public sealed class RebanhoQueryHandler(ContextoDaFazenda contexto, RepositorioGado gado, ServicoGado regra, RepositorioLeite leite,
    ContasDosLotes contas, ServicoResultadoDoLote regraConta, Frases frases, Relogio relogio) : IRequestHandler<RebanhoQuery, BaseResult<RebanhoDto>>
{
    public async Task<BaseResult<RebanhoDto>> Handle(RebanhoQuery request, CancellationToken cancelamento)
    {
        var id = contexto.Id;
        var hoje = relogio.Hoje;
        var lotes = await gado.ListarDaFazendaAsync(id, cancelamento);
        var encerrados = await gado.EncerradosAsync(id, cancelamento);
        var doLeite = new Dictionary<Guid, ResumoLeite>();
        if (lotes.Any(l => l.Finalidade == FinalidadeLote.Leite))
        {
            var producoes = await leite.DaFazendaAsync(id, hoje.AddDays(-2 * ServicoLeite.DiasDaMedia), cancelamento);
            foreach (var l in lotes.Where(l => l.Finalidade == FinalidadeLote.Leite))
                doLeite[l.Id] = ServicoLeite.Resumir(producoes.Where(p => p.LoteId == l.Id), hoje);
        }
        var linhas = new Dictionary<Guid, LinhaDaConta>();
        GadoQueDa? ganhos = null;
        if (contexto.VeDinheiro)
        {
            var dosLotes = await contas.DaFazendaAsync(contexto.Fazenda, cancelamento);
            foreach (var c in dosLotes) linhas[c.Lote.Id] = LinhaDaConta.De(c, regraConta, frases.ResultadoLote);
            ganhos = GadoQueDa.Montar(dosLotes, regraConta, frases.ResultadoLote);
        }
        var pesagens = await gado.PesagensDosLotesAsync(lotes.Select(l => l.Id), cancelamento);
        return BaseResult<RebanhoDto>.CreateSuccess(new(hoje,
            [.. lotes.Select(l => new LoteNoRebanhoDto(l, doLeite.GetValueOrDefault(l.Id), linhas.GetValueOrDefault(l.Id)))],
            encerrados, regra.Lotacao(lotes.Select(l => new LoteParaLotacao(l.Quantidade, l.PesoKg))),
            GraficoPeso.Montar(lotes.Select(l => (l.Nome, pesagens.GetValueOrDefault(l.Id) ?? (IReadOnlyList<Pesagem>)[])), hoje),
            contexto.VeDinheiro, ganhos, contexto.SoLeitura, contexto.EmNomeDe), "Rebanho.");
    }
}

/// <summary>
/// "Cadastrar lote" (porta do <c>Gado/Novo</c>): a primeira pergunta sem resposta válida. Resposta enviada e inválida
/// volta com a mensagem do campo; pergunta ainda não respondida, limpa.
/// </summary>
public sealed class NovoLoteQueryHandler(ContextoDaFazenda contexto, RepositorioGado gado, RepositorioAreas areas)
    : IRequestHandler<NovoLoteQuery, BaseResult<NovoLoteDto>>
{
    public const int Passos = 4;

    public async Task<BaseResult<NovoLoteDto>> Handle(NovoLoteQuery request, CancellationToken cancelamento)
    {
        var passo = await PassoAsync(gado, contexto.Id, request.Nome, request.Categoria, request.Quantidade, request.NomeEnviado,
            request.QuantidadeEnviada, cancelamento);
        var numero = passo.Passo;
        if (request.Para is >= 1 and < Passos && request.Para < numero) numero = request.Para.Value;
        IReadOnlyList<PastoDaCercaDto> lista = numero == Passos
            ? [.. (await areas.ListarDoProdutorAsync(contexto.Id, cancelamento)).Select(CercasDaFazenda.Pasto)]
            : [];
        return BaseResult<NovoLoteDto>.CreateSuccess(new(numero, passo.Campos, lista,
            passo.Categoria is { } c ? c.Especie().ExemploPeso() : null, passo.Categoria?.PodeDarLeite() == true), $"Pergunta {numero} de {Passos}.");
    }

    /// <summary>Em que pergunta está e o que já foi lido (a categoria e a quantidade valem só quando o passo passou delas).</summary>
    public sealed record PassoLido(int Passo, Dictionary<string, string> Campos, CategoriaLote? Categoria, int? Quantidade);

    public static async Task<PassoLido> PassoAsync(RepositorioGado gado, Guid fazendaId, string? nome, string? categoria, string? quantidade,
        bool nomeEnviado, bool quantidadeEnviada, CancellationToken cancelamento)
    {
        static PassoLido Erro(int passo, string campo, string mensagem, CategoriaLote? categoria = null) =>
            new(passo, new() { [campo] = mensagem }, categoria, null);
        // Campo vazio chega nulo: com o nome enviado, a pessoa tocou em Continuar sem escrever, e precisa ver o porquê
        if (nome is null)
            return nomeEnviado ? Erro(1, "nome", "Escreva o nome do lote para continuar, ex.: Vacas paridas.") : new(1, [], null, null);
        var limpo = nome.Trim();
        if (limpo.Length == 0) return Erro(1, "nome", "Escreva o nome do lote para continuar, ex.: Vacas paridas.");
        if (limpo.Length > 60) return Erro(1, "nome", "Use um nome mais curto (até 60 letras).");
        if (await gado.NomeEmUsoAsync(fazendaId, limpo, cancelamento)) return Erro(1, "nome", "Já existe um lote com esse nome nesta fazenda.");

        if (categoria is null) return new(2, [], null, null);
        if (!RotulosGado.TentarLer(categoria, out var lida)) return Erro(2, "categoria", "Escolha um dos tipos de animal.");

        if (quantidade is null)
            return quantidadeEnviada ? Erro(3, "quantidade", "Escreva quantos animais tem o lote, ex.: 40.", lida) : new(3, [], lida, null);
        var numero = Numeros.Ler(quantidade);
        if (numero is null || numero != Math.Floor(numero.Value) || numero < 1 || numero > 100000)
            return Erro(3, "quantidade", "Informe quantos animais tem o lote, só com números, ex.: 40.", lida);
        return new(Passos, [], lida, (int)numero.Value);
    }
}

/// <summary>
/// A ficha do lote (porta do <c>OnGet</c> de <c>Gado/Lote</c>): onde está, peso e ganho, o leite, o que come (com o custo
/// da arroba só com a ração e a comparação entre rações), a água, a nota do corpo, a saúde, o gráfico e o histórico.
/// </summary>
public sealed class LoteDetalheQueryHandler(ContextoDaFazenda contexto, ItensDaFazenda itens, RepositorioGado gado,
    ServicoGado regra, ServicoGanho ganho, ServicoPalma palma, RepositorioEscore escores, ServicoEscore regraEscore, RepositorioCustos custos,
    ServicoCustos regraCustos, RepositorioProtocolo protocolos, ServicoProtocolo regraProtocolo, RepositorioDespesas despesas, RepositorioSaude saude,
    RepositorioAgua agua, RepositorioLeite leite, ServicoLeite regraLeite, RepositorioEstoque estoque, Frases frases, ContasDosLotes contasDosLotes,
    PracasDaFazenda pracas, ServicoSuplementoQuePaga regraSuplemento, ServicoResultadoDoLote regraConta, ComparadorDoLote comparador,
    RepositorioChuva chuva, ServicoCenariosDeChuva regraCenarios, EstoqueDaFazenda estoqueDaFazenda, Relogio relogio)
    : IRequestHandler<LoteDetalheQuery, BaseResult<LoteDetalheDto>>
{
    public async Task<BaseResult<LoteDetalheDto>> Handle(LoteDetalheQuery request, CancellationToken cancelamento)
    {
        if (await itens.LoteAsync(request.LoteId, cancelamento, incluirEncerrados: true) is not { } lote)
            return BaseResult<LoteDetalheDto>.NaoEncontrado("Lote não encontrado.");
        var id = lote.Id;
        var fazenda = contexto.Fazenda;
        var hoje = relogio.Hoje;
        var dinheiro = contexto.VeDinheiro;
        var eventos = (await saude.EventosAsync(fazenda.Id, cancelamento)).Where(e => e.LoteId == id).ToList();
        var resumo = (await gado.ResumoAsync(id, cancelamento))!;
        var aguaDoLote = lote.Ativo ? await agua.AguaDoLoteAsync(fazenda.Id, id, cancelamento) : null;
        var locais = await gado.LocaisAsync(id, cancelamento);
        var pesagens = await gado.PesagensAsync(id, cancelamento);
        var suplementos = await gado.SuplementosAsync(id, cancelamento);
        var emUso = suplementos.Where(s => s.EmUso).ToList();

        ResumoLeite? resumoLeite = null;
        IReadOnlyList<string> frasesLeite = [], frasesDinheiroLeite = [];
        var notaCustoLeite = false;
        if (lote.Finalidade == FinalidadeLote.Leite)
        {
            var producoes = (await leite.DoLoteAsync(id, 30, cancelamento)).Where(p => !p.Rastro.Excluido).Select(p => p.Producao).ToList();
            resumoLeite = ServicoLeite.Resumir(producoes, hoje);
            frasesLeite = regraLeite.FrasesDoLeite(resumoLeite, hoje);
            if (dinheiro)
            {
                var custoLeite = ServicoLeite.Custo(emUso, lote.Quantidade, await estoque.ComprasAsync(fazenda.Id, cancelamento), resumoLeite.LitrosDia);
                frasesDinheiroLeite = regraLeite.FrasesDoDinheiro(resumoLeite, custoLeite,
                    ServicoLeite.PrecoDoLitro(await leite.VendasValendoAsync(fazenda.Id, cancelamento), hoje));
                notaCustoLeite = custoLeite.PorLitro is not null;
            }
        }
        var conta = ServicoResultadoDoLote.ServePara(lote) && dinheiro ? await contasDosLotes.DoLoteAsync(fazenda, id, cancelamento) : null;

        // "O suplemento se paga?": o custo do dia de cada suplemento com preço e o ganho a mais que paga, pela arroba de hoje
        // (gado de corte; no leite, a conta é a do litro)
        var sePaga = new Dictionary<long, string>();
        if (lote.Ativo && lote.Finalidade == FinalidadeLote.Corte && dinheiro
            && emUso.Any(s => s.PrecoKg is > 0 && ServicoSuplementoQuePaga.Tipos.Contains(s.Tipo)) && resumo.PesoKg is > 0)
        {
            var arroba = conta?.Arroba?.Preco ?? (ServicoResultadoDoLote.CotacaoDaVenda(lote.Categoria) is { } cotacao
                ? (await pracas.CarregarAsync(fazenda, cotacao, cancelamento))?.Sugerida?.Preco : null);
            foreach (var s in emUso.Where(s => ServicoSuplementoQuePaga.Tipos.Contains(s.Tipo)))
                if (regraSuplemento.DoLote(s, resumo.PesoKg, arroba) is { } dose) sePaga[s.Id] = regraSuplemento.NoLote(dose);
        }
        var adaptacao = new Dictionary<long, string>();
        if (emUso.Any(s => s.ProtocoloId is not null))
        {
            var lista = await protocolos.ListarAsync(fazenda.Id, cancelamento);
            foreach (var s in emUso.Where(s => s.ProtocoloId is not null))
                if (lista.FirstOrDefault(p => p.Id == s.ProtocoloId) is { } p && regraProtocolo.Hoje(p, s.Desde, resumo.PesoKg, hoje) is { } deHoje)
                    adaptacao[s.Id] = deHoje.Frase;
        }
        // O que ele come e o estoque não desconta (comprado com outro nome ou outro tipo, ou sem compra)
        var foraDoEstoque = lote.Ativo && emUso.Count > 0
            ? (await estoqueDaFazenda.CalcularAsync(fazenda.Id, hoje, cancelamento)).SemEstoque
                .Where(c => c.LoteId == id && c.SuplementoId is not null)
                .ToDictionary(c => c.SuplementoId!.Value, c => ComidaForaDoEstoque.Aviso(c, fazenda.Id, contexto.SoLeitura, frases.Estoque))
            : [];
        var notas = await escores.DoLoteAsync(id, 4, cancelamento);

        var recente = ganho.GanhoRecente(pesagens);
        var projecao = ganho.Projetar(pesagens, hoje);
        string? fraseCusto = null, fraseCustoFixo = null;
        IReadOnlyList<string> comidaAteAChuva = [];
        var pedirPreco = false;
        if (dinheiro)
        {
            if (recente is not null && ganho.CustoPorArroba(recente, suplementos) is { } custo) fraseCusto = ganho.FraseCusto(custo);
            // A comida do lote até a chuva pegar, pelas datas em que ela pegou aqui (ano bom, normal e seco)
            if (lote.Ativo && await comparador.ComidaAsync(lote.FazendaId, lote.Id, hoje, cancelamento) is { ReaisDia: > 0 } comida)
            {
                var chuvaDaFazenda = await chuva.ChuvaAsync(lote.FazendaId, ServicoPainel.InicioDoHistorico, hoje, cancelamento);
                var epoca = EpocaDasChuvas.Da(chuvaDaFazenda, hoje);
                var invernos = ServicoInverno.AnoAAno(chuvaDaFazenda, epoca, hoje);
                comidaAteAChuva = [.. ServicoCenariosDeChuva.Cenarios(invernos, epoca, hoje)
                    .Select(c => regraCenarios.Comida(c, comida.ReaisDia * (c.Ate.DayNumber - hoje.DayNumber), hoje))];
            }
            else pedirPreco = recente is not null && ServicoGanho.FaltaPreco(recente, suplementos);
            if (recente is not null && lote.Ativo)
            {
                var lotesNoCusto = await custos.LotesAsync(fazenda.Id, cancelamento);
                // Os custos fixos e as idas à fazenda do período entram juntos, divididos pelo peso
                var idas = (await despesas.ValendoAsync(fazenda.Id, cancelamento)).Where(d => d.EhDeslocamento).ToList();
                if (lotesNoCusto.FirstOrDefault(l => l.Id == id) is { } esteLote
                    && regraCustos.FixoPorArroba(await custos.ListarAsync(fazenda.Id, cancelamento), esteLote, lotesNoCusto, recente, idas) is { } fixo)
                    fraseCustoFixo = regraCustos.FraseArroba(fixo, ganho.CustoPorArroba(recente, suplementos),
                        idas.Any(d => d.Data >= recente.Inicio && d.Data < recente.Fim));
            }
        }

        // Lotes parecidos: mesma categoria, mesma fazenda
        var parecidos = (await gado.ListarDaFazendaAsync(fazenda.Id, cancelamento)).Where(l => l.Id != id && l.Categoria == lote.Categoria).ToList();
        var pesagensParecidos = await gado.PesagensDosLotesAsync(parecidos.Select(l => l.Id), cancelamento);
        var suplementosParecidos = await gado.SuplementosDosLotesAsync(parecidos.Select(l => l.Id), cancelamento);
        var comparacao = ganho.Comparacao(pesagens, suplementos, parecidos.Select(l =>
            new OutroLote(l.Nome, pesagensParecidos.GetValueOrDefault(l.Id) ?? [], suplementosParecidos.GetValueOrDefault(l.Id) ?? [])));

        var criado = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(lote.CriadoEm, relogio.Fuso).DateTime);
        var alteracoes = await gado.AlteracoesAsync(id, cancelamento);
        IReadOnlyList<EventoLote> historico = [.. regra.Historico(criado, locais).Concat(ganho.Historico(pesagens, suplementos))
            .Concat(regra.HistoricoDeEdicoes(alteracoes, lote)).OrderByDescending(e => e.Data).ThenByDescending(e => e.Tipo)];

        return BaseResult<LoteDetalheDto>.CreateSuccess(new(
            lote, resumo, hoje, contexto.SoLeitura, contexto.EmNomeDe, dinheiro, aguaDoLote,
            resumoLeite, frasesLeite, frasesDinheiroLeite, notaCustoLeite,
            conta is null ? null : ContaDoLoteNaTela.Montar(conta, regraConta, frases, hoje),
            [.. emUso.Select(s => new ComidaDoLoteDto(s, QuantidadeDaComida.Texto(s, frases.Gado), adaptacao.GetValueOrDefault(s.Id), sePaga.GetValueOrDefault(s.Id),
                foraDoEstoque.GetValueOrDefault(s.Id)))],
            lote.Ativo ? palma.SemFibra(emUso) : null,
            notas, regraEscore.Frases(notas, lote.Categoria, hoje),
            [.. pesagens.OrderByDescending(p => p.Data).ThenByDescending(p => p.Id)], ServicoSaude.PerdendoPeso(pesagens),
            ganho.FraseGanho(recente, hoje), recente is null ? null : Math.Round(recente.GanhoPorDia, 2, MidpointRounding.AwayFromZero),
            projecao, ganho.FrasesProjecao(projecao, pesagens, hoje), fraseCusto, fraseCustoFixo, pedirPreco, comidaAteAChuva, comparacao,
            [.. eventos.Take(3)], ServicoSaude.Doses(eventos, hoje),
            dinheiro ? [.. (await despesas.ValendoAsync(fazenda.Id, cancelamento)).Where(d => d.LoteId == id)] : [],
            GraficoPeso.Montar([(lote.Nome, pesagens)], hoje), historico), lote.Nome);
    }
}

/// <summary>O que vem preenchido em "Editar lote" (porta do <c>OnGet</c> de <c>Gado/Editar</c>).</summary>
public sealed class EditarLoteQueryHandler(ItensDaFazenda itens, RepositorioGado gado, Relogio relogio)
    : IRequestHandler<EditarLoteQuery, BaseResult<EditarLoteDto>>
{
    public async Task<BaseResult<EditarLoteDto>> Handle(EditarLoteQuery request, CancellationToken cancelamento)
    {
        if (await itens.LoteAsync(request.LoteId, cancelamento) is not { } lote) return BaseResult<EditarLoteDto>.NaoEncontrado("Lote não encontrado.");
        var locais = await gado.LocaisAsync(lote.Id, cancelamento);
        var chegou = locais.FirstOrDefault(l => l.Aberto)?.Desde;
        return BaseResult<EditarLoteDto>.CreateSuccess(new(lote.Nome, lote.Categoria.Banco(), lote.Quantidade, lote.Finalidade.Banco(),
            lote.Categoria.PodeDarLeite(), relogio.Hoje, chegou, ServicoGado.QuantidadeMudaDesde(locais)), lote.Nome);
    }
}

/// <summary>"Mudar de área" (porta do <c>OnGet</c> de <c>Gado/Mudar</c>): as áreas e os currais com quantas cabeças cabem.</summary>
public sealed class MudarLoteQueryHandler(ContextoDaFazenda contexto, ItensDaFazenda itens, RepositorioGado gado, RepositorioAreas areas,
    RepositorioCurrais currais, RepositorioParametros parametros, Relogio relogio) : IRequestHandler<MudarLoteQuery, BaseResult<MudarLoteDto>>
{
    public async Task<BaseResult<MudarLoteDto>> Handle(MudarLoteQuery request, CancellationToken cancelamento)
    {
        if (await itens.LoteAsync(request.LoteId, cancelamento) is not { } lote) return BaseResult<MudarLoteDto>.NaoEncontrado("Lote não encontrado.");
        var atual = (await gado.LocaisAsync(lote.Id, cancelamento)).FirstOrDefault(l => l.Aberto);
        var numeros = await parametros.ParametrosAsync(contexto.Id, cancelamento);
        var lista = (await currais.ListarAsync(contexto.Id, cancelamento))
            .Select(c => new CurralNaEscolhaDto(c.Id, c.Nome, ServicoCurral.Capacidade(c, numeros), c.Cabecas)).ToList();
        return BaseResult<MudarLoteDto>.CreateSuccess(new(lote.Nome, atual, await areas.ListarDoProdutorAsync(contexto.Id, cancelamento), lista,
            relogio.Hoje), lote.Nome);
    }
}

/// <summary>A pesagem (porta do <c>OnGet</c> de <c>Gado/Pesagem</c>): nova (hoje, o lote todo) ou a correção de uma pesagem.</summary>
public sealed class PesagemQueryHandler(ItensDaFazenda itens, RepositorioGado gado, Relogio relogio) : IRequestHandler<PesagemQuery, BaseResult<PesagemDto>>
{
    public async Task<BaseResult<PesagemDto>> Handle(PesagemQuery request, CancellationToken cancelamento)
    {
        if (await itens.LoteAsync(request.LoteId, cancelamento) is not { } lote) return BaseResult<PesagemDto>.NaoEncontrado("Lote não encontrado.");
        Pesagem? corrigindo = null;
        if (request.Corrigir is { } corrigir
            && (corrigindo = (await gado.PesagensAsync(lote.Id, cancelamento)).FirstOrDefault(p => p.Id == corrigir)) is null)
            return BaseResult<PesagemDto>.NaoEncontrado("Pesagem não encontrada.");
        var hoje = relogio.Hoje;
        return BaseResult<PesagemDto>.CreateSuccess(new(lote.Nome, corrigindo?.Data ?? hoje,
            corrigindo?.PesoMedioKg.ToString("0.#", Numeros.PtBr), corrigindo?.QtdAnimais ?? lote.Quantidade, lote.Quantidade,
            lote.Categoria.Especie().ExemploPeso(), corrigindo?.Id, hoje, lote.Categoria), lote.Nome);
    }
}

/// <summary>
/// As perguntas de um toque sobre a comida dos lotes, com a mesma conta do estoque da autonomia. Quem só lê não responde:
/// nenhuma pergunta.
/// </summary>
public sealed class PerguntasDaComidaQueryHandler(ContextoDaFazenda contexto, AutonomiaDaFazendaWeb autonomia, ComidaDosLotesWeb comida, Relogio relogio)
    : IRequestHandler<PerguntasDaComidaQuery, BaseResult<PerguntasDaComidaDto>>
{
    public async Task<BaseResult<PerguntasDaComidaDto>> Handle(PerguntasDaComidaQuery request, CancellationToken cancelamento)
    {
        if (contexto.SoLeitura) return BaseResult<PerguntasDaComidaDto>.CreateSuccess(new([]));
        var entradas = await autonomia.EntradasAsync(contexto.Id, relogio.Hoje, cancelamento);
        var perguntas = await comida.PerguntasAsync(entradas, cancelamento);
        return BaseResult<PerguntasDaComidaDto>.CreateSuccess(new([.. perguntas.Where(p => request.LoteId is null || p.LoteId == request.LoteId)]));
    }
}
