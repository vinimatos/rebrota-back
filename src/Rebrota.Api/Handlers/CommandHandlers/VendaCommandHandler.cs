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
/// Registra a venda (porta do <c>OnPost</c> de <c>Gado/Venda</c>): vender todos encerra o lote (e a engorda em andamento
/// dele, e o aviso traz o link para ver como foi); vender parte baixa a quantidade. Com carência em aberto no dia, só
/// grava com a confirmação de que os animais não vão para o abate.
/// </summary>
public sealed class VendaCommandHandler(ItensDaFazenda itens, RepositorioVendaEComida vendas, RepositorioSaude saude, RepositorioCiclos ciclos,
    ConfiguracaoGado configuracao, IUsuarioAtual usuario, Frases frases, Relogio relogio) : IRequestHandler<VendaCommand, BaseResult<AvisoDto>>
{
    public async Task<BaseResult<AvisoDto>> Handle(VendaCommand q, CancellationToken cancelamento)
    {
        if (await itens.LoteAsync(q.LoteId, cancelamento) is not { } lote) return BaseResult<AvisoDto>.NaoEncontrado("Lote não encontrado.");
        var hoje = relogio.Hoje;
        var (animais, peso, arroba, valor) = (Numeros.Ler(q.Animais), Numeros.Ler(q.Peso), Numeros.Ler(q.PrecoArroba), Numeros.Ler(q.Valor));
        var erros = new Erros().Juntar(ServicoVendaEComida.ValidarVenda(animais, lote.Quantidade, peso, arroba, valor, q.Data, q.Comprador, hoje));
        var carencia = ServicoSaude.CarenciaAberta(await saude.EventosAsync(lote.FazendaId, cancelamento), lote.Id, q.Data ?? hoje);
        if (carencia is not null && !q.SemAbate)
            erros.Add("data", Frases.Preencher(frases.Saude.CarenciaErro, ("libera", Formatos.Data(carencia.LiberaEm!.Value, hoje))));
        if (erros.Algum) return erros.Falha<AvisoDto>();

        var engorda = await VendaDoLote.EngordaAsync(ciclos, lote, cancelamento);
        var total = ServicoVendaEComida.Valor((int)animais!.Value, peso, arroba, valor, configuracao.KgPorArroba);
        var resultado = await vendas.RegistrarVendaAsync(lote.FazendaId, lote.Id, q.Data!.Value, (int)animais.Value, peso, arroba, total, q.Comprador,
            usuario.Id, q.Envio, cancelamento);
        // Confirmação em destaque só na venda nova (nunca no "já registrado" do reenvio)
        var destaque = frases.Gado.VendaRegistrada;
        const string titulo = "Venda registrada.";
        return resultado switch
        {
            ResultadoSaude.JaRegistrado => BaseResult<AvisoDto>.CreateSuccess(new(frases.SemSinal.JaRegistrado, JaRegistrado: true), frases.SemSinal.JaRegistrado),
            ResultadoSaude.LoteMudou => Erros.Campo<AvisoDto>("animais",
                "O lote mudou enquanto você lançava (encerrado ou com menos animais). Confira e salve de novo."),
            // O banco encerrou a engorda junto com o lote: o link leva a ver como foi
            ResultadoSaude.LoteEncerrado when engorda is not null => BaseResult<AvisoDto>.CreateSuccess(new(titulo,
                $"{Numeros.Reais(total)}. {Frases.Preencher(frases.Confinamento.EngordaEncerrada, ("engorda", engorda.Nome))}", Destaque: destaque,
                Link: new("Ver a engorda", $"/fazenda/{lote.FazendaId}/confinamento/plano/{engorda.Id}")), titulo),
            ResultadoSaude.LoteEncerrado => BaseResult<AvisoDto>.CreateSuccess(new(titulo,
                $"{Numeros.Reais(total)}. O lote {lote.Nome} foi encerrado como vendido; o histórico fica guardado.", Destaque: destaque), titulo),
            _ => BaseResult<AvisoDto>.CreateSuccess(new(titulo,
                $"{Numeros.Reais(total)}. O lote passa a ter {Numeros.Inteiro(lote.Quantidade - (int)animais.Value)} animais.", Destaque: destaque), titulo),
        };
    }
}
