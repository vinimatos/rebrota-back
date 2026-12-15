namespace Rebrota.Core.Dominio;

/// <summary>Quem faz o pedido, como a API o conhece pelo token (o suporte também é administrador).</summary>
public sealed record QuemPede(Guid Id, bool Admin, bool Suporte);

/// <summary>O que o pedido faz na fazenda.</summary>
public enum UsoDaFazenda
{
    /// <summary>Só olha.</summary>
    Ler,
    /// <summary>Grava como o produtor (cadastro, correção, exclusão lógica).</summary>
    Gravar,
    /// <summary>Equipe e dados da fazenda para baixar: só o dono e o suporte.</summary>
    SoDono,
}

/// <summary>Resposta da regra: liberado, ou o status que a API devolve.</summary>
public enum DecisaoDeAcesso
{
    Liberado,
    /// <summary>404, como fazenda que não existe: não revela que ela existe.</summary>
    NaoEncontrada,
    /// <summary>403 com o aviso de só leitura: a pessoa vê a fazenda, mas não grava nela.</summary>
    SoLeitura,
}

/// <summary>O que uma pessoa pode fazer numa fazenda (<see cref="RegrasDeAcesso.Na"/>).</summary>
public sealed record AcessoNaFazenda(
    bool Dono,
    PapelEquipe? Papel,
    bool Ve,
    bool VeDadosDoProdutor,
    bool Grava,
    bool SemDinheiro,
    bool EmNomeDoDono,
    bool Suporte)
{
    /// <summary>O dono ou alguém da equipe (gerente ou vaqueiro).</summary>
    public bool DaFazenda => Dono || Papel is not null;
}

/// <summary>
/// Regras de acesso à fazenda, as mesmas do protótipo (UsuarioAtual, AcessoGado, FiltroEquipe, FiltroSoLeitura e a
/// tela da equipe), num lugar só e sem ASP.NET: a API aplica com o atributo <c>[AcessoFazenda]</c>.
/// <list type="bullet">
/// <item>Vê a fazenda: o administrador (todas), o dono e quem é da equipe. Fazenda de outro responde 404.</item>
/// <item>Dados do produtor (gado, dinheiro, estoque): o dono, a equipe e o suporte; o administrador comum, não (404).</item>
/// <item>Grava: o dono, a equipe e o suporte. O administrador comum só lê (403, "só leitura").</item>
/// <item>O suporte que não é da fazenda grava em nome do dono, e cada gravação vai para a trilha.</item>
/// <item>O vaqueiro não abre o que é de dinheiro (404). O gerente faz tudo menos a equipe.</item>
/// <item>Equipe e "baixar os dados": só o dono e o suporte (404 para os outros).</item>
/// </list>
/// </summary>
public static class RegrasDeAcesso
{
    public const string AvisoSoLeitura =
        "Modo só leitura: você está vendo como o produtor. Só o dono e o suporte gravam os dados da fazenda.";

    public static AcessoNaFazenda Na(Fazenda fazenda, QuemPede quem)
    {
        ArgumentNullException.ThrowIfNull(fazenda);
        ArgumentNullException.ThrowIfNull(quem);
        var dono = fazenda.UsuarioId == quem.Id;
        var papel = dono ? null : fazenda.PapelDe(quem.Id);
        var daFazenda = dono || papel is not null;
        var admin = quem.Admin || quem.Suporte;
        return new AcessoNaFazenda(
            Dono: dono,
            Papel: papel,
            Ve: admin || daFazenda,
            VeDadosDoProdutor: quem.Suporte || daFazenda,
            Grava: quem.Suporte || daFazenda,
            SemDinheiro: !admin && papel == PapelEquipe.Vaqueiro,
            EmNomeDoDono: quem.Suporte && !daFazenda,
            Suporte: quem.Suporte);
    }

    /// <param name="dadosDoProdutor">O pedido mostra ou grava gado, dinheiro, estoque ou outro dado que é do produtor.</param>
    /// <param name="dinheiro">O pedido mostra preço, custo, venda ou conta (o vaqueiro não vê).</param>
    public static DecisaoDeAcesso Decidir(AcessoNaFazenda acesso, UsoDaFazenda uso, bool dadosDoProdutor = false, bool dinheiro = false)
    {
        ArgumentNullException.ThrowIfNull(acesso);
        if (!acesso.Ve) return DecisaoDeAcesso.NaoEncontrada;
        if ((dadosDoProdutor || dinheiro) && !acesso.VeDadosDoProdutor) return DecisaoDeAcesso.NaoEncontrada;
        if (dinheiro && acesso.SemDinheiro) return DecisaoDeAcesso.NaoEncontrada;
        return uso switch
        {
            UsoDaFazenda.SoDono => acesso.Dono || acesso.Suporte ? DecisaoDeAcesso.Liberado : DecisaoDeAcesso.NaoEncontrada,
            UsoDaFazenda.Gravar => acesso.Grava ? DecisaoDeAcesso.Liberado : DecisaoDeAcesso.SoLeitura,
            _ => DecisaoDeAcesso.Liberado,
        };
    }
}
