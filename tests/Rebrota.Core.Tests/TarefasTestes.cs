using Rebrota.Core.Dominio;

namespace Rebrota.Core.Tests;

/// <summary>Área em tarefas: a da planta quando informada; senão, a calculada arredondada.</summary>
public class TarefasTestes
{
    [Theory]
    [InlineData(329.8, 329.5, "329,5 tarefas")]
    [InlineData(291.2, 291.0, "291 tarefas")]
    [InlineData(291.2, null, "291 tarefas")]
    [InlineData(38.5, 38.5, "38,5 tarefas")]
    [InlineData(38.5, null, "39 tarefas")]
    [InlineData(1.2, null, "1 tarefa")]
    [InlineData(1234.4, null, "1.234 tarefas")]
    public void NaTela_PlantaOuCalculadaArredondada(double calculada, double? informada, string esperado)
    {
        var valor = Tarefas.NaTela((decimal)calculada, (decimal?)informada);

        Assert.Equal(esperado, Tarefas.Formatar(valor));
    }

    [Fact]
    public void SemDesenhoNemPlanta_Traco() => Assert.Equal("—", Tarefas.Formatar(Tarefas.NaTela(null, null)));

    [Theory]
    [InlineData("329,5", 329.5)]
    [InlineData("329.5", 329.5)]
    [InlineData(" 291 ", 291.0)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void Interpretar_Aceita(string? texto, double? esperado)
    {
        var erro = Tarefas.Interpretar(texto, out var valor);

        Assert.Null(erro);
        Assert.Equal((decimal?)esperado, valor);
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("0")]
    [InlineData("-3")]
    [InlineData("38,55")]
    [InlineData("1.2.3")]
    public void Interpretar_Recusa(string texto)
    {
        Assert.NotNull(Tarefas.Interpretar(texto, out var valor));
        Assert.Null(valor);
    }
}
