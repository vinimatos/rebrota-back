using Rebrota.Core.Dominio;

namespace Rebrota.Api.Application.Dto;

/// <summary>Selo da situação: o código (para cor e ícone) e o texto do produtor. A cor nunca é o único sinal.</summary>
public sealed record SeloDto(string Codigo, string Texto);

/// <summary>
/// O resumo do alto da tela "Meus pastos". Quando o satélite passou depois da foto e a nuvem cobriu a fazenda:
/// <c>NuvensCurta</c>, o chip ao lado da foto ("Nublado em 10 e 13 dez"), e <c>FraseNuvens</c>, o que ele explica ao
/// tocar ("O satélite passou em 10 e 13 de dezembro, mas as nuvens cobriram a fazenda. Vale a última foto boa."). Nulas
/// quando o satélite não passou depois da foto. <c>Contagem</c>: a mesma frase do número do Início ("3 de 6 pastos mais
/// secos que nos outros anos, nesta época."), nula sem área mais seca; <c>MaisSecas</c>: quais são, da pior para a melhor
/// (o atalho para o cartão de cada uma).
/// </summary>
public sealed record ResumoPastosDto(string? Frase, string? Acao, SeloDto Selo, DateOnly? UltimaFoto, string? FraseFoto, Guid? AreaDaAcao,
    string? FraseNuvens, string? NuvensCurta, string? Contagem, IReadOnlyList<Guid> MaisSecas, DateOnly? ProximaPassagem = null,
    string? ProximaPassagemCurta = null);

/// <summary>"O que pode vir": a frase e a fonte da previsão.</summary>
public sealed record PrevisaoDaAreaDto(string Frase, string Fonte);

/// <summary>A última resposta da pessoa ao "Isso bate?" nesta área ("bate", "nao_bate" ou "nao_sei").</summary>
public sealed record RetornoDto(long Id, DateOnly Data, string Resposta);

/// <summary>
/// Parte nova de uma divisão, ainda sem foto boa do satélite: o aviso e a última situação da área de onde veio (o selo,
/// a frase principal, o que vale conferir e o dia da última foto; o bloco "Antes da divisão" só aparece quando ela tinha foto).
/// </summary>
public sealed record AntesDaDivisaoDto(string Selo, string Frase, string FraseAntes, SeloDto SeloAnterior, string? FrasePrincipal,
    string? Acao, DateOnly? DataUltimaFoto);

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
    AntesDaDivisaoDto? AntesDaDivisao,
    ReguaDosAnos? Regua);

/// <summary>A tela "Meus pastos" (sem as represas, que ficam na tela Água). <see cref="Resumo"/> nulo: nenhuma área ainda.</summary>
public sealed record PastosDto(DateOnly Hoje, ResumoPastosDto? Resumo, IReadOnlyList<CartaoAreaDto> Areas);
