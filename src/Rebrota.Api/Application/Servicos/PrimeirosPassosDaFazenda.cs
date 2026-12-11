using System.Globalization;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Api.Application.Servicos;

/// <summary>
/// Os primeiros passos na tela: quem vê (quem lança como o produtor e vê o gado, menos o vaqueiro, que não cuida do
/// cadastro da fazenda), a montagem da regra e o endereço de cada passo e de cada item que falta.
/// </summary>
public sealed class PrimeirosPassosDaFazenda(RepositorioPrimeirosPassos repositorio, ServicoPrimeirosPassos regra)
{
    /// <summary>Dono, gerente e suporte. O administrador comum (só lê) e o vaqueiro não veem os passos.</summary>
    public static bool Ve(AcessoNaFazenda acesso) => acesso.VeDadosDoProdutor && acesso.Grava && acesso.Papel != PapelEquipe.Vaqueiro;

    /// <summary>A equipe é do dono e do suporte (a rota responde 404 para os outros).</summary>
    public static bool CuidaDaEquipe(AcessoNaFazenda acesso) => acesso.Dono || acesso.Suporte;

    public async Task<GuiaPrimeirosPassos> MontarAsync(Fazenda fazenda, AcessoNaFazenda acesso, CancellationToken cancelamento) =>
        regra.Montar(await repositorio.RetratoAsync(fazenda.Id, cancelamento), comEquipe: CuidaDaEquipe(acesso));

    /// <summary>
    /// Para onde o botão do passo leva. Com um item só faltando, vai direto a ele. Na água guardada, vai direto à primeira
    /// represa ou cisterna que falta, aberta na pergunta (na lista da Água, as outras mostram a pendência em vermelho).
    /// </summary>
    public static string Link(Guid fazendaId, PassoDaFazenda passo) =>
        passo.Pendentes.Count == 1 || (passo.Tipo == PassoInicial.AguaGuardada && passo.Pendentes.Count > 0)
            ? LinkDoItem(fazendaId, passo.Tipo, passo.Pendentes[0]) : passo.Tipo switch
        {
            PassoInicial.Pastos => $"/fazenda/{fazendaId}/pastos",
            PassoInicial.Rebanho => $"/fazenda/{fazendaId}/gado/novo",
            PassoInicial.Pesagem or PassoInicial.Leite or PassoInicial.AguaDoLote or PassoInicial.Comida or PassoInicial.NotaDoCorpo => $"/fazenda/{fazendaId}/gado",
            PassoInicial.AguaGuardada => $"/fazenda/{fazendaId}/agua",
            PassoInicial.ContagemEstoque => $"/fazenda/{fazendaId}/estoque/contagem",
            PassoInicial.EstoqueMinimo => $"/fazenda/{fazendaId}/estoque/minimo",
            PassoInicial.CustosFixos => $"/fazenda/{fazendaId}/custos/novo",
            PassoInicial.Estruturas => $"/fazenda/{fazendaId}/manutencao/nova",
            PassoInicial.ComidaNoCampo => $"/fazenda/{fazendaId}/estoque/campo",
            PassoInicial.Saude => $"/fazenda/{fazendaId}/saude/novo",
            PassoInicial.Pluviometro => $"/fazenda/{fazendaId}/chuva#titulo-lancar",
            _ => $"/fazenda/{fazendaId}/equipe",
        };

    /// <summary>A tela de um lote, represa ou cisterna que falta no passo.</summary>
    public static string LinkDoItem(Guid fazendaId, PassoInicial passo, ItemPendente item) => passo switch
    {
        PassoInicial.Pesagem => $"/lote/{item.Id}/pesagem",
        PassoInicial.Leite => $"/lote/{item.Id}/leite",
        PassoInicial.AguaDoLote => $"/lote/{item.Id}/agua",
        PassoInicial.Comida => $"/lote/{item.Id}/racao",
        // Represa tem o id do pasto (Guid); cisterna e caixa d'água, o número da estrutura
        PassoInicial.AguaGuardada when Guid.TryParse(item.Id, out var represa) => LinksDaFazenda.CompletarRepresa(fazendaId, represa),
        PassoInicial.AguaGuardada when long.TryParse(item.Id, NumberStyles.None, CultureInfo.InvariantCulture, out _) => $"/fazenda/{fazendaId}/manutencao/{item.Id}",
        _ => $"/lote/{item.Id}",
    };
}
