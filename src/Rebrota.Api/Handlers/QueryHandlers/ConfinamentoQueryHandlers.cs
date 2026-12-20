using System.Globalization;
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
/// O confinamento (porta do <c>OnGet</c> de <c>Confinamento/Index</c>): os currais com a capacidade, o gado e a água; as
/// engordas no curral, com o dia, a etapa e o trato de hoje (todos veem); e as planejadas, com o resumo do plano (só quem vê dinheiro).
/// </summary>
public sealed class ConfinamentoQueryHandler(ContextoDaFazenda contexto, RepositorioCurrais currais, RepositorioParametros parametros, RepositorioCiclos ciclos,
    ContasDoCiclo contas, Frases frases, Relogio relogio) : IRequestHandler<ConfinamentoQuery, BaseResult<ConfinamentoDto>>
{
    public async Task<BaseResult<ConfinamentoDto>> Handle(ConfinamentoQuery request, CancellationToken cancelamento)
    {
        var id = contexto.Id;
        var hoje = relogio.Hoje;
        var t = frases.Confinamento;
        var numeros = await parametros.ParametrosAsync(id, cancelamento);
        var listaCurrais = (await currais.ListarAsync(id, cancelamento)).Select(c => ServicoCurral.Descrever(c, numeros, t, hoje)).ToList();
        var todos = await ciclos.ListarAsync(id, cancelamento);
        var mostraNumeros = contexto.VeDinheiro;

        var resumos = new Dictionary<Guid, (IReadOnlyList<string> Resumo, bool? Sobra)>();
        if (mostraNumeros)
        {
            var (_, projetados) = await contas.ProjetarAsync(id, todos, cancelamento);
            // A encerrada não tem mais o que projetar: só quando acabou (como foi está no plano)
            foreach (var p in projetados)
                resumos[p.Ciclo.Id] = p.Ciclo.EncerradoEm is { } fim
                    ? ([Frases.Preencher(t.EncerradaEm, ("data", Formatos.Data(fim, hoje)))], null)
                    : (ServicoProjecao.Resumo(p.Projecao, p.Ciclo.Dados.Cabecas, t, hoje), p.Projecao.Hoje is { } h ? h.ResultadoCabeca >= 0 : null);
        }

        var f = $"/fazenda/{id}/confinamento";
        var noCurral = new List<EngordaNoCurralDto>();
        foreach (var ciclo in todos.Where(c => c.Status == StatusCiclo.Andamento && c.Fases.Count > 0))
        {
            var tratos = await ciclos.TratosAsync(ciclo.Id, cancelamento);
            var ultimo = tratos.LastOrDefault(x => x.Data <= hoje);
            var dia = hoje.DayNumber - ciclo.Dados.DataEntrada.DayNumber + 1;
            var fase = ultimo?.Fase ?? ciclo.Fases[0].Fase;
            var feito = ultimo?.Data == hoje;
            noCurral.Add(new(ciclo.Id, ciclo.Nome, ciclo.CurralNome, ServicoCurral.Cabecas(ciclo.Dados.Cabecas, t), dia, fase,
                Frases.Preencher(t.DiaDoCiclo, ("dia", dia), ("etapa", fase.Nome())), feito, feito ? t.TratoFeito : t.TratoFalta,
                resumos.TryGetValue(ciclo.Id, out var r) ? [.. r.Resumo.Take(2)] : [], $"{f}/hoje/{ciclo.Id}", mostraNumeros ? $"{f}/plano/{ciclo.Id}" : null));
        }
        var planejadas = todos.Where(c => c.Status != StatusCiclo.Andamento && resumos.ContainsKey(c.Id))
            .Select(c => new EngordaPlanejadaDto(c, resumos[c.Id].Resumo, resumos[c.Id].Sobra, $"{f}/plano/{c.Id}")).ToList();

        return BaseResult<ConfinamentoDto>.CreateSuccess(new(hoje, listaCurrais, noCurral, planejadas, mostraNumeros, contexto.SoLeitura, contexto.EmNomeDe));
    }
}

