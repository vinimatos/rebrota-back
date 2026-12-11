using Rebrota.Core.Dominio;

namespace Rebrota.Core.Servicos;

/// <summary>
/// As contas do curral (puras): quantas cabeças cabem e o que limita, como fica com o gado que está dentro e a água do
/// dia e da reserva. Os números vêm dos parâmetros do confinamento (os da fazenda, se ela mudou). Também confere o
/// cadastro feito pelo produtor, com erro por campo.
/// </summary>
public static class ServicoCurral
{
    public const decimal MedidaMinimaM = 2m;
    public const decimal MedidaMaximaM = 1000m;
    public const decimal CochoMinimoM = 0.5m;
    public const decimal CochoMaximoM = 2000m;
    public const decimal SombraMinimaM = 0.5m;
    public const decimal SombraMaximaM = 1000m;

    /// <summary>
    /// Quantas cabeças cabem: o menor entre área, cocho e sombra (os informados). Empate fica com a área, depois o cocho:
    /// é o que o produtor mede primeiro. O máximo (acima dele o app não põe gado) nunca fica abaixo do recomendado.
    /// </summary>
    public static CapacidadeDoCurral Capacidade(decimal areaM2, decimal? cochoM, bool cochoDoisLados, decimal? sombraM2, ParametrosConfinamento p)
    {
        var pelaArea = Cabem(areaM2, p.AreaM2PorCabeca);
        int? peloCocho = cochoM is { } c ? Cabem(c * 100 * (cochoDoisLados ? 2 : 1), p.CochoCmPorCabeca) : null;
        int? pelaSombra = sombraM2 is { } s ? Cabem(s, p.SombraM2PorCabeca) : null;

        var (cabecas, limite) = (pelaArea, LimiteDoCurral.Area);
        if (peloCocho is { } nc && nc < cabecas) (cabecas, limite) = (nc, LimiteDoCurral.Cocho);
        if (pelaSombra is { } ns && ns < cabecas) (cabecas, limite) = (ns, LimiteDoCurral.Sombra);

        var maximo = Math.Max(Cabem(areaM2, p.AreaM2MinimaPorCabeca), cabecas);
        return new CapacidadeDoCurral(cabecas, limite, pelaArea, peloCocho, pelaSombra, maximo);
    }

    public static CapacidadeDoCurral Capacidade(Curral curral, ParametrosConfinamento p) =>
        Capacidade(curral.AreaM2, curral.CochoM, curral.CochoDoisLados, curral.SombraM2, p);

    /// <summary>Como fica o curral com <paramref name="cabecas"/>: vazio, cabe, acima do recomendado ou acima do máximo.</summary>
    public static LotacaoDoCurral Lotacao(CapacidadeDoCurral capacidade, int cabecas) => cabecas switch
    {
        <= 0 => LotacaoDoCurral.Vazio,
        _ when cabecas <= capacidade.Cabecas => LotacaoDoCurral.Cabe,
        _ when cabecas <= capacidade.Maximo => LotacaoDoCurral.AcimaDoRecomendado,
        _ => LotacaoDoCurral.AcimaDoMaximo,
    };

    /// <summary>
    /// A água para <paramref name="cabecas"/>: o consumo do dia e a reserva pedida. Cisterna e caixa d'água com o tamanho
    /// informado dizem para quantos dias guardam (e se não chegam à reserva); poço e água encanada não acabam; a represa
    /// quem acompanha é o satélite. Sem fonte escolhida, o curral fica com o aviso.
    /// </summary>
    public static AguaDoCurral Agua(int cabecas, FonteDoCurral? fonte, ParametrosConfinamento p)
    {
        var porDia = Math.Max(cabecas, 0) * p.AguaLitrosCabecaDia;
        var reserva = porDia * p.AguaDiasReserva;
        decimal? dias = fonte is { Guarda: true, CapacidadeLitros: { } litros } && porDia > 0 ? Math.Round(litros / porDia, 1) : null;
        return new AguaDoCurral(porDia, reserva, dias, dias is { } d && d < p.AguaDiasReserva, fonte is null);
    }

