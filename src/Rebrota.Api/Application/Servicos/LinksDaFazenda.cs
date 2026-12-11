namespace Rebrota.Api.Application.Servicos;

/// <summary>
/// Endereços das telas do front que a API devolve pronto (linha do painel, ponto de atenção, passo inicial). São os
/// mesmos caminhos do protótipo, para o front repetir a navegação dele.
/// </summary>
public static class LinksDaFazenda
{
    /// <summary>A tela Água com o cartão da represa aberto na pergunta que falta.</summary>
    public static string CompletarRepresa(Guid fazendaId, Guid areaId) => $"/fazenda/{fazendaId}/agua?completar={areaId}#completar-{areaId}";
}
