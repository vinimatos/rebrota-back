using Rebrota.Core.Dominio;

namespace Rebrota.Core.Servicos;

/// <summary>
/// "Não bate com o que vejo" no cartão do pasto: por padrão vale a leitura do satélite, e o produtor só avisa quando o
/// que vê no campo é diferente. Um toque grava "não bate" (<see cref="RespostaRetorno.NaoBate"/>); desfazer grava "bate".
/// </summary>
public static class AvisoDoPasto
{
    /// <summary>
    /// O cartão mostra o aviso dado (com o comentário e o desfazer) em vez do botão: a última resposta da pessoa é
    /// "não bate" e não é de antes da foto mais recente. Foto nova, ou resposta "bate" ou "não sei" (das versões
    /// antigas da pergunta), voltam ao botão.
    /// </summary>
    public static bool Avisou(RetornoCampo? ultimo, DateOnly? dataFoto) =>
        ultimo is { Resposta: RespostaRetorno.NaoBate } && (dataFoto is not { } foto || ultimo.Data >= foto);
}
