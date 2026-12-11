using Rebrota.Core.Servicos;

namespace Rebrota.Api.Application.Dto;

/// <summary>
/// Uma correção ou exclusão no rastro de um lançamento, pronta para a tela: o que foi ("Corrigiu a venda do leite"), o
/// resumo do lançamento (na lista da tela inteira), quem fez, quando (escrito e o instante) e cada campo de quanto para quanto.
/// </summary>
public sealed record AlteracaoDto(long Id, string Titulo, string? Resumo, string Usuario, string Quando, DateTimeOffset Em, IReadOnlyList<MudancaDeCampo> Mudancas);
