using System.Globalization;
using Rebrota.Core.Dominio;

namespace Rebrota.Core.Servicos;

/// <summary>Um ponto marcado no mapa (toque ou GPS do celular), em graus.</summary>
public readonly record struct PontoNoMapa(double Latitude, double Longitude);

/// <summary>
/// O cadastro da represa que o satélite não vê, já conferido: o tamanho de cheia em m², a profundidade em metros e onde ela
/// fica no mapa (nulo só quando a pessoa escolheu cadastrar sem marcar: aí a marca fica no meio do pasto).
/// </summary>
public sealed record RepresaNova(string Nome, Guid PastoId, decimal? CheiaM2, decimal? ProfundidadeM, int? NivelPct, PontoNoMapa? Ponto = null);

/// <summary>
/// Confere o cadastro da represa feito pelo produtor: nome, pasto onde fica, tamanho quando cheia (em tarefas, opcional),
/// profundidade no meio (opcional), como está a água hoje (opcional) e o ponto no mapa. Erros por campo. Se o ponto cai
/// dentro do pasto escolhido, quem confere é o banco (<c>RepositorioAgua.PastoDoPontoAsync</c>).
/// <para>
/// O ponto é obrigatório (decisão de produto: sem ele, a represa fica no meio do pasto, no lugar errado, sem a pessoa
/// saber). A saída consciente é <c>semPonto</c>: a pessoa viu o aviso e escolheu "Cadastrar sem marcar" (na roça sem
/// sinal o mapa não carrega, e o cadastro não pode travar).
/// </para>
/// </summary>
public static class CadastroDeRepresa
{
    /// <summary>De um décimo de tarefa (uns 400 m² de água) a mil tarefas.</summary>
    public const decimal TarefasMinimas = 0.1m;
    public const decimal TarefasMaximas = 1000m;
    public const decimal ProfundidadeMinimaM = 0.3m;
    public const decimal ProfundidadeMaximaM = 30m;

    /// <summary>Erro do ponto que não foi marcado (sem a escolha de cadastrar sem marcar).</summary>
    public const string SemPonto = "Marque no mapa onde a represa fica, ou escolha cadastrar sem marcar.";

    public static (RepresaNova? Represa, Dictionary<string, string> Erros) Conferir(string? nome, Guid? pastoId,
        IReadOnlyCollection<Guid> pastos, string? tamanhoTarefas, string? profundidade, int? nivelPct, bool nomeEmUso,
        string? latitude = null, string? longitude = null, bool semPonto = false)
    {
        var erros = new Dictionary<string, string>();
        var limpo = nome?.Trim() ?? "";
        if (limpo.Length < 2) erros["Nome"] = "Informe o nome da represa, como vocês chamam (ex.: Represa do Curral).";
        else if (limpo.Length > 60) erros["Nome"] = "Use um nome de até 60 letras.";
        else if (nomeEmUso) erros["Nome"] = $"Já existe uma área ou represa chamada \"{limpo}\" nesta fazenda. Use outro nome.";

        if (pastoId is not { } pasto || !pastos.Contains(pasto)) erros["Pasto"] = "Escolha o pasto onde a represa fica.";

        var (cheiaM2, erroTamanho) = LerTamanho(tamanhoTarefas);
        if (erroTamanho is not null) erros["Tamanho"] = erroTamanho;

        decimal? metros = null;
        if (!string.IsNullOrWhiteSpace(profundidade))
        {
            metros = Numeros.Ler(profundidade);
            if (metros is not { } m || m < ProfundidadeMinimaM || m > ProfundidadeMaximaM)
                erros["Profundidade"] = "Informe os metros no meio da represa cheia, de 0,3 a 30 (ex.: 2,5).";
            else metros = Math.Round(m, 1);
        }

        if (nivelPct is { } n && ServicoManutencao.Niveis.All(x => x.Pct != n)) erros["Nivel"] = "Escolha como está a água.";

        var (ponto, erroPonto) = LerPonto(latitude, longitude);
        if (erroPonto is not null) erros["Ponto"] = erroPonto;
        else if (ponto is null && !semPonto) erros["Ponto"] = SemPonto;

        return erros.Count > 0 ? (null, erros) : (new RepresaNova(limpo, pastoId!.Value, cheiaM2, metros, nivelPct, ponto), erros);
    }

    /// <summary>
    /// O ponto que o mapa pôs nos campos escondidos (com ponto decimal). Os dois vazios: sem ponto, que é válido. Um só,
    /// ou fora do mundo, é ponto que não chegou inteiro.
    /// </summary>
    public static (PontoNoMapa? Ponto, string? Erro) LerPonto(string? latitude, string? longitude)
    {
        if (string.IsNullOrWhiteSpace(latitude) && string.IsNullOrWhiteSpace(longitude)) return (null, null);
        static double? Ler(string? texto) =>
            double.TryParse(texto, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && double.IsFinite(v) ? v : null;
        return Ler(latitude) is { } lat && Ler(longitude) is { } lon && Math.Abs(lat) <= 90 && Math.Abs(lon) <= 180
            ? (new PontoNoMapa(lat, lon), null)
            : (null, "O ponto não ficou marcado direito. Toque no mapa de novo.");
    }

    /// <summary>O tamanho quando cheia, digitado em tarefas ("1,5"), em m². Vazio é válido (sem tamanho).</summary>
    public static (decimal? CheiaM2, string? Erro) LerTamanho(string? tarefasDigitadas)
    {
        if (Tarefas.Interpretar(tarefasDigitadas, out var tarefas) is not null)
            return (null, "Informe o tamanho em tarefas só com números, com até uma casa (ex.: 1,5).");
        if (tarefas is { } t && (t < TarefasMinimas || t > TarefasMaximas))
            return (null, "Informe entre 0,1 e 1.000 tarefas. Um chute serve.");
        return (tarefas is { } ok ? Math.Round(ok * Tarefas.MetrosQuadrados) : null, null);
    }
}
