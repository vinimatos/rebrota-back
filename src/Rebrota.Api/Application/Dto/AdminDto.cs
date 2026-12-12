using Rebrota.Core.Dominio;

namespace Rebrota.Api.Application.Dto;

/// <summary>Uma fazenda na área técnica: o município, o dono, o tamanho (só com o desenho; sem ele, "Falta o KML") e se o produtor a cadastrou e falta conferir.</summary>
public sealed record FazendaNaAdminDto(Guid Id, string Nome, string Municipio, string Uf, Guid DonoId, string? DonoNome, bool TemDesenho, string? Tamanho,
    bool AConferir, string Link);

/// <summary>Uma divisão de área que o produtor fez e espera a conferência do desenho.</summary>
public sealed record DivisaoAguardandoDto(Guid Id, Guid FazendaId, string FazendaNome, string Original, string NomeA, string NomeB, DateOnly Data,
    string UsuarioNome, string Link);

/// <summary>Um motivo de recusa do servidor ao "Terminar cerca" e quantas vezes.</summary>
public sealed record RecusaDaCercaDto(string Motivo, int Vezes);

/// <summary>
/// Os toques em "Terminar cerca" dos últimos 30 dias, de todas as fazendas (a meta: menos de 0,3 erro por cerca salva):
/// as cercas salvas, os erros por cerca, as barradas no celular (por motivo) e as recusadas no servidor.
/// </summary>
public sealed record TentativasDaCercaDto(int Salvas, decimal? ErrosPorCerca, bool AcimaDaMeta, int Barradas, int Recusadas, int BarradaFim, int BarradaInicio,
    int BarradaNo, int BarradaPoucos, IReadOnlyList<RecusaDaCercaDto> Recusas);

/// <summary>Um acesso para escolher como dono: nome e login (celular formatado ou e-mail).</summary>
public sealed record PessoaParaEscolherDto(Guid Id, string Nome, string Login);

/// <summary>
/// A área técnica (porta do <c>Admin/Index</c>): as fazendas, os donos para o cadastro de uma nova (os acessos ativos), as
/// divisões esperando a conferência e as tentativas de cerca (nulas sem nenhuma nos últimos 30 dias).
/// </summary>
public sealed record FazendasDaAdminDto(IReadOnlyList<FazendaNaAdminDto> Fazendas, IReadOnlyList<PessoaParaEscolherDto> Donos,
    IReadOnlyList<DivisaoAguardandoDto> Divisoes, TentativasDaCercaDto? Tentativas);

/// <summary>Uma fazenda que o acesso usa: como dono (<c>papel</c> nulo) ou na equipe.</summary>
public sealed record FazendaDoAcessoDto(Guid FazendaId, string Fazenda, PapelEquipe? Papel, string Link);

/// <summary>Um acesso na área técnica: perfil, situação, se troca a senha no próximo acesso, o último acesso e as fazendas que usa. <see cref="Eu"/>: o próprio (não muda perfil nem desativa).</summary>
public sealed record AcessoNaAdminDto(Guid Id, string Nome, string Login, Perfil Perfil, string PerfilNome, bool Ativo, bool TrocarSenha, string? UltimoAcesso,
    IReadOnlyList<FazendaDoAcessoDto> Fazendas, bool Eu);

/// <summary>Um pedido de acesso do "Criar meu acesso": em análise ou recusado, quando pediu, quando foi decidido e o que cria.</summary>
public sealed record PedidoDeAcessoDto(Guid Id, string Nome, string Login, AcessoConta Acesso, string PedidoEm, string? DecididoEm, IReadOnlyList<string> Cria);

/// <summary>Um perfil para escolher: o valor e o nome.</summary>
public sealed record PerfilParaEscolherDto(Perfil Perfil, string Nome);

/// <summary>Os acessos (porta do <c>Admin/Usuarios</c>): os pedidos de acesso no alto, os acessos com as fazendas e os perfis (o suporte não aparece).</summary>
public sealed record AcessosDaAdminDto(IReadOnlyList<PedidoDeAcessoDto> Pedidos, IReadOnlyList<AcessoNaAdminDto> Acessos, IReadOnlyList<PerfilParaEscolherDto> Perfis);

/// <summary>Uma execução do job do satélite (agendada ou pedida): quem pediu, o arquivo ou a fazenda, os horários, as imagens novas, os erros e a mensagem.</summary>
public sealed record ProcessamentoDto(long Id, OrigemProcessamento Origem, StatusProcessamento Status, string? PedidoPorNome, string? Arquivo, string? FazendaNome,
    string PedidoEm, string? Inicio, string? Fim, int ImagensNovas, int Erros, string? Mensagem);

/// <summary>
/// As execuções do job, 50 por página, e o "Processar agora": só quando o job roda num servidor e olha a fila
/// (<c>Processamento:JobLeFila</c>); <see cref="TemPedidoNaFila"/> quando já há um pendente.
/// </summary>
public sealed record ProcessamentosDto(IReadOnlyList<ProcessamentoDto> Itens, int Total, int Pagina, int TotalPaginas, bool JobLeFila, bool TemPedidoNaFila);
