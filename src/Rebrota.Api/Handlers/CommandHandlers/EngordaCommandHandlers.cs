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
/// Planejar uma engorda (porta de <c>OnPost</c> e <c>OnPostExcluir</c> de <c>Confinamento/Ciclo</c>): o lote completa as
/// cabeças e o peso em branco; a dieta final não grava com o que impede; as fases da adaptação saem dela e são gravadas
/// junto. Cadastra com <c>envio</c>, corrige só a planejada (com a <c>versao</c>: 409 se outra pessoa corrigiu) e exclui.
/// </summary>
public sealed class EngordaCommandHandlers(ContextoDaFazenda contexto, RepositorioCiclos ciclos, RepositorioIngredientes ingredientes,
    RepositorioGado gado, RepositorioCurrais currais, RepositorioParametros parametros, Frases frases, IUsuarioAtual usuario) :
    IRequestHandler<EngordaCommand, BaseResult<AvisoDto>>,
    IRequestHandler<ExcluirEngordaCommand, BaseResult<AvisoDto>>
{
    private const string ErroNumero = "Use um número, como 380 ou 1,2.";

    public async Task<BaseResult<AvisoDto>> Handle(EngordaCommand q, CancellationToken cancelamento)
    {
        var id = contexto.Id;
        var t = frases.Confinamento;
        CicloConfinamento? atual = null;
        if (q.CicloId is { } c && (atual = await ciclos.ObterAsync(id, c, cancelamento)) is null)
            return BaseResult<AvisoDto>.NaoEncontrado(t.CicloNaoEncontrado);
        var alimentos = await ingredientes.ComPrecoAsync(id, cancelamento);
        var lotes = (await gado.ListarDaFazendaAsync(id, cancelamento)).Where(x => x.Finalidade == FinalidadeLote.Corte || x.Id == atual?.Dados.LoteId).ToList();
        var listaCurrais = await currais.ListarAsync(id, cancelamento);
        var numerosDaFazenda = await parametros.ParametrosAsync(id, cancelamento);
        var erros = new Erros();

        // O lote escolhido completa as cabeças e o peso que ficaram em branco
        var lote = q.Lote is { } l ? lotes.FirstOrDefault(x => x.Id == l) : null;
        erros.Se(q.Lote is not null && lote is null, "lote", "Escolha um lote da lista.")
            .Se(q.Curral is { } cu && listaCurrais.All(x => x.Id != cu), "curral", "Escolha um curral da lista.");
        var textoCabecas = lote is not null && string.IsNullOrWhiteSpace(q.Cabecas) ? lote.Quantidade.ToString(Numeros.PtBr) : q.Cabecas;
        var textoPeso = lote?.PesoKg is { } pesoDoLote && string.IsNullOrWhiteSpace(q.PesoEntrada) ? pesoDoLote.ToString("#,##0.#", Numeros.PtBr) : q.PesoEntrada;
        decimal? Ler(string campo, string? texto)
        {
            if (string.IsNullOrWhiteSpace(texto)) return null;
            if (Numeros.Ler(texto) is { } valor) return valor;
            erros.Add(campo, ErroNumero);
            return null;
        }
        int? cabecas = int.TryParse(textoCabecas?.Trim().Replace(".", "", StringComparison.Ordinal), out var n) ? n : null;
        var (peso, gmd, alvo) = (Ler("pesoEntrada", textoPeso), Ler("gmd", q.Gmd), Ler("pesoAlvo", q.PesoAlvo));
        var (consumo, reposicao, diaria) = (Ler("consumo", q.Consumo), Ler("reposicao", q.Reposicao), Ler("diaria", q.Diaria));
        bool? porPeso = q.Objetivo switch { "peso" => true, "data" => false, _ => null };
        erros.Juntar(ServicoProjecao.Validar(q.Nome, q.Modalidade, q.Categoria, cabecas, peso, q.DataEntrada, gmd, porPeso, alvo, q.DataSaida, consumo,
            reposicao, diaria, q.Praca));

        // A dieta final: cada parte de 0 a 100, a soma fecha 100 e nada que impeça (no peso de entrada)
        string? Parte(long alimento) => q.Partes?.GetValueOrDefault(alimento);
        var partes = alimentos.Select(a => (DietaQueryHandler.Campo(a.Ingrediente.Id), Numeros.Ler(Parte(a.Ingrediente.Id)))).ToList();
        foreach (var a in alimentos.Where(a => !string.IsNullOrWhiteSpace(Parte(a.Ingrediente.Id)) && Numeros.Ler(Parte(a.Ingrediente.Id)) is null))
            erros.Add(DietaQueryHandler.Campo(a.Ingrediente.Id), "Use um número, como 30 ou 12,5.");
        erros.Juntar(ServicoDieta.ValidarEntrada(ServicoDieta.PesoMinimo, 1, partes));
        var final = alimentos.Zip(partes).Where(x => x.Second.Item2 is > 0)
            .Select(x => new ItemDieta(AlimentoNaDieta.De(x.First), x.Second.Item2!.Value)).ToList();
        if (final.Count > 0 && final.All(i => i.PctMs <= 100))
        {
            // Sem o peso de entrada certo, confere só a soma (a ureia por trato depende do peso)
            var pesoValido = peso is >= ServicoDieta.PesoMinimo and <= ServicoDieta.PesoMaximo;
            var numeros = consumo is >= 0.1m and <= 5m ? numerosDaFazenda.Com(("cms_pct_pv", consumo.Value)) : numerosDaFazenda;
            var conferencia = ServicoDieta.Conferir(final, pesoValido ? peso!.Value : ServicoDieta.PesoMinimo, 1, numeros,
                q.Modalidade?.Preso() == false ? ModoConferencia.Seguranca : ModoConferencia.Completa);
            var problemas = conferencia.Impedimentos.Where(p => pesoValido || p.Regra == RegraDieta.Soma).Select(p => p.Texto).ToList();
            // O protótipo mostrava a lista abaixo dos alimentos; aqui ela vem no campo "dieta": a primeira linha diz o que é e
            // cada problema vem na sua linha (a tela lista um por linha; quem só mostra o texto lê a frase inteira)
            if (problemas.Count > 0) erros.Add("dieta", string.Join('\n', ["A dieta final tem o que impede:", .. problemas]));
        }
        if (erros.Algum) return erros.Falha<AvisoDto>();

        var dados = new DadosCiclo(q.Nome!.Trim(), lote?.Id, q.Curral, q.Modalidade!.Value, q.Categoria!.Value, cabecas!.Value, peso!.Value,
            q.DataEntrada!.Value, gmd!.Value, porPeso == true ? alvo : null, porPeso == true ? null : q.DataSaida, consumo, reposicao, diaria,
            string.IsNullOrWhiteSpace(q.Praca) ? null : q.Praca.Trim());
        var plano = ServicoAdaptacao.Gerar(final, dados.Modalidade, numerosDaFazenda);
        List<FaseDoCiclo> fases = [.. plano.Fases.Select(f => new FaseDoCiclo(f.Fase, f.Dias, [.. f.Itens.Select(i => new ItemDaFase(i.Alimento.Id, i.PctMs))]))];

        ResultadoCiclo resultado;
        Guid cicloId;
        if (atual is { } a2)
        {
            resultado = await ciclos.CorrigirAsync(id, a2.Id, dados, fases, usuario.Id, q.Versao, cancelamento);
            cicloId = a2.Id;
        }
        else
        {
            (resultado, var novo) = await ciclos.CadastrarAsync(id, dados, fases, usuario.Id, q.Envio, cancelamento);
            cicloId = novo ?? Guid.Empty;
        }
        var inicio = Engordas.Inicio(id);
        var link = new LinkDoAvisoDto(dados.Nome, $"{inicio}/plano/{cicloId}");
        switch (resultado)
        {
            case ResultadoCiclo.NaoEncontrado: return BaseResult<AvisoDto>.NaoEncontrado(t.CicloNaoEncontrado);
            case ResultadoCiclo.NomeEmUso: return Erros.Campo<AvisoDto>("nome", t.CicloNomeEmUso);
            case ResultadoCiclo.AlteradoPorOutro: return BaseResult<AvisoDto>.CreateFailure(t.CicloAlteradoPorOutro, TipoErro.Conflito);
            case ResultadoCiclo.NaoPlanejado: return BaseResult<AvisoDto>.CreateFailure(t.CicloNaoPlanejado, TipoErro.Conflito);
            case ResultadoCiclo.Repetido:
                return BaseResult<AvisoDto>.CreateSuccess(new(t.CicloRepetido, dados.Nome, JaRegistrado: true,
                    Id: cicloId == Guid.Empty ? null : cicloId.ToString(), Link: cicloId == Guid.Empty ? new(t.Titulo, inicio) : link), t.CicloRepetido);
        }
        if (atual is not null) return BaseResult<AvisoDto>.CreateSuccess(new(t.CicloCorrigido, dados.Nome, Id: cicloId.ToString(), Link: link), t.CicloCorrigido);
        return BaseResult<AvisoDto>.CreateSuccess(new(t.CicloGravado, dados.Nome, Destaque: t.CicloGravado.TrimEnd('.'), Id: cicloId.ToString(), Link: link),
            t.CicloGravado);
    }

    public async Task<BaseResult<AvisoDto>> Handle(ExcluirEngordaCommand q, CancellationToken cancelamento)
    {
        var t = frases.Confinamento;
        if (await ciclos.ObterAsync(contexto.Id, q.CicloId, cancelamento) is not { } atual
            || !await ciclos.ExcluirAsync(contexto.Id, atual.Id, usuario.Id, cancelamento))
            return BaseResult<AvisoDto>.NaoEncontrado(t.CicloNaoEncontrado);
        return BaseResult<AvisoDto>.CreateSuccess(new(t.CicloExcluido, atual.Nome, Link: new(t.Titulo, Engordas.Inicio(contexto.Id))), t.CicloExcluido);
    }
}

