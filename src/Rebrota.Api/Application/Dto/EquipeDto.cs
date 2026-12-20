using Rebrota.Core.Dominio;

namespace Rebrota.Api.Application.Dto;

/// <summary>A equipe da fazenda (só o dono e o suporte veem). <see cref="DonoNome"/>: a primeira linha ("Fulano · dono").</summary>
public sealed record EquipeDto(IReadOnlyList<MembroDaEquipe> Membros, string? EmNomeDe, string? DonoNome);

/// <summary>
/// Pessoa posta na equipe. <see cref="SenhaTemporaria"/>: só quando o acesso foi criado agora (mostrada uma vez; a
/// pessoa troca no primeiro acesso); nula quando ela já tinha acesso ao Rebrota.
/// </summary>
public sealed record MembroNovoDto(AvisoDto Aviso, string? SenhaTemporaria);

/// <summary>Um item que falta num passo, com a tela onde se resolve.</summary>
public sealed record ItemDoPassoDto(ItemPendente Item, string Link);

/// <summary>Um passo inicial com o endereço do botão e de cada item que falta.</summary>
public sealed record PassoCompletoDto(PassoDaFazenda Passo, string Link, IReadOnlyList<ItemDoPassoDto> Itens);

/// <summary>Os primeiros passos: o que lançar para o app funcionar na fazenda, na ordem.</summary>
public sealed record PrimeirosPassosCompletoDto(GuiaPrimeirosPassos Guia, IReadOnlyList<PassoCompletoDto> Passos, string? EmNomeDe);
