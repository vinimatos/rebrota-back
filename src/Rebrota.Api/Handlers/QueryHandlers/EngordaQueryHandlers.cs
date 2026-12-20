using System.Text.Json;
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

/// <summary>O que as telas da engorda repetem: o lote para escolher, a entrada do lote e os números como a tela mostra.</summary>
public static class Engordas
{
    public static LoteDaEngordaDto Lote(LoteResumo l) => new(l.Id, l.Nome, l.Quantidade, l.PesoKg is { } p ? Numeros.Kg(p) : null, l.Lugar);

    public static IReadOnlyList<ItemDaEntradaDto> Entrada(IReadOnlyList<ItemEntrada> feito) =>
        [.. Enum.GetValues<ItemEntrada>().Select(i => new ItemDaEntradaDto(i, i.Nome(), feito.Contains(i)))];

    /// <summary>Um número como a tela mostra no formulário ("1,2"; nulo fica nulo).</summary>
    public static string? Texto(decimal? valor, string formato = "#,##0.##") => valor?.ToString(formato, Numeros.PtBr);

    public static string Inicio(Guid fazendaId) => $"/fazenda/{fazendaId}/confinamento";
}

/// <summary>
/// O formulário da engorda (porta do <c>OnGet</c> de <c>Confinamento/Ciclo</c>): nova, com os padrões (terminação, boi
/// gordo, entra hoje, sai pelo peso), ou a planejada preenchida; a que já começou não muda (409).
/// </summary>
public sealed class EngordaFormQueryHandler(ContextoDaFazenda contexto, RepositorioCiclos ciclos, RepositorioIngredientes ingredientes,
    RepositorioGado gado, RepositorioCurrais currais, RepositorioParametros parametros, Frases frases, Relogio relogio)
    : IRequestHandler<EngordaFormQuery, BaseResult<EngordaFormDto>>
{
    public async Task<BaseResult<EngordaFormDto>> Handle(EngordaFormQuery request, CancellationToken cancelamento)
    {
        var id = contexto.Id;
        var t = frases.Confinamento;
        CicloConfinamento? atual = null;
        if (request.CicloId is { } c && (atual = await ciclos.ObterAsync(id, c, cancelamento)) is null)
            return BaseResult<EngordaFormDto>.NaoEncontrado(t.CicloNaoEncontrado);
        if (atual is { Status: not StatusCiclo.Planejado }) return BaseResult<EngordaFormDto>.CreateFailure(t.CicloNaoPlanejado, TipoErro.Conflito);
        var alimentos = await ingredientes.ComPrecoAsync(id, cancelamento);
        var lotes = (await gado.ListarDaFazendaAsync(id, cancelamento)).Where(l => l.Finalidade == FinalidadeLote.Corte || l.Id == atual?.Dados.LoteId)
            .Select(Engordas.Lote).ToList();
        var listaCurrais = (await currais.ListarAsync(id, cancelamento)).Select(x => new CurralDaEngordaDto(x.Id, x.Nome)).ToList();
        var inicio = Engordas.Inicio(id);
        var partes = (atual?.Terminacao?.Itens ?? []).ToDictionary(i => i.IngredienteId, i => Engordas.Texto(i.PctMs));
        var naDieta = alimentos.Select(a => new AlimentoDaDietaDto(a, DietaQueryHandler.Campo(a.Ingrediente.Id), partes.GetValueOrDefault(a.Ingrediente.Id)))
            .ToList();
        // Os números das ajudas das contas: a parte da diária que é comida e o consumo do gado preso
        var numeros = await parametros.ParametrosAsync(id, cancelamento);

        if (atual is not { } ciclo)
            return BaseResult<EngordaFormDto>.CreateSuccess(new(null, null, ModalidadeCiclo.Terminacao, CategoriaCotacao.BoiGordo, null, null, null, null,
                relogio.Hoje, null, "peso", null, null, null, null, null, null, naDieta, lotes, listaCurrais, null, Guid.NewGuid(), inicio, contexto.EmNomeDe,
                numeros.ParcelaAlimentacaoPct, numeros.CmsPctPv));
        var d = ciclo.Dados;
        return BaseResult<EngordaFormDto>.CreateSuccess(new(ciclo, d.Nome, d.Modalidade, d.CategoriaVenda, d.LoteId, d.CurralId,
            d.Cabecas.ToString(Numeros.PtBr), Engordas.Texto(d.PesoEntradaKg), d.DataEntrada, Engordas.Texto(d.GmdKg), d.PesoAlvoKg is null ? "data" : "peso",
            Engordas.Texto(d.PesoAlvoKg), d.DataSaida, d.Praca, Engordas.Texto(d.ConsumoPctPv), Engordas.Texto(d.ReposicaoReais), Engordas.Texto(d.DiariaReais),
            naDieta, lotes, listaCurrais, ciclo.Versao, null, $"{inicio}/plano/{ciclo.Id}", contexto.EmNomeDe, numeros.ParcelaAlimentacaoPct,
            numeros.CmsPctPv));
    }
}