/// <summary>O formulário do curral (porta do <c>OnGet</c> de <c>Confinamento/Curral</c>): novo ou preenchido, com as fontes de água e o mapa.</summary>
public sealed class CurralQueryHandler(ContextoDaFazenda contexto, RepositorioCurrais currais, RepositorioFazendas fazendas, RepositorioAreas areas,
    Frases frases) : IRequestHandler<CurralQuery, BaseResult<CurralFormDto>>
{
    public async Task<BaseResult<CurralFormDto>> Handle(CurralQuery request, CancellationToken cancelamento)
    {
        var id = contexto.Id;
        Curral? atual = null;
        if (request.CurralId is { } c && (atual = await currais.ObterAsync(id, c, cancelamento)) is null)
            return BaseResult<CurralFormDto>.NaoEncontrado("Curral não encontrado.");
        var fontes = await currais.FontesDeAguaAsync(id, cancelamento);
        // A fonte de antes continua na lista na correção (a represa desativada ainda é a água do curral)
        if (atual?.Fonte is { } fonte && !fontes.Any(o => o.Valor == fonte.Valor)) fontes = [.. fontes, fonte];
        var mapa = await ManutencaoNaTela.MapaAsync(id, fazendas, areas, [], cancelamento);
        static string? M(decimal? metros) => metros?.ToString("#,##0.#", Numeros.PtBr);
        var voltar = $"/fazenda/{id}/confinamento";
        var dto = atual is { } a
            ? new CurralFormDto(a, a.Nome, M(a.ComprimentoM), M(a.LarguraM), M(a.CochoM), a.CochoDoisLados, M(a.SombraComprimentoM), M(a.SombraLarguraM),
                a.Fonte?.Valor, a.Ponto?.Latitude.ToString("0.######", CultureInfo.InvariantCulture),
                a.Ponto?.Longitude.ToString("0.######", CultureInfo.InvariantCulture), a.Versao, null, fontes, mapa, frases.SemSinal.DescricaoCurral, voltar)
            : new CurralFormDto(null, null, null, null, null, false, null, null, null, null, null, null, Guid.NewGuid(), fontes, mapa,
                frases.SemSinal.DescricaoCurral, voltar);
        return BaseResult<CurralFormDto>.CreateSuccess(dto);
    }
}

/// <summary>
/// Os números do confinamento desta fazenda (porta do <c>OnGet</c> de <c>Confinamento/Numeros</c>): os do sistema e os
/// que a fazenda mudou; com <c>editar</c>, o número aberto com o histórico dele.
/// </summary>
public sealed class NumerosDoConfinamentoQueryHandler(ContextoDaFazenda contexto, RepositorioParametros parametros, Relogio relogio)
    : IRequestHandler<NumerosDoConfinamentoQuery, BaseResult<NumerosDoConfinamentoDto>>
{
    /// <summary>Os números em uso, os do sistema e as chaves que a fazenda mudou (a última linha dela com valor).</summary>
    public static async Task<(ParametrosConfinamento Valores, ParametrosConfinamento DoSistema, IReadOnlySet<string> DaFazenda, IReadOnlyList<ValorParametro> Historico)>
        LerAsync(RepositorioParametros parametros, Guid fazendaId, CancellationToken cancelamento)
    {
        var historico = await parametros.HistoricoAsync(fazendaId, null, cancelamento);
        var daFazenda = historico.Where(v => v.FazendaId is not null).GroupBy(v => v.Chave)
            .Where(g => g.OrderByDescending(v => v.Em).ThenByDescending(v => v.Id).First().Valor is not null).Select(g => g.Key).ToHashSet();
        return (ParametrosConfinamento.Montar(historico), ParametrosConfinamento.Montar(historico.Where(v => v.FazendaId is null)), daFazenda, historico);
    }

    public async Task<BaseResult<NumerosDoConfinamentoDto>> Handle(NumerosDoConfinamentoQuery request, CancellationToken cancelamento)
    {
        ParametroConfinamento? editando = null;
        if (request.Editar is { } chave && (editando = CatalogoParametros.Obter(chave)) is null)
            return BaseResult<NumerosDoConfinamentoDto>.NaoEncontrado("Número não encontrado.");
        var (valores, doSistema, daFazenda, historico) = await LerAsync(parametros, contexto.Id, cancelamento);
        NumeroDoConfinamentoDto Numero(ParametroConfinamento p) => new(p, valores[p.Chave], CatalogoParametros.Formatar(valores[p.Chave]),
            doSistema[p.Chave], CatalogoParametros.Formatar(doSistema[p.Chave]), daFazenda.Contains(p.Chave));
        var grupos = CatalogoParametros.Todos.OrderBy(p => p.Grupo).ThenBy(p => p.Ordem).GroupBy(p => p.Grupo)
            .Select(g => new GrupoDeNumerosDto(g.Key, g.Key.Nome(), [.. g.Select(Numero)])).ToList();
        var hoje = relogio.Hoje;
        NumeroEmEdicaoDto? emEdicao = editando is { } e
            ? new(Numero(e), CatalogoParametros.Formatar(valores[e.Chave]),
                $"Do sistema {CatalogoParametros.Formatar(doSistema[e.Chave])} {e.Unidade} · aceita de {CatalogoParametros.Formatar(e.Minimo)} a {CatalogoParametros.Formatar(e.Maximo)} {e.Unidade}",
                [.. historico.Where(v => v.Chave == e.Chave).Select(v => new HistoricoDoNumeroDto(v.Valor,
                    v.Valor is { } valor ? $"{CatalogoParametros.Formatar(valor)} {e.Unidade}" : "Voltou ao do sistema", v.Motivo,
                    v.FazendaId is null ? "sistema" : "nesta fazenda", Formatos.Quando(v.Em, relogio.Fuso, hoje), v.Usuario))])
            : null;
        return BaseResult<NumerosDoConfinamentoDto>.CreateSuccess(new(grupos, emEdicao, contexto.SoLeitura, contexto.EmNomeDe));
    }
}

