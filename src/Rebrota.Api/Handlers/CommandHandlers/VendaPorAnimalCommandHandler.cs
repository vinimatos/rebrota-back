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
/// Fecha a venda pelo brinco: confere os brincos (ativos e deste lote), refaz a conta do Core e grava a venda com o
/// combinado, os brincos e a saída de cada um. Vender todos encerra o lote (e a engorda dele); com carência em aberto no
/// dia, só grava com a confirmação de que os animais não vão para o abate.
/// </summary>
public sealed class VendaPorAnimalCommandHandler(ItensDaFazenda itens, RepositorioAnimais animais, RepositorioVendaEComida vendas, RepositorioSaude saude,
    RepositorioCiclos ciclos, ConfiguracaoGado configuracao, IUsuarioAtual usuario, Frases frases, Relogio relogio)
    : IRequestHandler<VendaPorAnimalCommand, BaseResult<AvisoDto>>
{
    public async Task<BaseResult<AvisoDto>> Handle(VendaPorAnimalCommand q, CancellationToken cancelamento)
    {
        // O reenvio da fila do celular responde "já registrado" mesmo com os brincos já fora (e o lote encerrado, se foram todos)
        if (await itens.LoteAsync(q.LoteId, cancelamento, incluirEncerrados: true) is { } doEnvio && q.Envio is { } envio
            && await vendas.EnvioGravadoAsync(doEnvio.Id, envio, cancelamento))
            return BaseResult<AvisoDto>.CreateSuccess(new(frases.SemSinal.JaRegistrado, JaRegistrado: true), frases.SemSinal.JaRegistrado);
        if (await itens.LoteAsync(q.LoteId, cancelamento) is not { } lote) return BaseResult<AvisoDto>.NaoEncontrado("Lote não encontrado.");
        var hoje = relogio.Hoje;
        var doLote = (await animais.DoLoteAsync(lote.Id, cancelamento)).ToDictionary(a => a.Animal.Id, a => a.Animal.Brinco);
        // Brinco que não é deste lote (ou já saiu) não entra: a lista da tela está velha
        if (q.Animais.Any(a => !doLote.ContainsKey(a.Id)) || q.Animais.DistinctBy(a => a.Id).Count() != q.Animais.Count)
            return Erros.Campo<AvisoDto>("animais", "A lista de animais mudou enquanto você lançava. Volte e marque de novo.");
        var lido = CombinadoDaVenda.Ler([.. q.Animais.Select(a => (a.Id, doLote[a.Id], a.Peso))], lote.Quantidade, q.Forma, q.Preco, q.Rendimento,
            q.Funrural, q.Comissao, q.Frete, q.Parcelas, q.PrimeiraParcela, q.Data, q.Comprador, hoje);
        var erros = new Erros().Juntar(lido.Erros);
        var carencia = ServicoSaude.CarenciaAberta(await saude.EventosAsync(lote.FazendaId, cancelamento), lote.Id, q.Data ?? hoje);
        if (carencia is not null && !q.SemAbate)
            erros.Add("data", Frases.Preencher(frases.Saude.CarenciaErro, ("libera", Formatos.Data(carencia.LiberaEm!.Value, hoje))));
        if (erros.Algum || lido.Condicoes is not { } condicoes) return erros.Falha<AvisoDto>();
        var conta = ServicoVendaPorAnimal.Conta(lido.Animais, condicoes, q.Data!.Value, configuracao.KgPorArroba);
        if (conta.Liquido <= 0) return Erros.Campo<AvisoDto>("frete", frases.VendaPorAnimal.DescontosPassam);

        var engorda = await VendaDoLote.EngordaAsync(ciclos, lote, cancelamento);
        var resultado = await vendas.RegistrarVendaPorAnimalAsync(lote.FazendaId, lote.Id, q.Data.Value, lido.Animais, condicoes, conta, q.Comprador,
            usuario.Id, q.Envio, cancelamento);
        const string titulo = "Venda registrada.";
        var valor = Numeros.Reais(conta.Liquido);
        var t = frases.VendaPorAnimal;
        return resultado switch
        {
            ResultadoSaude.JaRegistrado => BaseResult<AvisoDto>.CreateSuccess(new(frases.SemSinal.JaRegistrado, JaRegistrado: true), frases.SemSinal.JaRegistrado),
            ResultadoSaude.LoteMudou => Erros.Campo<AvisoDto>("animais", "O lote mudou enquanto você lançava (encerrado, com menos animais ou um brinco já saiu). Confira e feche de novo."),
            ResultadoSaude.LoteEncerrado when engorda is not null => BaseResult<AvisoDto>.CreateSuccess(new(titulo,
                $"{Frases.Preencher(t.Encerrada, ("valor", valor))} {Frases.Preencher(frases.Confinamento.EngordaEncerrada, ("engorda", engorda.Nome))}",
                Destaque: frases.Gado.VendaRegistrada,
                Link: new("Ver a engorda", $"/fazenda/{lote.FazendaId}/confinamento/plano/{engorda.Id}")), titulo),
            ResultadoSaude.LoteEncerrado => BaseResult<AvisoDto>.CreateSuccess(new(titulo, Frases.Preencher(t.Encerrada, ("valor", valor)),
                Destaque: frases.Gado.VendaRegistrada), titulo),
            _ => BaseResult<AvisoDto>.CreateSuccess(new(titulo, Frases.Preencher(t.Registrada, ("valor", valor), ("n", Numeros.Inteiro(conta.Animais)),
                ("restam", Numeros.Inteiro(lote.Quantidade - conta.Animais))), Destaque: frases.Gado.VendaRegistrada), titulo),
        };
    }
}
