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
using static Rebrota.Api.Application.Servicos.DadosMapa;

namespace Rebrota.Api.Handlers.CommandHandlers;

/// <summary>
/// "Separar pastos" (porta dos POST de <c>Fazenda/Dividir</c>): a prévia das duas partes, a gravação, a cerca começada,
/// a tentativa barrada e o desfazer. O corte é sempre refeito no banco a partir da linha. Problema da linha volta no
/// campo <c>linha</c>; dos nomes, em <c>nomeA</c>/<c>nomeB</c>; lote sem parte, em <c>parteDoLote.{lote}</c>.
/// </summary>
public sealed class DivisaoCommandHandlers(ContextoDaFazenda contexto, CercasDaFazenda cercas, RepositorioDivisao divisao, ServicoDivisao regra,
    IUsuarioAtual usuario, Relogio relogio) :
    IRequestHandler<PreverDivisaoCommand, BaseResult<PreviaDivisaoDto>>,
    IRequestHandler<DividirAreaCommand, BaseResult<AvisoDto>>,
    IRequestHandler<GuardarRascunhoCommand, BaseResult<AvisoDto>>,
    IRequestHandler<RegistrarTentativaCommand, BaseResult<AvisoDto>>,
    IRequestHandler<DesfazerDivisaoCommand, BaseResult<AvisoDto>>
{
    public async Task<BaseResult<PreviaDivisaoDto>> Handle(PreverDivisaoCommand request, CancellationToken cancelamento)
    {
        if (await cercas.AlvoDaDivisaoAsync(request.AreaId, request.Refazer, cancelamento) is not { } achado)
            return BaseResult<PreviaDivisaoDto>.NaoEncontrado("Área não encontrada.");
        var (alvo, substituida) = achado;
        var corte = await CortarAsync(alvo, request.Linha, cancelamento);
        if (corte.Erro is { } erro) return Erros.Campo<PreviaDivisaoDto>("linha", erro);
        await divisao.RegistrarTentativaAsync(contexto.Id, "dividir", ResultadoTentativa.Conferida, cancelamento: cancelamento);
        var (nomeA, nomeB) = substituida is { } antiga
            ? (antiga.NomeA, antiga.NomeB)
            : ServicoDivisao.SugerirNomes(alvo.Nome, await divisao.NomesEmUsoAsync(contexto.Id, null, cancelamento));
        var lotes = await cercas.LotesDaDivisaoAsync(alvo, substituida, cancelamento);
        var mapa = await MapaDaConferenciaAsync(alvo, substituida, corte.Partes, nomeA, nomeB, corte.Linha, cancelamento);
        return BaseResult<PreviaDivisaoDto>.CreateSuccess(new(corte.Linha, CercasDaFazenda.Partes(corte.Partes), nomeA, nomeB, lotes, mapa),
            "Confira as duas partes.");
    }

    public async Task<BaseResult<AvisoDto>> Handle(DividirAreaCommand request, CancellationToken cancelamento)
    {
        if (await cercas.AlvoDaDivisaoAsync(request.AreaId, request.Refazer, cancelamento) is not { } achado)
            return BaseResult<AvisoDto>.NaoEncontrado("Área não encontrada.");
        var (alvo, substituida) = achado;
        var corte = await CortarAsync(alvo, request.Linha, cancelamento);
        if (corte.Erro is { } erroLinha) return Erros.Campo<AvisoDto>("linha", erroLinha);

        var erros = new Erros().Juntar(ServicoDivisao.ValidarNomes(request.NomeA, request.NomeB,
            await divisao.NomesEmUsoAsync(contexto.Id, substituida is { } s ? [s.AreaAId, s.AreaBId] : null, cancelamento)));
        var lotes = await cercas.LotesDaDivisaoAsync(alvo, substituida, cancelamento);
        foreach (var lote in ServicoDivisao.LotesSemParte(lotes.Select(l => l.Id), request.ParteDoLote))
            erros.Add($"parteDoLote.{lote}", "Escolha em qual parte este lote fica.");
        if (erros.Algum) return erros.Falha<AvisoDto>();

        var pedido = new PedidoDivisao(contexto.Id, alvo.Id, ServicoDivisao.LerLinha(corte.Linha)!, request.NomeA!, request.NomeB!,
            request.ParteDoLote.Where(p => lotes.Any(l => l.Id == p.Key)).ToDictionary(), usuario.Id, relogio.Hoje, substituida?.Id);
        // A fazenda cadastrada pelo produtor pelo CAR espera a conferência: a divisão não se aprova sozinha antes dela
        var aprovacaoAutomatica = regra.Configuracao.AprovacaoAutomatica;
        var resultado = await divisao.DividirAsync(pedido, aprovacaoAutomatica && !contexto.Fazenda.AConferir, cancelamento);
        if (!resultado.Gravou)
            return resultado.Corte != ResultadoCorte.Ok
                ? Erros.Campo<AvisoDto>("linha", resultado.Erro!)
                : BaseResult<AvisoDto>.CreateFailure(resultado.Erro!);

        await divisao.RegistrarTentativaAsync(contexto.Id, "dividir", ResultadoTentativa.Salva, cancelamento: cancelamento);
        var titulo = $"Salvo! {alvo.Nome} agora é {request.NomeA!.Trim()} e {request.NomeB!.Trim()}.";
        return BaseResult<AvisoDto>.CreateSuccess(new(titulo, aprovacaoAutomatica
            ? "As duas partes já estão no painel. As fotos do satélite delas chegam na próxima atualização."
            : "As duas partes já estão no painel e você já pode mudar lotes para elas. As fotos do satélite começam depois que a nossa equipe conferir o desenho.",
            Id: resultado.DivisaoId.ToString()), titulo);
    }

    public async Task<BaseResult<AvisoDto>> Handle(GuardarRascunhoCommand request, CancellationToken cancelamento)
    {
        if (await cercas.AlvoDaDivisaoAsync(request.AreaId, null, cancelamento) is not { } achado)
            return BaseResult<AvisoDto>.NaoEncontrado("Área não encontrada.");
        var linha = string.IsNullOrWhiteSpace(request.Linha) ? [] : ServicoDivisao.LerRascunho(request.Linha);
        if (linha is null) return Erros.Campo<AvisoDto>("linha", "A cerca marcada veio com pontos que não dá para ler.");
        if (!await divisao.GuardarRascunhoAsync(contexto.Id, achado.Alvo.Id, linha, usuario.Id, cancelamento))
            return BaseResult<AvisoDto>.NaoEncontrado("Área não encontrada.");
        var titulo = linha.Count == 0 ? "Cerca começada apagada." : "Cerca começada guardada.";
        return BaseResult<AvisoDto>.CreateSuccess(new(titulo), titulo);
    }

    public async Task<BaseResult<AvisoDto>> Handle(RegistrarTentativaCommand request, CancellationToken cancelamento)
    {
        if (request.AreaId is { } area && await cercas.AlvoDaDivisaoAsync(area, null, cancelamento) is null)
            return BaseResult<AvisoDto>.NaoEncontrado("Área não encontrada.");
        if (CercasDaFazenda.ResultadoBarrada(request.Motivo) is not { } resultado)
            return Erros.Campo<AvisoDto>("motivo", "Motivo desconhecido: use poucos, no, inicio ou fim.");
        await divisao.RegistrarTentativaAsync(contexto.Id, request.Tela, resultado, cancelamento: cancelamento);
        return BaseResult<AvisoDto>.CreateSuccess(new("Tentativa registrada."), "Tentativa registrada.");
    }

    public async Task<BaseResult<AvisoDto>> Handle(DesfazerDivisaoCommand request, CancellationToken cancelamento)
    {
        if (await divisao.EditavelAsync(contexto.Id, request.DivisaoId, cancelamento) is not { } desfazer)
            return BaseResult<AvisoDto>.NaoEncontrado("Divisão não encontrada.");
        if (await divisao.DesfazerAsync(contexto.Id, request.DivisaoId, usuario.Id, relogio.Hoje, cancelamento) is { } erro)
            return BaseResult<AvisoDto>.CreateFailure($"A divisão não foi desfeita. {erro}", TipoErro.Conflito);
        var titulo = $"{desfazer.OriginalNome} voltou a ser uma área só.";
        return BaseResult<AvisoDto>.CreateSuccess(new(titulo,
            $"{desfazer.NomeA} e {desfazer.NomeB} saíram do painel; os lotes que estavam nelas voltaram para {desfazer.OriginalNome}. Se quiser, divida de novo.",
            Id: desfazer.AreaOriginalId.ToString()), titulo);
    }

    private sealed record Corte(string Linha, IReadOnlyList<ParteDaArea> Partes, string? Erro);

    // Corta pela linha marcada; sem corte bom, o problema (e a tentativa recusada entra na medição)
    private async Task<Corte> CortarAsync(Area alvo, string? linhaDoCampo, CancellationToken cancelamento)
    {
        if (ServicoDivisao.LerLinha(linhaDoCampo) is not { } linha) return new("", [], regra.Mensagem(ResultadoCorte.LinhaInvalida, []));
        var (resultado, partes) = await divisao.CortarAsync(alvo.Id, linha, cancelamento);
        if (resultado == ResultadoCorte.Ok) return new(ServicoDivisao.LinhaParaCampo(linha), partes, null);
        await divisao.RegistrarTentativaAsync(contexto.Id, "dividir", ResultadoTentativa.Recusada, resultado.Banco(), cancelamento);
        return new(ServicoDivisao.LinhaParaCampo(linha), partes, regra.Mensagem(resultado, [.. partes.Select(p => p.Tarefas)]));
    }

    private async Task<System.Text.Json.Nodes.JsonObject> MapaDaConferenciaAsync(Area alvo, DivisaoArea? substituida, IReadOnlyList<ParteDaArea> partes,
        string nomeA, string nomeB, string linha, CancellationToken cancelamento)
    {
        var lista = (await cercas.ReferenciaDaDivisaoAsync(alvo, substituida, cancelamento)).Where(a => !a.Foco).ToList();
        lista.Add(new AreaNoMapa(nomeA, $"Parte 1 · {Formatos.Tarefas(partes[0].Tarefas)}", CorParte1, partes[0].GeoJson, Foco: true));
        lista.Add(new AreaNoMapa(nomeB, $"Parte 2 · {Formatos.Tarefas(partes[1].Tarefas)}", CorParte2, partes[1].GeoJson, Foco: true));
        return await cercas.MapaAsync(lista, linha, marcar: false, cancelamento: cancelamento);
    }
}

