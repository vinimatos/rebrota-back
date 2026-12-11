using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Tests;

/// <summary>Animal individual: cadastro, pesagem com método, idade por extenso e a média do dia (sem a estimativa a olho).</summary>
public sealed class AnimaisTestes
{
    private static readonly DateOnly Hoje = new(2026, 11, 20);

    [Fact]
    public void Validar_CadastroEPesagem()
    {
        Assert.Empty(ServicoAnimais.ValidarAnimal("0412", null, null, Hoje));
        Assert.Equal(["Brinco", "Nascimento"], ServicoAnimais.ValidarAnimal(" ", null, Hoje.AddDays(1), Hoje).Keys.Order());
        Assert.Contains("Nascimento", ServicoAnimais.ValidarAnimal("1", null, Hoje.AddYears(-31), Hoje).Keys);
        Assert.Empty(ServicoAnimais.ValidarPesagem(380.5m, Hoje, MetodoPesagem.Fita, Hoje));
        Assert.Equal(["Data", "Metodo", "Peso"], ServicoAnimais.ValidarPesagem(null, null, null, Hoje).Keys.Order());
        Assert.Contains("Peso", ServicoAnimais.ValidarPesagem(380.55m, Hoje, MetodoPesagem.Balanca, Hoje).Keys);
    }

    [Fact]
    public void Idade_PorExtenso()
    {
        Assert.Equal("2 anos e 3 meses", ServicoAnimais.Idade(new DateOnly(2024, 8, 10), Hoje));
        Assert.Equal("1 ano", ServicoAnimais.Idade(new DateOnly(2025, 11, 20), Hoje));
        Assert.Equal("8 meses", ServicoAnimais.Idade(new DateOnly(2026, 3, 1), Hoje));
        Assert.Equal("1 mês", ServicoAnimais.Idade(new DateOnly(2026, 10, 20), Hoje));
        Assert.Equal("20 dias", ServicoAnimais.Idade(new DateOnly(2026, 10, 31), Hoje));
    }

    [Fact]
    public void MediaDoDia_SoBalancaEFita_ESemACorrigida()
    {
        var (a, b, c) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        List<PesagemAnimal> p = [
            new(1, a, Hoje, 400, MetodoPesagem.Balanca, null, Corrigida: true),
            new(2, a, Hoje, 380, MetodoPesagem.Balanca, 1, false),
            new(3, b, Hoje, 360, MetodoPesagem.Fita, null, false),
            new(4, c, Hoje, 500, MetodoPesagem.Estimado, null, false),
            new(5, c, Hoje.AddDays(-1), 300, MetodoPesagem.Balanca, null, false),
        ];
        Assert.Equal((370m, 2), ServicoAnimais.MediaDoDia(p, Hoje));
        Assert.Null(ServicoAnimais.MediaDoDia(p, Hoje.AddDays(-2)));
        Assert.Equal([4L, 3, 2, 5], ServicoAnimais.Validas(p).Select(x => x.Id));
    }
}