/// <summary>Os alimentos do confinamento (porta do <c>OnGet</c> de <c>Confinamento/Alimentos</c>) e o texto do preço em uso.</summary>
public sealed class AlimentosQueryHandler(ContextoDaFazenda contexto, RepositorioIngredientes ingredientes, Frases frases, Relogio relogio)
    : IRequestHandler<AlimentosQuery, BaseResult<AlimentosDto>>
{
    /// <summary>"R$ 0,15 o quilo, da compra de 20 de novembro" (nulo sem preço).</summary>
    public static string? TextoDoPreco(PrecoEmUso? preco, FrasesConfinamento t, DateOnly hoje) => preco is null ? null
        : Frases.Preencher(preco.Origem == OrigemPreco.Compra ? t.PrecoCompra : t.PrecoInformado,
            ("preco", Numeros.Reais(preco.PrecoKg)), ("data", Formatos.Data(preco.Data, hoje)));

    public async Task<BaseResult<AlimentosDto>> Handle(AlimentosQuery request, CancellationToken cancelamento)
    {
        var id = contexto.Id;
        var hoje = relogio.Hoje;
        var alimentos = await ingredientes.ComPrecoAsync(id, cancelamento);
        var jaTem = alimentos.Select(a => a.Ingrediente.Codigo).OfType<string>().ToHashSet();
        var catalogo = (await ingredientes.CatalogoAsync(cancelamento)).Where(c => !jaTem.Contains(c.Codigo)).ToList();
        return BaseResult<AlimentosDto>.CreateSuccess(new(
            [.. alimentos.Select(a => new AlimentoNaListaDto(a, TextoDoPreco(a.Preco, frases.Confinamento, hoje), $"/fazenda/{id}/confinamento/alimento/{a.Ingrediente.Id}"))],
            catalogo, Guid.NewGuid(), contexto.SoLeitura, contexto.EmNomeDe));
    }
}