/// <summary>
/// O que se grava no plano da engorda (porta de <c>OnPostPreco</c> e <c>OnPostEntrada</c> de <c>Confinamento/Plano</c>):
/// o preço da arroba oferecido ao produtor (entra nas cotações da fazenda, com <c>envio</c>) e a entrada do lote (só em
/// andamento: 409 nas outras).
/// </summary>
public sealed class PlanoDaEngordaCommandHandlers(ContextoDaFazenda contexto, RepositorioCiclos ciclos, RepositorioCotacoes cotacoes, Frases frases,
    IUsuarioAtual usuario, Relogio relogio) :
    IRequestHandler<PrecoOferecidoCommand, BaseResult<AvisoDto>>,
    IRequestHandler<EntradaDaEngordaCommand, BaseResult<AvisoDto>>
{
    public async Task<BaseResult<AvisoDto>> Handle(PrecoOferecidoCommand q, CancellationToken cancelamento)
    {
        var id = contexto.Id;
        var t = frases.Confinamento;
        if (await ciclos.ObterAsync(id, q.CicloId, cancelamento) is not { } ciclo) return BaseResult<AvisoDto>.NaoEncontrado(t.CicloNaoEncontrado);
        var fazenda = contexto.Fazenda;
        var preco = Numeros.Ler(q.PrecoArroba);
        var praca = ciclo.Dados.Praca ?? fazenda.Municipio;
        var conferido = ServicoCotacao.ValidarManual(ciclo.Dados.CategoriaVenda, UnidadeCotacao.Arroba, null, praca, fazenda.Uf, q.Data, preco, null, null,
            relogio.Hoje, naFazenda: true);
        var erros = new Erros();
        if (conferido.Remove("Preco", out var erroPreco)) erros.Add("precoArroba", erroPreco);
        if (conferido.Remove("Data", out var erroData)) erros.Add("data", erroData);
        // Praça e estado vêm da fazenda: sem eles não há como gravar
        if (conferido.Count > 0) erros.Add("precoArroba", "Confira o município e o estado da fazenda antes de lançar o preço.");
        if (erros.Algum) return erros.Falha<AvisoDto>();

        var gravou = await cotacoes.LancarAsync(id, ciclo.Dados.CategoriaVenda, UnidadeCotacao.Arroba, null, praca!, fazenda.Uf!, q.Data!.Value, preco!.Value,
            "Oferta ao produtor", null, usuario.Id, q.Envio, cancelamento);
        var titulo = gravou ? t.PrecoOfertaGravado : t.PrecoOfertaRepetido;
        return BaseResult<AvisoDto>.CreateSuccess(new(titulo, ServicoProjecao.Redondo(preco.Value, 1), JaRegistrado: !gravou,
            Link: new(ciclo.Nome, $"{Engordas.Inicio(id)}/plano/{ciclo.Id}")), titulo);
    }

    public async Task<BaseResult<AvisoDto>> Handle(EntradaDaEngordaCommand q, CancellationToken cancelamento)
    {
        var id = contexto.Id;
        var t = frases.Confinamento;
        if (await ciclos.ObterAsync(id, q.CicloId, cancelamento) is not { } ciclo) return BaseResult<AvisoDto>.NaoEncontrado(t.CicloNaoEncontrado);
        if (!await ciclos.EntradaAsync(id, ciclo.Id, [.. (q.Feito ?? []).Distinct()], usuario.Id, cancelamento))
            return BaseResult<AvisoDto>.CreateFailure(t.TratoNaoAndamento, TipoErro.Conflito);
        return BaseResult<AvisoDto>.CreateSuccess(new(t.EntradaGravada, ciclo.Nome, Link: new(ciclo.Nome, $"{Engordas.Inicio(id)}/plano/{ciclo.Id}")),
            t.EntradaGravada);
    }
}

