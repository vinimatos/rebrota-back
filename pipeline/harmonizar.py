"""
Ajuste entre sensores: põe o Landsat na escala do Sentinel-2 antes de ir para o sistema.

Por que: o NDVI e o NDTI do Landsat e do Sentinel-2 não saem iguais para o mesmo pasto no mesmo dia (as
bandas têm larguras diferentes, a correção da atmosfera é outra, o pixel e o horário também). No pasto
seco do semiárido, com pouco verde, uma diferença pequena no vermelho já muda muito o NDVI. Na Campo
Formoso (dezembro de 2026, 26 pares de 2017 a 2026) o Landsat 8 e 9 deu NDVI 0,077 e NDTI 0,039 acima do
Sentinel-2, mais que o dobro dos limiares do ritmo do pasto (0,02 e 0,03 de NDVI em 45 dias): sem o
ajuste, trocar de satélite pareceria o pasto mudando.

Como: o ajuste é medido na própria fazenda, nos dias em que o Landsat e o Sentinel-2 passaram com até
MAX_DIAS_PAR dias de diferença, os dois com a área limpa (80% ou mais, a regra do sistema). Para cada
índice, uma reta Sentinel-2 = a + b x Landsat (regressão de eixo maior reduzido, a de Roy et al. 2016
para o Landsat 7 x 8, porque os dois lados têm erro), com as zonas da fazenda juntas. Par que destoa
muito (chuva entre as duas passagens, nuvem que a máscara não pegou) sai do cálculo. Na Campo Formoso,
conferindo cada data com a reta feita sem ela, a diferença típica caiu de 0,077 para 0,015 no NDVI e de
0,039 para 0,017 no NDTI; só somar a diferença média (sem inclinar a reta) deixava 0,025 no NDVI.

Com menos de MIN_PARES pares, o Landsat não é ajustado e não vai para a série (rode com --inicio
cobrindo 2018 em diante, quando os dois satélites existem). O Sentinel-2 nunca muda.

O ajuste_sensores.csv guarda as retas e quanto a diferença caiu; comparacao_sensores.png mostra os pares.
"""

import os

import numpy as np
import pandas as pd

import landsat

MAX_DIAS_PAR = 3    # no período seco o pasto muda pouco em 3 dias; mais longe, a chuva entra no meio
MIN_PARES = 15      # por índice; com menos, a inclinação da reta fica incerta demais
INDICES = ("ndvi", "ndti")
GRUPOS = ("oli",)   # o Landsat 5 e 7 ficaram de fora (ver landsat.py)
NOMES_GRUPO = {"oli": "Landsat 8 e 9", "tm_etm": "Landsat 5 e 7"}
COLUNAS_SERIE = ["data", "item", "satelite", "nuvem_cena_pct", "zona", "pixels_zona", "pixels_validos_pct",
                 "ndvi", "ndti", "ndvi_p25", "ndvi_p75"]


def _validas(bruto, min_validos):
    df = bruto[(bruto["pixels_validos_pct"] >= min_validos) & bruto["ndvi"].notna() & bruto["ndti"].notna()].copy()
    df["data"] = pd.to_datetime(df["data"])
    df["grupo"] = df["item"].map(landsat.grupo)
    return df


def _uma_por_dia(df):
    return (df.sort_values(["pixels_validos_pct", "item"], ascending=[False, True], kind="mergesort")
              .drop_duplicates(["zona", "data"]))


def pares(bruto, min_validos=80.0):
    """Landsat x Sentinel-2 da mesma zona com até MAX_DIAS_PAR dias de diferença (o Sentinel-2 mais perto)."""
    df = _validas(bruto, min_validos)
    s2 = _uma_por_dia(df[df["grupo"] == "sentinel-2"])[["zona", "data", "item", "ndvi", "ndti"]]
    s2 = s2.rename(columns={"data": "data_s2", "item": "item_s2", "ndvi": "ndvi_s2", "ndti": "ndti_s2"})
    s2 = s2.sort_values("data_s2")
    saida = []
    for g in GRUPOS:
        lan = _uma_por_dia(df[df["grupo"] == g])[["zona", "data", "item", "ndvi", "ndti"]].sort_values("data")
        if lan.empty or s2.empty:
            continue
        m = pd.merge_asof(lan, s2, left_on="data", right_on="data_s2", by="zona", direction="nearest",
                          tolerance=pd.Timedelta(days=MAX_DIAS_PAR)).dropna(subset=["data_s2"])
        m.insert(0, "grupo", g)
        saida.append(m)
    colunas = ["grupo", "zona", "data", "item", "ndvi", "ndti", "data_s2", "item_s2", "ndvi_s2", "ndti_s2"]
    return pd.concat(saida, ignore_index=True)[colunas] if saida else pd.DataFrame(columns=colunas)