/// <summary>
/// "Tirar cerca" (porta dos POST de <c>Fazenda/Juntar</c>): os dois pastos vizinhos viram um só, com os lotes dos dois.
/// Se os dois são as partes de uma divisão, tirar a cerca desfaz a divisão. Escolha ruim volta no campo <c>cerca</c>.
/// </summary>
public sealed class JuncaoCommandHandlers(ContextoDaFazenda contexto, CercasDaFazenda cercas, RepositorioDivisao divisao, ServicoDivisao regra,
    IUsuarioAtual usuario, Relogio relogio) :
    IRequestHandler<PreverJuncaoCommand, BaseResult<PreviaJuncaoDto>>,
    IRequestHandler<JuntarPastosCommand, BaseResult<AvisoDto>>
{
    public async Task<BaseResult<PreviaJuncaoDto>> Handle(PreverJuncaoCommand request, CancellationToken cancelamento)
    {
        var previsto = await PreverAsync(request.Areas, request.Cerca, cancelamento);
        if (previsto.Erro is { } erro) return Erros.Campo<PreviaJuncaoDto>("cerca", erro);
        var (a, b, previa, pastos) = (previsto.A!, previsto.B!, previsto.Previa!, previsto.Pastos);
        var nome = ServicoDivisao.SugerirNomeJunto(previa, a.TarefasNaTela >= b.TarefasNaTela ? a.Nome : b.Nome);
        return BaseResult<PreviaJuncaoDto>.CreateSuccess(new([a.Id, b.Id], a.Nome, b.Nome, nome, Formatos.Tarefas(previa.Tarefas),
            previa.Divisao is not null, previa.NomeOriginal, await cercas.LotesAsync([a.Id, b.Id], cancelamento),
            await MapaAsync(pastos, a, b, previa, nome, cancelamento)), "Confira o pasto junto.");
    }

    public async Task<BaseResult<AvisoDto>> Handle(JuntarPastosCommand request, CancellationToken cancelamento)
    {
        var previsto = await PreverAsync(request.Areas, request.Cerca, cancelamento);
        if (previsto.Erro is { } erroEscolha) return Erros.Campo<AvisoDto>("cerca", erroEscolha);
        var (a, b, previa) = (previsto.A!, previsto.B!, previsto.Previa!);
        var (erro, area) = await divisao.JuntarAsync(new PedidoJuncao(contexto.Id, a.Id, b.Id, request.Nome ?? "", usuario.Id, relogio.Hoje), cancelamento);
        if (erro is not null || area is null) return Erros.Campo<AvisoDto>("nome", erro ?? "Não foi possível tirar a cerca. Tente de novo.");
        var titulo = $"Cerca tirada: {a.Nome} e {b.Nome} agora são {request.Nome!.Trim()}.";
        return BaseResult<AvisoDto>.CreateSuccess(new(titulo, previa.Divisao is not null
            ? "A divisão foi desfeita e o pasto voltou a ser um só, com o histórico dele."
            : "O pasto junto já está no painel, com os lotes dos dois. As fotos do satélite dele chegam na próxima atualização. Para pôr a cerca em outro lugar, use Separar pastos.",
            Id: area.ToString()), titulo);
    }

    private sealed record Previsto(Area? A, Area? B, PreviaJuncao? Previa, IReadOnlyList<Area> Pastos, string? Erro);

    private async Task<Previsto> PreverAsync(IReadOnlyList<Guid> areas, string? cerca, CancellationToken cancelamento)
    {
        var pastos = await cercas.PastosAsync(cancelamento);
        if (CercasDaFazenda.Escolhidos(pastos, areas, cerca) is not (var a, var b))
            return new(null, null, null, pastos, "Toque na cerca que vai sair (a linha branca no mapa) ou escolha a cerca na lista.");
        var previa = await divisao.PreverJuncaoAsync(contexto.Id, a.Id, b.Id, cancelamento);
        return previa.Resultado == ResultadoJuncao.Ok
            ? new(a, b, previa, pastos, null)
            : new(a, b, previa, pastos, regra.Mensagem(previa) ?? "Esses dois pastos não podem ser juntados.");
    }

    private async Task<System.Text.Json.Nodes.JsonObject> MapaAsync(IReadOnlyList<Area> pastos, Area a, Area b, PreviaJuncao previa, string nome,
        CancellationToken cancelamento)
    {
        var lista = await cercas.ReferenciaAsync(pastos.Where(p => p.Id != a.Id && p.Id != b.Id).Select(p => p.Id), cancelamento);
        lista.Add(new AreaNoMapa(string.IsNullOrWhiteSpace(nome) ? "Pasto junto" : nome.Trim(), Formatos.Tarefas(previa.Tarefas), CorAlvo, previa.GeoJson!,
            Foco: true));
        return await cercas.MapaAsync(lista, linha: null, marcar: false, cerca: previa.Cerca, cancelamento: cancelamento);
    }
}