    /// <summary>
    /// Onde e quanto bebe o lote, para a conta da água: o lote no curral bebe na fonte do curral (sem fonte marcada no
    /// curral, continua na do lote) e os litros por cabeça do confinamento (<c>agua_litros_cabeca_dia</c>); fora do
    /// curral, nada muda.
    /// </summary>
    public static (LoteBebendo Lote, Guid? RepresaId, long? EstruturaId) BebeNoCurral(LoteBebendo lote, Guid? represaId, long? estruturaId,
        IReadOnlyList<Curral> currais, ParametrosConfinamento p)
    {
        if (currais.FirstOrDefault(c => c.Lotes.Any(l => l.LoteId == lote.Id)) is not { } curral) return (lote, represaId, estruturaId);
        var noCurral = lote with { LitrosCabecaDia = p.AguaLitrosCabecaDia };
        return curral.Fonte is { } fonte ? (noCurral, fonte.RepresaId, fonte.EstruturaId) : (noCurral, represaId, estruturaId);
    }

    /// <summary>"12 cabeças" (ou "1 cabeça").</summary>
    public static string Cabecas(int n, FrasesConfinamento t) =>
        Frases.Preencher(n == 1 ? t.Cabeca : t.Cabecas, ("n", Numeros.Inteiro(n)));

