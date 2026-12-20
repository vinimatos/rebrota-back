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

/// <summary>
/// "O que ele come" (porta do <c>OnPost</c> de <c>Gado/Racao</c>): começa, troca ou corrige. Sem preço digitado, vale o da
/// compra mais recente do mesmo produto no estoque. Os erros de item vêm com o índice da lista enviada (<c>itens[0].kg</c>).
/// </summary>
public sealed class RacaoCommandHandler(ItensDaFazenda itens, CuidadosDoLote cuidados, RepositorioGado gado, Frases frases, Relogio relogio)
    : IRequestHandler<RacaoCommand, BaseResult<AvisoDto>>
{
    public async Task<BaseResult<AvisoDto>> Handle(RacaoCommand request, CancellationToken cancelamento)
    {
        if (await itens.LoteAsync(request.LoteId, cancelamento) is not { } lote) return BaseResult<AvisoDto>.NaoEncontrado("Lote não encontrado.");
        // Antes de conferir: o envio já gravado deixaria o item "em uso" (ou a troca encerrada) e a conferência o recusaria
        if (request.Corrigir is null && request.Envio is { } envio && await gado.SuplementoJaGravadoAsync(lote.Id, envio, cancelamento))
            return BaseResult<AvisoDto>.CreateSuccess(new(frases.SemSinal.JaRegistrado, JaRegistrado: true), frases.SemSinal.JaRegistrado);
        var hoje = relogio.Hoje;
        if (await cuidados.RacaoAsync(lote, request.Trocar, request.Corrigir, hoje, cancelamento) is not { } racao)
            return BaseResult<AvisoDto>.NaoEncontrado("Registro não encontrado.");

        // Ao corrigir, só o tipo do registro, sempre marcado
        IReadOnlyList<ItemRacao> enviados = racao.Corrigindo is { } c
            ? [(request.Itens.FirstOrDefault(i => i.Tipo == c.Tipo) ?? new ItemRacao(c.Tipo, true, null, null, null, null)) with { Marcado = true }]
            : request.Itens;
        var (validos, errosItens) = FormularioRacao.Validar(
            [.. enviados.Select(i => new ItemRacaoDigitado(i.Tipo, i.Marcado, i.Nome, i.Kg, i.Preco, i.PeloLote, i.Quantidade, i.KgSaco, i.ProtocoloId, i.TemUreia))],
            racao.JaEmUso, lote.Quantidade);
        var erros = new Erros().Juntar(errosItens);
        // O protocolo escolhido em cada item vale só se for desta fazenda
        var novos = validos.Select(i => i.ProtocoloId is { } p && !racao.Protocolos.Any(x => x.Id == p) ? i with { ProtocoloId = null } : i).ToList();
        var desde = racao.Corrigindo is { } emCorrecao ? request.Desde ?? emCorrecao.Desde : request.Desde;
        if (FormularioRacao.ErroDoInicio(desde, hoje, racao.Trocando, racao.Corrigindo, racao.DoLote) is { } erroDoInicio) erros.Add("desde", erroDoInicio);
        if (erros.Algum) return erros.Falha<AvisoDto>();
        if (racao.Corrigindo is { } corrigindo)
            return await gado.CorrigirSuplementoAsync(lote.Id, corrigindo.Id, novos[0], desde!.Value, cancelamento)
                ? BaseResult<AvisoDto>.CreateSuccess(new("Corrigido.", desde == corrigindo.Desde
                    ? "O registro errado sai das contas; o certo vale desde a mesma data."
                    : $"O registro errado sai das contas; o certo vale desde {Formatos.Data(desde!.Value, hoje)}, e o estoque já foi refeito."), "Corrigido.")
                : BaseResult<AvisoDto>.CreateFailure("Não foi possível corrigir. Esse registro já tinha sido encerrado.", TipoErro.Conflito);

        novos = [.. novos.Select(i => i.PrecoKg is null && CuidadosDoLote.PrecoDoEstoque(racao.Estoque, new ProdutoRacao(i.Tipo, i.Nome)) is { } preco
            ? i with { PrecoKg = preco } : i)];
        if (!await gado.ComecarSuplementosAsync(lote.Id, novos, desde!.Value, racao.Trocando?.Id, request.Envio, cancelamento))
            return BaseResult<AvisoDto>.CreateFailure("Não foi possível registrar a troca. O registro que seria trocado já tinha sido encerrado.", TipoErro.Conflito);
        var nomes = string.Join(", ", novos.Select(i => i.Nome ?? i.Tipo.Nome().ToLowerInvariant()));
        var titulo = racao.Trocando is null ? "Registrado." : "Troca registrada.";
        return BaseResult<AvisoDto>.CreateSuccess(new(titulo, Datas.Maiuscula(nomes) + ".",
            Destaque: racao.Trocando is null ? frases.Gado.ComidaRegistrada : null), titulo);
    }
}

