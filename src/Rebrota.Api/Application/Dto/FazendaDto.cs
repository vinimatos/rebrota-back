namespace Rebrota.Api.Application.Dto;

/// <summary>
/// Uma fazenda na lista de quem entrou. <see cref="Papel"/>: nulo para o dono, "gerente" ou "vaqueiro" na equipe.
/// <see cref="Tarefas"/> e <see cref="AConferir"/>: como no <see cref="FazendaDto"/>, para a lista não pedir cada fazenda.
/// </summary>
public sealed record FazendaResumoDto(Guid Id, string Nome, string Municipio, string Uf, bool Dono, string? Papel, decimal? Tarefas,
    bool AConferir);

/// <summary>
/// O que a pessoa pode fazer nesta fazenda, para o front esconder botões e telas (o servidor confere de novo em cada
/// pedido). <see cref="EmNomeDe"/>: o nome do dono quando o suporte grava por ele (aviso no topo da tela).
/// <see cref="DonoNome"/>: o nome do dono, para a faixa "Vendo como…" de quem só olha (nulo se a fazenda não tem).
/// </summary>
public sealed record AcessoDto(bool Dono, string? Papel, bool SoLeitura, bool SemDinheiro, bool VeDadosDoProdutor, string? EmNomeDe,
    string? DonoNome);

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

/// <summary>Uma tela para guardar de antemão: o caminho da tela no front e a rota GET da API com os dados dela.</summary>
public sealed record TelaSemSinalDto(string Tela, string Api);

/// <summary>
/// O que o celular baixa antes de ficar sem sinal (o <c>sem-sinal.js</c> do protótipo): as telas principais e, para quem
/// vê o gado, as de lançamento, as de cada lote, de cada pasto, de cada estrutura e o trato do dia de cada engorda no curral.
/// </summary>
public sealed record SemSinalDto(IReadOnlyList<TelaSemSinalDto> Telas);
