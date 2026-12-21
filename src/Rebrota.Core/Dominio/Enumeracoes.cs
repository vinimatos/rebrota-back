namespace Rebrota.Core.Dominio;

/// <summary>Selo do cartão da área. O texto da tela é <see cref="Rotulos.Nome(Selo)"/>, em palavras de campo.</summary>
public enum Selo { Bom, Normal, Atencao, Critico, SemDados }

/// <summary>Onde a leitura mais recente cai em relação aos anos anteriores no mesmo mês.</summary>
public enum Situacao { MuitoAcima, Acima, Normal, Abaixo, MuitoAbaixo }

public enum TipoArea { Pasto, Caatinga, Piquete, Represa }

/// <summary>
/// Perfil do acesso. Técnico de campo e agente de crédito atendem muitas fazendas e não são donos de nenhuma: usam a
/// consulta por CAR (/consulta). <see cref="TecnicoCredito"/> é quem faz as duas coisas (acompanha a fazenda e analisa o
/// financiamento): no login recebe os dois papéis (<see cref="Rotulos.PapeisDoLogin"/>). Gravado em minúsculas
/// (<c>tecnico_credito</c>).
/// </summary>
public enum Perfil { Produtor, Admin, Tecnico, Credito, TecnicoCredito }

/// <summary>
/// Papel do login: o que o token leva (pelo nome, "Admin") e o que as rotas conferem. Os números são fixos e não mudam
/// de lugar. O 0 é <see cref="Nenhum"/> de propósito: é o valor padrão de qualquer enum em .NET, então um papel que
/// ficou sem valor cai em "sem acesso", nunca no de mais poder. <see cref="Nenhum"/> nunca vai para o token.
/// <see cref="Suporte"/> (o "super root") não é um perfil que se escolhe: vem só de <c>usuario.suporte</c>, que nenhuma
/// rota da API altera (só o banco, com o procedimento da migração 0118).
/// </summary>
public enum PapelNoSistema
{
    Nenhum = 0,
    Produtor = 1,
    Admin = 2,
    Tecnico = 3,
    Credito = 4,
    Suporte = 5,
}

public enum Indice { Ndvi, Ndti }

public enum StatusProcessamento { Pendente, Executando, Concluido, Erro }

public enum OrigemProcessamento { Agendado, Manual, Importacao, Divisao }

public enum RespostaRetorno { Bate, NaoBate, NaoSei }

/// <summary>Resultado de cada entrada, saída ou tentativa, para o histórico de acessos.</summary>
public enum ResultadoAcesso { Entrou, Saiu, SenhaIncorreta, LoginDesconhecido, UsuarioDesativado, Bloqueou, TentouBloqueado, CriouConta, AcessoEmAnalise, AcessoRecusado }

/// <summary>
/// Acesso por convite (usuario.acesso): a conta criada pelo próprio produtor espera em análise até a área técnica
/// aprovar ou recusar; as criadas pela área técnica ou pelo dono da fazenda já nascem aprovadas.
/// </summary>
public enum AcessoConta { Aprovado, EmAnalise, Recusado }

/// <summary>Situação do acesso de um usuário, como o painel de suporte mostra.</summary>
public enum SituacaoAcesso { Ativo, Bloqueado, AguardandoTrocaDeSenha, Desativado }

/// <summary>
/// Os enums vão para o banco em minúsculas, com sublinhado entre as palavras (<c>nao_bate</c>), que é
/// como o script Python também grava. A leitura aceita o mesmo formato.
/// </summary>
public static class ValoresBanco
{
    public static string Banco<T>(this T valor) where T : struct, Enum
    {
        var nome = valor.ToString();
        var texto = new System.Text.StringBuilder(nome.Length + 4);
        for (var i = 0; i < nome.Length; i++)
        {
            if (i > 0 && char.IsUpper(nome[i])) texto.Append('_');
            texto.Append(char.ToLowerInvariant(nome[i]));
        }
        return texto.ToString();
    }

    public static T DoBanco<T>(string valor) where T : struct, Enum =>
        Enum.Parse<T>(valor.Replace("_", "", StringComparison.Ordinal), ignoreCase: true);

    /// <summary>O valor gravado ("em_obra") de volta ao enum, só quando é exatamente um dos valores (número não vale).</summary>
    public static bool TentarDoBanco<T>(string? valor, out T resultado) where T : struct, Enum
    {
        resultado = default;
        if (string.IsNullOrEmpty(valor) || !valor.All(c => c is (>= 'a' and <= 'z') or '_')) return false;
        if (!Enum.TryParse(valor.Replace("_", "", StringComparison.Ordinal), ignoreCase: true, out T lido) || lido.Banco() != valor) return false;
        resultado = lido;
        return true;
    }
}