/// <summary>A nota do corpo (porta do <c>OnPost</c> de <c>Gado/Escore</c>): o reenvio grava uma vez só.</summary>
public sealed class EscoreCommandHandler(ItensDaFazenda itens, RepositorioEscore escores, IUsuarioAtual usuario, Frases frases, Relogio relogio)
    : IRequestHandler<EscoreCommand, BaseResult<AvisoDto>>
{
    public async Task<BaseResult<AvisoDto>> Handle(EscoreCommand request, CancellationToken cancelamento)
    {
        if (await itens.LoteAsync(request.LoteId, cancelamento) is not { } lote) return BaseResult<AvisoDto>.NaoEncontrado("Lote não encontrado.");
        // A nota vem do botão escolhido ("2.5"); aceita também a vírgula de quem digita
        var nota = decimal.TryParse(request.Nota, NumberStyles.Number, CultureInfo.InvariantCulture, out var n) ? n : Numeros.Ler(request.Nota);
        var animais = Numeros.Ler(request.Animais);
        var erros = ServicoEscore.Validar(nota, request.Data, animais, !string.IsNullOrWhiteSpace(request.Animais) && animais is null, request.Observacao,
            lote.Quantidade, relogio.Hoje);
        if (erros.Count > 0) return new Erros().Juntar(erros).Falha<AvisoDto>();
        var t = frases.Escore;
        if (await escores.RegistrarAsync(lote.FazendaId, lote.Id, request.Data!.Value, nota!.Value, animais is { } a ? (int)a : null, request.Observacao,
                usuario.Id, request.Envio, cancelamento) is null)
            return BaseResult<AvisoDto>.CreateSuccess(new(frases.SemSinal.JaRegistrado, JaRegistrado: true), frases.SemSinal.JaRegistrado);
        return BaseResult<AvisoDto>.CreateSuccess(new(t.Salvo, Destaque: t.Salvo.TrimEnd('.')), t.Salvo);
    }
}

