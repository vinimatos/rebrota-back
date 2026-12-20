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
using static Rebrota.Api.Application.Servicos.CustosNaTela;

namespace Rebrota.Api.Handlers.CommandHandlers;

/// <summary>
/// Os custos fixos (porta dos POST de <c>Custos/Lancamento</c>): lançar (o reenvio não grava de novo), corrigir no lugar
/// (409 se outra pessoa corrigiu antes; o antes fica no histórico), parar o que se repete e excluir (fica guardado).
/// </summary>
public sealed class CustoFixoCommandHandlers(ContextoDaFazenda contexto, RepositorioCustos custos, RepositorioAlteracoes alteracoes, IUsuarioAtual usuario,
    Frases frases, Relogio relogio) :
    IRequestHandler<CustoFixoCommand, BaseResult<AvisoDto>>,
    IRequestHandler<PararCustoFixoCommand, BaseResult<AvisoDto>>,
    IRequestHandler<ExcluirCustoFixoCommand, BaseResult<AvisoDto>>
{
    private FrasesCustos T => frases.Custos;

    private async Task<CustoLancado?> ValendoAsync(long custo, CancellationToken cancelamento) =>
        await custos.ObterAsync(contexto.Id, custo, cancelamento) is { Rastro.Excluido: false } c ? c : null;

    public async Task<BaseResult<AvisoDto>> Handle(CustoFixoCommand q, CancellationToken cancelamento)
    {
        var id = contexto.Id;
        var hoje = relogio.Hoje;
        var mesAtual = new DateOnly(hoje.Year, hoje.Month, 1);
        CustoLancado? atual = null;
        if (q.Custo is { } numero && (atual = await ValendoAsync(numero, cancelamento)) is null) return BaseResult<AvisoDto>.NaoEncontrado("Custo não encontrado.");
        var valor = Numeros.Ler(q.Valor);
        var mes = LerMes(q.Mes);
        var erros = new Erros().Se(q.Categoria is null, "categoria", "Escolha o tipo de custo.").Juntar(ServicoCustos.Validar(q.Descricao, valor, mes, hoje));
        if (erros.Algum) return erros.Falha<AvisoDto>();
        // O que repete todo mês e já começou aparece no mês de agora; o de um mês só (ou que ainda vai começar), no mês dele
        var naLista = new LinkDoAvisoDto("Ver os gastos do mês", NoMes(id, q.TodoMes && mes!.Value <= mesAtual ? mesAtual : mes!.Value, hoje));
        if (atual is not null)
        {
            var ultima = await alteracoes.UltimaAsync(id, RegistroAlterado.CustoFixo, atual.Custo.Id, cancelamento);
            switch (await custos.CorrigirAsync(id, atual.Custo.Id, q.Categoria!.Value, q.Descricao, valor!.Value, mes!.Value, q.TodoMes, usuario.Id, q.Versao,
                        cancelamento))
            {
                case ResultadoCorrecao.NaoEncontrado: return BaseResult<AvisoDto>.NaoEncontrado("Custo não encontrado.");
                case ResultadoCorrecao.AlteradoPorOutro: return BaseResult<AvisoDto>.CreateFailure(T.AlteradoPorOutro, TipoErro.Conflito);
            }
            return BaseResult<AvisoDto>.CreateSuccess(new(T.Corrigido, ServicoAlteracoes.AvisoDaCorrecao(ultima,
                await alteracoes.UltimaAsync(id, RegistroAlterado.CustoFixo, atual.Custo.Id, cancelamento), hoje), Link: naLista), T.Corrigido);
        }
        var gravou = await custos.LancarAsync(id, q.Categoria!.Value, q.Descricao, valor!.Value, mes!.Value, q.TodoMes, usuario.Id, q.Envio, cancelamento);
        // Confirmação em destaque só no cadastro novo, nunca no "já registrado" do reenvio
        return gravou
            ? BaseResult<AvisoDto>.CreateSuccess(new(T.Salvo, Destaque: T.CustoCadastrado, Link: naLista), T.Salvo)
            : BaseResult<AvisoDto>.CreateSuccess(new(T.Duplicado, JaRegistrado: true, Link: naLista), T.Duplicado);
    }

    public async Task<BaseResult<AvisoDto>> Handle(PararCustoFixoCommand q, CancellationToken cancelamento)
    {
        if (await ValendoAsync(q.Custo, cancelamento) is not { } atual) return BaseResult<AvisoDto>.NaoEncontrado("Custo não encontrado.");
        var hoje = relogio.Hoje;
        if (!await custos.PararAsync(contexto.Id, atual.Custo.Id, new DateOnly(hoje.Year, hoje.Month, 1), usuario.Id, cancelamento))
            return BaseResult<AvisoDto>.CreateFailure("Este custo não se repete ou já estava parado.", TipoErro.Conflito);
        return BaseResult<AvisoDto>.CreateSuccess(new(T.Parado, atual.Custo.NomeNaTela), T.Parado);
    }

    public async Task<BaseResult<AvisoDto>> Handle(ExcluirCustoFixoCommand q, CancellationToken cancelamento)
    {
        if (await ValendoAsync(q.Custo, cancelamento) is not { } atual || !await custos.ExcluirAsync(contexto.Id, atual.Custo.Id, usuario.Id, cancelamento))
            return BaseResult<AvisoDto>.NaoEncontrado("Custo não encontrado.");
        return BaseResult<AvisoDto>.CreateSuccess(new(T.Excluido, $"{atual.Custo.NomeNaTela}, {Numeros.Reais(atual.Custo.Valor)} por mês."), T.Excluido);
    }
}