/// <summary>
/// O plano de uma engorda (porta do <c>OnGet</c> de <c>Confinamento/Plano</c>): o resumo para o produtor, o cocho de
/// cada fase, a conta do técnico e os saltos de concentrado; em andamento, o peso do lote, a carência que passa da saída
/// e os alertas; encerrada, como foi. Tela de dinheiro.
/// </summary>
public sealed class PlanoDaEngordaQueryHandler(ContextoDaFazenda contexto, RepositorioCiclos ciclos, RepositorioSaude saude,
    RepositorioVendaEComida vendas, RepositorioDespesas despesas, ContasDoCiclo contas, AlertasDasEngordas alertasDasEngordas, Frases frases,
    Relogio relogio) : IRequestHandler<PlanoDaEngordaQuery, BaseResult<PlanoDaEngordaDto>>
{
    public async Task<BaseResult<PlanoDaEngordaDto>> Handle(PlanoDaEngordaQuery request, CancellationToken cancelamento)
    {
        var id = contexto.Id;
        var t = frases.Confinamento;
        var hoje = relogio.Hoje;
        if (await ciclos.ObterAsync(id, request.CicloId, cancelamento) is not { } atual)
            return BaseResult<PlanoDaEngordaDto>.NaoEncontrado(t.CicloNaoEncontrado);
        var (numeros, projetados) = await contas.ProjetarAsync(id, [atual], cancelamento);
        var plano = projetados[0];
        var projecao = plano.Projecao;
        var d = atual.Dados;
        IReadOnlyList<string> peso = [], avisosDoGanho = [], frasesResultado = [];
        string? carenciaNaSaida = null;
        var horaDePesar = false;
        ResultadoEngorda? resultado = null;
        var alertas = AlertasDaEngorda.Nenhum;

        if (atual.Status != StatusCiclo.Planejado && d.LoteId is { } lote)
        {
            var eventos = await saude.EventosAsync(id, cancelamento);
            if (atual.Status == StatusCiclo.Andamento) alertas = await alertasDasEngordas.DaEngordaAsync(id, atual.Id, hoje, true, cancelamento);
            if (plano.Ganho is { } ganho)
            {
                peso = ServicoGanhoDoCiclo.Frases(ganho, d, projecao, t, hoje, alertas.Alertas.Any(a => a.Tipo == TipoAlertaEngorda.Ganho));
                horaDePesar = ganho.HoraDePesar(hoje);
                avisosDoGanho = ServicoGanhoDoCiclo.Avisos(ganho, plano.Planejada, projecao, numeros, hoje);
                // A saída cai na carência de algum remédio do lote
                if (ServicoSaude.CarenciaAberta(eventos, lote, projecao.DataSaida) is { } carencia)
                    carenciaNaSaida = Frases.Preencher(t.CarenciaNaSaida, ("produto", carencia.Produto ?? carencia.Tipo.Nome().ToLowerInvariant()),
                        ("data", Formatos.Data(carencia.Data, hoje)), ("libera", Formatos.Data(carencia.LiberaEm!.Value, hoje)));
            }
            if (atual.Status == StatusCiclo.Encerrado)
            {
                var precos = plano.Fases.SelectMany(f => f.Itens).Select(i => i.Alimento).DistinctBy(a => a.Id).ToDictionary(a => a.Id, a => a.PrecoKg);
                resultado = ServicoSaida.Resultado(atual, await vendas.VendasAsync(id, cancelamento), await ciclos.TratosAsync(atual.Id, cancelamento),
                    precos, await despesas.ValendoAsync(id, cancelamento), eventos, plano.Planejada.Reposicao, numeros);
                frasesResultado = ServicoSaida.Frases(resultado, t, hoje);
            }
        }

        // O que falta na entrada do lote, numa frase (só em andamento)
        var falta = Enum.GetValues<ItemEntrada>().Except(atual.EntradaFeito).Select(i => i.Nome().Split(':')[0].ToLowerInvariant()).ToList();
        var entradaFalta = atual.Status == StatusCiclo.Andamento && falta.Count > 0
            ? Frases.Preencher(t.EntradaFalta, ("lista", string.Join("; ", falta))) : null;
        var f = Engordas.Inicio(id);
        var planejado = atual.Status == StatusCiclo.Planejado;
        var links = new LinksDoPlanoDto(f, planejado && !contexto.SoLeitura ? $"{f}/ciclo/{atual.Id}" : null,
            planejado && !contexto.SoLeitura ? $"{f}/comecar/{atual.Id}" : null, planejado ? $"{f}/comparar/{atual.Id}" : null,
            atual.Status == StatusCiclo.Andamento ? $"{f}/hoje/{atual.Id}" : null);

        return BaseResult<PlanoDaEngordaDto>.CreateSuccess(new(atual, projecao, plano.Fases, numeros, ServicoProjecao.Resumo(projecao, d.Cabecas, t, hoje),
            ServicoProjecao.NoCocho(projecao, t), ServicoAdaptacao.Saltos(plano.Fases, d.Modalidade, numeros), peso, horaDePesar, avisosDoGanho, carenciaNaSaida,
            resultado, frasesResultado, alertas, Engordas.Entrada(atual.EntradaFeito), entradaFalta, hoje, Guid.NewGuid(), links, hoje, contexto.SoLeitura,
            contexto.EmNomeDe));
    }
}

