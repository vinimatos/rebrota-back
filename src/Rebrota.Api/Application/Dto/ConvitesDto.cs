using Rebrota.Core.Dominio;

namespace Rebrota.Api.Application.Dto;

/// <summary>Uma fazenda de que a pessoa é dona: o convite pode ir em nome dela.</summary>
public sealed record FazendaParaConvidarDto(Guid Id, string Nome);

/// <summary>
/// Um convite que a pessoa mandou, como a lista de "Convidar fazendeiros" mostra: o e-mail, o nome (se ela pôs), a
/// fazenda em nome da qual foi, a situação (Esperando, Entrou, Venceu, Cancelado), a linha do que aconteceu ("Enviado
/// em 18 de dezembro. Vale até 17 de janeiro.") e o que ainda dá para fazer com ele.
/// </summary>
public sealed record ConviteDaPessoaDto(long Id, string Email, string? Para, string? Fazenda, SituacaoConvite Situacao, string SituacaoNome, string Linha,
    bool PodeReenviar, bool PodeCancelar);

/// <summary>
/// A tela "Convidar fazendeiros": se a pessoa pode mandar um convite agora (e, se não, por quê), o limite que vale para
/// ela (nulo = sem limite) e quantos ainda cabem, os dias que o convite vale, as fazendas de que é dona (o convite vai
/// em nome de uma; obrigatória para o produtor, opcional para o administrador e o suporte) e os convites mandados (os
/// 100 mais novos).
/// </summary>
public sealed record ConvitesDto(bool Convida, bool PodeConvidar, string? PorQueNao, int? Limite, int? Restantes, int DiasValidade,
    IReadOnlyList<FazendaParaConvidarDto> Fazendas, bool FazendaObrigatoria, IReadOnlyList<ConviteDaPessoaDto> Convites);

/// <summary>
/// O convite que acabou de sair: o aviso, o código (aparece só nesta resposta: o banco guarda só o hash), o endereço do
/// "Criar meu acesso" já com o código (<c>/cadastro?convite=...</c>, para o front completar com o domínio e mandar pelo
/// WhatsApp ou copiar), até quando vale, se o e-mail saiu e o convite na lista.
/// </summary>
public sealed record ConviteEnviadoDto(AvisoDto Aviso, string Codigo, string Endereco, string Validade, bool EmailEnviado, ConviteDaPessoaDto Convite);

/// <summary>A regra de convites de uma pessoa, como o suporte vê no acesso dela (só produtor e administrador convidam).</summary>
public sealed record ConvitesNoAcessoDto(RegraDeConvites Regra, int? Limite, int? Padrao, int? Efetivo, int Ocupados);
