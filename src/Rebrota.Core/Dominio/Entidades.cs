namespace Rebrota.Core.Dominio;

public sealed class Usuario
{
    public Guid Id { get; init; }
    public string Nome { get; init; } = "";
    public string Login { get; init; } = "";
    public string SenhaHash { get; init; } = "";
    public Perfil Perfil { get; init; }
    public bool Ativo { get; init; }
    public Guid Carimbo { get; init; }
    public bool TrocarSenha { get; init; }
    public int FalhasSeguidas { get; init; }
    public DateTimeOffset? BloqueadoAte { get; init; }
    public DateTimeOffset? UltimoAcesso { get; init; }
    public DateTimeOffset CriadoEm { get; init; }
    /// <summary>Responsável pela ferramenta: marcado só no banco, vê tudo e tem o painel de suporte.</summary>
    public bool Suporte { get; init; }
    /// <summary>Preferência da tela "Minha conta": telas no tema escuro, em todos os aparelhos.</summary>
    public bool TemaEscuro { get; init; }
    /// <summary>Preferência da tela "Minha conta": quer receber avisos do app no celular.</summary>
    public bool Notificacoes { get; init; }
    /// <summary>Acesso por convite: só o aprovado entra.</summary>
    public AcessoConta Acesso { get; init; }
    public DateTimeOffset? AcessoDecididoEm { get; init; }
    /// <summary>O que a pessoa cria, como gravado ("corte", "ovinos"...): os modelos de protocolo que ela vê.</summary>
    public string[] Cria { get; init; } = [];
    /// <summary>E-mail da conta (opcional para quem entra pelo celular): avisos e o código de acesso.</summary>
    public string? Email { get; init; }
    /// <summary>Quando um código mandado para o e-mail foi digitado certo. Vazio: o e-mail ainda não foi provado.</summary>
    public DateTimeOffset? EmailConfirmadoEm { get; init; }

    /// <summary><see cref="Cria"/> lido (valores desconhecidos ficam de fora).</summary>
    public IReadOnlyList<Criacao> Criacoes => [.. Cria.Select(c => ValoresBanco.TentarDoBanco<Criacao>(c, out var v) ? (Criacao?)v : null).OfType<Criacao>()];
}

/// <summary>Papel de quem é da equipe da fazenda (além do dono). Gravado em minúsculas.</summary>
public enum PapelEquipe { Gerente, Vaqueiro }

/// <summary>Uma pessoa da equipe da fazenda.</summary>
public sealed record MembroDaEquipe(long Id, Guid UsuarioId, string Nome, string Login, PapelEquipe Papel);

/// <summary>
/// Uma fazenda que o usuário usa: como dono (<paramref name="AcessoId"/> e <paramref name="Papel"/> nulos) ou na equipe
/// (a linha de fazenda_acesso e o papel, desde <paramref name="Desde"/>).
/// </summary>
public sealed record FazendaDoUsuario(Guid FazendaId, string Nome, string Municipio, string Uf, long? AcessoId, PapelEquipe? Papel, DateTimeOffset? Desde)
{
    public bool Dono => AcessoId is null;
}

/// <summary>Como terminou a fazenda pelo CAR.</summary>
public enum DesfechoFazendaCar { Criada, CarJaCadastrado, EntraEmOutra }

/// <summary>A fazenda pelo CAR: o número da criada ou por que não foi (com a mensagem do banco, quando entra em outra).</summary>
public sealed record ResultadoFazendaCar(Guid? FazendaId, DesfechoFazendaCar Desfecho, string? Mensagem);

public sealed class Fazenda
{
    public Guid Id { get; init; }
    public string Nome { get; init; } = "";
    public string Municipio { get; init; } = "";
    public string Uf { get; init; } = "";
    public decimal? AreaHa { get; init; }
    /// <summary>Calculada pelo desenho no banco.</summary>
    public decimal? Tarefas { get; init; }
    /// <summary>Informada pelo técnico, como está na planta.</summary>
    public decimal? TarefasInformadas { get; init; }
    public Guid UsuarioId { get; init; }
    public string? DonoNome { get; init; }
    public bool TemDesenho { get; init; }
    /// <summary>O número do CAR quando a fazenda nasceu do desenho do CAR ("BA-2905800-...").</summary>
    public string? CarCodigo { get; init; }
    /// <summary>Criada pelo próprio produtor pelo CAR e ainda não conferida pelo administrador: o satélite espera.</summary>
    public bool AConferir { get; init; }
    /// <summary>A equipe ativa, como vem do banco: "usuarioId:papel;usuarioId:papel" (nulo sem equipe).</summary>
    public string? Equipe { get; init; }

    /// <summary>O papel do usuário na equipe da fazenda; nulo para quem não é da equipe (o dono também não é).</summary>
    public PapelEquipe? PapelDe(Guid usuarioId) =>
        (Equipe ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries)
            .Select(p => p.Split(':'))
            .Where(p => p.Length == 2 && Guid.TryParse(p[0], out var id) && id == usuarioId)
            .Select(p => (PapelEquipe?)ValoresBanco.DoBanco<PapelEquipe>(p[1]))
            .FirstOrDefault();

