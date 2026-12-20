using System.Text.Json.Nodes;
using Rebrota.Core.Dominio;

namespace Rebrota.Api.Application.Dto;

/// <summary>Um pasto que entra em "Separar pastos", "Tirar cerca" ou "Mudar cerca de lugar": nome e tamanho em tarefas.</summary>
public sealed record PastoDaCercaDto(Guid Id, string Nome, string Tamanho, TipoArea Tipo, bool ReservaLegal);

/// <summary>
/// Uma divisão que vale hoje: dá para desfazer ou mudar a linha (<c>refazer</c>). <see cref="TamanhoA"/> e
/// <see cref="TamanhoB"/>: o tamanho de cada parte com uma casa ("3,4 tarefas"), o da divisão.
/// </summary>
public sealed record DivisaoFeitaDto(Guid Id, Guid AreaOriginalId, string OriginalNome, Guid AreaAId, string NomeA, Guid AreaBId, string NomeB,
    DateOnly Data, bool Aprovada, string TamanhoA, string TamanhoB);

/// <summary>Uma cerca começada e não terminada (o rascunho guardado enquanto se marca).</summary>
public sealed record CercaComecadaDto(Guid AreaId, string AreaNome, DateOnly Dia, string UsuarioNome);

/// <summary>Um lote que está num dos pastos que mudam (cada um vai para uma das partes).</summary>
public sealed record LoteNaCercaDto(Guid Id, string Nome, int Quantidade, Guid? AreaId, string? AreaNome, CategoriaLote Categoria);

/// <summary>Uma das duas partes, para conferir (o desenho vai no mapa).</summary>
public sealed record ParteDaCercaDto(int Numero, string Tamanho);

/// <summary>
/// "Separar pastos", a escolha: as áreas que podem ser separadas, as divisões que dá para desfazer ou refazer, as cercas
/// começadas e o mapa (cada área com o link da marcação). <see cref="IrDireto"/>: uma área só e nenhuma divisão para
/// mexer, a tela vai direto para a marcação dela.
/// </summary>
public sealed record DividirDto(IReadOnlyList<PastoDaCercaDto> Divisiveis, IReadOnlyList<DivisaoFeitaDto> Feitas,
    IReadOnlyList<CercaComecadaDto> Comecadas, JsonObject Mapa, decimal TarefasMinimas, bool AprovacaoAutomatica, Guid? IrDireto,
    string? EmNomeDe, DateOnly Hoje);

/// <summary>
/// "Separar pastos", a marcação: a área em destaque e as outras de referência. <see cref="Linha"/> e
/// <see cref="Retomada"/>: a cerca começada que voltou do sistema ("Continuando a cerca começada em ... por ...").
/// <see cref="Substitui"/>: a divisão que a nova troca ("mudar a linha").
/// </summary>
public sealed record MarcarDivisaoDto(PastoDaCercaDto Alvo, JsonObject Mapa, string? Linha, string? Retomada, DivisaoFeitaDto? Substitui,
    decimal TarefasMinimas, bool AprovacaoAutomatica, string? EmNomeDe);

/// <summary>"Terminar cerca": as duas partes, os nomes sugeridos, os lotes da área (cada um vai para uma parte) e o mapa.</summary>
public sealed record PreviaDivisaoDto(string Linha, IReadOnlyList<ParteDaCercaDto> Partes, string NomeA, string NomeB,
    IReadOnlyList<LoteNaCercaDto> Lotes, JsonObject Mapa);

/// <summary>Uma cerca entre dois pastos vizinhos; <see cref="Par"/> é o valor de <c>cerca</c> ("idA,idB").</summary>
public sealed record CercaEntrePastosDto(string Par, Guid AreaA, string NomeA, Guid AreaB, string NomeB);

/// <summary>
/// "Tirar cerca" e "Mudar cerca de lugar", a escolha: os pastos, as cercas entre vizinhos (no mapa e na lista) e os
/// dois já escolhidos.
/// </summary>
public sealed record EscolherCercaDto(IReadOnlyList<PastoDaCercaDto> Pastos, IReadOnlyList<CercaEntrePastosDto> Cercas,
    IReadOnlyList<Guid> Escolhidos, JsonObject Mapa, decimal TarefasMinimas, string? EmNomeDe);

/// <summary>
/// "Tirar cerca", a conferência: o pasto junto (tamanho e nome sugerido), se tirar a cerca desfaz uma divisão (e a área
/// volta a ser <see cref="NomeOriginal"/>), os lotes dos dois e o mapa com a cerca que sai em vermelho.
/// </summary>
public sealed record PreviaJuncaoDto(IReadOnlyList<Guid> Areas, string NomeA, string NomeB, string Nome, string Tamanho, bool DesfazDivisao,
    string? NomeOriginal, IReadOnlyList<LoteNaCercaDto> Lotes, JsonObject Mapa);

/// <summary>"Mudar cerca de lugar", a marcação: os dois juntos e a cerca de hoje (<see cref="Linha"/>), pronta para arrastar.</summary>
public sealed record MarcarMudancaDto(IReadOnlyList<Guid> Areas, string NomeA, string NomeB, string Tamanho, string? Linha, JsonObject Mapa,
    decimal TarefasMinimas);

/// <summary>"Mudar cerca de lugar", a conferência: os dois pastos com o tamanho novo (cada um fica com o nome e os lotes dele).</summary>
public sealed record PreviaMudancaDto(IReadOnlyList<Guid> Areas, string Linha, IReadOnlyList<ParteDaCercaDto> Partes, string NomeA, string NomeB,
    IReadOnlyList<LoteNaCercaDto> Lotes, JsonObject Mapa);