/// <summary>
/// Começar a engorda (porta do <c>OnGet</c> de <c>Confinamento/Comecar</c>): o lote do plano, o curral, hoje e o peso
/// mais recente do lote (ou o do plano). A engorda que já começou responde 409.
/// </summary>
public sealed class ComecarEngordaQueryHandler(ContextoDaFazenda contexto, RepositorioCiclos ciclos, RepositorioGado gado, RepositorioCurrais currais,
    Frases frases, Relogio relogio) : IRequestHandler<ComecarEngordaQuery, BaseResult<ComecarEngordaDto>>
{
    public async Task<BaseResult<ComecarEngordaDto>> Handle(ComecarEngordaQuery request, CancellationToken cancelamento)
    {
        var id = contexto.Id;
        var t = frases.Confinamento;
        if (await ciclos.ObterAsync(id, request.CicloId, cancelamento) is not { } ciclo)
            return BaseResult<ComecarEngordaDto>.NaoEncontrado(t.CicloNaoEncontrado);
        if (ciclo.Status != StatusCiclo.Planejado) return BaseResult<ComecarEngordaDto>.CreateFailure(t.ComecarNaoPlanejado, TipoErro.Conflito);
        var lotes = (await gado.ListarDaFazendaAsync(id, cancelamento)).Where(x => x.Finalidade == FinalidadeLote.Corte).ToList();
        var listaCurrais = (await currais.ListarAsync(id, cancelamento)).Select(x => new CurralDaEngordaDto(x.Id, x.Nome)).ToList();
        var d = ciclo.Dados;
        var lote = lotes.FirstOrDefault(l => l.Id == d.LoteId);
        var peso = lote?.PesoKg ?? d.PesoEntradaKg;
        return BaseResult<ComecarEngordaDto>.CreateSuccess(new(ciclo, lote?.Id, d.CurralId, relogio.Hoje, peso.ToString("#,##0.#", Numeros.PtBr),
            Engordas.Entrada(ciclo.EntradaFeito), [.. lotes.Select(Engordas.Lote)], listaCurrais, $"{Engordas.Inicio(id)}/plano/{ciclo.Id}",
            contexto.EmNomeDe, relogio.Hoje));
    }
}

