using System.Globalization;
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
/// Cadastrar estrutura (porta do POST de <c>Manutencao/Estrutura</c>): o que é, o nome, o pasto e o ponto (opcionais) e
/// as medidas. Quem vê dinheiro diz quanto custou a compra: a despesa entra em Compras, ligada à estrutura, com o mesmo
/// envio (o reenvio não lança duas vezes). Já tendo uma despesa com o mesmo valor, pergunta se é a mesma (campo
/// <c>escolhaCompra</c>, com o número dela em <c>parecida</c>).
/// </summary>
public sealed class NovaEstruturaCommandHandler(ContextoDaFazenda contexto, RepositorioManutencao manutencao, RepositorioAreas areas,
    RepositorioDespesas despesas, Frases frases, ServicoManutencao regras, IUsuarioAtual usuario, Relogio relogio)
    : IRequestHandler<NovaEstruturaCommand, BaseResult<AvisoDto>>
{
    public async Task<BaseResult<AvisoDto>> Handle(NovaEstruturaCommand q, CancellationToken cancelamento)
    {
        var id = contexto.Id;
        var hoje = relogio.Hoje;
        var t = frases.Manutencao;
        var custos = frases.Custos;
        var erros = new Erros();
        erros.Se(q.Area is { } a && (await areas.ListarDoProdutorAsync(id, cancelamento)).All(x => x.Id != a), "area", "Escolha um pasto da lista.");
        erros.Juntar(ServicoManutencao.ValidarEstrutura(q.Tipo, q.Nome, q.Latitude, q.Longitude));
        var (errosMedidas, medidas) = regras.ValidarMedidas(q.Tipo, q.Quantidade, q.Comprimento, q.Litros, q.Extensao);
        erros.Juntar(errosMedidas);
        // A compra (opcional, só quem vê dinheiro): valor e dia como numa despesa
        var compra = contexto.VeDinheiro && !string.IsNullOrWhiteSpace(q.Compra) ? Numeros.Ler(q.Compra) ?? -1 : (decimal?)null;
        if (compra is not null)
            foreach (var (campo, mensagem) in RelatorioFinanceiro.ValidarDespesa(null, compra, q.CompraDia, hoje))
                erros.Add(campo == "Data" ? "compraDia" : "compra", mensagem);
        if (erros.Algum) return erros.Falha<AvisoDto>();
        var nome = q.Nome!.Trim();
        // Já tem uma despesa com o mesmo valor, sem estrutura: é a mesma compra?
        Despesa? ligarA = null;
        if (compra is { } valor && q.EscolhaCompra != "nova"
            && RelatorioFinanceiro.Parecida(valor, q.CompraDia!.Value, (await despesas.ValendoAsync(id, cancelamento)).Where(d => d.EstruturaId is null)) is { } parecida)
        {
            if (q.EscolhaCompra == "ligar" && q.Parecida == parecida.Id) ligarA = parecida;
            else
            {
                var texto = q.EscolhaCompra is null
                    ? Frases.Preencher(custos.CompraParecida, ("gasto", parecida.NaFrase), ("valor", Numeros.Reais(parecida.Valor)),
                        ("dia", Formatos.Data(parecida.Data, hoje)), ("estrutura", nome))
                    : custos.CompraEscolha;
                return new Erros().Add("escolhaCompra", texto).Add("parecida", parecida.Id.ToString(CultureInfo.InvariantCulture)).Falha<AvisoDto>(texto);
            }
        }
        long estrutura;
        try
        {
            estrutura = await manutencao.CriarEstruturaAsync(id, q.Tipo!.Value, nome, q.Area, q.Latitude, q.Longitude, usuario.Id, q.Envio, medidas, cancelamento);
        }
        catch (Npgsql.PostgresException e) when (e.MessageText.Contains("fora da fazenda", StringComparison.Ordinal))
        {
            return Erros.Campo<AvisoDto>("ponto", "O ponto marcado fica fora da fazenda. Marque de novo no mapa.");
        }
        string? detalhe = null;
        if (ligarA is not null)
        {
            await despesas.LigarAEstruturaAsync(id, ligarA.Id, estrutura, usuario.Id, cancelamento);
            detalhe = Frases.Preencher(custos.CompraLigadaDetalhe, ("estrutura", nome));
        }
        else if (compra is { } lancar)
        {
            // O mesmo envio da estrutura: o reenvio sem sinal não lança a compra duas vezes
            var nova = new Estrutura(estrutura, q.Tipo.Value, nome, null, null, null, null, Medidas: medidas);
            await despesas.LancarAsync(id, CategoriaDespesa.Compras, regras.DescricaoDaCompra(nova), lancar, q.CompraDia!.Value, null, usuario.Id, q.Envio,
                estruturaId: estrutura, cancelamento: cancelamento);
            detalhe = Frases.Preencher(t.CadastradaComCompra, ("valor", Numeros.Reais(lancar)));
        }
        // Sem a compra, o que vem a seguir (medidas, água, compra, lançar) fica na ficha, sob "Se quiser, complete:"
        return BaseResult<AvisoDto>.CreateSuccess(new(t.Cadastrada, detalhe, Destaque: t.CadastradaTitulo, RestoOpcional: true,
            Id: estrutura.ToString(CultureInfo.InvariantCulture), Link: new("Ver a estrutura", $"{ManutencaoNaTela.Link(id, estrutura)}?nova=true")), t.Cadastrada);
    }
}