/// <summary>
/// Um alimento (porta do <c>OnGet</c> de <c>Confinamento/Alimento</c>): novo ou o da fazenda preenchido, com o do catálogo,
/// o preço em uso, os preços informados, o histórico e os produtos do estoque para ligar.
/// </summary>
public sealed class AlimentoQueryHandler(ContextoDaFazenda contexto, RepositorioIngredientes ingredientes, RepositorioEstoque estoque,
    RepositorioAlteracoes alteracoes, Frases frases, Relogio relogio) : IRequestHandler<AlimentoQuery, BaseResult<AlimentoDto>>
{
    /// <summary>O valor do produto do estoque na lista ("racao|Milho").</summary>
    public static string ValorProduto(ProdutoRacao produto) => $"{produto.Tipo.Banco()}|{produto.Nome?.Trim()}";

    /// <summary>Os produtos do estoque já comprados (e o que o alimento já tem), para ligar ao alimento.</summary>
    public static async Task<IReadOnlyList<ProdutoRacao>> ProdutosAsync(RepositorioEstoque estoque, Guid fazendaId, Ingrediente? atual, CancellationToken cancelamento)
    {
        var comprados = (await estoque.ComprasAsync(fazendaId, cancelamento)).Select(c => c.Produto);
        return [.. comprados.Concat(atual?.Produto is { } p ? [p] : [])
            .GroupBy(p => p.Chave).Select(g => g.Last()).OrderBy(p => p.Tipo.Nome()).ThenBy(p => p.NomeNaTela)];
    }

    /// <summary>"R$ 0,1234" vira "R$ 0,12"; o preço de quilo pequeno mostra até 4 casas.</summary>
    public static string PrecoDoQuilo(decimal preco) => "R$ " + preco.ToString(preco < 1 ? "#,##0.00##" : "#,##0.00", Numeros.PtBr);

    public async Task<BaseResult<AlimentoDto>> Handle(AlimentoQuery request, CancellationToken cancelamento)
    {
        var id = contexto.Id;
        var hoje = relogio.Hoje;
        var t = frases.Confinamento;
        var voltar = $"/fazenda/{id}/confinamento/alimentos";
        Ingrediente? atual = null;
        if (request.AlimentoId is { } numero && (atual = await ingredientes.ObterAsync(id, numero, cancelamento)) is null)
            return BaseResult<AlimentoDto>.NaoEncontrado("Alimento não encontrado.");
        var produtos = (await ProdutosAsync(estoque, id, atual, cancelamento)).Select(p => new ProdutoDoAlimentoDto(ValorProduto(p), $"{p.Tipo.Nome()}: {p.NomeNaTela}")).ToList();
        var soConsulta = contexto.SoLeitura || atual?.Rastro.Excluido == true;
        if (atual is not { } a)
            return BaseResult<AlimentoDto>.CreateSuccess(new(null, null, t.OutroAlimento, null, [], [], produtos, null, null, false, null, null, null, null, null,
                null, null, null, Guid.NewGuid(), Guid.NewGuid(), hoje, soConsulta, voltar, hoje));

        var historico = await alteracoes.ListarAsync(id, [RegistroAlterado.Ingrediente], a.Id, cancelamento: cancelamento);
        var precos = await ingredientes.PrecosAsync(id, a.Id, cancelamento);
        var emUso = (await ingredientes.ComPrecoAsync(id, cancelamento)).FirstOrDefault(x => x.Ingrediente.Id == a.Id)?.Preco;
        var doCatalogo = a.Codigo is { } codigo ? (await ingredientes.CatalogoAsync(cancelamento)).FirstOrDefault(c => c.Codigo == codigo) : null;
        static string P(decimal valor) => valor.ToString("#,##0.##", Numeros.PtBr);
        var comp = a.Composicao;
        return BaseResult<AlimentoDto>.CreateSuccess(new(a, doCatalogo, a.Nome, AlimentosQueryHandler.TextoDoPreco(emUso, t, hoje),
            [.. precos.Select(p => new PrecoDoAlimentoDto(p, PrecoDoQuilo(p.PrecoKg), Formatos.Data(p.Data, hoje)))],
            HistoricoDeAlteracoes.Montar(historico, false, relogio.Fuso, hoje), produtos, a.Nome, a.Classe, a.NaoUsual, P(comp.MsPct), P(comp.PbPct),
            P(comp.NdtPct), P(comp.FdnPct), P(comp.EePct), a.Laudo, a.Produto is { } produto ? ValorProduto(produto) : "", a.Rastro.Versao, null,
            Guid.NewGuid(), hoje, soConsulta, voltar, hoje));
    }
}