/// <summary>
/// As despesas (porta dos POST de <c>Custos/Despesa</c>): lançar (por diária, os dias vezes a diária dão o valor),
/// corrigir no lugar e excluir. Antes de lançar confere se o gasto já não está nas contas: o custo lançado na
/// manutenção ou na saúde com o mesmo valor (campo <c>outroGasto</c>, com o endereço dele em <c>outroGasto.link</c>:
/// "É outro gasto" grava assim mesmo) e, na compra da estrutura, a despesa já lançada com o mesmo valor (campo
/// <c>escolhaCompra</c>, com o número dela em <c>parecida</c>: "ligar" a ela ou lançar "nova").
/// </summary>
public sealed class DespesaCommandHandlers(ContextoDaFazenda contexto, RepositorioDespesas despesas, RepositorioAlteracoes alteracoes, RepositorioCiclos ciclos,
    RepositorioManutencao manutencao, RepositorioMelhorias melhorias, RelatoriosDaFazenda relatorios, IUsuarioAtual usuario, Frases frases, Relogio relogio) :
    IRequestHandler<DespesaCommand, BaseResult<AvisoDto>>,
    IRequestHandler<ExcluirDespesaCommand, BaseResult<AvisoDto>>
{
    private FrasesCustos T => frases.Custos;

    public async Task<BaseResult<AvisoDto>> Handle(DespesaCommand q, CancellationToken cancelamento)
    {
        var id = contexto.Id;
        var hoje = relogio.Hoje;
        DespesaLancada? atual = null;
        if (q.Despesa is { } numero && ((atual = await despesas.ObterAsync(id, numero, cancelamento)) is null || atual.Rastro.Excluido || atual.Despesa.EhDeslocamento))
            return BaseResult<AvisoDto>.NaoEncontrado("Despesa não encontrada.");
        var (lotes, engordas, obras, estrutura) = await DespesaQueryHandler.LigacoesAsync(id, atual?.Despesa, atual is null ? q.Estrutura : null, despesas,
            ciclos, manutencao, melhorias, cancelamento);
        var erros = new Erros();
        // Por diária: os dias vezes o valor da diária dão o valor, e o resumo entra na descrição
        var porDiaria = atual is null && q.Categoria == CategoriaDespesa.MaoDeObra && (!string.IsNullOrWhiteSpace(q.Dias) || !string.IsNullOrWhiteSpace(q.ValorDiaria));
        var (pagamento, errosDiaria) = porDiaria ? RelatorioFinanceiro.Diarias(q.Dias, q.ValorDiaria, q.Descricao, T) : (null, []);
        erros.Juntar(errosDiaria);
        var valor = pagamento?.Total ?? Numeros.Ler(q.Valor);
        erros.Se(q.Categoria is null or CategoriaDespesa.Deslocamento, "categoria", "Escolha o tipo de despesa.")
            .Se(q.Lote is { } l && lotes.All(x => x.Id != l), "lote", "Escolha um lote da lista.");
        var engorda = q.Engorda is { } e ? engordas.FirstOrDefault(x => x.Id == e) : null;
        erros.Se(q.Engorda is not null && engorda is null && q.Engorda != atual?.Despesa.CicloId, "engorda", T.EngordaErro)
            .Se(q.Obra is { } o && obras.All(x => x.Id != o), "obra", frases.Melhorias.ErroObra);
        // A despesa da engorda sem lote escolhido vai para o lote da engorda
        var lote = q.Lote ?? (engorda?.Dados.LoteId is { } doLote && lotes.Any(x => x.Id == doLote) ? doLote : null);
        var errosDespesa = RelatorioFinanceiro.ValidarDespesa(pagamento?.Descricao ?? q.Descricao, valor, q.Data, hoje);
        // Com as diárias erradas, o erro fica nelas, e não no valor
        if (porDiaria) errosDespesa.Remove("Valor");
        erros.Juntar(errosDespesa);
        if (erros.Algum) return erros.Falha<AvisoDto>();
        var data = q.Data!.Value;
        var naLista = new LinkDoAvisoDto("Ver os gastos do mês", NoMes(id, data, hoje));

        if (atual is not null)
        {
            var ultima = await alteracoes.UltimaAsync(id, RegistroAlterado.Despesa, atual.Despesa.Id, cancelamento);
            switch (await despesas.CorrigirAsync(id, atual.Despesa.Id, q.Categoria!.Value, q.Descricao, valor!.Value, data, lote, usuario.Id, q.Versao, q.Engorda,
                        (q.Obra, true), cancelamento))
            {
                case ResultadoCorrecao.NaoEncontrado: return BaseResult<AvisoDto>.NaoEncontrado("Despesa não encontrada.");
                case ResultadoCorrecao.AlteradoPorOutro: return BaseResult<AvisoDto>.CreateFailure(T.AlteradoPorOutro, TipoErro.Conflito);
            }
            return BaseResult<AvisoDto>.CreateSuccess(new(T.DespesaCorrigida, ServicoAlteracoes.AvisoDaCorrecao(ultima,
                await alteracoes.UltimaAsync(id, RegistroAlterado.Despesa, atual.Despesa.Id, cancelamento), hoje), Link: naLista), T.DespesaCorrigida);
        }

        // Na compra da estrutura: a despesa já lançada com o mesmo valor (ligar a ela ou lançar outra)
        if (estrutura is not null && q.EscolhaCompra != "nova"
            && RelatorioFinanceiro.Parecida(valor!.Value, data, (await despesas.ValendoAsync(id, cancelamento)).Where(d => d.EstruturaId is null)) is { } parecida)
        {
            var naFicha = new LinkDoAvisoDto("Ver a estrutura", $"/fazenda/{id}/manutencao/{estrutura.Id}");
            if (q.EscolhaCompra == "ligar" && q.Parecida == parecida.Id)
            {
                await despesas.LigarAEstruturaAsync(id, parecida.Id, estrutura.Id, usuario.Id, cancelamento);
                return BaseResult<AvisoDto>.CreateSuccess(new(T.CompraLigada, Frases.Preencher(T.CompraLigadaDetalhe, ("estrutura", estrutura.Nome)),
                    Link: naFicha), T.CompraLigada);
            }
            var texto = q.EscolhaCompra is null
                ? Frases.Preencher(T.CompraParecida, ("gasto", parecida.NaFrase), ("valor", Numeros.Reais(parecida.Valor)), ("dia", Formatos.Data(parecida.Data, hoje)),
                    ("estrutura", estrutura.Nome))
                : T.CompraEscolha;
            return new Erros().Add("escolhaCompra", texto).Add("parecida", parecida.Id.ToString(System.Globalization.CultureInfo.InvariantCulture))
                .Falha<AvisoDto>(texto);
        }
        // O custo da manutenção ou da saúde que já entra nas contas ("É outro gasto" grava assim mesmo)
        if (!q.OutroGasto && RelatorioFinanceiro.Parecido(valor!.Value, data, await relatorios.DeOutrasTelasAsync(id, cancelamento), g => g.Gasto) is { } jaNasContas)
        {
            var texto = Frases.Preencher(T.JaNasContas, ("gasto", jaNasContas.Gasto.NaFrase), ("valor", Numeros.Reais(jaNasContas.Gasto.Valor)),
                ("dia", Formatos.Data(jaNasContas.Gasto.Data, hoje)), ("onde", jaNasContas.Origem == OrigemDoGasto.Manutencao ? T.NaManutencao : T.NaSaude));
            // "Ver onde foi lançado": o endereço do lançamento parecido vem à parte, no campo "outroGasto.link"
            return new Erros().Add("outroGasto", texto).Add("outroGasto.link", jaNasContas.Link).Falha<AvisoDto>(texto);
        }

        var descricao = pagamento?.Descricao ?? q.Descricao;
        var gravou = await despesas.LancarAsync(id, q.Categoria!.Value, descricao, valor!.Value, data, lote, usuario.Id, q.Envio, q.Engorda, estrutura?.Id, q.Obra,
            cancelamento);
        // A compra da estrutura volta para a ficha; o gasto da obra, para a ficha da obra
        var depois = estrutura is { } comprada ? new LinkDoAvisoDto("Ver a estrutura", $"/fazenda/{id}/manutencao/{comprada.Id}")
            : q.Obra is { } daObra ? new LinkDoAvisoDto("Ver a obra", $"/fazenda/{id}/melhorias/{daObra}#gastos")
            : naLista;
        return gravou
            ? BaseResult<AvisoDto>.CreateSuccess(new(T.DespesaSalva,
                $"{q.Categoria!.Value.NomeCurto()}, {Numeros.Reais(valor.Value)}{(pagamento is null ? "" : $": {pagamento.Descricao}")}.",
                Destaque: T.DespesaCadastrada, Link: depois), T.DespesaSalva)
            : BaseResult<AvisoDto>.CreateSuccess(new(T.Duplicado, JaRegistrado: true, Link: depois), T.Duplicado);
    }

    public async Task<BaseResult<AvisoDto>> Handle(ExcluirDespesaCommand q, CancellationToken cancelamento)
    {
        var id = contexto.Id;
        var hoje = relogio.Hoje;
        if (await despesas.ObterAsync(id, q.Despesa, cancelamento) is not { Rastro.Excluido: false } atual || atual.Despesa.EhDeslocamento != q.Deslocamento
            || !await despesas.ExcluirAsync(id, atual.Despesa.Id, usuario.Id, cancelamento))
            return BaseResult<AvisoDto>.NaoEncontrado(q.Deslocamento ? "Ida à fazenda não encontrada." : "Despesa não encontrada.");
        var d = atual.Despesa;
        var naLista = new LinkDoAvisoDto("Ver os gastos do mês", NoMes(id, d.Data, hoje));
        return q.Deslocamento
            ? BaseResult<AvisoDto>.CreateSuccess(new(frases.Deslocamento.Excluida, $"{Formatos.Data(d.Data, hoje)}, {Numeros.Reais(d.Valor)}.", Link: naLista),
                frases.Deslocamento.Excluida)
            : BaseResult<AvisoDto>.CreateSuccess(new(T.DespesaExcluida, $"{d.NomeNaTela}, {Numeros.Reais(d.Valor)}.", Link: naLista), T.DespesaExcluida);
    }
}

