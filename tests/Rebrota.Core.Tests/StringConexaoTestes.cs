using Npgsql;
using Rebrota.Core.Dados;

namespace Rebrota.Core.Tests;

public class StringConexaoTestes
{
    [Fact]
    public void UrlDoNeon_ViraConexaoDoNpgsql()
    {
        var conexao = new NpgsqlConnectionStringBuilder(StringConexao.Normalizar(
            " \"postgresql://pasto:s3nh%40@ep-cool-123-pooler.sa-east-1.aws.neon.tech/neondb?sslmode=require&channel_binding=require\" "));

        Assert.Equal("ep-cool-123-pooler.sa-east-1.aws.neon.tech", conexao.Host);
        Assert.Equal(5432, conexao.Port);
        Assert.Equal("neondb", conexao.Database);
        Assert.Equal("pasto", conexao.Username);
        Assert.Equal("s3nh@", conexao.Password);
        Assert.Equal(SslMode.Require, conexao.SslMode);
        Assert.Equal(ChannelBinding.Require, conexao.ChannelBinding);
        Assert.Equal(30, conexao.Timeout);
    }

    [Fact]
    public void FormatoDoNpgsql_FicaComoEsta()
    {
        const string valor = "Host=localhost;Database=pasto_satelite;Username=pasto;Password=x";

        Assert.Equal(valor, StringConexao.Normalizar(valor));
    }
}