/// <summary>
/// Conferir uma dieta (porta do <c>OnGet</c> de <c>Confinamento/Dieta</c>): a parte de cada alimento na matéria seca, o
/// peso vivo e as cabeças; a conta diz se fecha, a composição contra as faixas, quanto vai no cocho e o custo. Não grava.
/// </summary>
public sealed class DietaQueryHandler(ContextoDaFazenda contexto, RepositorioIngredientes ingredientes, RepositorioParametros parametros, Frases frases)
    : IRequestHandler<DietaQuery, BaseResult<DietaDto>>
{
    /// <summary>A dieta-exemplo do documento (% da MS por alimento do catálogo): palma, silagem, milho, caroço e ureia + mineral.</summary>
    private static readonly (string Codigo, decimal Pct)[] Exemplo =
        [("palma", 30m), ("silagem_sorgo", 25m), ("milho_moido", 30m), ("caroco_algodao", 12m), ("ureia", 1m), ("mineral", 2m)];

    public static string Campo(long alimento) => $"p{alimento}";

    public async Task<BaseResult<DietaDto>> Handle(DietaQuery request, CancellationToken cancelamento)
    {
        var id = contexto.Id;
        var alimentos = await ingredientes.ComPrecoAsync(id, cancelamento);
        var limites = await parametros.ParametrosAsync(id, cancelamento);
        var endereco = $"/fazenda/{id}/confinamento/dieta";
        var porCodigo = alimentos.Where(a => a.Ingrediente.Codigo is not null).ToDictionary(a => a.Ingrediente.Codigo!, a => a.Ingrediente.Id);
        var exemplo = Exemplo.All(e => porCodigo.ContainsKey(e.Codigo))
            ? $"{endereco}?peso=380&cabecas=1&" + string.Join("&", Exemplo.Select(e => $"{Campo(porCodigo[e.Codigo])}={e.Pct.ToString(Numeros.PtBr)}"))
            : null;
        string? Parte(long alimento) => request.Partes.GetValueOrDefault(alimento);
        var modo = request.Modo ?? ModoConferencia.Completa;
        DietaDto Dto(ConferenciaDieta? resultado)
        {
            NoCochoDto? noCocho = null;
            if (resultado is not null)
            {
                var (porCabeca, noLote, custo) = ServicoDieta.NoCocho(resultado, frases.Confinamento);
                noCocho = new(porCabeca, noLote, custo);
            }
            return new([.. alimentos.Select(a => new AlimentoDaDietaDto(a, Campo(a.Ingrediente.Id), Parte(a.Ingrediente.Id)))], request.Peso, request.Cabecas,
                modo, resultado, noCocho, exemplo, contexto.SoLeitura, contexto.EmNomeDe, LimitesDaDietaDto.De(limites));
        }

        // Sem o peso, é a primeira vez: só o formulário
        if (!request.Conferir) return BaseResult<DietaDto>.CreateSuccess(Dto(null));

        var peso = Numeros.Ler(request.Peso);
        int? cabecas = int.TryParse(request.Cabecas?.Trim().Replace(".", "", StringComparison.Ordinal), out var n) ? n : null;
        var partes = alimentos.Select(a => (Campo(a.Ingrediente.Id), Numeros.Ler(Parte(a.Ingrediente.Id)))).ToList();
        var erros = new Erros();
        foreach (var a in alimentos.Where(a => !string.IsNullOrWhiteSpace(Parte(a.Ingrediente.Id)) && Numeros.Ler(Parte(a.Ingrediente.Id)) is null))
            erros.Add(Campo(a.Ingrediente.Id), "Use um número, como 30 ou 12,5.");
        erros.Juntar(ServicoDieta.ValidarEntrada(peso, cabecas, partes));
        if (erros.Algum) return erros.Falha<DietaDto>();

        var itens = alimentos.Zip(partes).Where(x => x.Second.Item2 is > 0)
            .Select(x => new ItemDieta(AlimentoNaDieta.De(x.First), x.Second.Item2!.Value)).ToList();
        return BaseResult<DietaDto>.CreateSuccess(Dto(ServicoDieta.Conferir(itens, peso!.Value, cabecas!.Value, limites, modo)));
    }
}