/// <summary>
/// O trato do dia (porta do <c>OnGet</c> de <c>Confinamento/Hoje</c>): quanto colocar hoje antes da leitura e o que o app
/// fala em cada leitura do cocho e das fezes (pronto, para funcionar sem sinal); o trato já lançado no dia abre para
/// corrigir. Sem dinheiro: o vaqueiro também abre (o alerta do preço não vem).
/// </summary>
public sealed class TratoDoDiaQueryHandler(ContextoDaFazenda contexto, RepositorioCiclos ciclos, RepositorioGado gado, ContasDoCiclo contas,
    AlertasDasEngordas alertasDasEngordas, Frases frases, Relogio relogio) : IRequestHandler<TratoDoDiaQuery, BaseResult<TratoDoDiaDto>>
{
    public async Task<BaseResult<TratoDoDiaDto>> Handle(TratoDoDiaQuery request, CancellationToken cancelamento)
    {
        var id = contexto.Id;
        var t = frases.Confinamento;
        var hoje = relogio.Hoje;
        if (await ciclos.ObterAsync(id, request.CicloId, cancelamento) is not { } ciclo)
            return BaseResult<TratoDoDiaDto>.NaoEncontrado(t.CicloNaoEncontrado);
        var inicio = Engordas.Inicio(id);
        TratoDoDiaDto Dto(string? semTrato, DiaDoTratoDto? dia) => new(ciclo, hoje, semTrato, dia, inicio, contexto.SoLeitura, contexto.EmNomeDe);
        if (ciclo.Status != StatusCiclo.Andamento || ciclo.Fases.Count == 0) return BaseResult<TratoDoDiaDto>.CreateSuccess(Dto(t.TratoNaoAndamento, null));

        var conta = await TratoDaEngorda.CarregarAsync(id, ciclo, ciclos, gado, contas, cancelamento);
        var fiqueDeOlho = await alertasDasEngordas.DaEngordaAsync(id, ciclo.Id, hoje, false, cancelamento);
        var dia = request.Data is { } d && d <= hoje && d >= ciclo.Dados.DataEntrada ? d : hoje;
        var (numeros, fases, ganho, tratos, cabecas) = (conta.Numeros, conta.Fases, conta.Ganho, conta.Tratos, conta.Cabecas);
        var existente = tratos.FirstOrDefault(x => x.Data == dia);
        var antes = ServicoTrato.Sugerir(ciclo.Dados, cabecas, fases, tratos, dia, null, null, numeros, ganho);
        var sugestoes = new Dictionary<string, IReadOnlyList<string>>();
        // Fezes normais (5) e moles (1): a fase só muda com as fezes normais
        for (var cocho = 0; cocho <= 4; cocho++)
            foreach (var (fezes, chave) in new[] { (5, 0), (1, 1) })
                sugestoes[$"c{cocho}f{chave}"] = ServicoTrato.NoCocho(
                    ServicoTrato.Sugerir(ciclo.Dados, cabecas, fases, tratos, dia, cocho, fezes, numeros, ganho), numeros, t);
        var nomes = conta.Alimentos.ToDictionary(a => a.Id, a => a.Nome);
        IReadOnlyList<string> salvo = [];
        if (existente is { } e)
        {
            var sugerido = ServicoTrato.Sugerir(ciclo.Dados, e.Dados.Cabecas, fases, tratos, dia, e.Leitura.CochoNota, e.Leitura.FezesNota, numeros, ganho);
            salvo = e.Dados.ComoSugerido
                ? ServicoTrato.NoCocho(sugerido, numeros, t)
                : [Frases.Preencher(t.TratoColocou, ("lista", ServicoDieta.Lista(
                    e.Dados.Itens.Select(i => (nomes.GetValueOrDefault(i.IngredienteId, "alimento"), i.KgMnLote)), t)))];
        }
        var digitado = existente is { Dados.ComoSugerido: false } ? existente.Dados.Itens.ToDictionary(i => i.IngredienteId, i => i.KgMnLote) : [];
        var alimentos = conta.Alimentos.Select(a => new AlimentoDoTratoDto(a.Id, a.Nome,
            digitado.TryGetValue(a.Id, out var kg) ? kg.ToString("#,##0.#", Numeros.PtBr) : null)).ToList();
        string? horaDePesar = ganho is { } g && dia == hoje && g.HoraDePesar(hoje)
            ? g.Pesagem is { } p ? Frases.Preencher(t.HoraDePesar, ("data", Formatos.Data(p.Data, hoje)))
                : Frases.Preencher(t.HoraDePesarPrimeira, ("data", Formatos.Data(ciclo.Dados.DataEntrada, hoje)))
            : null;
        var aqui = $"{inicio}/hoje/{ciclo.Id}";
        var ultimos = tratos.OrderByDescending(x => x.Data).Take(10).Select(x => new TratoNaListaDto(x.Data, Formatos.Data(x.Data, hoje),
            $"{x.Fase.Nome()} · cocho: {Nota(t.CochoNotas, x.Leitura.CochoNota)}", $"{aqui}?data={x.Data:yyyy-MM-dd}")).ToList();

        return BaseResult<TratoDoDiaDto>.CreateSuccess(Dto(null, new(dia, cabecas, antes.Dia, antes.Fase.Nome(), existente, ServicoTrato.NoCocho(antes, numeros, t),
            salvo, sugestoes,
            (int)numeros.FezesNotaMole, ServicoTrato.Alertas([.. tratos.Where(x => x.Data <= dia).Select(x => x.Leitura)], numeros, t), fiqueDeOlho,
            horaDePesar, alimentos, ultimos, existente?.Leitura.CochoNota, existente?.Leitura.FezesNota,
            existente?.Leitura.Doentes.ToString(Numeros.PtBr) ?? "0", existente?.Leitura.BebedouroLimpo,
            existente?.Leitura.SobraKg?.ToString("#,##0.#", Numeros.PtBr), existente?.Versao, existente is null ? Guid.NewGuid() : null,
            Frases.Preencher(frases.SemSinal.DescricaoTrato, ("engorda", ciclo.Nome)))));
    }

    private static string Nota(IReadOnlyList<string> notas, int nota) =>
        nota >= 0 && nota < notas.Count ? notas[nota].Split(':')[0].ToLowerInvariant() : nota.ToString(Numeros.PtBr);
}