/// <summary>
/// A ficha da estrutura (porta dos POST de <c>Manutencao/Detalhe</c>): problema, reparo ou revisão (o reparo fecha os
/// problemas em aberto; o custo já lançado nas despesas pede o "É outro gasto", campo <c>outroGasto</c>), a água da
/// fonte, o carro-pipa (lançar e excluir), as medidas, levar para outro pasto, excluir um registro e tirar da lista.
/// </summary>
public sealed class EstruturaCommandHandlers(ContextoDaFazenda contexto, RepositorioManutencao manutencao, RepositorioAgua agua, RepositorioAreas areas,
    RepositorioDespesas despesas, Frases frases, ServicoManutencao regras, IUsuarioAtual usuario, Relogio relogio) :
    IRequestHandler<OcorrenciaCommand, BaseResult<AvisoDto>>,
    IRequestHandler<AguaDaFonteCommand, BaseResult<AvisoDto>>,
    IRequestHandler<CarroPipaCommand, BaseResult<AvisoDto>>,
    IRequestHandler<ExcluirCarroPipaCommand, BaseResult<AvisoDto>>,
    IRequestHandler<MedidasDaEstruturaCommand, BaseResult<AvisoDto>>,
    IRequestHandler<LevarEstruturaCommand, BaseResult<AvisoDto>>,
    IRequestHandler<ExcluirOcorrenciaCommand, BaseResult<AvisoDto>>,
    IRequestHandler<TirarEstruturaCommand, BaseResult<AvisoDto>>
{
    private const string NaoEncontrada = "Estrutura não encontrada.";
    private FrasesManutencao T => frases.Manutencao;

    private async Task<(IReadOnlyList<Estrutura> Todas, Estrutura? Esta)> EstruturaAsync(long estrutura, CancellationToken cancelamento)
    {
        var todas = await manutencao.EstruturasAsync(contexto.Id, cancelamento);
        return (todas, todas.FirstOrDefault(e => e.Id == estrutura));
    }

    public async Task<BaseResult<AvisoDto>> Handle(OcorrenciaCommand q, CancellationToken cancelamento)
    {
        var id = contexto.Id;
        var hoje = relogio.Hoje;
        if ((await EstruturaAsync(q.Estrutura, cancelamento)).Esta is not { } esta) return BaseResult<AvisoDto>.NaoEncontrado(NaoEncontrada);
        var erros = new Erros();
        var foto = FotosEnviadas.Ler(q.Foto, erros);
        // O vaqueiro não lança valor (o campo nem aparece para ele)
        var custo = contexto.VeDinheiro ? Numeros.Ler(q.Custo) : null;
        erros.Juntar(ServicoManutencao.ValidarOcorrencia(q.Tipo, q.Descricao, custo, q.Data, q.ProximaRevisao, hoje));
        if (regras.ValidarAfetados(esta, q.Afetados, out var afetados) is { } erroAfetados) erros.Add("afetados", erroAfetados);
        if (erros.Algum) return erros.Falha<AvisoDto>();
        // O custo já lançado nas despesas contaria duas vezes: avisa antes ("É outro gasto" grava assim mesmo)
        if (custo is > 0 && !q.OutroGasto && RelatorioFinanceiro.Parecida(custo.Value, q.Data!.Value, await despesas.ValendoAsync(id, cancelamento)) is { } parecida)
        {
            var texto = Frases.Preencher(T.CustoJaLancado, ("gasto", parecida.NaFrase), ("valor", Numeros.Reais(parecida.Valor)),
                ("dia", Formatos.Data(parecida.Data, hoje)));
            return new Erros().Add("outroGasto", texto).Falha<AvisoDto>(texto);
        }
        var abertos = ServicoManutencao.Situacao([esta], await manutencao.OcorrenciasAsync(id, cancelamento), hoje)[0].ProblemasAbertos.Count;
        if (!await manutencao.RegistrarOcorrenciaAsync(id, esta.Id, q.Tipo!.Value, q.Data!.Value, q.Descricao!, custo, q.ProximaRevisao, foto, usuario.Id, q.Envio,
                afetados, cancelamento))
            return BaseResult<AvisoDto>.CreateSuccess(new(frases.SemSinal.JaRegistrado, JaRegistrado: true), frases.SemSinal.JaRegistrado);
        var titulo = $"{q.Tipo.Value.Nome()} registrado.";
        var detalhe = string.Join(" ", new[]
        {
            q.Tipo == TipoOcorrencia.Reparo && abertos > 0 ? "Os problemas em aberto desta estrutura foram dados como resolvidos." : null,
            custo is > 0 ? Frases.Preencher(T.CustoNasContas, ("valor", Numeros.Reais(custo.Value))) : null,
        }.Where(x => x is not null));
        return BaseResult<AvisoDto>.CreateSuccess(new(titulo, detalhe.Length > 0 ? detalhe : null), titulo);
    }

    public async Task<BaseResult<AvisoDto>> Handle(AguaDaFonteCommand q, CancellationToken cancelamento)
    {
        var id = contexto.Id;
        var hoje = relogio.Hoje;
        if ((await EstruturaAsync(q.Estrutura, cancelamento)).Esta is not { } esta || !esta.Tipo.FonteDeAgua())
            return BaseResult<AvisoDto>.NaoEncontrado("Fonte de água não encontrada.");
        var erros = new Erros();
        int? capacidade = null;
        if (!esta.Tipo.NaoAcaba())
        {
            var lido = Numeros.Ler(q.Capacidade);
            if (lido is not null && (lido < 100 || lido > 100_000_000 || lido != Math.Floor(lido.Value)))
                erros.Add("capacidade", "Informe quantos litros cabem, só com números, ex.: 16000.");
            else capacidade = (int?)lido;
            erros.Juntar(ServicoManutencao.ValidarMedicao(q.Nivel, q.DataNivel, q.Metodo, hoje));
            erros.Se(q.Fundo is not null && ServicoManutencao.Fundos.All(f => f.Pct != q.Fundo), "fundo", "Escolha quanto fica no fundo.");
        }
        var lotes = q.Lotes ?? [];
        var validos = (await agua.LotesComFonteAsync(id, cancelamento)).Select(l => l.Lote.Id).ToHashSet();
        erros.Se(lotes.Any(l => !validos.Contains(l)), "lotes", "Escolha lotes da lista.");
        if (erros.Algum) return erros.Falha<AvisoDto>();
        // O nível só vale para cisterna e caixa d'água (poço e água encanada não acabam na conta)
        var medicao = esta.Tipo.TemNivel() && q.Nivel is { } nivel ? new MedicaoNova(nivel, q.DataNivel!.Value, q.Metodo!.Value, usuario.Id, q.Envio) : null;
        var gravou = await manutencao.SalvarAguaAsync(id, esta.Id, capacidade, medicao, [.. lotes], esta.Tipo.TemNivel() ? q.Fundo : null, cancelamento);
        if (medicao is not null && !gravou)
            return BaseResult<AvisoDto>.CreateSuccess(new(frases.SemSinal.JaRegistrado, JaRegistrado: true), frases.SemSinal.JaRegistrado);
        const string salva = "Água desta fonte salva.";
        return BaseResult<AvisoDto>.CreateSuccess(new(salva,
            medicao is null ? "A autonomia da fazenda já conta com ela." : "O nível entrou no histórico e a autonomia já conta com ele."), salva);
    }

    public async Task<BaseResult<AvisoDto>> Handle(CarroPipaCommand q, CancellationToken cancelamento)
    {
        var id = contexto.Id;
        var hoje = relogio.Hoje;
        if ((await EstruturaAsync(q.Estrutura, cancelamento)).Esta is not { } esta || !esta.Tipo.TemNivel())
            return BaseResult<AvisoDto>.NaoEncontrado("Cisterna ou caixa d'água não encontrada.");
        // O vaqueiro não lança valor (o campo nem aparece para ele)
        var (erros, litros, valor) = regras.ValidarCarroPipa(esta, q.Data, q.Litros, contexto.VeDinheiro ? q.Valor : null, q.Nivel, hoje);
        if (erros.Count > 0) return new Erros().Juntar(erros).Falha<AvisoDto>();
        // O valor já lançado nas despesas contaria duas vezes: avisa antes ("É outro gasto" grava assim mesmo)
        if (valor is > 0 && !q.OutroGasto && RelatorioFinanceiro.Parecida(valor.Value, q.Data!.Value, await despesas.ValendoAsync(id, cancelamento)) is { } parecida)
        {
            var texto = Frases.Preencher(T.CustoJaLancado, ("gasto", parecida.NaFrase), ("valor", Numeros.Reais(parecida.Valor)),
                ("dia", Formatos.Data(parecida.Data, hoje)));
            return new Erros().Add("outroGasto", texto).Falha<AvisoDto>(texto);
        }
        if (!await manutencao.RegistrarCarroPipaAsync(id, esta.Id, new CarroPipaNovo(q.Data!.Value, litros, valor, q.Nivel, usuario.Id, q.Envio), cancelamento))
            return BaseResult<AvisoDto>.CreateSuccess(new(frases.SemSinal.JaRegistrado, JaRegistrado: true), frases.SemSinal.JaRegistrado);
        var detalhe = string.Join(" ", new[]
        {
            Frases.Preencher(T.PipaSalvoDetalhe, ("litros", Numeros.Inteiro(litros)), ("dia", Formatos.Data(q.Data.Value, hoje))),
            valor is > 0 ? Frases.Preencher(T.CustoNasContas, ("valor", Numeros.Reais(valor.Value))) : null,
            q.Nivel is null ? T.PipaSemNivel : T.PipaComNivel,
        }.Where(x => x is not null));
        return BaseResult<AvisoDto>.CreateSuccess(new(T.PipaSalvo, detalhe), T.PipaSalvo);
    }

    public async Task<BaseResult<AvisoDto>> Handle(ExcluirCarroPipaCommand q, CancellationToken cancelamento)
    {
        if (!await manutencao.ExcluirCarroPipaAsync(contexto.Id, q.Estrutura, q.CarroPipa, usuario.Id, cancelamento))
            return BaseResult<AvisoDto>.NaoEncontrado(T.PipaNaoEncontrado);
        return BaseResult<AvisoDto>.CreateSuccess(new(T.PipaExcluido, T.PipaExcluidoDetalhe), T.PipaExcluido);
    }

    public async Task<BaseResult<AvisoDto>> Handle(MedidasDaEstruturaCommand q, CancellationToken cancelamento)
    {
        if ((await EstruturaAsync(q.Estrutura, cancelamento)).Esta is not { } esta || !esta.Tipo.TemMedidas())
            return BaseResult<AvisoDto>.NaoEncontrado(NaoEncontrada);
        var (errosMedidas, medidas) = regras.ValidarMedidas(esta.Tipo, q.Quantidade, q.Comprimento, q.Litros, q.Extensao);
        if (errosMedidas.Count > 0) return new Erros().Juntar(errosMedidas).Falha<AvisoDto>();
        await manutencao.AtualizarEstruturaAsync(contexto.Id, esta.Id, esta.Nome, medidas, cancelamento);
        return BaseResult<AvisoDto>.CreateSuccess(new(T.MedidasSalvas, regras.Medida(esta with { Medidas = medidas })), T.MedidasSalvas);
    }

    public async Task<BaseResult<AvisoDto>> Handle(LevarEstruturaCommand q, CancellationToken cancelamento)
    {
        var id = contexto.Id;
        var (todas, achada) = await EstruturaAsync(q.Estrutura, cancelamento);
        if (achada is not { } esta || !esta.Tipo.SeMuda()) return BaseResult<AvisoDto>.NaoEncontrado(NaoEncontrada);
        long? juntar = q.Destino is ['g', .. var g] && long.TryParse(g, CultureInfo.InvariantCulture, out var gid)
            && todas.Any(x => x.Id == gid && ServicoManutencao.PodeJuntar(esta, x)) ? gid : null;
        Guid? pasto = q.Destino is ['p', .. var a] && Guid.TryParse(a, out var aid)
            && (await areas.ListarDoProdutorAsync(id, cancelamento)).Any(x => x.Id == aid && x.Tipo != TipoArea.Represa && x.Id != esta.AreaId) ? aid : null;
        var erros = regras.ValidarMudanca(esta, q.Quantos, juntar is not null || pasto is not null, q.NomeNovo, pasto is not null, q.Dia, relogio.Hoje,
            out var quantidade);
        if (erros.Count > 0) return new Erros().Juntar(erros).Falha<AvisoDto>();
        var resultado = await manutencao.MudarAsync(id, esta.Id, quantidade, juntar, pasto, q.NomeNovo, q.Dia!.Value, usuario.Id, q.Envio, cancelamento);
        return resultado.Desfecho switch
        {
            // Foram todos para um grupo de lá: este saiu da lista, a ficha certa é a do grupo que recebeu
            DesfechoMudanca.Feita => BaseResult<AvisoDto>.CreateSuccess(new(T.MudarFeita, Link: new("Ver a estrutura",
                ManutencaoNaTela.Link(id, resultado.ParaEstruturaId is { } para && juntar is not null && quantidade == esta.Quantidade ? para : esta.Id))), T.MudarFeita),
            DesfechoMudanca.JaFeita => BaseResult<AvisoDto>.CreateSuccess(new(frases.SemSinal.JaRegistrado, JaRegistrado: true), frases.SemSinal.JaRegistrado),
            DesfechoMudanca.NaoTemTantos => Erros.Campo<AvisoDto>("quantos", T.MudarErroNaoTem),
            _ => Erros.Campo<AvisoDto>("destino", T.MudarErroDestino),
        };
    }

    public async Task<BaseResult<AvisoDto>> Handle(ExcluirOcorrenciaCommand q, CancellationToken cancelamento)
    {
        var id = contexto.Id;
        if ((await manutencao.OcorrenciasAsync(id, cancelamento)).All(o => o.Id != q.Ocorrencia || o.EstruturaId != q.Estrutura)
            || !await manutencao.ExcluirOcorrenciaAsync(id, q.Ocorrencia, usuario.Id, cancelamento))
            return BaseResult<AvisoDto>.NaoEncontrado("Registro não encontrado.");
        const string excluido = "Registro excluído.";
        return BaseResult<AvisoDto>.CreateSuccess(new(excluido, "Ele sai das contas e fica guardado."), excluido);
    }

    public async Task<BaseResult<AvisoDto>> Handle(TirarEstruturaCommand q, CancellationToken cancelamento)
    {
        if ((await EstruturaAsync(q.Estrutura, cancelamento)).Esta is not { } esta
            || !await manutencao.DesativarEstruturaAsync(contexto.Id, esta.Id, usuario.Id, cancelamento))
            return BaseResult<AvisoDto>.NaoEncontrado(NaoEncontrada);
        const string tirada = "Estrutura tirada da lista.";
        return BaseResult<AvisoDto>.CreateSuccess(new(tirada, "O histórico dela fica guardado."), tirada);
    }
}