def reta(x, y, rodadas=5, corte=3.0):
    """
    Reta y = a + b x por eixo maior reduzido (b = sinal(r) x dp(y) / dp(x)), tirando os pares com resíduo
    maior que `corte` desvios robustos (MAD) e refazendo até parar de mudar. Devolve (a, b, usados).
    """
    x, y = np.asarray(x, float), np.asarray(y, float)
    usar = np.isfinite(x) & np.isfinite(y)
    a, b = 0.0, 1.0
    for _ in range(rodadas):
        xs, ys = x[usar], y[usar]
        if len(xs) < 3 or np.std(xs) == 0:
            break
        r = np.corrcoef(xs, ys)[0, 1]
        b = float(np.sign(r) * np.std(ys) / np.std(xs)) if r != 0 else 1.0
        a = float(np.mean(ys) - b * np.mean(xs))
        res = y - (a + b * x)
        centro = np.median(res[usar])
        mad = 1.4826 * np.median(np.abs(res[usar] - centro))
        novo = np.isfinite(res) & (np.abs(res - centro) <= corte * mad) if mad > 0 else usar
        if np.array_equal(novo, usar):
            break
        usar = novo
    return a, b, usar


def _zonas_do_ajuste(p):
    """As zonas da fazenda juntas; a "fazenda" (soma das outras) só entra se for a única."""
    outras = p[p["zona"] != "fazenda"]
    return outras if not outras.empty else p


def ajustar(bruto, min_validos=80.0):
    """Uma linha por grupo e índice: a, b, pares usados e a diferença Landsat - Sentinel-2 antes e depois."""
    p = pares(bruto, min_validos)
    linhas = []
    for g in GRUPOS:
        pg = _zonas_do_ajuste(p[p["grupo"] == g])
        if pg.empty:
            continue
        for ind in INDICES:
            x, y = pg[ind].to_numpy(float), pg[f"{ind}_s2"].to_numpy(float)
            a, b, usar = reta(x, y)
            n = int(usar.sum())
            antes, depois = x[usar] - y[usar], (a + b * x[usar]) - y[usar]
            linhas.append({
                "grupo": g, "indice": ind, "a": round(a, 6), "b": round(b, 6),
                "pares": n, "pares_fora": int(len(x) - n),
                "r": round(float(np.corrcoef(x[usar], y[usar])[0, 1]), 4) if n >= 3 else np.nan,
                "dif_mediana_antes": round(float(np.median(antes)), 4) if n else np.nan,
                "dif_mediana_depois": round(float(np.median(depois)), 4) if n else np.nan,
                "erro_antes": round(float(np.median(np.abs(antes))), 4) if n else np.nan,
                "erro_depois": round(float(np.median(np.abs(depois))), 4) if n else np.nan,
                "usado": n >= MIN_PARES,
            })
    return pd.DataFrame(linhas)


def aplicar(df, ajuste):
    """Aplica a reta de cada grupo ao Landsat (o NDVI também nos percentis 25 e 75). Sentinel-2 não muda."""
    df = df.copy()
    grupos = df["item"].map(landsat.grupo)
    for _, l in ajuste[ajuste["usado"]].iterrows():
        sel = grupos == l["grupo"]
        colunas = ("ndvi", "ndvi_p25", "ndvi_p75") if l["indice"] == "ndvi" else ("ndti",)
        for c in colunas:
            df.loc[sel, c] = (l["a"] + l["b"] * df.loc[sel, c]).clip(-1, 1)
    return df