/// <summary>O que o trato do dia precisa da engorda: os números, as fases com os preços, o ganho medido, os tratos, as cabeças de agora e os alimentos.</summary>
public sealed record TratoDaEngorda(ParametrosConfinamento Numeros, IReadOnlyList<FasePlanejada> Fases, GanhoDoCiclo? Ganho, IReadOnlyList<Trato> Tratos,
    int Cabecas, IReadOnlyList<AlimentoNaDieta> Alimentos)
{
    public static async Task<TratoDaEngorda> CarregarAsync(Guid fazendaId, CicloConfinamento ciclo, RepositorioCiclos ciclos, RepositorioGado gado,
        ContasDoCiclo contas, CancellationToken cancelamento)
    {
        var (numeros, projetados) = await contas.ProjetarAsync(fazendaId, [ciclo], cancelamento);
        var fases = projetados[0].Fases;
        var tratos = await ciclos.TratosAsync(ciclo.Id, cancelamento);
        // As cabeças de agora no lote (a morte lançada na saúde baixa o lote); sem o lote, as do começo
        var cabecas = ciclo.Dados.LoteId is { } lote && await gado.ResumoAsync(lote, cancelamento) is { } resumo ? resumo.Quantidade : ciclo.Dados.Cabecas;
        return new(numeros, fases, projetados[0].Ganho, tratos, cabecas, [.. fases.SelectMany(f => f.Itens).Select(i => i.Alimento).DistinctBy(a => a.Id)]);
    }
}