/// <summary>
/// Começar a engorda planejada (porta de <c>OnPost</c> de <c>Confinamento/Comecar</c>): o lote de corte vai inteiro para o
/// curral no dia da entrada (não depois de hoje nem da saída planejada), com o peso de entrada; a dieta começa pela
/// primeira fase. A que já começou responde 409.
/// </summary>
public sealed class ComecarEngordaCommandHandler(ContextoDaFazenda contexto, RepositorioCiclos ciclos, RepositorioGado gado, RepositorioCurrais currais,
    Frases frases, IUsuarioAtual usuario, Relogio relogio) : IRequestHandler<ComecarEngordaCommand, BaseResult<AvisoDto>>
{
    public async Task<BaseResult<AvisoDto>> Handle(ComecarEngordaCommand q, CancellationToken cancelamento)
    {
        var id = contexto.Id;
        var t = frases.Confinamento;
        var hoje = relogio.Hoje;
        if (await ciclos.ObterAsync(id, q.CicloId, cancelamento) is not { } ciclo) return BaseResult<AvisoDto>.NaoEncontrado(t.CicloNaoEncontrado);
        if (ciclo.Status != StatusCiclo.Planejado) return BaseResult<AvisoDto>.CreateFailure(t.ComecarNaoPlanejado, TipoErro.Conflito);
        var lotes = (await gado.ListarDaFazendaAsync(id, cancelamento)).Where(x => x.Finalidade == FinalidadeLote.Corte).ToList();
        var listaCurrais = await currais.ListarAsync(id, cancelamento);
        var d = ciclo.Dados;
        var erros = new Erros()
            .Se(q.Lote is null || lotes.All(l => l.Id != q.Lote), "lote", "Escolha o lote que vai para o curral.")
            .Se(q.Curral is null || listaCurrais.All(c => c.Id != q.Curral), "curral", "Escolha o curral.");
        if (q.Data is null) erros.Add("data", "Informe o dia da entrada.");
        else if (q.Data > hoje) erros.Add("data", "A entrada não pode ser depois de hoje: comece a engorda no dia em que o gado entrar.");
        else if (d.DataSaida is { } saida && q.Data >= saida) erros.Add("data", $"A saída planejada é em {Formatos.Data(saida, hoje)}: mude o plano antes de começar.");
        var peso = Numeros.Ler(q.PesoEntrada);
        if (peso is null || peso < ServicoDieta.PesoMinimo || peso > ServicoDieta.PesoMaximo)
            erros.Add("pesoEntrada", "Informe o peso médio de entrada, de 100 a 1.000 kg.");
        else if (d.PesoAlvoKg is { } alvo && peso >= alvo)
            erros.Add("pesoEntrada", $"O peso de saída planejado é {Numeros.Kg(alvo)}: mude o plano antes de começar.");
        if (erros.Algum) return erros.Falha<AvisoDto>();

        var (resultado, desde) = await ciclos.ComecarAsync(id, ciclo.Id,
            new ComecoDoCiclo(q.Lote!.Value, q.Curral!.Value, q.Data!.Value, peso!.Value, [.. (q.Entrada ?? []).Distinct()]), usuario.Id, cancelamento);
        switch (resultado)
        {
            case ResultadoComeco.NaoEncontrado: return BaseResult<AvisoDto>.NaoEncontrado(t.CicloNaoEncontrado);
            case ResultadoComeco.NaoPlanejado: return BaseResult<AvisoDto>.CreateFailure(t.ComecarNaoPlanejado, TipoErro.Conflito);
            case ResultadoComeco.LoteEmOutra: return Erros.Campo<AvisoDto>("lote", t.ComecarLoteEmOutra);
            case ResultadoComeco.LoteSemLugar: return Erros.Campo<AvisoDto>("lote", t.ComecarLoteSemLugar);
            case ResultadoComeco.LugarDepois:
                return Erros.Campo<AvisoDto>("data", Frases.Preencher(t.ComecarLugarDepois, ("data", Formatos.Data(desde!.Value, hoje))));
            case ResultadoComeco.DataInvalida: return Erros.Campo<AvisoDto>("data", "A entrada precisa ser antes da saída planejada.");
        }
        return BaseResult<AvisoDto>.CreateSuccess(new(t.Comecado, ciclo.Nome, Destaque: t.EngordaComecada, Id: ciclo.Id.ToString(),
            Link: new(t.TratoTitulo, $"{Engordas.Inicio(id)}/hoje/{ciclo.Id}")), t.Comecado);
    }
}