/// <summary>
/// A água do lote (porta do <c>OnPost</c> de <c>Gado/Agua</c>): onde bebe hoje e a reserva. A principal de antes continua
/// a primeira, se ainda está marcada; as outras vão na ordem da lista. O aviso traz o link para a conta da água.
/// </summary>
public sealed class AguaDoLoteCommandHandler(ContextoDaFazenda contexto, ItensDaFazenda itens, CuidadosDoLote cuidados, RepositorioAgua agua,
    ServicoAguaDoLote regra, Frases frases) : IRequestHandler<AguaDoLoteCommand, BaseResult<AvisoDto>>
{
    public async Task<BaseResult<AvisoDto>> Handle(AguaDoLoteCommand request, CancellationToken cancelamento)
    {
        if (await itens.LoteAsync(request.LoteId, cancelamento) is not { } lote
            || await agua.AguaDoLoteAsync(contexto.Id, lote.Id, cancelamento) is not { } antes)
            return BaseResult<AvisoDto>.NaoEncontrado("Lote não encontrado.");
        var opcoes = await cuidados.AguasAsync(contexto.Id, cancelamento);
        var t = frases.AguaDoLote;
        FonteDoLote? Escolhida(string? valor, bool aceitaNenhuma) =>
            FonteDoLote.Ler(valor) is { } fonte && (fonte.Vazia ? aceitaNenhuma : opcoes.Any(o => o.Fonte == fonte)) ? fonte : null;

        var escolhidas = request.Fontes.Where(f => !string.IsNullOrEmpty(f)).Distinct().Select(f => Escolhida(f, aceitaNenhuma: false)).ToList();
        var reserva = Escolhida(request.Reserva ?? FonteDoLote.ValorNenhuma, aceitaNenhuma: true);
        var erros = new Erros()
            .Se(escolhidas.Any(f => f is null), "fontes", t.EscolhaDaLista)
            .Se(reserva is null, "reserva", t.EscolhaDaLista);
        var ordem = opcoes.Select(o => o.Fonte).ToList();
        var fontes = escolhidas.OfType<FonteDoLote>().OrderBy(f => f == antes.Principal ? -1 : ordem.IndexOf(f)).ToList();
        if (!erros.Algum && regra.ConferirFontes(fontes, reserva!.Value) is { } problema)
            erros.Add(problema.Campo == CampoAguaDoLote.Principal ? "fontes" : "reserva", problema.Mensagem);
        if (erros.Algum) return erros.Falha<AvisoDto>();

        string Nome(FonteDoLote fonte) => opcoes.First(o => o.Fonte == fonte).Nome;
        var depois = new AguaDoLote(fontes[0], Nome(fontes[0]), reserva!.Value, reserva.Value.Vazia ? null : Nome(reserva.Value),
            [.. fontes.Skip(1).Select(f => new FonteComNome(f, Nome(f)))]);
        var aviso = regra.Aviso(antes, depois, lote.Nome);
        if (aviso.Mudou && !await agua.DefinirAguaDoLoteAsync(contexto.Id, lote.Id, depois.Principal, depois.Reserva, [.. fontes.Skip(1)], cancelamento))
            return BaseResult<AvisoDto>.NaoEncontrado("Lote não encontrado.");
        // Já estava assim: azul; mudou: verde
        return BaseResult<AvisoDto>.CreateSuccess(new(aviso.Titulo, aviso.Mensagem, Link: new(t.VerConta, $"/fazenda/{contexto.Id}/autonomia"))
            { Tipo = aviso.Mudou ? TipoDoAviso.Sucesso : TipoDoAviso.Info }, aviso.Titulo);
    }
}

/// <summary>
/// A cor do olho (porta dos POST de <c>Gado/Famacha</c>): só cabras e ovelhas de lote ativo (os outros: 404). Sem remédio
/// e sem dose; o reenvio grava uma vez só; a lançada por engano sai do histórico e fica guardada.
/// </summary>
public sealed class FamachaCommandHandlers(ItensDaFazenda itens, RepositorioLotacao repositorio, ServicoDetalheLote regra, IUsuarioAtual usuario,
    Frases frases, Relogio relogio) :
    IRequestHandler<FamachaCommand, BaseResult<AvisoDto>>,
    IRequestHandler<TirarFamachaCommand, BaseResult<AvisoDto>>
{
    public async Task<BaseResult<AvisoDto>> Handle(FamachaCommand request, CancellationToken cancelamento)
    {
        if (await itens.LoteAsync(request.LoteId, cancelamento) is not { } lote || !ServicoDetalheLote.TemFamacha(lote.Categoria))
            return BaseResult<AvisoDto>.NaoEncontrado("Lote não encontrado.");
        var notas = Enumerable.Range(0, 5).Select(i => i < request.Notas.Count ? request.Notas[i] : null).ToList();
        var numeros = notas.Select(Numeros.Ler).ToList();
        var invalido = notas.Where((n, i) => !string.IsNullOrWhiteSpace(n) && numeros[i] is null).Any();
        var erros = new Erros().Juntar(regra.ValidarFamacha(numeros, invalido, request.Data, lote.Quantidade, relogio.Hoje))
            .Se(request.Observacao?.Length > 300, "observacao", "Use até 300 letras.");
        if (erros.Algum) return erros.Falha<AvisoDto>();
        var t = frases.DetalheLote;
        if (!await repositorio.RegistrarFamachaAsync(lote.FazendaId, lote.Id, request.Data!.Value, [.. numeros.Select(n => (int)(n ?? 0))],
                request.Observacao, usuario.Id, request.Envio, cancelamento))
            return BaseResult<AvisoDto>.CreateSuccess(new(t.FamachaJaGravada, JaRegistrado: true), t.FamachaJaGravada);
        return BaseResult<AvisoDto>.CreateSuccess(new(t.FamachaGravada, Destaque: t.FamachaGravada.TrimEnd('.')), t.FamachaGravada);
    }

    public async Task<BaseResult<AvisoDto>> Handle(TirarFamachaCommand request, CancellationToken cancelamento)
    {
        if (await itens.LoteAsync(request.LoteId, cancelamento, incluirEncerrados: true) is not { } lote || !ServicoDetalheLote.TemFamacha(lote.Categoria)
            || !await repositorio.CancelarFamachaAsync(lote.Id, request.ConferenciaId, usuario.Id, cancelamento))
            return BaseResult<AvisoDto>.NaoEncontrado("Conferência não encontrada.");
        return BaseResult<AvisoDto>.CreateSuccess(new(frases.DetalheLote.FamachaTirada), frases.DetalheLote.FamachaTirada);
    }
}

