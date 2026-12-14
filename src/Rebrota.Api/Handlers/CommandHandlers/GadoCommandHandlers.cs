using System.Globalization;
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

/// <summary>"Cadastrar lote" (porta do <c>OnPost</c> de <c>Gado/Novo</c>): confere as quatro respostas de novo e grava.</summary>
public sealed class CadastrarLoteCommandHandler(ContextoDaFazenda contexto, RepositorioGado gado, RepositorioAreas areas, Frases frases,
    Relogio relogio) : IRequestHandler<CadastrarLoteCommand, BaseResult<AvisoDto>>
{
    public const string NaoSei = "nao-sei";

    public async Task<BaseResult<AvisoDto>> Handle(CadastrarLoteCommand request, CancellationToken cancelamento)
    {
        var passo = await NovoLoteQueryHandler.PassoAsync(gado, contexto.Id, request.Nome, request.Categoria, request.Quantidade, true, true,
            cancelamento);
        if (passo.Passo < NovoLoteQueryHandler.Passos) return new Erros().Juntar(passo.Campos).Falha<AvisoDto>();
        var categoria = passo.Categoria!.Value;

        var erros = new Erros();
        Guid? areaId = null;
        if (!string.IsNullOrEmpty(request.Local) && request.Local != NaoSei)
        {
            if (Guid.TryParse(request.Local, out var lido) && (await areas.ListarDoProdutorAsync(contexto.Id, cancelamento)).Any(a => a.Id == lido))
                areaId = lido;
            else erros.Add("local", "Escolha uma das áreas da lista, ou \"Não sei\".");
        }
        decimal? peso = null;
        if (!string.IsNullOrWhiteSpace(request.Peso))
        {
            peso = Numeros.Ler(request.Peso);
            if (peso is null or < 1 or > 2000)
                erros.Add("peso", $"Informe o peso médio de um animal em kg, ex.: {categoria.Especie().ExemploPeso()}. Se não souber, deixe em branco.");
            else peso = Math.Round(peso.Value, 1);
        }
        if (erros.Algum) return erros.Falha<AvisoDto>();

        var finalidade = RotulosLeite.TentarLer(request.Finalidade, out var f) ? f : FinalidadeLote.Corte;
        var loteId = await gado.CriarAsync(contexto.Id, request.Nome!.Trim(), categoria, passo.Quantidade!.Value, peso, areaId, relogio.Hoje, finalidade,
            cancelamento);
        // Da calculadora "É uma boa compra?": falta só conferir a compra e salvar a conta do lote
        return BaseResult<AvisoDto>.CreateSuccess(request.DaCalculadora
            ? new AvisoDto("Lote cadastrado.", frases.ResultadoLote.ConfiraACompra, Id: loteId.ToString())
            : new AvisoDto("Lote cadastrado.", Destaque: frases.Gado.LoteCadastrado, RestoOpcional: true, Id: loteId.ToString()), "Lote cadastrado.");
    }
}

