using MediatR;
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
/// A ficha do animal (porta do <c>OnGet</c> de <c>Animal/Detalhe</c>): o cadastro, as pesagens e o que os formulários
/// precisam. O animal que saiu, e o do lote encerrado, abrem só para consulta.
/// </summary>
public sealed class FichaDoAnimalQueryHandler(ContextoDaFazenda contexto, ItensDaFazenda itens, RepositorioAnimais animais, RepositorioGado gado,
    Frases frases, Relogio relogio) : IRequestHandler<FichaDoAnimalQuery, BaseResult<FichaDoAnimalDto>>
{
    public const string Explica = "\"A olho\" é estimativa: não entra na média do lote. A pesagem corrigida fica guardada e sai das contas.";

    public async Task<BaseResult<FichaDoAnimalDto>> Handle(FichaDoAnimalQuery request, CancellationToken cancelamento)
    {
        if (await itens.AnimalAsync(request.AnimalId, cancelamento) is not { } a
            || await itens.LoteAsync(a.LoteId, cancelamento, incluirEncerrados: true) is not { } lote)
            return BaseResult<FichaDoAnimalDto>.NaoEncontrado("Animal não encontrado.");
        var hoje = relogio.Hoje;
        var soConsulta = contexto.SoLeitura || !a.Ativo;
        var pesagens = await animais.PesagensAsync(a.Id, cancelamento);
        PesagemDoAnimalDto Dto(PesagemAnimal p) =>
            new(p.Id, p.Data, p.PesoKg, p.Metodo, p.Metodo.Nome().ToLowerInvariant(), p.Corrigida, !p.Corrigida && !soConsulta);
        var corrigindo = request.Corrigir is { } c && !soConsulta ? pesagens.FirstOrDefault(p => p.Id == c && !p.Corrigida) : null;
        var detalhes = string.Join(" · ", new[] { a.Sexo?.Nome(), a.Raca, a.Nascimento is { } n ? ServicoAnimais.Idade(n, hoje) : null }
            .Where(x => x is not null));
        var lotes = await gado.ListarDaFazendaAsync(contexto.Id, cancelamento);
        var titulo = $"Animal {a.Brinco}";
        return BaseResult<FichaDoAnimalDto>.CreateSuccess(new(a, titulo, detalhes == "" ? null : detalhes, lote.Nome, $"/lote/{a.LoteId}/animais",
            a.SaiuEm is { } saiu ? $"Saiu do cadastro em {Formatos.Data(saiu, hoje)} ({a.Saida!.Value.Nome().ToLowerInvariant()})." : null,
            hoje, soConsulta, [.. pesagens.Select(Dto)], ServicoAnimais.Validas(pesagens) is [var ultima, ..] ? Dto(ultima) : null, Explica,
            corrigindo is null ? null : Dto(corrigindo),
            corrigindo is null ? "Pesar" : $"Corrigir a pesagem de {Formatos.Data(corrigindo.Data, hoje)} ({Numeros.Kg(corrigindo.PesoKg)})",
            [.. lotes.Select(l => new LoteNaEscolhaDto(l.Id, l.Nome))],
            Frases.Preencher(frases.SemSinal.DescricaoPesagemAnimal, ("brinco", a.Brinco))), $"{titulo} · {lote.Nome}");
    }
}