/// <summary>
/// Raça, fase das fêmeas e descarte (porta do <c>OnPost</c> de <c>Gado/Detalhe</c>): uma linha por lote, corrigida no
/// lugar. Lote só de machos não tem fase (o que vier é ignorado).
/// </summary>
public sealed class DetalheDoLoteCommandHandler(ItensDaFazenda itens, RepositorioLotacao repositorio, ServicoDetalheLote regra, IUsuarioAtual usuario,
    Frases frases) : IRequestHandler<DetalheDoLoteCommand, BaseResult<AvisoDto>>
{
    public async Task<BaseResult<AvisoDto>> Handle(DetalheDoLoteCommand request, CancellationToken cancelamento)
    {
        if (await itens.LoteAsync(request.LoteId, cancelamento) is not { } lote) return BaseResult<AvisoDto>.NaoEncontrado("Lote não encontrado.");
        var femeas = ServicoDetalheLote.TemFemeas(lote.Categoria);
        var textos = new Dictionary<string, string?>
        {
            ["Prenhes"] = femeas ? request.Prenhes : null, ["Paridas"] = femeas ? request.Paridas : null, ["Vazias"] = femeas ? request.Vazias : null,
            ["Improdutivos"] = request.Improdutivos, ["PesoAbate"] = request.PesoAbate,
        };
        var numeros = textos.ToDictionary(p => p.Key, p => Numeros.Ler(p.Value));
        var invalidos = textos.Where(p => !string.IsNullOrWhiteSpace(p.Value) && numeros[p.Key] is null).Select(p => p.Key).ToHashSet();
        var raca = regra.Raca(request.Raca, lote.Categoria.Especie());
        var erros = regra.Validar(lote.Quantidade, raca, numeros, invalidos);
        if (erros.Count > 0) return new Erros().Juntar(erros).Falha<AvisoDto>();
        int? Inteiro(string campo) => numeros[campo] is { } v ? (int)v : null;
        var detalhe = new DetalheLote(lote.Id, raca, Inteiro("Prenhes"), Inteiro("Paridas"), Inteiro("Vazias"), Inteiro("Improdutivos"), Inteiro("PesoAbate"));
        var t = frases.DetalheLote;
        // O lote mudou de quantidade entre abrir e gravar: o banco recusa; confere de novo com a quantidade de agora
        if (!await repositorio.GravarDetalheAsync(detalhe, usuario.Id, cancelamento))
            return Erros.Campo<AvisoDto>("prenhes", Frases.Preencher(t.ErroFases, ("qtd", Numeros.Inteiro(lote.Quantidade))));
        return BaseResult<AvisoDto>.CreateSuccess(new(t.Gravado), t.Gravado);
    }
}

