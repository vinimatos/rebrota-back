using Dapper;
using Npgsql;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;

namespace Rebrota.Core.Tests;

/// <summary>Lista "Já tenho" do crédito rural no banco: marca, troca, desfaz e o banco recusa chave e situação erradas.</summary>
public sealed class CreditoNoBancoTestes(BancoDeTeste banco) : IClassFixture<BancoDeTeste>
{
    private RepositorioCredito Repositorio => new(banco.Fabrica);

    private async Task<(Guid Usuario, Guid Fazenda)> CriarAsync()
    {
        await using var conexao = await banco.Fabrica.AbrirAsync();
        var usuario = await conexao.ExecuteScalarAsync<Guid>(
            "INSERT INTO usuario (nome, login, senha_hash, perfil) VALUES ('Cássio', @login, 'x', 'produtor') RETURNING id",
            new { login = Guid.NewGuid().ToString("N") });
        var fazenda = await conexao.ExecuteScalarAsync<Guid>(
            "INSERT INTO fazenda (nome, municipio, uf, usuario_id) VALUES ('Boa Vista', 'Campo Formoso', 'BA', @usuario) RETURNING id", new { usuario });
        return (usuario, fazenda);
    }

    [FatoComBanco]
    public async Task MarcaTrocaEDesfaz()
    {
        var (usuario, fazenda) = await CriarAsync();
        var hoje = new DateOnly(2026, 11, 22);
        await Repositorio.MarcarAsync(fazenda, "car", SituacaoDocumento.Tenho, hoje.AddDays(-10), usuario);
        await Repositorio.MarcarAsync(fazenda, "conjuge", SituacaoDocumento.NaoPreciso, hoje, usuario);
        // Marcar de novo atualiza o dia (conferiu a validade)
        await Repositorio.MarcarAsync(fazenda, "car", SituacaoDocumento.Tenho, hoje, usuario);

        var marcas = await Repositorio.MarcasAsync(fazenda);
        Assert.Equal(2, marcas.Count);
        Assert.Equal(new MarcaDocumento(SituacaoDocumento.Tenho, hoje), marcas["car"]);
        Assert.Equal(SituacaoDocumento.NaoPreciso, marcas["conjuge"].Situacao);

        await Repositorio.MarcarAsync(fazenda, "conjuge", SituacaoDocumento.Tenho, hoje, usuario);
        Assert.Equal(SituacaoDocumento.Tenho, (await Repositorio.MarcasAsync(fazenda))["conjuge"].Situacao);

        await Repositorio.DesmarcarAsync(fazenda, "car");
        Assert.False((await Repositorio.MarcasAsync(fazenda)).ContainsKey("car"));
    }

    [FatoComBanco]
    public async Task BancoRecusaChaveESituacaoErradas()
    {
        var (usuario, fazenda) = await CriarAsync();
        await using var conexao = await banco.Fabrica.AbrirAsync();
        await Assert.ThrowsAsync<PostgresException>(() => conexao.ExecuteAsync(
            "INSERT INTO credito_documento (fazenda_id, documento, situacao, marcado_em, usuario_id) VALUES (@fazenda, 'Car; drop', 'tenho', current_date, @usuario)",
            new { fazenda, usuario }));
        await Assert.ThrowsAsync<PostgresException>(() => conexao.ExecuteAsync(
            "INSERT INTO credito_documento (fazenda_id, documento, situacao, marcado_em, usuario_id) VALUES (@fazenda, 'car', 'talvez', current_date, @usuario)",
            new { fazenda, usuario }));
    }
}