    /// <summary>
    /// O retrato do curral para a tela do produtor: quantas cabeças cabem e por quê, o gado dentro, o cocho, a sombra e a
    /// água (do gado dentro; vazio, a do curral cheio).
    /// </summary>
    public static CurralNaTela Descrever(Curral curral, ParametrosConfinamento p, FrasesConfinamento t, DateOnly hoje)
    {
        var capacidade = Capacidade(curral, p);
        var cabecas = curral.Cabecas;
        var lotacao = Lotacao(capacidade, cabecas);
        var agua = Agua(cabecas > 0 ? cabecas : capacidade.Cabecas, curral.Fonte, p);
        string M(decimal metros) => Numeros.UmaCasa(metros);

        var (selo, seloTexto) = lotacao switch
        {
            LotacaoDoCurral.Vazio => (Selo.Normal, t.SeloVazio),
            LotacaoDoCurral.Cabe => (Selo.Bom, t.SeloCabe),
            LotacaoDoCurral.AcimaDoRecomendado => (Selo.Atencao, t.SeloApertado),
            _ => (Selo.Critico, t.SeloDemais),
        };
        var cabem = capacidade.Cabecas > 0 ? Frases.Preencher(t.Cabem, ("cabecas", Cabecas(capacidade.Cabecas, t))) : t.CabemNenhuma;
        var limite = capacidade.Limite switch
        {
            LimiteDoCurral.Cocho => Frases.Preencher(t.LimiteCocho, ("cm", Numeros.UmaCasa(p.CochoCmPorCabeca))),
            LimiteDoCurral.Sombra => Frases.Preencher(t.LimiteSombra, ("m2", Numeros.UmaCasa(p.SombraM2PorCabeca))),
            _ => Frases.Preencher(t.LimiteArea, ("m2", Numeros.UmaCasa(p.AreaM2PorCabeca))),
        };
        var maximo = capacidade.Maximo > capacidade.Cabecas ? Frases.Preencher(t.Maximo, ("maximo", Cabecas(capacidade.Maximo, t))) : null;
        var dentro = curral.Lotes.Count == 0 ? t.SemGado
            : Frases.Preencher(t.Dentro, ("lotes", string.Join("; ", curral.Lotes.Select(l =>
                Frases.Preencher(t.LoteDentro, ("nome", l.Nome), ("cabecas", Cabecas(l.Quantidade, t)), ("data", Datas.PorExtenso(l.Desde, hoje)))))));
        var avisoLotacao = lotacao switch
        {
            LotacaoDoCurral.AcimaDoRecomendado => Frases.Preencher(t.Apertado, ("cabecas", Cabecas(cabecas, t)), ("recomendado", Numeros.Inteiro(capacidade.Cabecas))),
            LotacaoDoCurral.AcimaDoMaximo => Frases.Preencher(t.Demais, ("cabecas", Cabecas(cabecas, t)), ("maximo", Numeros.Inteiro(capacidade.Maximo)),
                ("sobra", Cabecas(cabecas - capacidade.Maximo, t))),
            _ => null,
        };
        var cocho = curral.CochoM is { } c ? Frases.Preencher(curral.CochoDoisLados ? t.CochoDoisLados : t.Cocho, ("metros", M(c))) : t.SemCocho;
        var sombra = curral.SombraComprimentoM is { } sc && curral.SombraLarguraM is { } sl
            ? Frases.Preencher(t.Sombra, ("comprimento", M(sc)), ("largura", M(sl))) : t.SemSombra;

        var litros = Numeros.Inteiro((int)Math.Round(agua.LitrosPorDia));
        var aguaDoDia = Frases.Preencher(cabecas > 0 ? t.AguaDoDia : t.AguaCheio, ("litros", litros));
        var aguaReserva = agua.ReservaLitros > 0
            ? Frases.Preencher(t.AguaReserva, ("reserva", Numeros.Inteiro((int)Math.Round(agua.ReservaLitros))), ("dias", Numeros.UmaCasa(p.AguaDiasReserva)))
            : null;
        var fonte = curral.Fonte;
        var aguaFonte = fonte switch
        {
            null => t.SemFonte,
            { RepresaId: not null } => Frases.Preencher(t.AguaRepresa, ("fonte", fonte.Nome)),
            { NaoAcaba: true } => Frases.Preencher(t.AguaNaoAcaba, ("fonte", fonte.Nome)),
            { Guarda: true, CapacidadeLitros: null } => Frases.Preencher(t.AguaSemTamanho, ("fonte", fonte.Nome)),
            _ when agua.DiasGuardados is { } dias => Frases.Preencher(agua.ReservaCurta ? t.AguaCurta : t.AguaGuarda, ("fonte", fonte.Nome),
                ("dias", Numeros.UmaCasa(dias)), ("reserva", Numeros.UmaCasa(p.AguaDiasReserva))),
            _ => Frases.Preencher(t.AguaFonte, ("fonte", fonte.Nome)),
        };

        return new CurralNaTela(curral, capacidade, lotacao, agua, selo, seloTexto, Frases.Preencher(t.Medidas, ("comprimento", M(curral.ComprimentoM)),
            ("largura", M(curral.LarguraM))), cabem, limite, maximo, dentro, avisoLotacao, cocho, curral.CochoM is null, sombra,
            curral.SombraM2 is null, aguaDoDia, aguaReserva, aguaFonte, agua.SemFonte || agua.ReservaCurta);
    }

    /// <summary>"r:{guid}" (represa) ou "e:{id}" (estrutura), como vem do formulário; outro texto não é fonte.</summary>
    public static (Guid? RepresaId, long? EstruturaId)? LerFonte(string? valor)
    {
        if (string.IsNullOrWhiteSpace(valor)) return null;
        if (valor.StartsWith("r:", StringComparison.Ordinal) && Guid.TryParse(valor[2..], out var represa)) return (represa, null);
        if (valor.StartsWith("e:", StringComparison.Ordinal) && long.TryParse(valor[2..], out var estrutura) && estrutura > 0) return (null, estrutura);
        return null;
    }