def montar_serie(bruto, min_validos=80.0):
    """
    O que vai para o serie_cenas.csv: o Sentinel-2 como veio e o Landsat já ajustado; Landsat sem ajuste
    não vai. Devolve (serie, ajuste ou None, avisos).
    """
    df = bruto.copy()
    if "satelite" not in df.columns:
        df["satelite"] = df["item"].map(landsat.satelite)
    grupos = df["item"].map(landsat.grupo)
    df = df[grupos.isin(("sentinel-2",) + GRUPOS)]
    grupos = grupos.loc[df.index]
    avisos = []
    if not (grupos != "sentinel-2").any():
        return df[COLUNAS_SERIE], None, avisos

    ajuste = ajustar(bruto, min_validos)
    for g in GRUPOS:
        if not (grupos == g).any():
            continue
        linhas = ajuste[ajuste["grupo"] == g]
        if linhas.empty or not linhas["usado"].all():
            n = int(linhas["pares"].min()) if not linhas.empty else 0
            avisos.append(f"o {NOMES_GRUPO[g]} ficou fora da série: {n} pares com o Sentinel-2 (precisa de "
                          f"{MIN_PARES}) para medir a diferença entre os satélites. Rode com --inicio cobrindo de 2018 "
                          "em diante.")
            df = df[grupos.loc[df.index] != g]
    return aplicar(df, ajuste)[COLUNAS_SERIE], ajuste, avisos


def resumo(ajuste):
    if ajuste is None or ajuste.empty:
        return "Ajuste entre satélites: sem pares Landsat x Sentinel-2."
    linhas = ["Ajuste do Landsat para a escala do Sentinel-2 (diferença típica no mesmo dia, antes → depois):"]
    for _, l in ajuste.iterrows():
        estado = "" if l["usado"] else "  (poucos pares: não usado)"
        linhas.append(f"  {NOMES_GRUPO[l['grupo']]} {l['indice'].upper()}: S2 = {l['a']:+.4f} + {l['b']:.4f} x Landsat, "
                      f"{l['pares']} pares; diferença mediana {l['dif_mediana_antes']:+.3f} → {l['dif_mediana_depois']:+.3f}, "
                      f"erro típico {l['erro_antes']:.3f} → {l['erro_depois']:.3f}{estado}")
    return "\n".join(linhas)


def grafico(bruto, ajuste, pasta, min_validos=80.0):
    """comparacao_sensores.png: Landsat x Sentinel-2 nos pares, com a reta do ajuste."""
    import matplotlib
    matplotlib.use("Agg")
    import matplotlib.pyplot as plt

    p = pares(bruto, min_validos)
    grupos = [g for g in GRUPOS if (ajuste["grupo"] == g).any()]
    if not grupos:
        return []
    fig, eixos = plt.subplots(len(grupos), 2, figsize=(10, 4.6 * len(grupos)), squeeze=False)
    for i, g in enumerate(grupos):
        pg = _zonas_do_ajuste(p[p["grupo"] == g])
        for j, ind in enumerate(INDICES):
            ax = eixos[i][j]
            l = ajuste[(ajuste["grupo"] == g) & (ajuste["indice"] == ind)].iloc[0]
            x, y = pg[ind].to_numpy(float), pg[f"{ind}_s2"].to_numpy(float)
            _, _, usar = reta(x, y)
            ax.scatter(x[usar], y[usar], s=12, color="#3E6E96", alpha=0.6, label=f"pares ({int(usar.sum())})")
            if (~usar).any():
                ax.scatter(x[~usar], y[~usar], s=12, color="#B5541B", marker="x", label=f"fora do ajuste ({int((~usar).sum())})")
            lim = [np.nanmin(np.r_[x, y]) - 0.02, np.nanmax(np.r_[x, y]) + 0.02]
            ax.plot(lim, lim, color="#888", lw=1, ls="--", label="iguais")
            ax.plot(lim, [l["a"] + l["b"] * v for v in lim], color="#1B7A3E", lw=1.8,
                    label=f"ajuste: S2 = {l['a']:+.3f} + {l['b']:.3f} x L")
            ax.set_xlabel(f"{ind.upper()} {NOMES_GRUPO[g]}")
            ax.set_ylabel(f"{ind.upper()} Sentinel-2")
            ax.set_title(f"Erro típico {l['erro_antes']:.3f} → {l['erro_depois']:.3f}", fontsize=10)
            ax.grid(alpha=0.25)
            ax.spines[["top", "right"]].set_visible(False)
            ax.legend(fontsize=8, frameon=False, loc="upper left")
    fig.suptitle(f"Landsat x Sentinel-2 (até {MAX_DIAS_PAR} dias de diferença, área 80% limpa)", fontsize=12, x=0.02, ha="left")
    fig.tight_layout()
    arq = os.path.join(pasta, "comparacao_sensores.png")
    fig.savefig(arq, dpi=140)
    plt.close(fig)
    return [arq]
