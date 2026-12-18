using Rebrota.Api.Application.Dto;
using Rebrota.Api.Infrastructure;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Api.Application.Servicos;

/// <summary>
/// Onde a pessoa está para convidar: a regra (com o padrão do perfil), as fazendas de que é dona, quantos convites
/// ocupam vaga e quantos saíram nas últimas 24 horas, o limite que vale e o que a impede de mandar um agora.
/// </summary>
public sealed record AvaliacaoDeConvites(RegraDaPessoa Regra, IReadOnlyList<FazendaDoConvite> Fazendas, ContagemDeConvites Contagem, int? Limite,
    RecusaNovoConvite? Bloqueio)
{
    /// <summary>Tem direito a convidar (o limite e o freio do dia podem segurar, mas a tela aparece).</summary>
    public bool Convida => Bloqueio is not (RecusaNovoConvite.NaoConvida or RecusaNovoConvite.SemFazenda);

    /// <summary>O produtor escolhe uma das fazendas dele; o administrador e o suporte podem convidar em nome próprio.</summary>
    public bool FazendaObrigatoria => !Regra.Suporte && Regra.Perfil == Perfil.Produtor;
}

/// <summary>
/// As regras de "Convidar fazendeiros" que a tela e as ações dividem: quem convida (o suporte, sem limite; o
/// administrador; o produtor dono de fazenda), as frases das recusas e o convite como a lista mostra.
/// </summary>
public sealed class ConvitesDaPessoa(RepositorioConvites convites, Relogio relogio, Frases frases)
{
    public const int NaLista = 100;

    private FrasesConvites Textos => frases.Convites;

    public async Task<AvaliacaoDeConvites?> AvaliarAsync(Guid usuarioId, CancellationToken cancelamento)
    {
        if (await convites.RegraAsync(usuarioId, cancelamento) is not { } regra) return null;
        var fazendas = await convites.FazendasDoDonoAsync(usuarioId, cancelamento);
        var contagem = await convites.ContarAsync(usuarioId, relogio.Agora, cancelamento);
        var limite = regra.Efetivo;
        RecusaNovoConvite? bloqueio =
            !regra.Suporte && LimiteDeConvites.PerfilDoPadrao(regra.Perfil) is null ? RecusaNovoConvite.NaoConvida
            : !regra.Suporte && regra.Perfil == Perfil.Produtor && fazendas.Count == 0 ? RecusaNovoConvite.SemFazenda
            : limite is { } l && contagem.Ocupados >= l ? RecusaNovoConvite.LimiteAtingido
            : contagem.Hoje >= LimiteDeConvites.PorDia ? RecusaNovoConvite.MuitosHoje
            : null;
        return new AvaliacaoDeConvites(regra, fazendas, contagem, limite, bloqueio);
    }

    /// <summary>A frase de por que não vai (o limite entra na frase; limite zero tem a sua).</summary>
    public string Recusa(RecusaNovoConvite recusa, int? limite) => recusa switch
    {
        RecusaNovoConvite.NaoConvida => Textos.NaoConvida,
        RecusaNovoConvite.SemFazenda => Textos.SemFazenda,
        RecusaNovoConvite.LimiteAtingido when limite is 0 or null => Textos.LimiteZero,
        RecusaNovoConvite.LimiteAtingido => Frases.Preencher(Textos.LimiteAtingido, ("limite", limite!.Value)),
        RecusaNovoConvite.MuitosHoje => Frases.Preencher(Textos.MuitosHoje, ("n", LimiteDeConvites.PorDia)),
        RecusaNovoConvite.EmailComConta => Textos.EmailComConta,
        RecusaNovoConvite.EmailJaConvidadoPorVoce => Textos.EmailJaConvidadoPorVoce,
        _ => Textos.EmailJaConvidado,
    };

    /// <summary>"18 de dezembro" (com o ano só quando não é o deste ano), no fuso da fazenda.</summary>
    public string Dia(DateTimeOffset instante) =>
        Datas.PorExtenso(DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(instante, relogio.Fuso).DateTime), relogio.Hoje);

    public ConviteDaPessoaDto Dto(ConviteDaPessoa c)
    {
        var situacao = c.Situacao(relogio.Agora);
        var (nome, linha) = situacao switch
        {
            SituacaoConvite.Valendo => (Textos.SituacaoValendo, Frases.Preencher(c.EmailEnviadoEm is null ? Textos.LinhaValendoSemEmail : Textos.LinhaValendo,
                ("data", Dia(c.CriadoEm)), ("validade", Dia(c.ExpiraEm)))),
            SituacaoConvite.Usado => (Textos.SituacaoUsado, Frases.Preencher(Textos.LinhaUsado, ("nome", c.EntrouNome ?? c.Email), ("data", Dia(c.EntrouEm ?? c.CriadoEm)))),
            SituacaoConvite.Vencido => (Textos.SituacaoVencido, Frases.Preencher(Textos.LinhaVencido, ("data", Dia(c.ExpiraEm)))),
            _ => (Textos.SituacaoRevogado, Frases.Preencher(Textos.LinhaRevogado, ("data", Dia(c.RevogadoEm ?? c.CriadoEm)))),
        };
        return new ConviteDaPessoaDto(c.Id, c.Email, c.Para, c.FazendaNome, situacao, nome, linha, LimiteDeConvites.PodeReenviar(situacao),
            situacao == SituacaoConvite.Valendo);
    }
}
