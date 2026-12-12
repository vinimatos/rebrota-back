using MediatR;
using Rebrota.Api.Application;
using Rebrota.Api.Application.Authorization;
using Rebrota.Api.Application.Commands;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Handlers.QueryHandlers;
using Rebrota.Api.Shared;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Api.Handlers.CommandHandlers;

/// <summary>
/// Os protocolos (porta dos POST de <c>Manejo/Protocolo</c> e de <c>Manejo/Index</c>): cadastrar (o reenvio do celular
/// não grava outro), corrigir (os lotes que seguem passam a ver as semanas corrigidas; 409 se outra pessoa corrigiu
/// antes), excluir (só se nenhum lote usou) e usar um modelo do catálogo.
/// </summary>
public sealed class ProtocoloCommandHandlers(ContextoDaFazenda contexto, RepositorioProtocolo protocolos, RepositorioModelosProtocolo catalogo,
    RepositorioUsuarios usuarios, RepositorioGado gado, IUsuarioAtual usuario, Frases frases) :
    IRequestHandler<ProtocoloCommand, BaseResult<AvisoDto>>,
    IRequestHandler<ExcluirProtocoloCommand, BaseResult<AvisoDto>>,
    IRequestHandler<UsarModeloCommand, BaseResult<AvisoDto>>
{
    private FrasesProtocolo T => frases.Protocolo;

    public async Task<BaseResult<AvisoDto>> Handle(ProtocoloCommand q, CancellationToken cancelamento)
    {
        var id = contexto.Id;
        Protocolo? atual = null;
        if (q.Protocolo is { } numero && (atual = (await protocolos.ObterAsync(id, numero, cancelamento))?.Protocolo) is null)
            return BaseResult<AvisoDto>.NaoEncontrado("Protocolo não encontrado.");
        // Reenvio de um cadastro que já chegou: antes da validação, que daria "nome já cadastrado"
        if (atual is null && q.Envio is { } envio && await protocolos.EnvioGravadoAsync(id, envio, cancelamento))
            return BaseResult<AvisoDto>.CreateSuccess(new(frases.SemSinal.JaRegistrado, JaRegistrado: true), frases.SemSinal.JaRegistrado);
        var todos = await protocolos.ListarAsync(id, cancelamento);
        var linhas = Enumerable.Range(0, ServicoProtocolo.MaximoDeSemanas)
            .Select(i => (q.Minimo?.ElementAtOrDefault(i), q.Maximo?.ElementAtOrDefault(i))).ToList();
        var (semanas, erros) = ServicoProtocolo.Validar(q.Nome, linhas, todos.Where(p => p.Id != atual?.Id).Select(p => p.Nome));
        if (erros.Count > 0) return new Erros().Juntar(erros).Falha<AvisoDto>();
        var fase = q.Fase ?? FaseProtocolo.Recria;

        if (atual is not null)
        {
            switch (await protocolos.CorrigirAsync(id, atual.Id, q.Nome!, fase, semanas, usuario.Id, q.Versao, cancelamento))
            {
                case ResultadoCorrecao.NaoEncontrado: return BaseResult<AvisoDto>.NaoEncontrado("Protocolo não encontrado.");
                case ResultadoCorrecao.AlteradoPorOutro: return BaseResult<AvisoDto>.CreateFailure(frases.Custos.AlteradoPorOutro, TipoErro.Conflito);
            }
            return BaseResult<AvisoDto>.CreateSuccess(new(T.Corrigido, q.Nome!.Trim()), T.Corrigido);
        }
        if (await protocolos.CriarAsync(id, q.Nome!, fase, semanas, usuario.Id, q.Envio, cancelamento) is not { } novo)
            return BaseResult<AvisoDto>.CreateSuccess(new(frases.SemSinal.JaRegistrado, JaRegistrado: true), frases.SemSinal.JaRegistrado);
        return BaseResult<AvisoDto>.CreateSuccess(new(T.Salvo, q.Nome!.Trim(), Destaque: T.Salvo.TrimEnd('.'), Id: novo.ToString(Numeros.PtBr)), T.Salvo);
    }

    public async Task<BaseResult<AvisoDto>> Handle(ExcluirProtocoloCommand q, CancellationToken cancelamento)
    {
        var id = contexto.Id;
        if ((await protocolos.ObterAsync(id, q.Protocolo, cancelamento))?.Protocolo is not { } atual)
            return BaseResult<AvisoDto>.NaoEncontrado("Protocolo não encontrado.");
        return await protocolos.ApagarAsync(id, atual.Id, usuario.Id, cancelamento) switch
        {
            ResultadoApagarProtocolo.NaoEncontrado => BaseResult<AvisoDto>.NaoEncontrado("Protocolo não encontrado."),
            ResultadoApagarProtocolo.EmUso => BaseResult<AvisoDto>.CreateFailure(T.EmUso, TipoErro.Conflito),
            _ => BaseResult<AvisoDto>.CreateSuccess(new(T.Excluido, atual.Nome), T.Excluido),
        };
    }

    public async Task<BaseResult<AvisoDto>> Handle(UsarModeloCommand q, CancellationToken cancelamento)
    {
        var id = contexto.Id;
        var (cat, _, _) = await ProtocolosQueryHandler.CatalogoAsync(contexto.Fazenda, (await protocolos.ListarAsync(id, cancelamento)).Select(p => p.Nome),
            usuarios, gado, catalogo, cancelamento);
        // Toque duplo: o modelo já foi copiado na primeira vez (sai do catálogo da fazenda)
        if (cat.Modelos.FirstOrDefault(m => m.Id == q.Modelo) is not { } escolhido)
            return BaseResult<AvisoDto>.CreateSuccess(new("Este modelo já está na sua lista.", JaRegistrado: true), "Este modelo já está na sua lista.");
        await protocolos.CriarAsync(id, escolhido.Nome, escolhido.Fase, escolhido.Semanas, usuario.Id, cancelamento: cancelamento);
        return BaseResult<AvisoDto>.CreateSuccess(new(T.Salvo, escolhido.Nome, Destaque: T.Salvo.TrimEnd('.')), T.Salvo);
    }
}