/// <summary>
/// A ida à fazenda (porta dos POST de <c>Custos/Deslocamento</c>): só o dia e o valor são exigidos; com os km, o consumo
/// e o preço do litro o app faz a conta, e o valor que o produtor diz vale no lugar dela. O caminho digitado pode ser
/// salvo para as próximas viagens. Também os caminhos salvos (porta dos POST de <c>Custos/Caminhos</c>).
/// </summary>
public sealed class DeslocamentoCommandHandlers(ContextoDaFazenda contexto, RepositorioDespesas despesas, RepositorioDeslocamento deslocamento,
    RepositorioAlteracoes alteracoes, IUsuarioAtual usuario, Frases frases, Relogio relogio) :
    IRequestHandler<DeslocamentoCommand, BaseResult<AvisoDto>>,
    IRequestHandler<CaminhoCommand, BaseResult<AvisoDto>>,
    IRequestHandler<CaminhoNaListaCommand, BaseResult<AvisoDto>>
{
    private FrasesDeslocamento T => frases.Deslocamento;

    public async Task<BaseResult<AvisoDto>> Handle(DeslocamentoCommand q, CancellationToken cancelamento)
    {
        var id = contexto.Id;
        var hoje = relogio.Hoje;
        DespesaLancada? atual = null;
        if (q.Despesa is { } numero && ((atual = await despesas.ObterAsync(id, numero, cancelamento)) is null || atual.Rastro.Excluido || !atual.Despesa.EhDeslocamento))
            return BaseResult<AvisoDto>.NaoEncontrado("Ida à fazenda não encontrada.");
        var viagem = atual?.Despesa.Viagem;
        var caminhos = (await deslocamento.TrajetosAsync(id, cancelamento)).Where(c => c.Ativo || c.Id == viagem?.TrajetoId).ToList();
        var veiculos = (await deslocamento.EquipamentosAsync(id, cancelamento)).Where(e => e.Ativo || e.Id == viagem?.EquipamentoId).ToList();
        var erros = new Erros();
        var caminho = q.Caminho is > 0 ? caminhos.FirstOrDefault(c => c.Id == q.Caminho) : null;
        erros.Se(q.Caminho is > 0 && caminho is null, "caminho", T.ErroCaminho);
        var veiculo = q.Meio is null or MeioDaViagem.VeiculoFazenda && q.Veiculo is { } v ? veiculos.FirstOrDefault(e => e.Id == v) : null;
        erros.Se(q.Meio is null or MeioDaViagem.VeiculoFazenda && q.Veiculo is not null && veiculo is null, "veiculo", T.ErroEquipamento);
        // Com o caminho salvo escolhido, os km digitados (a viagem foi por outro lugar) valem; a origem é a dele
        var formulario = new FormularioViagem(q.Data, q.Valor, q.Meio, veiculo, caminho, caminho is null ? q.Origem : null, caminho is null ? q.KmIda : null, q.SoIda,
            q.Consumo, q.Combustivel, q.PrecoLitro, q.Desgaste, q.Pedagio, q.Alimentacao, q.Descricao);
        var (pronta, errosViagem) = ServicoDeslocamento.Montar(formulario, hoje, T);
        erros.Juntar(errosViagem);
        if (erros.Algum || pronta is null) return erros.Falha<AvisoDto>();

        // "Salvar este caminho": o digitado vira um caminho da lista, e a viagem fica ligada a ele
        if (caminho is null && q.SalvarCaminho && atual is null && pronta.Viagem.Origem is { } origem && Numeros.Ler(q.KmIda) is { } kmIda)
        {
            var salvo = await deslocamento.SalvarTrajetoAsync(id, origem, kmIda, usuario.Id, cancelamento);
            pronta = pronta with { Viagem = pronta.Viagem with { TrajetoId = salvo.Id } };
        }
        var data = q.Data!.Value;
        var naLista = new LinkDoAvisoDto("Ver os gastos do mês", NoMes(id, data, hoje));
        if (atual is not null)
        {
            var ultima = await alteracoes.UltimaAsync(id, RegistroAlterado.Despesa, atual.Despesa.Id, cancelamento);
            switch (await despesas.CorrigirViagemAsync(id, atual.Despesa.Id, pronta, data, usuario.Id, q.Versao, cancelamento))
            {
                case ResultadoCorrecao.NaoEncontrado: return BaseResult<AvisoDto>.NaoEncontrado("Ida à fazenda não encontrada.");
                case ResultadoCorrecao.AlteradoPorOutro: return BaseResult<AvisoDto>.CreateFailure(frases.Custos.AlteradoPorOutro, TipoErro.Conflito);
            }
            return BaseResult<AvisoDto>.CreateSuccess(new(T.Corrigida, ServicoAlteracoes.AvisoDaCorrecao(ultima,
                await alteracoes.UltimaAsync(id, RegistroAlterado.Despesa, atual.Despesa.Id, cancelamento), hoje), Link: naLista), T.Corrigida);
        }
        var gravou = await despesas.LancarViagemAsync(id, pronta, data, usuario.Id, q.Envio, cancelamento);
        var resumo = ServicoDeslocamento.Resumo(pronta.Viagem);
        return gravou
            ? BaseResult<AvisoDto>.CreateSuccess(new(T.Salva, $"{Numeros.Reais(pronta.Valor)}{(resumo.Length > 0 ? $": {resumo}" : "")}.", Destaque: T.Cadastrada,
                Link: naLista), T.Salva)
            : BaseResult<AvisoDto>.CreateSuccess(new(frases.Custos.Duplicado, JaRegistrado: true, Link: naLista), frases.Custos.Duplicado);
    }

    public async Task<BaseResult<AvisoDto>> Handle(CaminhoCommand q, CancellationToken cancelamento)
    {
        var id = contexto.Id;
        var caminhos = await deslocamento.TrajetosAsync(id, cancelamento);
        if (q.Caminho is { } numero && caminhos.All(c => c.Id != numero)) return BaseResult<AvisoDto>.NaoEncontrado("Caminho não encontrado.");
        var origem = q.Origem?.Trim();
        var km = Numeros.Ler(q.KmIda);
        var erros = new Erros().Se(origem is not { Length: >= 2 and <= 60 }, "origem", T.ErroOrigem)
            .Se(km is not > 0 || km > ServicoDeslocamento.MaximoKmIda, "kmIda", T.ErroKm);
        if (erros.Algum) return erros.Falha<AvisoDto>();
        if (q.Caminho is { } corrigir)
            return await deslocamento.CorrigirTrajetoAsync(id, corrigir, origem!, km!.Value, usuario.Id, cancelamento)
                ? BaseResult<AvisoDto>.CreateSuccess(new(T.CaminhoCorrigido), T.CaminhoCorrigido)
                : Erros.Campo<AvisoDto>("origem", T.CaminhoRepetido);
        if (caminhos.Any(c => c.Ativo && string.Equals(c.Origem.Trim(), origem, StringComparison.OrdinalIgnoreCase)))
            return Erros.Campo<AvisoDto>("origem", T.CaminhoRepetido);
        var salvo = await deslocamento.SalvarTrajetoAsync(id, origem!, km!.Value, usuario.Id, cancelamento);
        return BaseResult<AvisoDto>.CreateSuccess(new(T.CaminhoSalvo, Destaque: T.CaminhoCadastrado, RestoOpcional: true,
            Id: salvo.Id.ToString(System.Globalization.CultureInfo.InvariantCulture)), T.CaminhoSalvo);
    }

    public async Task<BaseResult<AvisoDto>> Handle(CaminhoNaListaCommand q, CancellationToken cancelamento)
    {
        var id = contexto.Id;
        if ((await deslocamento.TrajetosAsync(id, cancelamento)).All(c => c.Id != q.Caminho)) return BaseResult<AvisoDto>.NaoEncontrado("Caminho não encontrado.");
        if (await deslocamento.TrajetoNaListaAsync(id, q.Caminho, q.Ativo, usuario.Id, cancelamento))
            return BaseResult<AvisoDto>.CreateSuccess(new(q.Ativo ? T.CaminhoVoltou : T.CaminhoTirado), q.Ativo ? T.CaminhoVoltou : T.CaminhoTirado);
        // Volta à lista com o nome de outro que já está nela
        return q.Ativo
            ? BaseResult<AvisoDto>.CreateFailure(T.CaminhoRepetido, TipoErro.Conflito)
            : BaseResult<AvisoDto>.CreateSuccess(new(T.CaminhoTirado), T.CaminhoTirado);
    }
}