/// <summary>Os animais do lote (porta dos POST de <c>Gado/Animais</c>): cadastrar pelo brinco e usar a média do dia como pesagem do lote.</summary>
public sealed class AnimaisDoLoteCommandHandlers(ItensDaFazenda itens, RepositorioAnimais animais, RepositorioGado gado, CuidadosDoLote cuidados,
    IUsuarioAtual usuario, Frases frases, Relogio relogio) :
    IRequestHandler<CadastrarAnimalCommand, BaseResult<AvisoDto>>,
    IRequestHandler<MediaDosAnimaisCommand, BaseResult<AvisoDto>>
{
    public async Task<BaseResult<AvisoDto>> Handle(CadastrarAnimalCommand request, CancellationToken cancelamento)
    {
        if (await itens.LoteAsync(request.LoteId, cancelamento) is not { } lote) return BaseResult<AvisoDto>.NaoEncontrado("Lote não encontrado.");
        var erros = ServicoAnimais.ValidarAnimal(request.Brinco, request.Raca, request.Nascimento, relogio.Hoje);
        if (erros.Count > 0) return new Erros().Juntar(erros).Falha<AvisoDto>();
        if (await animais.CriarAsync(lote.FazendaId, lote.Id, request.Brinco!, request.Sexo, request.Raca, request.Nascimento, usuario.Id, request.Envio,
                cancelamento) is not { } id)
            return Erros.Campo<AvisoDto>("brinco", "Esse brinco já é de outro animal da fazenda.");
        var titulo = $"Animal {request.Brinco!.Trim()} cadastrado.";
        return BaseResult<AvisoDto>.CreateSuccess(new(titulo, "Pese na ficha dele, tocando no brinco.", Destaque: frases.Gado.AnimalCadastrado,
            RestoOpcional: true, Id: id.ToString()), titulo);
    }

    /// <summary>O lote pode ter mais animais que os pesados: a quantidade da pesagem não passa da do lote.</summary>
    public async Task<BaseResult<AvisoDto>> Handle(MediaDosAnimaisCommand request, CancellationToken cancelamento)
    {
        if (await itens.LoteAsync(request.LoteId, cancelamento) is not { } lote) return BaseResult<AvisoDto>.NaoEncontrado("Lote não encontrado.");
        var hoje = relogio.Hoje;
        var medias = await cuidados.MediasAsync(lote.Id, hoje, cancelamento);
        if (!medias.Any(m => m.Dia == request.Dia && m.Animais > 0))
            return BaseResult<AvisoDto>.NaoEncontrado("Não há animais pesados nesse dia, ou o lote já tem pesagem nele.");
        var media = medias.First(m => m.Dia == request.Dia);
        await gado.RegistrarPesagemAsync(lote.Id, media.Dia, media.Peso, Math.Min(media.Animais, lote.Quantidade), usuario.Id, cancelamento: cancelamento);
        return BaseResult<AvisoDto>.CreateSuccess(new("Pesagem do lote registrada.", AnimaisDoLoteQueryHandler.Frase(media.Dia, media.Peso, media.Animais, hoje)),
            "Pesagem do lote registrada.");
    }
}