    /// <summary>Dono ou da equipe: usa a fazenda como o produtor (o vaqueiro, sem as telas de dinheiro).</summary>
    public bool EhDaFazenda(Guid usuarioId) => UsuarioId == usuarioId || PapelDe(usuarioId) is not null;

    /// <summary>A área que o produtor vê: a da planta ou a calculada arredondada.</summary>
    public decimal? TarefasNaTela => Dominio.Tarefas.NaTela(Tarefas, TarefasInformadas);
}

public sealed class Area
{
    public Guid Id { get; init; }
    public Guid FazendaId { get; init; }
    /// <summary>Nome do jeito do produtor ("Manga de baixo"), trocado na área técnica.</summary>
    public string Nome { get; init; } = "";
    /// <summary>Nome dado na importação do KML ("Área aberta"): liga a área às zonas do script.</summary>
    public string NomeOriginal { get; init; } = "";
    public TipoArea Tipo { get; init; }
    /// <summary>Calculada pelo desenho no banco.</summary>
    public decimal Tarefas { get; init; }
    /// <summary>Informada pelo técnico, como está na planta.</summary>
    public decimal? TarefasInformadas { get; init; }
    public bool Ativa { get; init; }
    /// <summary>
    /// O satélite pode ler a área. Falso só na parte de uma divisão que ainda espera a aprovação: ela fica fora do
    /// KML das áreas para o script e da importação do resultado.
    /// </summary>
    public bool LeituraLiberada { get; init; } = true;
    /// <summary>Marcada pelo técnico conforme o CAR (Código Florestal, Lei 12.651/2012).</summary>
    public bool ReservaLegal { get; init; }
    public DateTimeOffset DesenhoAlteradoEm { get; init; }
    /// <summary>Represa: profundidade no meio quando cheia, informada pelo produtor (o satélite não vê).</summary>
    public decimal? ProfundidadeM { get; init; }
    /// <summary>Represa cadastrada pelo produtor (o satélite não a vê): o desenho é só uma marca no meio do pasto dela.</summary>
    public bool Informada { get; init; }
    /// <summary>Represa: o pasto onde fica, escolhido no cadastro.</summary>
    public Guid? PastoId { get; init; }
    /// <summary>Represa informada: tamanho da água quando cheia, como o produtor informou (opcional).</summary>
    public decimal? CheiaInformadaM2 { get; init; }
    /// <summary>Represa do satélite coberta de plantas (rufo): a foto não diz como está a água.</summary>
    public bool CobertaPlantas { get; init; }
    /// <summary>Represa: o último "como está a água" informado (0 a 100) e o dia.</summary>
    public int? NivelPct { get; init; }
    public DateOnly? NivelEm { get; init; }

    /// <summary>O que o produtor diz da represa, para a conta da água (nulo quando a conta é só pela foto).</summary>
    public InformacaoDoProdutor? Produtor => Tipo == TipoArea.Represa && (Informada || CobertaPlantas)
        ? new(Informada, CobertaPlantas, (double?)CheiaInformadaM2, NivelPct is { } p && NivelEm is { } d ? new(p, d) : null)
        : null;

    /// <summary>A área que o produtor vê: a da planta ou a calculada arredondada.</summary>
    /// <summary>Número fixo do pasto na fazenda (mapa e cartões); nulo na represa. Dado pelo banco (gatilho area_numerar).</summary>
    public int? Numero { get; init; }
    public decimal TarefasNaTela => Dominio.Tarefas.NaTela(Tarefas, TarefasInformadas) ?? 0;
}

/// <summary>Uma leitura de uma área numa foto do satélite, como o job gravou.</summary>
public sealed class Leitura
{
    public long Id { get; init; }
    public Guid AreaId { get; init; }
    public DateOnly Data { get; init; }
    public string Satelite { get; init; } = "";
    public string CenaId { get; init; } = "";
    public double Ndvi { get; init; }
    public double Ndti { get; init; }
    public double PctLimpa { get; init; }
    public bool Valida { get; init; }
}

public sealed class Processamento
{
    public long Id { get; init; }
    public OrigemProcessamento Origem { get; init; }
    public StatusProcessamento Status { get; init; }
    public string? PedidoPorNome { get; init; }
    public string? Arquivo { get; init; }
    public string? FazendaNome { get; init; }
    public DateTimeOffset PedidoEm { get; init; }
    public DateTimeOffset? Inicio { get; init; }
    public DateTimeOffset? Fim { get; init; }
    public int ImagensNovas { get; init; }
    public int Erros { get; init; }
    public string? Mensagem { get; init; }
}

public sealed class RetornoCampo
{
    public long Id { get; init; }
    public Guid AreaId { get; init; }
    public string AreaNome { get; init; } = "";
    public string FazendaNome { get; init; } = "";
    public string UsuarioNome { get; init; } = "";
    public DateOnly Data { get; init; }
    public RespostaRetorno Resposta { get; init; }
    public string? Comentario { get; init; }
    public string? Foto { get; init; }
    public bool TemFoto { get; init; }
}
