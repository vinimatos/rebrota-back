namespace Rebrota.Api.Application.Dto;

/// <summary>Selo da situação: o código (para cor e ícone) e o texto do produtor. A cor nunca é o único sinal.</summary>
public sealed record SeloDto(string Codigo, string Texto);

/// <summary>
/// O resumo do alto da tela "Meus pastos". <c>FraseNuvens</c>, ao lado da data da foto: "Nas passagens de 10 e 13 de
/// dezembro, as nuvens cobriram a fazenda." (nula quando o satélite não passou depois da foto).
/// </summary>
public sealed record ResumoPastosDto(string? Frase, string? Acao, SeloDto Selo, DateOnly? UltimaFoto, string? FraseFoto, Guid? AreaDaAcao,
    string? FraseNuvens);

/// <summary>"O que pode vir": a frase e a fonte da previsão.</summary>
public sealed record PrevisaoDaAreaDto(string Frase, string Fonte);

/// <summary>A última resposta da pessoa ao "Isso bate?" nesta área ("bate", "nao_bate" ou "nao_sei").</summary>
public sealed record RetornoDto(long Id, DateOnly Data, string Resposta);

/// <summary>Parte nova de uma divisão, ainda sem foto boa do satélite: o aviso e o selo da área de onde veio.</summary>
public sealed record AntesDaDivisaoDto(string Selo, string Frase, string FraseAntes, SeloDto SeloAnterior);

/// <summary>
/// Um cartão de área: situação e frases já prontas (do Core e de frases.pt-BR.json), sem número técnico. Na ordem em
/// que o produtor deve ver: o que pede mais atenção primeiro.
/// </summary>
public sealed record CartaoAreaDto(
    Guid AreaId,
    int? Numero,
    string Nome,
    string Tipo,
    decimal Tarefas,
    SeloDto Selo,
    string FrasePrincipal,
    IReadOnlyList<string> Frases,
    string? OQueSignifica,
    string? Acao,
    DateOnly? DataUltimaFoto,
    string? AvisoFoto,
    bool ReservaLegal,
    IReadOnlyList<string> Gado,
    PrevisaoDaAreaDto? OQuePodeVir,
    RetornoDto? UltimoRetorno,
    AntesDaDivisaoDto? AntesDaDivisao);

/// <summary>A tela "Meus pastos" (sem as represas, que ficam na tela Água). <see cref="Resumo"/> nulo: nenhuma área ainda.</summary>
public sealed record PastosDto(DateOnly Hoje, ResumoPastosDto? Resumo, IReadOnlyList<CartaoAreaDto> Areas);