    /// <summary>
    /// Confere o cadastro do curral: nome, comprimento e largura (obrigatórios), cocho (opcional, comido de um ou dos
    /// dois lados), sombra (as duas medidas ou nenhuma, sem passar do tamanho do curral), a fonte de água (uma das
    /// <paramref name="fontes"/> da fazenda, ou nenhuma) e o ponto no mapa (opcional). Erros por campo.
    /// </summary>
    public static (CurralNovo? Curral, Dictionary<string, string> Erros) Conferir(string? nome, string? comprimento, string? largura,
        string? cocho, bool cochoDoisLados, string? sombraComprimento, string? sombraLargura, string? agua,
        IReadOnlyCollection<FonteDoCurral> fontes, bool nomeEmUso, string? latitude = null, string? longitude = null)
    {
        var erros = new Dictionary<string, string>();
        var limpo = nome?.Trim() ?? "";
        if (limpo.Length < 2) erros["Nome"] = "Informe o nome do curral, como vocês chamam (ex.: Curral do confinamento).";
        else if (limpo.Length > 60) erros["Nome"] = "Use um nome de até 60 letras.";
        else if (nomeEmUso) erros["Nome"] = $"Já existe um curral chamado \"{limpo}\" nesta fazenda. Use outro nome.";

        var comprimentoM = Medida(comprimento, "Comprimento", "o comprimento do curral", erros);
        var larguraM = Medida(largura, "Largura", "a largura do curral", erros);

        decimal? cochoM = null;
        if (!string.IsNullOrWhiteSpace(cocho))
        {
            cochoM = Numeros.Ler(cocho);
            if (cochoM is not { } c || c < CochoMinimoM || c > CochoMaximoM)
                erros["Cocho"] = "Informe o comprimento do cocho em metros, de 0,5 a 2.000 (ex.: 12).";
            else cochoM = Math.Round(c, 1);
        }

        decimal? sombraC = null, sombraL = null;
        var temSombraC = !string.IsNullOrWhiteSpace(sombraComprimento);
        var temSombraL = !string.IsNullOrWhiteSpace(sombraLargura);
        if (temSombraC || temSombraL)
        {
            sombraC = MedidaDaSombra(sombraComprimento);
            sombraL = MedidaDaSombra(sombraLargura);
            if (!temSombraC || !temSombraL)
                erros["Sombra"] = "Informe as duas medidas da sombra (comprimento e largura), ou deixe as duas em branco.";
            else if (sombraC is null || sombraL is null)
                erros["Sombra"] = "Informe as medidas da sombra em metros, de 0,5 a 1.000 (ex.: 6 por 4).";
            else if (comprimentoM is { } cc && larguraM is { } ll && sombraC.Value * sombraL.Value > cc * ll)
                erros["Sombra"] = "A sombra ficou maior que o curral. Confira as medidas.";
        }

        Guid? represaId = null;
        long? estruturaId = null;
        if (!string.IsNullOrWhiteSpace(agua))
        {
            var lida = LerFonte(agua);
            var fonte = lida is { } f ? fontes.FirstOrDefault(o => o.RepresaId == f.RepresaId && o.EstruturaId == f.EstruturaId) : null;
            if (fonte is null) erros["Agua"] = "Escolha de onde vem a água do curral.";
            else (represaId, estruturaId) = (fonte.RepresaId, fonte.EstruturaId);
        }

        var (ponto, erroPonto) = CadastroDeRepresa.LerPonto(latitude, longitude);
        if (erroPonto is not null) erros["Ponto"] = erroPonto;

        return erros.Count > 0
            ? (null, erros)
            : (new CurralNovo(limpo, comprimentoM!.Value, larguraM!.Value, cochoM, cochoDoisLados, sombraC, sombraL, represaId, estruturaId, ponto), erros);
    }

    private static int Cabem(decimal total, decimal porCabeca) => porCabeca > 0 ? (int)Math.Floor(total / porCabeca) : 0;

    private static decimal? Medida(string? texto, string campo, string oQue, Dictionary<string, string> erros)
    {
        if (string.IsNullOrWhiteSpace(texto))
        {
            erros[campo] = $"Informe {oQue} em metros (ex.: 20).";
            return null;
        }
        if (Numeros.Ler(texto) is { } m && m >= MedidaMinimaM && m <= MedidaMaximaM) return Math.Round(m, 1);
        erros[campo] = $"Informe {oQue} em metros, de 2 a 1.000 (ex.: 20).";
        return null;
    }

    private static decimal? MedidaDaSombra(string? texto) =>
        Numeros.Ler(texto) is { } m && m >= SombraMinimaM && m <= SombraMaximaM ? Math.Round(m, 1) : null;
}