/// <summary>
/// "Editar lote" (porta dos POST de <c>Gado/Editar</c>, com o apagar de vez de <c>Gado/Lote</c>): editar, encerrar e,
/// só o suporte, apagar de vez.
/// </summary>
public sealed class EditarLoteCommandHandlers(ContextoDaFazenda contexto, ItensDaFazenda itens, RepositorioGado gado, IUsuarioAtual usuario,
    Relogio relogio) :
    IRequestHandler<EditarLoteCommand, BaseResult<AvisoDto>>,
    IRequestHandler<EncerrarLoteCommand, BaseResult<AvisoDto>>,
    IRequestHandler<ApagarLoteDeVezCommand, BaseResult<AvisoDto>>
{
    public async Task<BaseResult<AvisoDto>> Handle(EditarLoteCommand request, CancellationToken cancelamento)
    {
        if (await itens.LoteAsync(request.LoteId, cancelamento) is not { } lote) return BaseResult<AvisoDto>.NaoEncontrado("Lote não encontrado.");
        var erros = new Erros();
        if (ServicoGado.ValidarNome(request.Nome) is { } erroNome) erros.Add("nome", erroNome);
        else if (!string.Equals(request.Nome!.Trim(), lote.Nome.Trim(), StringComparison.OrdinalIgnoreCase)
                 && await gado.NomeEmUsoAsync(lote.FazendaId, request.Nome, cancelamento))
            erros.Add("nome", "Já existe outro lote com esse nome nesta fazenda.");
        if (!RotulosGado.TentarLer(request.Categoria, out var categoria)) erros.Add("categoria", "Escolha um dos tipos de animal.");
        var (quantidade, erroQuantidade) = ServicoGado.LerQuantidade(request.Quantidade);
        if (erroQuantidade is not null) erros.Add("quantidade", erroQuantidade);
        if (erros.Algum) return erros.Falha<AvisoDto>();

        var finalidade = RotulosLeite.TentarLer(request.Finalidade, out var f) ? f : lote.Finalidade;
        var alteracoes = ServicoGado.Alteracoes(lote, request.Nome!, categoria, quantidade!.Value, finalidade);
        if (alteracoes.Count == 0) return BaseResult<AvisoDto>.CreateSuccess(new("Nada mudou."), "Nada mudou.");
        await gado.EditarAsync(lote.Id, request.Nome!, categoria, quantidade.Value, alteracoes, relogio.Hoje, usuario.Id, finalidade, cancelamento);
        return BaseResult<AvisoDto>.CreateSuccess(new("Lote salvo.", "A mudança fica registrada no histórico do lote."), "Lote salvo.");
    }

    public async Task<BaseResult<AvisoDto>> Handle(EncerrarLoteCommand request, CancellationToken cancelamento)
    {
        if (await itens.LoteAsync(request.LoteId, cancelamento) is not { } lote) return BaseResult<AvisoDto>.NaoEncontrado("Lote não encontrado.");
        var chegou = (await gado.LocaisAsync(lote.Id, cancelamento)).FirstOrDefault(l => l.Aberto)?.Desde;
        MotivoEncerramento? motivo = Enum.TryParse<MotivoEncerramento>(request.Motivo, ignoreCase: true, out var m) && Enum.IsDefined(m) ? m : null;
        var erros = new Erros().Se(motivo is null, "motivo", "Escolha por que o lote saiu.");
        if (ServicoGado.ValidarEncerramento(request.Data, relogio.Hoje, chegou) is { } erroData) erros.Add("data", erroData);
        if (erros.Algum) return erros.Falha<AvisoDto>();
        await gado.EncerrarAsync(lote.Id, motivo!.Value, request.Data!.Value, cancelamento);
        return BaseResult<AvisoDto>.CreateSuccess(new("Lote encerrado.", "Ele saiu da lista e das contas. O histórico continua guardado."),
            "Lote encerrado.");
    }

    /// <summary>Só o suporte apaga de vez (cadastro de teste); o produtor encerra e o histórico fica. Vai para a trilha, com o que saiu.</summary>
    public async Task<BaseResult<AvisoDto>> Handle(ApagarLoteDeVezCommand request, CancellationToken cancelamento)
    {
        if (!usuario.Suporte || await itens.LoteAsync(request.LoteId, cancelamento, incluirEncerrados: true) is not { } lote)
            return BaseResult<AvisoDto>.NaoEncontrado("Lote não encontrado.");
        if (!string.Equals(request.Confirmacao?.Trim(), lote.Nome.Trim(), StringComparison.OrdinalIgnoreCase))
            return Erros.Campo<AvisoDto>("confirmacao", $"Para apagar, digite o nome do lote exatamente: {lote.Nome}.");
        if (await gado.ApagarDeVezAsync(lote.Id, cancelamento) is not { } apagado) return BaseResult<AvisoDto>.NaoEncontrado("Lote não encontrado.");
        var detalhes = $"{apagado.Pesagens} pesagens, {apagado.Suplementos} registros do que come, {apagado.Locais} lugares e {apagado.Alteracoes} edições";
        contexto.TrilhaDetalhada =
            $"apagou de vez o lote \"{lote.Nome}\" ({lote.Quantidade} {lote.Categoria.Nome().ToLowerInvariant()}), com {detalhes}";
        var titulo = $"Lote \"{lote.Nome}\" apagado de vez.";
        return BaseResult<AvisoDto>.CreateSuccess(new(titulo, $"Saíram também {detalhes}. Ficou registrado na trilha do suporte."), titulo);
    }
}

