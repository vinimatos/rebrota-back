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
/// A ficha do animal (porta dos POST de <c>Animal/Detalhe</c>): pesar (o reenvio do celular não grava de novo; a
/// correção guarda a antiga, que sai das contas), corrigir o cadastro e tirar do cadastro. Quem saiu não grava mais.
/// </summary>
public sealed class AnimalCommandHandlers(ItensDaFazenda itens, RepositorioAnimais animais, RepositorioGado gado, IUsuarioAtual usuario, Frases frases,
    Relogio relogio) :
    IRequestHandler<PesarAnimalCommand, BaseResult<AvisoDto>>,
    IRequestHandler<EditarAnimalCommand, BaseResult<AvisoDto>>,
    IRequestHandler<TirarAnimalCommand, BaseResult<AvisoDto>>
{
    private async Task<Animal?> AtivoAsync(Guid id, CancellationToken cancelamento) =>
        await itens.AnimalAsync(id, cancelamento) is { Ativo: true } animal ? animal : null;

    public async Task<BaseResult<AvisoDto>> Handle(PesarAnimalCommand request, CancellationToken cancelamento)
    {
        if (await AtivoAsync(request.AnimalId, cancelamento) is not { } animal) return BaseResult<AvisoDto>.NaoEncontrado("Animal não encontrado.");
        PesagemAnimal? corrigindo = null;
        if (request.Corrige is { } c
            && (corrigindo = (await animais.PesagensAsync(animal.Id, cancelamento)).FirstOrDefault(p => p.Id == c && !p.Corrigida)) is null)
            return BaseResult<AvisoDto>.NaoEncontrado("Pesagem não encontrada.");
        var peso = Numeros.Ler(request.Peso);
        var erros = ServicoAnimais.ValidarPesagem(peso, request.Data, request.Metodo, relogio.Hoje);
        if (erros.Count > 0) return new Erros().Juntar(erros).Falha<AvisoDto>();
        if (!await animais.PesarAsync(animal.FazendaId, animal.Id, request.Data!.Value, peso!.Value, request.Metodo!.Value, usuario.Id, corrigindo?.Id,
                request.Envio, cancelamento))
            return BaseResult<AvisoDto>.CreateSuccess(new(frases.SemSinal.JaRegistrado, JaRegistrado: true), frases.SemSinal.JaRegistrado);
        return corrigindo is null
            ? BaseResult<AvisoDto>.CreateSuccess(new("Pesagem registrada.", Destaque: frases.Gado.PesagemRegistrada), "Pesagem registrada.")
            : BaseResult<AvisoDto>.CreateSuccess(new("Pesagem corrigida.", "A antiga fica guardada e sai das contas."), "Pesagem corrigida.");
    }

    public async Task<BaseResult<AvisoDto>> Handle(EditarAnimalCommand request, CancellationToken cancelamento)
    {
        if (await AtivoAsync(request.AnimalId, cancelamento) is not { } animal) return BaseResult<AvisoDto>.NaoEncontrado("Animal não encontrado.");
        var erros = new Erros().Juntar(ServicoAnimais.ValidarAnimal(request.Brinco, request.Raca, request.Nascimento, relogio.Hoje));
        var lotes = await gado.ListarDaFazendaAsync(animal.FazendaId, cancelamento);
        erros.Se(lotes.All(l => l.Id != request.LoteId), "loteId", "Escolha um lote da lista.");
        if (erros.Algum) return erros.Falha<AvisoDto>();
        if (!await animais.EditarAsync(animal.FazendaId, animal.Id, request.LoteId!.Value, request.Brinco!, request.Sexo, request.Raca, request.Nascimento,
                cancelamento))
            return Erros.Campo<AvisoDto>("brinco", "Esse brinco já é de outro animal da fazenda.");
        return BaseResult<AvisoDto>.CreateSuccess(new("Cadastro corrigido."), "Cadastro corrigido.");
    }

    public async Task<BaseResult<AvisoDto>> Handle(TirarAnimalCommand request, CancellationToken cancelamento)
    {
        if (await AtivoAsync(request.AnimalId, cancelamento) is not { } animal) return BaseResult<AvisoDto>.NaoEncontrado("Animal não encontrado.");
        var erros = new Erros()
            .Se(request.Saida is null, "saida", "Diga por que o animal saiu.")
            .Se(request.SaiuEm is null || request.SaiuEm > relogio.Hoje || (animal.Nascimento is { } n && request.SaiuEm < n), "saiuEm",
                "Informe o dia em que ele saiu (até hoje).");
        if (erros.Algum) return erros.Falha<AvisoDto>();
        await animais.TirarAsync(animal.FazendaId, animal.Id, request.SaiuEm!.Value, request.Saida!.Value, cancelamento);
        var titulo = $"Animal {animal.Brinco} tirado do cadastro.";
        return BaseResult<AvisoDto>.CreateSuccess(new(titulo, "As pesagens dele ficam guardadas.",
            Link: new LinkDoAvisoDto("Ver os animais do lote", $"/lote/{animal.LoteId}/animais")), titulo);
    }
}
