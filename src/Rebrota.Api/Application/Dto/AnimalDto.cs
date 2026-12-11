using Rebrota.Core.Dominio;

namespace Rebrota.Api.Application.Dto;

/// <summary>Um lote na escolha do cadastro do animal.</summary>
public sealed record LoteNaEscolhaDto(Guid Id, string Nome);

/// <summary>Uma pesagem do animal, com o rótulo do método ("balança") e se ainda pode ser corrigida.</summary>
public sealed record PesagemDoAnimalDto(long Id, DateOnly Data, decimal PesoKg, MetodoPesagem Metodo, string MetodoNome, bool Corrigida, bool PodeCorrigir);

/// <summary>
/// A ficha do animal: o cadastro e a linha de baixo do título (sexo · raça · idade), o lote (com o link da lista dos
/// animais), a saída (quem saiu abre só para consulta), as pesagens (as corrigidas ficam guardadas e saem das contas),
/// a última que vale, a pesagem aberta para corrigir com o título do formulário, os lotes para a correção do cadastro e
/// a descrição da fila sem sinal.
/// </summary>
public sealed record FichaDoAnimalDto(
    Animal Animal,
    string Titulo,
    string? Detalhes,
    string Lote,
    string LinkLote,
    string? Saiu,
    DateOnly Hoje,
    bool SoConsulta,
    IReadOnlyList<PesagemDoAnimalDto> Pesagens,
    PesagemDoAnimalDto? Ultima,
    string Explica,
    PesagemDoAnimalDto? Corrigindo,
    string TituloPesar,
    IReadOnlyList<LoteNaEscolhaDto> Lotes,
    string DescricaoSemSinal);