/// <summary>
/// Os equipamentos da fazenda (porta dos POST de <c>Manutencao/Equipamentos</c>): cadastrar, corrigir (nome repetido:
/// erro no campo) e tirar da lista ou pôr de volta. Nada se apaga.
/// </summary>
public sealed class EquipamentoCommandHandlers(ContextoDaFazenda contexto, RepositorioDeslocamento deslocamento, Frases frases, IUsuarioAtual usuario) :
    IRequestHandler<EquipamentoCommand, BaseResult<AvisoDto>>,
    IRequestHandler<EquipamentoNaListaCommand, BaseResult<AvisoDto>>
{
    private FrasesDeslocamento T => frases.Deslocamento;

    public async Task<BaseResult<AvisoDto>> Handle(EquipamentoCommand q, CancellationToken cancelamento)
    {
        var id = contexto.Id;
        if (q.Equipamento is { } numero && (await deslocamento.EquipamentosAsync(id, cancelamento)).All(e => e.Id != numero))
            return BaseResult<AvisoDto>.NaoEncontrado("Equipamento não encontrado.");
        var nome = q.Nome?.Trim();
        var consumo = Numeros.Ler(q.Consumo);
        var erros = new Erros().Se(nome is not { Length: >= 1 and <= 40 }, "nome", T.ErroNome).Se(q.Tipo is null, "tipo", T.ErroTipo)
            .Se(!string.IsNullOrWhiteSpace(q.Consumo) && (consumo is not > 0 || consumo > 100), "consumo", T.ErroNumero);
        if (erros.Algum) return erros.Falha<AvisoDto>();
        if (q.Equipamento is { } corrigir)
            return await deslocamento.CorrigirEquipamentoAsync(id, corrigir, nome!, q.Tipo!.Value, q.Combustivel, consumo, usuario.Id, cancelamento)
                ? BaseResult<AvisoDto>.CreateSuccess(new(T.EquipamentoCorrigido), T.EquipamentoCorrigido)
                : Erros.Campo<AvisoDto>("nome", T.EquipamentoRepetido);
        return await deslocamento.CadastrarEquipamentoAsync(id, nome!, q.Tipo!.Value, q.Combustivel, consumo, usuario.Id, cancelamento) is { } novo
            ? BaseResult<AvisoDto>.CreateSuccess(new(T.EquipamentoSalvo, Destaque: T.EquipamentoCadastrado, RestoOpcional: true,
                Id: novo.ToString(CultureInfo.InvariantCulture)), T.EquipamentoSalvo)
            : Erros.Campo<AvisoDto>("nome", T.EquipamentoRepetido);
    }

    public async Task<BaseResult<AvisoDto>> Handle(EquipamentoNaListaCommand q, CancellationToken cancelamento)
    {
        var id = contexto.Id;
        if ((await deslocamento.EquipamentosAsync(id, cancelamento)).All(e => e.Id != q.Equipamento))
            return BaseResult<AvisoDto>.NaoEncontrado("Equipamento não encontrado.");
        if (await deslocamento.EquipamentoNaListaAsync(id, q.Equipamento, q.Ativo, usuario.Id, cancelamento))
            return BaseResult<AvisoDto>.CreateSuccess(new(q.Ativo ? T.EquipamentoVoltou : T.EquipamentoTirado), q.Ativo ? T.EquipamentoVoltou : T.EquipamentoTirado);
        // Volta à lista com o nome de outro que já está nela
        return q.Ativo
            ? BaseResult<AvisoDto>.CreateFailure(T.EquipamentoRepetido, TipoErro.Conflito)
            : BaseResult<AvisoDto>.CreateSuccess(new(T.EquipamentoTirado), T.EquipamentoTirado);
    }
}