public static class Rotulos
{
    public static string Nome(this Selo selo) => selo switch
    {
        Selo.Bom => "Melhor que o normal",
        Selo.Normal => "Normal para a época",
        Selo.Atencao => "Mais seco que o normal",
        Selo.Critico => "Muito mais seco que o normal",
        _ => "Sem foto recente",
    };

    public static string Nome(this TipoArea tipo) => tipo switch
    {
        TipoArea.Pasto => "Pasto (área aberta)",
        TipoArea.Caatinga => "Caatinga",
        TipoArea.Piquete => "Piquete",
        _ => "Represa",
    };

    public static string Nome(this Perfil perfil) => perfil switch
    {
        Perfil.Admin => "Administrador",
        Perfil.Tecnico => "Técnico de campo",
        Perfil.Credito => "Agente de crédito",
        Perfil.TecnicoCredito => "Técnico de campo e agente de crédito",
        _ => "Produtor",
    };

    /// <summary>O perfil com o que ele faz, para escolher no cadastro de acesso (área técnica e suporte).</summary>
    public static string Descricao(this Perfil perfil) => perfil switch
    {
        Perfil.Admin => "Administrador (vê tudo)",
        Perfil.Tecnico => "Técnico de campo (consulta por CAR)",
        Perfil.Credito => "Agente de crédito (consulta por CAR)",
        Perfil.TecnicoCredito => "Técnico e agente de crédito",
        _ => "Produtor (vê só as próprias fazendas)",
    };

    /// <summary>
    /// Os papéis do login. O suporte é administrador e suporte, e só isso. Perfil desconhecido não recebe papel nenhum
    /// (fecha, não abre).
    /// </summary>
    public static IReadOnlyList<PapelNoSistema> PapeisDoLogin(this Perfil perfil, bool suporte) =>
        suporte
            ? [PapelNoSistema.Admin, PapelNoSistema.Suporte]
            : perfil switch
            {
                Perfil.Produtor => [PapelNoSistema.Produtor],
                Perfil.Admin => [PapelNoSistema.Admin],
                Perfil.Tecnico => [PapelNoSistema.Tecnico],
                Perfil.Credito => [PapelNoSistema.Credito],
                Perfil.TecnicoCredito => [PapelNoSistema.Tecnico, PapelNoSistema.Credito],
                _ => [],
            };

    /// <summary>Usa a consulta por CAR como profissional (não é produtor nem administrador).</summary>
    public static bool Profissional(this Perfil perfil) => perfil is Perfil.Tecnico or Perfil.Credito or Perfil.TecnicoCredito;

    /// <summary>Pode pedir para ver os dados da fazenda (agente de crédito, sozinho ou junto com técnico).</summary>
    public static bool AgenteDeCredito(this Perfil perfil) => perfil.PapeisDoLogin(suporte: false).Contains(PapelNoSistema.Credito);

    public static string Nome(this StatusProcessamento status) => status switch
    {
        StatusProcessamento.Pendente => "Na fila",
        StatusProcessamento.Executando => "Executando",
        StatusProcessamento.Concluido => "Concluído",
        _ => "Erro",
    };

    public static string Nome(this ResultadoAcesso resultado) => resultado switch
    {
        ResultadoAcesso.Entrou => "Entrou",
        ResultadoAcesso.Saiu => "Saiu",
        ResultadoAcesso.SenhaIncorreta => "Senha incorreta",
        ResultadoAcesso.LoginDesconhecido => "Login que não existe",
        ResultadoAcesso.UsuarioDesativado => "Acesso desativado",
        ResultadoAcesso.Bloqueou => "Errou a senha e foi bloqueado",
        ResultadoAcesso.CriouConta => "Criou a conta pela tela de entrar",
        _ => "Tentou entrar bloqueado",
    };

    public static string Nome(this SituacaoAcesso situacao) => situacao switch
    {
        SituacaoAcesso.Ativo => "Ativo",
        SituacaoAcesso.Bloqueado => "Bloqueado",
        SituacaoAcesso.AguardandoTrocaDeSenha => "Senha temporária",
        _ => "Desativado",
    };

    public static string Nome(this RespostaRetorno resposta) => resposta switch
    {
        RespostaRetorno.Bate => "Sim, bate",
        RespostaRetorno.NaoBate => "Não bate",
        _ => "Não sei",
    };
}

public static class RotulosOrigem
{
    public static string Nome(this OrigemDado origem) => origem switch
    {
        OrigemDado.Satelite => "Foto do satélite",
        OrigemDado.Estimativa => "Estimativa",
        OrigemDado.Previsao => "Previsão",
        OrigemDado.Modelo => "Previsão do modelo",
        _ => "Informado por você",
    };
}