/// <summary>
/// "Mudar de área" (porta do <c>OnPost</c> de <c>Gado/Mudar</c>): fecha o lugar anterior e abre um novo. No curral, o lote
/// não entra acima do máximo e entra com aviso acima do recomendado.
/// </summary>
public sealed class MudarLoteCommandHandler(ContextoDaFazenda contexto, ItensDaFazenda itens, RepositorioGado gado, RepositorioAreas areas,
    RepositorioCurrais currais, RepositorioParametros parametros, Frases frases, Relogio relogio) : IRequestHandler<MudarLoteCommand, BaseResult<AvisoDto>>
{
    public const string PrefixoCurral = "curral:";

    public async Task<BaseResult<AvisoDto>> Handle(MudarLoteCommand request, CancellationToken cancelamento)
    {
        if (await itens.LoteAsync(request.LoteId, cancelamento) is not { } lote) return BaseResult<AvisoDto>.NaoEncontrado("Lote não encontrado.");
        // Antes de conferir: a mudança já gravada deixaria o lote no lugar novo e a conferência recusaria o reenvio
        if (request.Envio is { } envio && await gado.MudancaJaGravadaAsync(lote.Id, envio, cancelamento))
            return BaseResult<AvisoDto>.CreateSuccess(new(frases.SemSinal.JaRegistrado, JaRegistrado: true), frases.SemSinal.JaRegistrado);

        var hoje = relogio.Hoje;
        var lista = await areas.ListarDoProdutorAsync(contexto.Id, cancelamento);
        var numeros = await parametros.ParametrosAsync(contexto.Id, cancelamento);
        var t = frases.Confinamento;
        var erros = new Erros();
        Guid? areaId = null;
        Curral? curral = null;
        CapacidadeDoCurral? capacidade = null;
        var local = request.Local;
        if (string.IsNullOrEmpty(local)) erros.Add("local", "Escolha para onde o lote foi.");
        else if (local.StartsWith(PrefixoCurral, StringComparison.Ordinal))
        {
            if (Guid.TryParse(local[PrefixoCurral.Length..], out var lido)
                && (await currais.ListarAsync(contexto.Id, cancelamento)).FirstOrDefault(c => c.Id == lido) is { } achado)
                (curral, capacidade) = (achado, ServicoCurral.Capacidade(achado, numeros));
            else erros.Add("local", "Escolha um dos currais da lista.");
        }
        else if (local != CadastrarLoteCommandHandler.NaoSei)
        {
            if (Guid.TryParse(local, out var lido) && lista.Any(a => a.Id == lido)) areaId = lido;
            else erros.Add("local", "Escolha uma das áreas da lista, ou \"Não sei\".");
        }
        erros.Se(request.Data is null, "data", "Informe a data da mudança.");
        if (erros.Algum) return erros.Falha<AvisoDto>();

        // No curral: o gado que já está dentro (outros lotes) mais este lote
        var cabecas = curral is not null ? curral.Lotes.Where(l => l.LoteId != lote.Id).Sum(l => l.Quantidade) + lote.Quantidade : 0;
        var lotacao = curral is not null ? ServicoCurral.Lotacao(capacidade!, cabecas) : LotacaoDoCurral.Vazio;
        if (curral is not null && lotacao == LotacaoDoCurral.AcimaDoMaximo)
            return Erros.Campo<AvisoDto>("local", Frases.Preencher(t.MudarNaoCabe, ("curral", curral.Nome),
                ("maximo", ServicoCurral.Cabecas(capacidade!.Maximo, t)), ("cabecas", ServicoCurral.Cabecas(cabecas, t))));

        var (mudanca, erro, erroNaData) = ServicoGado.MudarDeArea(await gado.LocaisAsync(lote.Id, cancelamento), areaId, request.Data!.Value, hoje,
            curral?.Id);
        if (mudanca is null) return Erros.Campo<AvisoDto>(erroNaData ? "data" : "local", erro!);
        await gado.MudarDeAreaAsync(lote.Id, mudanca, request.Envio, cancelamento);
        // O aviso diz para onde o lote foi ("Lote das vacas foi para a Manga de baixo."), não só que gravou
        var lugar = curral?.Nome ?? lista.FirstOrDefault(a => a.Id == areaId)?.Nome;
        var feito = lugar is null ? "Mudança registrada." : Frases.Preencher(frases.Gado.Mudou, ("lote", lote.Nome), ("lugar", lugar));
        var apertado = curral is not null && lotacao == LotacaoDoCurral.AcimaDoRecomendado
            ? Frases.Preencher(t.MudarApertado, ("curral", curral.Nome), ("cabecas", ServicoCurral.Cabecas(cabecas, t)),
                ("recomendado", Numeros.Inteiro(capacidade!.Cabecas)))
            : null;
        return BaseResult<AvisoDto>.CreateSuccess(new(feito, apertado), feito);
    }
}