/// <summary>
/// O trato do dia (porta de <c>OnPost</c> de <c>Confinamento/Hoje</c>): grava a leitura do cocho e das fezes, os doentes,
/// o bebedouro, a sobra e quanto foi de cada alimento (o que o app falou ou o que foi digitado; longe demais do plano
/// não grava). Um trato por dia: lança com <c>envio</c> (outro lançamento no mesmo dia: erro no campo <c>data</c>) e
/// corrige com a <c>versao</c> (409 se outra pessoa corrigiu). Sem dinheiro: o vaqueiro também lança.
/// </summary>
public sealed class TratoCommandHandler(ContextoDaFazenda contexto, RepositorioCiclos ciclos, RepositorioGado gado, ContasDoCiclo contas, Frases frases,
    IUsuarioAtual usuario, Relogio relogio) : IRequestHandler<TratoCommand, BaseResult<AvisoDto>>
{
    public async Task<BaseResult<AvisoDto>> Handle(TratoCommand q, CancellationToken cancelamento)
    {
        var id = contexto.Id;
        var t = frases.Confinamento;
        var hoje = relogio.Hoje;
        if (await ciclos.ObterAsync(id, q.CicloId, cancelamento) is not { } ciclo) return BaseResult<AvisoDto>.NaoEncontrado(t.CicloNaoEncontrado);
        if (ciclo.Status != StatusCiclo.Andamento || ciclo.Fases.Count == 0) return BaseResult<AvisoDto>.CreateFailure(t.TratoNaoAndamento, TipoErro.Conflito);
        var conta = await TratoDaEngorda.CarregarAsync(id, ciclo, ciclos, gado, contas, cancelamento);
        var erros = new Erros();
        decimal? Ler(string campo, string? texto)
        {
            if (string.IsNullOrWhiteSpace(texto)) return null;
            if (Numeros.Ler(texto) is { } valor) return valor;
            erros.Add(campo, "Use um número, como 720 ou 12,5.");
            return null;
        }
        int? doentes = string.IsNullOrWhiteSpace(q.Doentes) ? 0
            : int.TryParse(q.Doentes.Trim().Replace(".", "", StringComparison.Ordinal), out var n) ? n : -1;
        var sobra = Ler("sobra", q.Sobra);
        var quilos = conta.Alimentos.ToDictionary(a => a.Id, a => Ler($"kg[{a.Id}]", q.Kg?.GetValueOrDefault(a.Id)));
        var digitado = quilos.Values.Any(v => v is not null);
        erros.Juntar(ServicoTrato.Validar(q.Data, ciclo.Dados.DataEntrada, hoje, q.Cocho, q.Fezes, doentes, conta.Cabecas, q.Bebedouro, sobra,
            digitado ? quilos : new Dictionary<long, decimal?>()));
        if (erros.Algum) return erros.Falha<AvisoDto>();

        var data = q.Data!.Value;
        var leitura = new LeituraDoTrato(q.Cocho!.Value, q.Fezes!.Value, sobra, doentes!.Value, q.Bebedouro!.Value);
        var sugestao = ServicoTrato.Sugerir(ciclo.Dados, conta.Cabecas, conta.Fases, conta.Tratos, data, q.Cocho, q.Fezes, conta.Numeros, conta.Ganho);
        var itens = ServicoTrato.Itens(sugestao);
        var fator = sugestao.Fator;
        if (digitado)
        {
            itens = [.. quilos.Where(x => x.Value is > 0).Select(x => new ItemDoTrato(x.Key, Math.Round(x.Value!.Value, 1, MidpointRounding.AwayFromZero)))];
            var planoCabeca = sugestao.Fator > 0 ? sugestao.Dieta.CmsKg / sugestao.Fator : 0;
            var digitadoFator = ServicoTrato.FatorDigitado(itens, conta.Alimentos.ToDictionary(a => a.Id), planoCabeca, conta.Cabecas);
            if (digitadoFator is null or < 0.3m or > 2m) return Erros.Campo<AvisoDto>("kg", t.TratoLongeDoPlano);
            fator = digitadoFator.Value;
        }

        var resultado = await ciclos.GravarTratoAsync(ciclo.Id, new NovoTrato(data, sugestao.Fase, conta.Cabecas, leitura, fator, !digitado, itens),
            usuario.Id, q.Envio, q.Versao, cancelamento);
        var aqui = $"{Engordas.Inicio(id)}/hoje/{ciclo.Id}";
        var link = new LinkDoAvisoDto(t.TratoTitulo, data == hoje ? aqui : $"{aqui}?data={data:yyyy-MM-dd}");
        switch (resultado)
        {
            case ResultadoTrato.NaoAndamento: return BaseResult<AvisoDto>.CreateFailure(t.TratoNaoAndamento, TipoErro.Conflito);
            case ResultadoTrato.Repetido: return BaseResult<AvisoDto>.CreateSuccess(new(t.TratoRepetido, ciclo.Nome, JaRegistrado: true, Link: link), t.TratoRepetido);
            // Recusa do campo "data": o lançamento que estava guardado no celular volta para corrigir com o dia marcado
            case ResultadoTrato.JaTemNoDia: return Erros.Campo<AvisoDto>("data", t.TratoJaTemNoDia);
            case ResultadoTrato.AlteradoPorOutro: return BaseResult<AvisoDto>.CreateFailure(t.TratoAlteradoPorOutro, TipoErro.Conflito);
        }
        var corrigido = resultado == ResultadoTrato.Corrigido;
        var titulo = corrigido ? t.TratoCorrigido : t.TratoGravado;
        return BaseResult<AvisoDto>.CreateSuccess(new(titulo,
            digitado ? Formatos.Data(data, hoje) : ServicoTrato.NoCocho(sugestao, conta.Numeros, t)[0],
            Destaque: corrigido ? null : t.TratoGravado.TrimEnd('.'), Link: link), titulo);
    }
}
