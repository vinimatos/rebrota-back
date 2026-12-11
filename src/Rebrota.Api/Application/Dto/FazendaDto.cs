namespace Rebrota.Api.Application.Dto;

/// <summary>Uma fazenda na lista de quem entrou. <see cref="Papel"/>: nulo para o dono, "gerente" ou "vaqueiro" na equipe.</summary>
public sealed record FazendaResumoDto(Guid Id, string Nome, string Municipio, string Uf, bool Dono, string? Papel);

/// <summary>
/// O que a pessoa pode fazer nesta fazenda, para o front esconder botões e telas (o servidor confere de novo em cada
/// pedido). <see cref="EmNomeDe"/>: o nome do dono quando o suporte grava por ele (aviso no topo da tela).
/// </summary>
public sealed record AcessoDto(bool Dono, string? Papel, bool SoLeitura, bool SemDinheiro, bool VeDadosDoProdutor, string? EmNomeDe);

/// <summary>A fazenda. <see cref="Tarefas"/>: a área que o produtor vê (da planta, ou a calculada pelo desenho).</summary>
public sealed record FazendaDto(
    Guid Id,
    string Nome,
    string Municipio,
    string Uf,
    decimal? Tarefas,
    bool TemDesenho,
    string? CarCodigo,
    bool AConferir,
    AcessoDto Acesso);
