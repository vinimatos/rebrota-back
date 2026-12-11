namespace Rebrota.Core.Dominio;

/// <summary>
/// De onde vem uma informação da tela do produtor. A tela sempre mostra junto, para ele saber o que foi
/// medido, o que é conta, o que é previsão e o que ele mesmo informou.
/// </summary>
public enum OrigemDado
{
    /// <summary>Medido na imagem do satélite (verde do pasto, tamanho da água).</summary>
    Satelite,
    /// <summary>Conta feita a partir de medições e premissas (até quando a água dura).</summary>
    Estimativa,
    /// <summary>Previsão do tempo: chance, não certeza.</summary>
    Previsao,
    /// <summary>Informado pelo produtor (pluviômetro, profundidade, lotes, retorno de campo).</summary>
    Produtor,
    /// <summary>Previsão de um modelo treinado com o histórico da fazenda (só depois de passar no portão): faixa, não certeza.</summary>
    Modelo,
}

/// <summary>De que parte da fazenda é o ponto de atenção (para o ícone e o link da tela).</summary>
public enum RecursoAtencao { Pasto, Agua, Imagem, Contribuicao, Estoque, Saude, Rebanho, Manutencao, Autonomia, Clima, Calor, Vedacao, Confinamento, Reproducao }

/// <summary>
/// Um item de "O que merece sua atenção?": o que foi observado, onde, quando, por que importa e o que vale
/// conferir no campo. Sempre apoio à decisão, nunca ordem; sem número técnico.
/// </summary>
/// <param name="Gravidade">Ordem na tela: 4 (mais urgente) a 0 (pedido de ajuda do produtor).</param>
/// <param name="AreaId">Área, represa, lote ou estrutura do ponto (para o link), conforme o recurso; vazio quando é da fazenda.</param>
/// <param name="MaisCerteza">O que lançar para a informação ficar mais certa; nulo quando não há o que lançar.</param>
/// <param name="Rotulo">Rótulo curto em palavras ("Mais seco que o normal"), junto com o ícone.</param>
public sealed record PontoDeAtencao(
    RecursoAtencao Recurso,
    int Gravidade,
    Guid AreaId,
    string Onde,
    string Rotulo,
    string OQueVimos,
    string PorQue,
    string OQueConferir,
    DateOnly? Data,
    OrigemDado Origem,
    string? MaisCerteza = null);

/// <summary>
/// Um pedido de ajuda de "Sua ajuda melhora as contas": o mesmo pedido para várias represas vira um bloco só, com os
/// nomes (cada um leva ao lugar de informar). Só apresentação: os pontos e as regras que os geram não mudam.
/// </summary>
public sealed record GrupoDeAjuda(string Titulo, string PorQue, string OQueConferir, IReadOnlyList<PontoDeAtencao> Itens);
