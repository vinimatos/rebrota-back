using Rebrota.Core.Dominio;

namespace Rebrota.Core.Tests;

public class RegrasDeAcessoTestes
{
    private static readonly Guid Dono = Guid.NewGuid();
    private static readonly Guid Gerente = Guid.NewGuid();
    private static readonly Guid Vaqueiro = Guid.NewGuid();
    private static readonly Guid Estranho = Guid.NewGuid();

    private static readonly Fazenda Fazenda = new()
    {
        Id = Guid.NewGuid(),
        Nome = "Fazenda Boa Vista",
        UsuarioId = Dono,
        Equipe = $"{Gerente}:gerente;{Vaqueiro}:vaqueiro",
    };

    private static DecisaoDeAcesso Decidir(QuemPede quem, UsoDaFazenda uso, bool dados = false, bool dinheiro = false) =>
        RegrasDeAcesso.Decidir(RegrasDeAcesso.Na(Fazenda, quem), uso, dados, dinheiro);

    private static QuemPede Pessoa(Guid id) => new(id, Admin: false, Suporte: false);
    private static readonly QuemPede Admin = new(Guid.NewGuid(), Admin: true, Suporte: false);
    private static readonly QuemPede Suporte = new(Guid.NewGuid(), Admin: true, Suporte: true);

    [Fact]
    public void Dono_FazTudo()
    {
        foreach (var uso in Enum.GetValues<UsoDaFazenda>())
            Assert.Equal(DecisaoDeAcesso.Liberado, Decidir(Pessoa(Dono), uso, dados: true, dinheiro: true));
    }

    [Fact]
    public void FazendaDeOutro_Responde404_AteParaLer()
    {
        Assert.Equal(DecisaoDeAcesso.NaoEncontrada, Decidir(Pessoa(Estranho), UsoDaFazenda.Ler));
        Assert.Equal(DecisaoDeAcesso.NaoEncontrada, Decidir(Pessoa(Estranho), UsoDaFazenda.Gravar));
    }

    [Fact]
    public void Gerente_GravaEVeDinheiro_MasNaoAEquipe()
    {
        Assert.Equal(DecisaoDeAcesso.Liberado, Decidir(Pessoa(Gerente), UsoDaFazenda.Gravar, dados: true, dinheiro: true));
        Assert.Equal(DecisaoDeAcesso.NaoEncontrada, Decidir(Pessoa(Gerente), UsoDaFazenda.SoDono));
    }

    [Fact]
    public void Vaqueiro_GravaOGado_MasNaoAbreDinheiro()
    {
        Assert.Equal(DecisaoDeAcesso.Liberado, Decidir(Pessoa(Vaqueiro), UsoDaFazenda.Gravar, dados: true));
        Assert.Equal(DecisaoDeAcesso.NaoEncontrada, Decidir(Pessoa(Vaqueiro), UsoDaFazenda.Ler, dinheiro: true));
        Assert.True(RegrasDeAcesso.Na(Fazenda, Pessoa(Vaqueiro)).SemDinheiro);
    }

    [Fact]
    public void AdminComum_VeOsPastos_NaoVeDadosDoProdutor_ESoLe()
    {
        Assert.Equal(DecisaoDeAcesso.Liberado, Decidir(Admin, UsoDaFazenda.Ler));
        Assert.Equal(DecisaoDeAcesso.NaoEncontrada, Decidir(Admin, UsoDaFazenda.Ler, dados: true));
        Assert.Equal(DecisaoDeAcesso.SoLeitura, Decidir(Admin, UsoDaFazenda.Gravar));
        Assert.Equal(DecisaoDeAcesso.NaoEncontrada, Decidir(Admin, UsoDaFazenda.SoDono));
    }

    [Fact]
    public void Suporte_GravaEmNomeDoDono_EVaiParaATrilha()
    {
        var acesso = RegrasDeAcesso.Na(Fazenda, Suporte);
        Assert.True(acesso.EmNomeDoDono);
        Assert.Equal(DecisaoDeAcesso.Liberado, Decidir(Suporte, UsoDaFazenda.Gravar, dados: true, dinheiro: true));
        Assert.Equal(DecisaoDeAcesso.Liberado, Decidir(Suporte, UsoDaFazenda.SoDono));
    }

    [Fact]
    public void QuemEDaFazenda_NaoGravaEmNomeDeOutro()
    {
        Assert.False(RegrasDeAcesso.Na(Fazenda, Pessoa(Dono)).EmNomeDoDono);
        Assert.False(RegrasDeAcesso.Na(Fazenda, Pessoa(Gerente)).EmNomeDoDono);
    }

    [Fact]
    public void AdminNaEquipe_NaoPerdeODinheiro()
    {
        var adminVaqueiro = new QuemPede(Vaqueiro, Admin: true, Suporte: false);
        Assert.Equal(DecisaoDeAcesso.Liberado, Decidir(adminVaqueiro, UsoDaFazenda.Ler, dinheiro: true));
    }
}
