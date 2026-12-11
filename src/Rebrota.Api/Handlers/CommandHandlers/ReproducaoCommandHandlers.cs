using MediatR;
using Rebrota.Api.Application;
using Rebrota.Api.Application.Authorization;
using Rebrota.Api.Application.Commands;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Infrastructure;
using Rebrota.Api.Shared;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Api.Handlers.CommandHandlers;

/// <summary>
/// A reprodução (porta dos POST de <c>Gado/Estacao</c>, <c>Gado/Diagnostico</c> e <c>Gado/Reproducao</c>): a estação não
/// cruza com outra; com exame lançado, o banco não deixa a estação começar depois dele; o exame vale para a última
/// estação que começou até o dia dele; o reenvio do celular não grava de novo.
/// </summary>
public sealed class ReproducaoCommandHandlers(ContextoDaFazenda contexto, RepositorioReproducao repositorio, ServicoReproducao regra, IUsuarioAtual usuario,
    Frases frases, Relogio relogio) :
    IRequestHandler<EstacaoCommand, BaseResult<AvisoDto>>,
    IRequestHandler<DiagnosticoCommand, BaseResult<AvisoDto>>,
    IRequestHandler<AnularExameCommand, BaseResult<AvisoDto>>
{
    private FrasesReproducao T => frases.Reproducao;

    public async Task<BaseResult<AvisoDto>> Handle(EstacaoCommand request, CancellationToken cancelamento)
    {
        // Antes de conferir: a estação já gravada por este envio cruzaria com ela mesma
        if (request.Corrigir is null && request.Envio is { } envio && await repositorio.EstacaoJaGravadaAsync(contexto.Id, envio, cancelamento))
            return BaseResult<AvisoDto>.CreateSuccess(new(frases.SemSinal.JaRegistrado, JaRegistrado: true), frases.SemSinal.JaRegistrado);
        var estacoes = await repositorio.EstacoesAsync(contexto.Id, cancelamento);
        EstacaoMonta? corrigindo = null;
        if (request.Corrigir is { } numero && (corrigindo = estacoes.FirstOrDefault(e => e.Id == numero)) is null)
            return BaseResult<AvisoDto>.NaoEncontrado("Estação não encontrada.");
        var erros = regra.ValidarEstacao(request.Inicio, request.Fim, estacoes, corrigindo?.Id, relogio.Hoje);
        if (erros.Count > 0) return new Erros().Juntar(erros).Falha<AvisoDto>();

        if (corrigindo is not null)
        {
            // Só o banco sabe: um exame lançado ficaria antes do tempo com o novo começo
            if (!await repositorio.CorrigirEstacaoAsync(contexto.Id, corrigindo.Id, request.Inicio!.Value, request.Fim!.Value, cancelamento))
                return Erros.Campo<AvisoDto>("inicio", T.ErroComExame);
            return BaseResult<AvisoDto>.CreateSuccess(new(T.EstacaoSalva), T.EstacaoSalva);
        }
        if (await repositorio.RegistrarEstacaoAsync(contexto.Id, request.Inicio!.Value, request.Fim!.Value, usuario.Id, request.Envio, cancelamento) is not { } id)
            return BaseResult<AvisoDto>.CreateSuccess(new(frases.SemSinal.JaRegistrado, JaRegistrado: true), frases.SemSinal.JaRegistrado);
        return BaseResult<AvisoDto>.CreateSuccess(new(T.EstacaoSalva, Destaque: T.EstacaoSalva, Id: id.ToString(Numeros.PtBr)), T.EstacaoSalva);
    }

    public async Task<BaseResult<AvisoDto>> Handle(DiagnosticoCommand request, CancellationToken cancelamento)
    {
        var hoje = relogio.Hoje;
        var estacoes = await repositorio.EstacoesAsync(contexto.Id, cancelamento);
        var lote = (await repositorio.LotesAsync(contexto.Id, cancelamento)).FirstOrDefault(l => l.Quantidade > 0 && l.Id == request.Lote);
        var erros = new Erros().Se(lote is null, "lote", T.ErroLote);
        var estacao = request.Data is { } dia ? estacoes.Where(e => e.Inicio <= dia).MaxBy(e => e.Inicio) : null;
        var (examinadas, prenhes, cedo, meio, tarde) =
            (Numeros.Ler(request.Examinadas), Numeros.Ler(request.Prenhes), Numeros.Ler(request.Cedo), Numeros.Ler(request.Meio), Numeros.Ler(request.Tarde));
        var terco = new[] { request.Cedo, request.Meio, request.Tarde }.Any(v => !string.IsNullOrWhiteSpace(v));
        erros.Juntar(regra.ValidarExame(request.Data, estacao, examinadas, prenhes, cedo, meio, tarde, terco, lote?.Quantidade ?? 0, hoje));
        if (erros.Algum) return erros.Falha<AvisoDto>();

        int? Inteiro(decimal? v) => terco ? (int)v!.Value : null;
        if (await repositorio.RegistrarExameAsync(contexto.Id, lote!.Id, estacao!.Id, request.Data!.Value, (int)examinadas!.Value, (int)prenhes!.Value,
                Inteiro(cedo), Inteiro(meio), Inteiro(tarde), usuario.Id, request.Envio, cancelamento) is null)
            return BaseResult<AvisoDto>.CreateSuccess(new(frases.SemSinal.JaRegistrado, JaRegistrado: true), frases.SemSinal.JaRegistrado);
        return BaseResult<AvisoDto>.CreateSuccess(new(T.ExameSalvo, Destaque: T.ExameSalvo), T.ExameSalvo);
    }

    public async Task<BaseResult<AvisoDto>> Handle(AnularExameCommand request, CancellationToken cancelamento) =>
        await repositorio.AnularExameAsync(contexto.Id, request.ExameId, usuario.Id, cancelamento)
            ? BaseResult<AvisoDto>.CreateSuccess(new(T.Anulado), T.Anulado)
            : BaseResult<AvisoDto>.NaoEncontrado("Exame não encontrado.");
}
