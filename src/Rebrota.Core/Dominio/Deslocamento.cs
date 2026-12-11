namespace Rebrota.Core.Dominio;

/// <summary>Como foi a viagem até a fazenda. Veículo particular (carro, moto) não se cadastra; o da fazenda, sim.</summary>
public enum MeioDaViagem { Carro, Moto, VeiculoFazenda, Outro }

public enum Combustivel { Gasolina, Etanol, Diesel, Outro }

/// <summary>Os veículos e as máquinas da fazenda.</summary>
public enum TipoEquipamento { Trator, Caminhonete, Moto, Caminhao, Forrageira, Outro }

/// <summary>Um veículo ou máquina da fazenda. Não se apaga: sai da lista (<see cref="Ativo"/> falso).</summary>
public sealed record Equipamento(long Id, string Nome, TipoEquipamento Tipo, Combustivel? Combustivel, decimal? ConsumoKmL, bool Ativo);

/// <summary>Um caminho salvo: de onde sai e os km de ida até a fazenda. Não se apaga: sai da lista.</summary>
public sealed record Trajeto(long Id, string Origem, string? MunicipioCodigo, decimal KmIda, bool Ativo);

/// <summary>Um município (a sede), para escolher de onde sai o caminho.</summary>
public sealed record Municipio(string Codigo, string Nome, string Uf);

/// <summary>
/// Os dados de uma ida à fazenda como foram usados na viagem (a "foto"): mudar depois o caminho ou o equipamento não muda
/// a viagem lançada. Tudo é opcional; <see cref="CustoCalculado"/> é a conta que o sistema fez, quando houve, e
/// <see cref="ValorDeclarado"/> diz que o valor lançado foi o que o produtor informou (recibo, "botei 200 de combustível").
/// </summary>
public sealed record Viagem(
    MeioDaViagem? Meio = null,
    long? EquipamentoId = null,
    string? EquipamentoNome = null,
    long? TrajetoId = null,
    string? Origem = null,
    decimal? Km = null,
    bool SoIda = false,
    decimal? ConsumoKmL = null,
    Combustivel? Combustivel = null,
    decimal? PrecoLitro = null,
    decimal? DesgasteKm = null,
    decimal? Pedagio = null,
    decimal? Alimentacao = null,
    decimal? CustoCalculado = null,
    bool ValorDeclarado = false);

public static class RotulosDeslocamento
{
    public static string Nome(this MeioDaViagem meio) => meio switch
    {
        MeioDaViagem.Carro => "Carro",
        MeioDaViagem.Moto => "Moto",
        MeioDaViagem.VeiculoFazenda => "Veículo da fazenda",
        _ => "Outro",
    };

    public static string Nome(this Combustivel combustivel) => combustivel switch
    {
        Combustivel.Gasolina => "Gasolina",
        Combustivel.Etanol => "Etanol",
        Combustivel.Diesel => "Diesel",
        _ => "Outro",
    };

    public static string Nome(this TipoEquipamento tipo) => tipo switch
    {
        TipoEquipamento.Trator => "Trator",
        TipoEquipamento.Caminhonete => "Caminhonete",
        TipoEquipamento.Moto => "Moto",
        TipoEquipamento.Caminhao => "Caminhão",
        TipoEquipamento.Forrageira => "Forrageira",
        _ => "Outro",
    };
}