/// <summary>
/// "Vender, segurar ou confinar?" de uma engorda planejada (porta de <c>Confinamento/Comparar</c>): para um lote de corte
/// no pasto (ou um lote como o do plano), vender hoje, segurar até a mesma data e confinar com o plano. A engorda que já
/// começou responde 409 (o lote já está no curral). Tela de dinheiro.
/// </summary>
public sealed class CompararEngordaQueryHandler(ContextoDaFazenda contexto, RepositorioCiclos ciclos, RepositorioGado gado, ContasDoCiclo contas,
    ComparadorDoLote comparador, Frases frases, Relogio relogio) : IRequestHandler<CompararEngordaQuery, BaseResult<CompararEngordaDto>>
{
    public async Task<BaseResult<CompararEngordaDto>> Handle(CompararEngordaQuery request, CancellationToken cancelamento)
    {
        var id = contexto.Id;
        var t = frases.Confinamento;
        var hoje = relogio.Hoje;
        if (await ciclos.ObterAsync(id, request.CicloId, cancelamento) is not { } atual)
            return BaseResult<CompararEngordaDto>.NaoEncontrado(t.CicloNaoEncontrado);
        if (atual.Status != StatusCiclo.Planejado) return BaseResult<CompararEngordaDto>.CreateFailure(t.CicloNaoPlanejado, TipoErro.Conflito);
        var (numeros, projetados) = await contas.ProjetarAsync(id, [atual], cancelamento);
        var plano = projetados[0];
        var d = atual.Dados;
        var lotes = (await gado.ListarDaFazendaAsync(id, cancelamento))
            .Where(l => l.CurralId is null && l.Finalidade == FinalidadeLote.Corte && l.Quantidade > 0).ToList();
        // Sem escolha ainda: o lote do plano; "lote=" vazio: um lote como o do plano
        var escolhido = request.LoteEnviado ? lotes.FirstOrDefault(l => l.Id == request.Lote) : lotes.FirstOrDefault(l => l.Id == d.LoteId);
        string? semPeso = null;
        if (escolhido is { PesoKg: null } sem)
        {
            semPeso = Frases.Preencher(t.CompararSemPeso, ("lote", sem.Nome));
            escolhido = null;
        }
        var lote = escolhido is { } l ? await comparador.LoteAsync(id, l, hoje, cancelamento)
            : new LoteParaComparar(atual.Nome, d.Cabecas, d.PesoEntradaKg, null, 0m);
        var cmp = ServicoComparador.Comparar(d, plano.Fases, numeros, plano.Projecao.Arroba, plano.Projecao.BoiMagro, lote, hoje);
        var inicio = Engordas.Inicio(id);
        ComparacaoDto? comparacao = null;
        if (cmp is not null)
            comparacao = ComparacaoParaTela.Montar(new ComparacaoNaTela(cmp, ServicoComparador.Frases(cmp, lote, t, hoje), lote, numeros, d,
                plano.Projecao.Arroba, hoje), frases);
        return BaseResult<CompararEngordaDto>.CreateSuccess(new(atual, [.. lotes.Select(Engordas.Lote)], escolhido?.Id, semPeso, comparacao,
            cmp is null ? t.CompararSemPreco : null, $"{inicio}/plano/{atual.Id}", contexto.EmNomeDe));
    }
}