/// <summary>
/// A pesagem e o que se apaga na ficha do lote (porta de <c>Gado/Pesagem</c> e dos POST de <c>Gado/Lote</c>): o que foi
/// lançado por engano fica guardado como anulado e sai das contas.
/// </summary>
public sealed class PesagemCommandHandlers(ItensDaFazenda itens, RepositorioGado gado, RepositorioEscore escores, Frases frases,
    IUsuarioAtual usuario, Relogio relogio) :
    IRequestHandler<RegistrarPesagemCommand, BaseResult<AvisoDto>>,
    IRequestHandler<ApagarPesagemCommand, BaseResult<AvisoDto>>,
    IRequestHandler<ApagarEscoreCommand, BaseResult<AvisoDto>>,
    IRequestHandler<ApagarComidaCommand, BaseResult<AvisoDto>>,
    IRequestHandler<PararComidaCommand, BaseResult<AvisoDto>>
{
    public async Task<BaseResult<AvisoDto>> Handle(RegistrarPesagemCommand request, CancellationToken cancelamento)
    {
        if (await itens.LoteAsync(request.LoteId, cancelamento) is not { } lote) return BaseResult<AvisoDto>.NaoEncontrado("Lote não encontrado.");
        Pesagem? corrigindo = null;
        if (request.Corrigir is { } corrigir
            && (corrigindo = (await gado.PesagensAsync(lote.Id, cancelamento)).FirstOrDefault(p => p.Id == corrigir)) is null)
            return BaseResult<AvisoDto>.NaoEncontrado("Pesagem não encontrada.");
        var hoje = relogio.Hoje;
        var erros = new Erros()
            .Se(request.Data is null, "data", "Informe o dia da pesagem.")
            .Se(request.Data > hoje, "data", "A pesagem não pode ser depois de hoje.");
        var peso = Numeros.Ler(request.Peso);
        erros.Se(peso is null or < 1 or > 2000, "peso", $"Informe o peso médio de um animal em kg, ex.: {lote.Categoria.Especie().ExemploPeso()}.");
        var animais = Numeros.Ler(request.Animais);
        if (animais is null || animais != Math.Floor(animais.Value) || animais < 1) erros.Add("animais", "Informe quantos animais foram pesados, só com números.");
        else erros.Se(animais > lote.Quantidade, "animais", $"O lote tem {Numeros.Inteiro(lote.Quantidade)} animais: informe no máximo esse número.");
        if (erros.Algum) return erros.Falha<AvisoDto>();

        if (!await gado.RegistrarPesagemAsync(lote.Id, request.Data!.Value, Math.Round(peso!.Value, 1), (int)animais!.Value, usuario.Id, corrigindo?.Id,
                corrigindo is null ? request.Envio : null, cancelamento))
            return corrigindo is null
                ? BaseResult<AvisoDto>.CreateSuccess(new(frases.SemSinal.JaRegistrado, JaRegistrado: true), frases.SemSinal.JaRegistrado)
                : BaseResult<AvisoDto>.CreateFailure("A correção não foi gravada: essa pesagem já tinha sido corrigida.", TipoErro.Conflito);
        return BaseResult<AvisoDto>.CreateSuccess(corrigindo is null
            ? new AvisoDto("Pesagem registrada.", Destaque: frases.Gado.PesagemRegistrada)
            : new AvisoDto("Pesagem corrigida.", "A pesagem antiga fica guardada, mas sai das contas."), "Pesagem gravada.");
    }

    public async Task<BaseResult<AvisoDto>> Handle(ApagarPesagemCommand request, CancellationToken cancelamento)
    {
        if (await itens.LoteAsync(request.LoteId, cancelamento) is not { } lote) return BaseResult<AvisoDto>.NaoEncontrado("Lote não encontrado.");
        return await gado.AnularPesagemAsync(lote.Id, request.PesagemId, usuario.Id, cancelamento)
            ? BaseResult<AvisoDto>.CreateSuccess(new("Pesagem apagada.", "Ela sai das contas e fica guardada no histórico do sistema."), "Pesagem apagada.")
            : BaseResult<AvisoDto>.NaoEncontrado("Essa pesagem já tinha sido corrigida ou apagada.");
    }

    public async Task<BaseResult<AvisoDto>> Handle(ApagarEscoreCommand request, CancellationToken cancelamento)
    {
        if (await itens.LoteAsync(request.LoteId, cancelamento) is not { } lote) return BaseResult<AvisoDto>.NaoEncontrado("Lote não encontrado.");
        return await escores.AnularAsync(lote.Id, request.EscoreId, usuario.Id, cancelamento)
            ? BaseResult<AvisoDto>.CreateSuccess(new(frases.Escore.Anulado), frases.Escore.Anulado)
            : BaseResult<AvisoDto>.NaoEncontrado("Nota do corpo não encontrada.");
    }

    public async Task<BaseResult<AvisoDto>> Handle(ApagarComidaCommand request, CancellationToken cancelamento)
    {
        if (await itens.LoteAsync(request.LoteId, cancelamento) is not { } lote) return BaseResult<AvisoDto>.NaoEncontrado("Lote não encontrado.");
        return await gado.ApagarSuplementoAsync(lote.Id, request.SuplementoId, cancelamento)
            ? BaseResult<AvisoDto>.CreateSuccess(new("Registro apagado.", "Ele sai das contas do custo da arroba."), "Registro apagado.")
            : BaseResult<AvisoDto>.NaoEncontrado("Esse registro já tinha sido encerrado.");
    }

    public async Task<BaseResult<AvisoDto>> Handle(PararComidaCommand request, CancellationToken cancelamento)
    {
        if (await itens.LoteAsync(request.LoteId, cancelamento) is not { } lote) return BaseResult<AvisoDto>.NaoEncontrado("Lote não encontrado.");
        const string JaEncerrado = "Esse registro já tinha sido encerrado.";
        if ((await gado.SuplementosAsync(lote.Id, cancelamento)).FirstOrDefault(s => s.Id == request.SuplementoId && s.EmUso) is not { } suplemento)
            return BaseResult<AvisoDto>.NaoEncontrado(JaEncerrado);
        var hoje = relogio.Hoje;
        var data = request.Data ?? hoje;
        var erros = new Erros()
            .Se(data > hoje, "data", "A data não pode ser depois de hoje.")
            .Se(data < suplemento.Desde, "data",
                $"O lote começou a comer isso em {Formatos.Data(suplemento.Desde, hoje)}: o fim não pode ser antes disso.");
        if (erros.Algum) return erros.Falha<AvisoDto>();
        return await gado.PararSuplementoAsync(lote.Id, suplemento.Id, data, cancelamento)
            ? BaseResult<AvisoDto>.CreateSuccess(new(data == hoje
                ? "Registrado: o lote parou de comer isso hoje."
                : $"Registrado: o lote parou de comer isso em {Formatos.Data(data, hoje)}.", "O estoque já foi refeito."), "Registrado.")
            : BaseResult<AvisoDto>.NaoEncontrado(JaEncerrado);
    }
}
