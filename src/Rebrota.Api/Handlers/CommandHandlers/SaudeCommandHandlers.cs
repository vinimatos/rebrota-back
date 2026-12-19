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
/// A saúde (porta dos POST de <c>Saude/Evento</c>, <c>Saude/Index</c> e <c>Saude/Remedio</c>): lançar (o reenvio do
/// celular não grava de novo; a morte baixa a quantidade do lote e, quando morrem todos, encerra o lote), excluir o
/// lançado por engano (fica guardado), guardar um remédio e tirá-lo da lista.
/// </summary>
public sealed class SaudeCommandHandlers(ContextoDaFazenda contexto, RepositorioGado gado, RepositorioSaude saude, IUsuarioAtual usuario, Frases frases,
    Relogio relogio) :
    IRequestHandler<RegistrarSaudeCommand, BaseResult<AvisoDto>>,
    IRequestHandler<ExcluirSaudeCommand, BaseResult<AvisoDto>>,
    IRequestHandler<GuardarRemedioCommand, BaseResult<AvisoDto>>,
    IRequestHandler<RemedioAcabouCommand, BaseResult<AvisoDto>>
{
    private FrasesSaude T => frases.Saude;

    public async Task<BaseResult<AvisoDto>> Handle(RegistrarSaudeCommand q, CancellationToken cancelamento)
    {
        var id = contexto.Id;
        var hoje = relogio.Hoje;
        var lote = (await gado.ListarDaFazendaAsync(id, cancelamento)).FirstOrDefault(l => l.Id == q.Lote);
        var erros = new Erros().Se(lote is null, "lote", "Escolha o lote.");
        var animais = Numeros.Ler(q.Animais);
        var custo = Numeros.Ler(q.Custo);
        erros.Juntar(ServicoSaude.Validar(q.Tipo, q.Produto, q.Dose, animais, custo, q.Data, q.ProximaDose, q.Observacao, lote?.Quantidade ?? int.MaxValue, hoje));
        var carencia = Numeros.Ler(q.Carencia);
        if (!string.IsNullOrWhiteSpace(q.Carencia) && carencia is null) erros.Add("carencia", "Informe os dias só com números.");
        else erros.Juntar(ServicoSaude.ValidarCarencia(q.Tipo, carencia));
        if (erros.Algum) return erros.Falha<AvisoDto>();

        var resultado = await saude.RegistrarAsync(id, lote!.Id, q.Tipo!.Value, q.Data!.Value, q.Produto, q.Dose, animais is { } a ? (int)a : null, custo,
            q.Observacao, q.ProximaDose, usuario.Id, q.Envio, carencia is { } c ? (int)c : null, cancelamento);
        switch (resultado)
        {
            case ResultadoSaude.JaRegistrado:
                return BaseResult<AvisoDto>.CreateSuccess(new(frases.SemSinal.JaRegistrado, JaRegistrado: true), frases.SemSinal.JaRegistrado);
            case ResultadoSaude.LoteMudou:
                return Erros.Campo<AvisoDto>("animais", "O lote mudou enquanto você lançava (encerrado ou com menos animais). Confira e salve de novo.");
            case ResultadoSaude.LoteEncerrado:
                // O lote encerrado não tem mais ficha para voltar: o link leva à saúde do rebanho da fazenda
                return BaseResult<AvisoDto>.CreateSuccess(new("Registrado.",
                    $"Morreram todos os animais do lote {lote.Nome}: ele foi encerrado e o histórico fica guardado.", Destaque: T.Registrado,
                    Link: new(T.VerSaudeDoRebanho, $"/fazenda/{id}/saude")), "Registrado.");
        }
        List<string> detalhes = q.Tipo == TipoSaude.Morte
            ? [$"O lote {lote.Nome} passa a ter {Numeros.Inteiro(lote.Quantidade - (int)animais!.Value)} animais."] : [];
        if (q.ProximaDose is { } p) detalhes.Add($"A próxima dose ficou marcada para {Formatos.Data(p, hoje)}.");
        if (carencia is { } dias) detalhes.Add(Frases.Preencher(T.CarenciaAte, ("data", Formatos.Data(q.Data.Value.AddDays((int)dias - 1), hoje))));
        return BaseResult<AvisoDto>.CreateSuccess(new("Registrado.", detalhes.Count > 0 ? string.Join(" ", detalhes) : null, Destaque: T.Registrado),
            "Registrado.");
    }

    public async Task<BaseResult<AvisoDto>> Handle(ExcluirSaudeCommand q, CancellationToken cancelamento)
    {
        if (!await saude.ExcluirAsync(contexto.Id, q.Evento, usuario.Id, cancelamento))
            return BaseResult<AvisoDto>.NaoEncontrado("O registro já tinha saído, ou é uma morte (corrija a quantidade em Editar lote).");
        return BaseResult<AvisoDto>.CreateSuccess(new("Registro excluído.", "Ele sai das listas e das contas, e fica guardado."), "Registro excluído.");
    }

    public async Task<BaseResult<AvisoDto>> Handle(GuardarRemedioCommand q, CancellationToken cancelamento)
    {
        var hoje = relogio.Hoje;
        var erros = ServicoSaude.ValidarRemedio(q.Nome, q.Quantidade, q.Validade, hoje);
        if (erros.Count > 0) return new Erros().Juntar(erros).Falha<AvisoDto>();
        if (!await saude.RegistrarRemedioAsync(contexto.Id, q.Nome!, q.Quantidade, q.Validade, usuario.Id, q.Envio, cancelamento))
            return BaseResult<AvisoDto>.CreateSuccess(new(frases.SemSinal.JaRegistrado, JaRegistrado: true), frases.SemSinal.JaRegistrado);
        return BaseResult<AvisoDto>.CreateSuccess(new("Remédio guardado na lista.", q.Validade is { } v ? $"O app avisa antes de {Formatos.Data(v, hoje)}." : null,
            Destaque: T.RemedioGuardado), "Remédio guardado na lista.");
    }

    public async Task<BaseResult<AvisoDto>> Handle(RemedioAcabouCommand q, CancellationToken cancelamento)
    {
        if (!await saude.RemedioAcabouAsync(contexto.Id, q.Remedio, usuario.Id, cancelamento))
            return BaseResult<AvisoDto>.NaoEncontrado("Remédio não encontrado.");
        return BaseResult<AvisoDto>.CreateSuccess(new("Remédio tirado da lista."), "Remédio tirado da lista.");
    }
}
