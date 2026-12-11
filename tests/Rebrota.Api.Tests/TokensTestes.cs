using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Rebrota.Api.Infrastructure.Seguranca;
using Rebrota.Core.Dominio;

namespace Rebrota.Api.Tests;

public class TokensTestes
{
    private static readonly ConfiguracaoTokens Config = new() { Chave = new string('k', 40), MinutosAcesso = 30, DiasRenovacao = 60 };

    [Fact]
    public void Papeis_ComoNoPrototipo()
    {
        Assert.Equal(["Produtor"], ServicoTokens.Papeis(new Usuario { Perfil = Perfil.Produtor }));
        Assert.Equal(["Tecnico", "Credito"], ServicoTokens.Papeis(new Usuario { Perfil = Perfil.TecnicoCredito }));
        // O suporte é administrador e suporte, e só isso
        Assert.Equal(["Admin", "Suporte"], ServicoTokens.Papeis(new Usuario { Perfil = Perfil.Produtor, Suporte = true }));
    }

    [Fact]
    public void TokenDeAcesso_LevaOCarimbo_OsPapeis_EVenceEm30Minutos()
    {
        var agora = new DateTimeOffset(2026, 12, 11, 12, 0, 0, TimeSpan.Zero);
        var servico = new ServicoTokens(Options.Create(Config), new TempoFixo(agora));
        var usuario = new Usuario { Id = Guid.NewGuid(), Nome = "Maria", Login = "71999990000", Perfil = Perfil.Produtor, Carimbo = Guid.NewGuid(), TrocarSenha = true };

        var token = servico.EmitirAcesso(usuario);
        var lido = new JsonWebTokenHandler().ReadJsonWebToken(token.Token);

        Assert.Equal(agora.AddMinutes(30), token.ExpiraEm);
        Assert.Equal(usuario.Id.ToString(), lido.Subject);
        Assert.Equal(usuario.Carimbo.ToString(), lido.GetClaim(Reivindicacoes.Carimbo).Value);
        Assert.Equal("sim", lido.GetClaim(Reivindicacoes.TrocarSenha).Value);
        Assert.Equal("Produtor", lido.GetClaim("role").Value);
    }

    [Fact]
    public void TokenDeRenovacao_Aleatorio_EOBancoGuardaSoOHash()
    {
        var servico = new ServicoTokens(Options.Create(Config), TimeProvider.System);
        var a = servico.EmitirRenovacao();
        var b = servico.EmitirRenovacao();
        Assert.NotEqual(a.Token, b.Token);
        Assert.Equal(32, a.Hash.Length);
        Assert.Equal(a.Hash, ServicoTokens.Hash(a.Token));
    }

    private sealed class TempoFixo(DateTimeOffset agora) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => agora;
    }
}
