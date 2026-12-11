using System.Security.Cryptography;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;

namespace Rebrota.Core.Tests;

/// <summary>
/// Sessão da API (migration 0096): o token de renovação vale uma vez (rotação), o reuso encerra a família, a saída
/// encerra a família, e a troca do carimbo do usuário (senha trocada, sessões encerradas) também encerra.
/// </summary>
public sealed class SessoesApiNoBancoTestes(BancoDeTeste banco) : IClassFixture<BancoDeTeste>
{
    private static readonly DateTimeOffset Agora = new(2026, 12, 11, 12, 0, 0, TimeSpan.Zero);

    private static byte[] Hash() => SHA256.HashData(RandomNumberGenerator.GetBytes(32));

    private async Task<(Guid Id, Guid Carimbo)> UsuarioAsync()
    {
        var usuarios = new RepositorioUsuarios(banco.Fabrica);
        var login = $"7199{Random.Shared.Next(1000000, 9999999)}";
        var id = (await usuarios.CriarAsync("Produtor de teste", login, Perfil.Produtor, "x", trocarSenha: false))!.Value;
        return (id, (await usuarios.ObterAsync(id))!.Carimbo);
    }

    [FatoComBanco]
    public async Task Renovar_TrocaOToken_EOAntigoNaoValeMais()
    {
        var sessoes = new RepositorioSessoesApi(banco.Fabrica);
        var (id, carimbo) = await UsuarioAsync();
        var primeiro = Hash();
        await sessoes.CriarAsync(id, carimbo, primeiro, Agora, Agora.AddDays(60), "10.0.0.1", "teste");

        var segundo = Hash();
        var renovada = await sessoes.RenovarAsync(primeiro, segundo, Agora.AddMinutes(30), Agora.AddDays(60), null, null);
        Assert.Equal(new RenovacaoDaSessao(DesfechoRenovacao.Renovada, id), renovada);
        Assert.Equal(1, await sessoes.AbertasAsync(id, Agora));

        // O primeiro voltou: alguém o copiou. A família inteira termina, inclusive o segundo
        var reuso = await sessoes.RenovarAsync(primeiro, Hash(), Agora.AddMinutes(31), Agora.AddDays(60), null, null);
        Assert.Equal(DesfechoRenovacao.Reusada, reuso.Desfecho);
        Assert.Equal(id, reuso.UsuarioId);
        Assert.Equal(0, await sessoes.AbertasAsync(id, Agora));
        Assert.Equal(DesfechoRenovacao.Encerrada, (await sessoes.RenovarAsync(segundo, Hash(), Agora, Agora.AddDays(60), null, null)).Desfecho);
    }

    [FatoComBanco]
    public async Task Sair_EncerraAFamilia_ENaoMexeNoOutroAparelho()
    {
        var sessoes = new RepositorioSessoesApi(banco.Fabrica);
        var (id, carimbo) = await UsuarioAsync();
        var celular = Hash();
        var computador = Hash();
        await sessoes.CriarAsync(id, carimbo, celular, Agora, Agora.AddDays(60), null, "celular");
        await sessoes.CriarAsync(id, carimbo, computador, Agora, Agora.AddDays(60), null, "computador");

        Assert.True(await sessoes.EncerrarAsync(celular, Agora));
        Assert.Equal(DesfechoRenovacao.Encerrada, (await sessoes.RenovarAsync(celular, Hash(), Agora, Agora.AddDays(60), null, null)).Desfecho);
        Assert.Equal(DesfechoRenovacao.Renovada, (await sessoes.RenovarAsync(computador, Hash(), Agora, Agora.AddDays(60), null, null)).Desfecho);
        Assert.False(await sessoes.EncerrarAsync(Hash(), Agora));
    }

    [FatoComBanco]
    public async Task CarimboTrocado_Vencida_EDesconhecida_NaoRenovam()
    {
        var sessoes = new RepositorioSessoesApi(banco.Fabrica);
        var usuarios = new RepositorioUsuarios(banco.Fabrica);
        var (id, carimbo) = await UsuarioAsync();
        var token = Hash();
        var vencido = Hash();
        await sessoes.CriarAsync(id, carimbo, token, Agora, Agora.AddDays(60), null, null);
        await sessoes.CriarAsync(id, carimbo, vencido, Agora, Agora.AddDays(1), null, null);

        Assert.Equal(DesfechoRenovacao.Vencida, (await sessoes.RenovarAsync(vencido, Hash(), Agora.AddDays(2), Agora.AddDays(60), null, null)).Desfecho);
        Assert.Equal(DesfechoRenovacao.Desconhecida, (await sessoes.RenovarAsync(Hash(), Hash(), Agora, Agora.AddDays(60), null, null)).Desfecho);

        // "Encerrar as sessões" (ou senha trocada) troca o carimbo
        await usuarios.EncerrarSessoesAsync(id);
        Assert.Equal(DesfechoRenovacao.CarimboTrocado, (await sessoes.RenovarAsync(token, Hash(), Agora, Agora.AddDays(60), null, null)).Desfecho);
        Assert.Equal(0, await sessoes.AbertasAsync(id, Agora));
    }
}