/// <summary>
/// "Mudar cerca de lugar" (porta dos POST de <c>Fazenda/MudarCerca</c>): a cerca de hoje entre dois vizinhos vai para o
/// lugar novo; cada pasto fica com o nome e os lotes dele. Escolha ruim volta no campo <c>cerca</c>; linha ruim, em
/// <c>linha</c>.
/// </summary>
public sealed class MudancaDeCercaCommandHandlers(ContextoDaFazenda contexto, CercasDaFazenda cercas, RepositorioDivisao divisao,
    ServicoDivisao regra, IUsuarioAtual usuario, Relogio relogio) :
    IRequestHandler<MarcarMudancaCommand, BaseResult<MarcarMudancaDto>>,
    IRequestHandler<PreverMudancaCommand, BaseResult<PreviaMudancaDto>>,
    IRequestHandler<MudarCercaCommand, BaseResult<AvisoDto>>
{
    private const string EscolhaRuim = "Toque na cerca que vai mudar (a linha branca no mapa) ou escolha a cerca na lista.";

    public async Task<BaseResult<MarcarMudancaDto>> Handle(MarcarMudancaCommand request, CancellationToken cancelamento)
    {
        var pastos = await cercas.PastosAsync(cancelamento);
        if (CercasDaFazenda.Escolhidos(pastos, request.Areas, request.Cerca) is not (var a, var b)) return Erros.Campo<MarcarMudancaDto>("cerca", EscolhaRuim);
        var (previa, atual) = await divisao.CercaAtualAsync(contexto.Id, a.Id, b.Id, cancelamento);
        if (previa.Resultado != ResultadoJuncao.Ok || previa.GeoJson is null)
            return Erros.Campo<MarcarMudancaDto>("cerca", regra.Mensagem(previa) ?? "Esses dois pastos não podem ter a cerca mudada.");
        var linha = ServicoDivisao.LerRascunho(request.Linha) is { } pontos ? ServicoDivisao.LinhaParaCampo(pontos) : atual;
        var lista = await cercas.ReferenciaAsync(pastos.Where(p => p.Id != a.Id && p.Id != b.Id).Select(p => p.Id), cancelamento);
        lista.Add(new AreaNoMapa($"{a.Nome} e {b.Nome}", Formatos.Tarefas(previa.Tarefas), CorAlvo, previa.GeoJson, Foco: true));
        var mapa = await cercas.MapaAsync(lista, linha, marcar: true, cancelamento: cancelamento);
        return BaseResult<MarcarMudancaDto>.CreateSuccess(new([a.Id, b.Id], a.Nome, b.Nome, Formatos.Tarefas(previa.Tarefas), linha, mapa,
            regra.Configuracao.TarefasMinimas), "Arraste a cerca para o lugar novo.");
    }

    public async Task<BaseResult<PreviaMudancaDto>> Handle(PreverMudancaCommand request, CancellationToken cancelamento)
    {
        var corte = await CortarAsync(request.Areas, request.Cerca, request.Linha, cancelamento);
        if (corte.Erro is { } erro) return Erros.Campo<PreviaMudancaDto>(corte.Campo, erro);
        var (a, b) = (corte.A!, corte.B!);
        await divisao.RegistrarTentativaAsync(contexto.Id, "mudar", ResultadoTentativa.Conferida, cancelamento: cancelamento);
        var lista = await cercas.ReferenciaAsync(corte.Pastos.Where(p => p.Id != a.Id && p.Id != b.Id).Select(p => p.Id), cancelamento);
        lista.Add(new AreaNoMapa(a.Nome, $"Parte 1 · {Formatos.Tarefas(corte.Partes[0].Tarefas)}", CorParte1, corte.Partes[0].GeoJson, Foco: true));
        lista.Add(new AreaNoMapa(b.Nome, $"Parte 2 · {Formatos.Tarefas(corte.Partes[1].Tarefas)}", CorParte2, corte.Partes[1].GeoJson, Foco: true));
        var mapa = await cercas.MapaAsync(lista, corte.Linha, marcar: false, cancelamento: cancelamento);
        return BaseResult<PreviaMudancaDto>.CreateSuccess(new([a.Id, b.Id], corte.Linha, CercasDaFazenda.Partes(corte.Partes), a.Nome, b.Nome,
            await cercas.LotesAsync([a.Id, b.Id], cancelamento), mapa), "Confira os dois pastos.");
    }

    public async Task<BaseResult<AvisoDto>> Handle(MudarCercaCommand request, CancellationToken cancelamento)
    {
        var corte = await CortarAsync(request.Areas, request.Cerca, request.Linha, cancelamento);
        if (corte.Erro is { } erroCorte) return Erros.Campo<AvisoDto>(corte.Campo, erroCorte);
        var (a, b) = (corte.A!, corte.B!);
        var (resultado, erro, _) = await divisao.MudarCercaAsync(new PedidoMudanca(contexto.Id, a.Id, b.Id, ServicoDivisao.LerLinha(corte.Linha)!,
            request.NomeA ?? "", request.NomeB ?? "", usuario.Id, relogio.Hoje), cancelamento);
        if (erro is not null)
            return resultado != ResultadoCorte.Ok ? Erros.Campo<AvisoDto>("linha", erro) : BaseResult<AvisoDto>.CreateFailure(erro);
        await divisao.RegistrarTentativaAsync(contexto.Id, "mudar", ResultadoTentativa.Salva, cancelamento: cancelamento);
        var titulo = $"Cerca mudada: agora {request.NomeA!.Trim()} tem {Formatos.Tarefas(corte.Partes[0].Tarefas)} e {request.NomeB!.Trim()}, {Formatos.Tarefas(corte.Partes[1].Tarefas)}.";
        return BaseResult<AvisoDto>.CreateSuccess(new(titulo,
            $"Os lotes ficaram nos mesmos pastos. As fotos do satélite dos dois chegam na próxima atualização; o histórico de antes de {a.Nome} e {b.Nome} fica guardado."),
            titulo);
    }

    private sealed record Corte(Area? A, Area? B, IReadOnlyList<Area> Pastos, string Linha, IReadOnlyList<ParteDaArea> Partes, string Campo = "",
        string? Erro = null);

    // Os dois escolhidos cortados juntos pela linha nova; sem corte bom, o problema e o campo dele
    private async Task<Corte> CortarAsync(IReadOnlyList<Guid> areas, string? cerca, string? linhaDoCampo, CancellationToken cancelamento)
    {
        var pastos = await cercas.PastosAsync(cancelamento);
        if (CercasDaFazenda.Escolhidos(pastos, areas, cerca) is not (var a, var b)) return new(null, null, pastos, "", [], "cerca", EscolhaRuim);
        if (ServicoDivisao.LerLinha(linhaDoCampo) is not { } linha)
            return new(a, b, pastos, "", [], "linha", regra.Mensagem(ResultadoCorte.LinhaInvalida, []));
        var previa = await divisao.PreverMudancaAsync(contexto.Id, a.Id, b.Id, linha, cancelamento);
        var campo = ServicoDivisao.LinhaParaCampo(linha);
        if (previa.ErroJuncao is { } erro) return new(a, b, pastos, campo, [], "cerca", erro);
        if (previa.Corte != ResultadoCorte.Ok)
        {
            await divisao.RegistrarTentativaAsync(contexto.Id, "mudar", ResultadoTentativa.Recusada, previa.Corte.Banco(), cancelamento);
            return new(a, b, pastos, campo, previa.Partes, "linha", regra.Mensagem(previa.Corte, [.. previa.Partes.Select(p => p.Tarefas)]));
        }
        return new(a, b, pastos, campo, previa.Partes);
    }
}