/// <summary>
/// A resposta de um toque sobre a comida do lote. "O mesmo do lote X" copia o registro em uso do outro lote desta fazenda
/// (tipo, nome, quanto cada animal come, preço e ureia) e começa hoje; a troca guarda a mesma cópia para quando a comida
/// de agora acabar; "Sim, desde hoje" faz a troca combinada. A pergunta que já foi respondida (em outro celular, ou pelo
/// "O que ele come") responde "já respondido", sem gravar de novo.
/// </summary>
public sealed class RespostaDaComidaCommandHandler(ItensDaFazenda itens, RepositorioGado gado, RepositorioComidaDoLote comidaDoLote,
    AutonomiaDaFazendaWeb autonomia, ComidaDosLotesWeb comida, Frases frases, Relogio relogio)
    : IRequestHandler<RespostaDaComidaCommand, BaseResult<AvisoDto>>
{
    public async Task<BaseResult<AvisoDto>> Handle(RespostaDaComidaCommand request, CancellationToken cancelamento)
    {
        if (await itens.LoteAsync(request.LoteId, cancelamento) is not { } lote) return BaseResult<AvisoDto>.NaoEncontrado("Lote não encontrado.");
        var t = frases.ComidaDoLote;
        var hoje = relogio.Hoje;
        BaseResult<AvisoDto> Pronto(string texto) => BaseResult<AvisoDto>.CreateSuccess(new(t.Registrado, texto), t.Registrado);
        var jaRespondido = BaseResult<AvisoDto>.CreateSuccess(new(t.JaRespondido, JaRegistrado: true), t.JaRespondido);

        switch (request.Resposta)
        {
            case ServicoComidaDoLote.Respostas.Igual:
            {
                if (await DoOutroLoteAsync(lote, request.SuplementoId, cancelamento) is not { } igual) return Escolha();
                // Já come alguma coisa (respondeu em outro lugar): a pergunta "O que come?" não vale mais
                if ((await gado.SuplementosAsync(lote.Id, cancelamento)).Any(s => s.EmUso)) return jaRespondido;
                if (!await gado.ComecarSuplementosAsync(lote.Id, [Copia(igual)], hoje, null, null, cancelamento)) return jaRespondido;
                return Pronto(Frases.Preencher(t.IgualRegistrado, ("lote", lote.Nome), ("produto", igual.NomeNaTela)));
            }
            case ServicoComidaDoLote.Respostas.SoPasto:
                return await comidaDoLote.MarcarSoPastoAsync(lote.Id, hoje, cancelamento)
                    ? Pronto(Frases.Preencher(t.SoPastoRegistrado, ("lote", lote.Nome)))
                    : jaRespondido;
            case ServicoComidaDoLote.Respostas.Trocar:
            case ServicoComidaDoLote.Respostas.NaoTrocar:
            {
                if (request.DepoisDe is not { } depoisDe) return Escolha();
                var agora = (await gado.SuplementosAsync(lote.Id, cancelamento)).FirstOrDefault(s => s.Id == depoisDe && s.EmUso);
                if (agora is null) return jaRespondido;
                if (request.Resposta == ServicoComidaDoLote.Respostas.NaoTrocar)
                    return await comidaDoLote.CombinarTrocaAsync(lote.Id, depoisDe, null, hoje, cancelamento)
                        ? Pronto(Frases.Preencher(t.TrocaRecusada, ("lote", lote.Nome), ("comida", agora.NomeNaTela)))
                        : jaRespondido;
                if (await DoOutroLoteAsync(lote, request.SuplementoId, cancelamento) is not { } novo) return Escolha();
                var entradas = await autonomia.EntradasAsync(lote.FazendaId, hoje, cancelamento);
                var aPartir = ServicoComidaDoLote.PrimeiraPergunta(agora, comida.Estoque(entradas), hoje);
                return await comidaDoLote.CombinarTrocaAsync(lote.Id, depoisDe, novo, aPartir, cancelamento)
                    ? Pronto(Frases.Preencher(t.TrocaCombinada, ("lote", lote.Nome), ("produto", novo.NomeNaTela)))
                    : jaRespondido;
            }
            case ServicoComidaDoLote.Respostas.Acabou:
            {
                if (request.TrocaId is not { } trocaId) return Escolha();
                var troca = (await comidaDoLote.TrocasAsync(lote.FazendaId, cancelamento)).FirstOrDefault(x => x.Id == trocaId && x.LoteId == lote.Id);
                return troca is not null && await comidaDoLote.FazerTrocaAsync(lote.Id, trocaId, hoje, cancelamento)
                    ? Pronto(Frases.Preencher(t.TrocaFeita, ("lote", lote.Nome), ("produto", troca.NomeNaTela)))
                    : jaRespondido;
            }
            case ServicoComidaDoLote.Respostas.AindaNao:
                if (request.TrocaId is not { } adiar) return Escolha();
                return await comidaDoLote.AdiarAsync(lote.Id, adiar, hoje.AddDays(ServicoComidaDoLote.DiasParaPerguntarDeNovo), cancelamento)
                    ? Pronto(t.Adiada)
                    : jaRespondido;
            default:
                return Escolha();
        }
    }

    private static BaseResult<AvisoDto> Escolha() => Erros.Campo<AvisoDto>("resposta", "Escolha uma das respostas.");

    /// <summary>O que o outro lote come hoje no cocho (desta fazenda, em uso e não do próprio lote).</summary>
    private async Task<Suplemento?> DoOutroLoteAsync(Lote lote, long? suplementoId, CancellationToken cancelamento)
    {
        if (suplementoId is not { } id) return null;
        var outros = (await gado.ListarDaFazendaAsync(lote.FazendaId, cancelamento)).Where(l => l.Id != lote.Id).Select(l => l.Id).ToList();
        if (outros.Count == 0) return null;
        var hoje = relogio.Hoje;
        return (await gado.SuplementosDosLotesAsync(outros, cancelamento)).Values.SelectMany(s => s)
            .FirstOrDefault(s => s.Id == id && s.EmUso && s.Desde <= hoje && ServicoComidaDoLote.EhSuplementoDeCocho(new ProdutoRacao(s.Tipo, s.Nome)));
    }

    /// <summary>A mesma comida, com a mesma quantidade por animal (sem o protocolo nem o saco do outro lote).</summary>
    private static NovoSuplemento Copia(Suplemento s) => new(s.Tipo, s.Nome, s.KgDiaPorAnimal, s.PrecoKg, TemUreia: s.TemUreia);
}
