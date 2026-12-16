#!/usr/bin/env python3
"""
Estudo: o radar do Sentinel-1 ajuda a saber se o pasto está secando ou verdejando quando a nuvem esconde a foto?

O Sentinel-1 é um radar: enxerga através da nuvem, mas não mede o verde (NDVI). Ele mede quanto sinal volta da
superfície em duas polarizações (VV e VH). O VH volta mais de folha e capim em pé; os dois sobem com o chão molhado.
Este estudo cruza, na própria fazenda, o radar com o verde das fotos boas e com a chuva, e mede se o radar acerta mais
que o que já se sabe sem ele.

Duas etapas:

  ler       Lê o radar já corrigido do relevo (Sentinel-1 RTC, gamma0, do Planetary Computer, de graça e sem
            cadastro) só sobre a fazenda, em cada passagem da mesma órbita (mesmo ângulo de visada, para comparar os
            anos), e grava radar_cenas.csv: uma linha por passagem e zona, com VV e VH em dB, a razão VH/VV e o RVI.
  analisar  Cruza radar_cenas.csv com o serie_cenas.csv (fotos boas, Sentinel-2 e Landsat ajustado, do
            analisar_fazenda.py) e o serie_chuva.csv (CHIRPS, do chuva_chirps.py) e grava o resultado.

O teste principal imita o uso de verdade: a última foto boa foi no dia t0, a nuvem fechou e o radar passou no dia t.
Quanto vale o verde em t? Cada modelo só vê o que se sabia em t (a foto de t0, o radar, a chuva) e é conferido com a
foto boa que veio em t (até 3 dias da passagem do radar). O treino é ano a ano: para testar um ano, os modelos aprendem
só com os outros anos.

  persistencia  o verde de t0 (nada mudou)
  epoca         o verde de t0 mais o que o normal da época muda de t0 para t (mediana dos outros anos)
  chuva         a época mais a chuva de t0 a t (o que o sistema já tem sem o radar)
  radar         a época mais a mudança do radar de t0 para t
  radar_chuva   tudo junto, com a chuva dos 3 dias antes do radar (chão molhado)

O radar só serve se o "radar" ou o "radar_chuva" errarem menos que a "chuva" e a "epoca" e acertarem mais o sentido
(secando ou verdejando) quando o verde mudou de verdade (0,03 ou mais).

O segundo teste pergunta se a umidade anuncia o verde: num dia com radar e foto boa (até 3 dias), adivinhar a foto
boa de 10 a 30 dias depois com a época, a época mais a chuva dos 10 e dos 30 dias antes, a época mais a umidade do
radar (o VV do dia e quanto o VV e o VH mudaram desde a passagem anterior) e tudo junto. Se a umidade errar menos que
a chuva, ela diz ao produtor algo que a chuva sozinha não diz ("vem verde por aí").

Uso:
  python estudo_radar.py ler FazCampoFormoso.kml --inicio 2017-01-01 --saida estudo
  python estudo_radar.py analisar --saida estudo        # lê estudo/serie_cenas.csv, serie_chuva.csv e radar_cenas.csv
"""
import argparse
import concurrent.futures as cf
import datetime as dt
import json
import os
import sys
import threading
import time
import urllib.request

import numpy as np
import pandas as pd

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import analisar_fazenda as af  # noqa: E402

STAC_URL = "https://planetarycomputer.microsoft.com/api/stac/v1"
COLECAO = "sentinel-1-rtc"
URL_TOKEN = f"https://planetarycomputer.microsoft.com/api/sas/v1/token/{COLECAO}"
RECUO_M = 10.0          # um pixel de 10 m para dentro da borda: não mistura cerca, estrada e vizinho
MIN_PIXELS = 50         # zona com menos pixels inteiros fica sem leitura (o radar é granulado)
DIAS_PAR = 3            # foto boa até 3 dias do radar vale como a verdade daquele dia
DIAS_RADAR_T0 = 6       # radar até 6 dias da última foto boa (a órbita repete a cada 12 dias)
GAP_MIN, GAP_MAX = 10, 60   # dias entre a última foto boa e o radar: o buraco que a nuvem deixa
MUDOU = 0.03            # mudança do verde que conta como "secou" ou "verdejou" (o limiar de verdejar do sistema)
MIN_VALIDOS = 80.0


# ---------------------------------------------------------------- ler

class _Token:
    """Token anônimo do Planetary Computer, pedido de novo quando faltam menos de 5 minutos para vencer."""

    def __init__(self):
        self._trava = threading.Lock()
        self._token, self._vence = None, 0.0

    def atual(self):
        with self._trava:
            if self._token is None or time.time() > self._vence - 300:
                for tentativa in range(4):
                    try:
                        with urllib.request.urlopen(URL_TOKEN, timeout=30) as r:
                            dados = json.load(r)
                        break
                    except OSError:
                        if tentativa == 3:
                            raise
                        time.sleep(5 * (tentativa + 1))
                self._token = dados["token"]
                vence = dados.get("msft:expiry")
                self._vence = (dt.datetime.fromisoformat(vence.replace("Z", "+00:00")).timestamp()
                               if vence else time.time() + 600)
            return self._token


_token = _Token()


def assinar(href):
    return f"{href.split('?', 1)[0]}?{_token.atual()}"


def buscar(geom, inicio, fim):
    from pystac_client import Client
    cli = Client.open(STAC_URL)
    return list(cli.search(collections=[COLECAO], intersects=geom.convex_hull.__geo_interface__,
                           datetime=f"{inicio}/{fim}", max_items=None).items())


def orbita_principal(itens):
    """A órbita (relativa e sentido) com mais passagens: mesmo ângulo de visada em todos os anos."""
    contagem = pd.Series([(i.properties.get("sat:relative_orbit"), i.properties.get("sat:orbit_state")) for i in itens])
    return contagem.value_counts().index[0]


def ler_cena(item, zonas_wgs84):
    import rasterio
    import shapely
    from pyproj import Transformer
    from rasterio.features import geometry_mask
    from rasterio.windows import from_bounds

    resultado = {}
    with rasterio.Env(**af.GDAL_ENV):
        bandas = {}
        for pol in ("vv", "vh"):
            with rasterio.open(assinar(item.assets[pol].href)) as ds:
                if ds.crs is None or ds.transform.is_identity:
                    raise IOError("arquivo sem georreferência (leitura incompleta)")
                if not bandas:
                    tr = Transformer.from_crs(4326, ds.crs, always_xy=True)
                    zonas = {n: shapely.transform(g, lambda c: np.column_stack(tr.transform(c[:, 0], c[:, 1])))
                             for n, g in zonas_wgs84.items()}
                    win = from_bounds(*zonas["fazenda"].buffer(30).bounds, ds.transform).round_offsets().round_lengths()
                    transform = ds.window_transform(win)
                arr = ds.read(1, window=win, boundless=True, fill_value=0).astype("float64")
                arr[~np.isfinite(arr) | (arr <= 0) | (arr == ds.nodata if ds.nodata is not None else False)] = np.nan
                bandas[pol] = arr
    for nome, g in zonas.items():
        dentro = geometry_mask([g.buffer(-RECUO_M).__geo_interface__], out_shape=bandas["vv"].shape,
                               transform=transform, invert=True) if not g.buffer(-RECUO_M).is_empty else None
        if dentro is None:
            continue
        ok = dentro & np.isfinite(bandas["vv"]) & np.isfinite(bandas["vh"])
        n = int(ok.sum())
        if n < MIN_PIXELS:
            continue
        # média em potência (linear), que é o que tem sentido físico; só depois vai para dB
        vv, vh = float(np.mean(bandas["vv"][ok])), float(np.mean(bandas["vh"][ok]))
        resultado[nome] = {"pixels": n, "vv_db": 10 * np.log10(vv), "vh_db": 10 * np.log10(vh),
                           "razao_db": 10 * np.log10(vh / vv), "rvi": 4 * vh / (vv + vh)}
    return resultado


def etapa_ler(a):
    zonas, _ = af.montar_zonas(a.kml)
    itens = buscar(zonas["fazenda"], a.inicio, a.fim or dt.date.today().isoformat())
    orbita = orbita_principal(itens)
    usar = [i for i in itens if (i.properties.get("sat:relative_orbit"), i.properties.get("sat:orbit_state")) == orbita]
    print(f"Radar: {len(itens)} passagens; órbita {orbita[0]} ({orbita[1]}): {len(usar)} usadas.")
    os.makedirs(a.saida, exist_ok=True)
    linhas, erros = [], []

    def tarefa(item):
        for tentativa in range(3):
            try:
                return item, ler_cena(item, zonas)
            except Exception as e:  # rede: tenta de novo com pausa
                if tentativa == 2:
                    raise
                time.sleep(5 * (tentativa + 1))

    with cf.ThreadPoolExecutor(a.workers) as ex:
        futuros = [ex.submit(tarefa, i) for i in usar]
        for k, f in enumerate(cf.as_completed(futuros), 1):
            try:
                item, r = f.result()
            except Exception as e:
                erros.append(str(e))
                continue
            for zona, m in r.items():
                linhas.append({"data": item.datetime.date().isoformat(), "item": item.id,
                               "plataforma": item.properties.get("platform", "").lower(),
                               "orbita": item.properties.get("sat:relative_orbit"), "zona": zona, **m})
            if k % 25 == 0:
                print(f"  {k}/{len(usar)} passagens lidas, {len(erros)} com erro")
    df = pd.DataFrame(linhas).sort_values(["data", "zona"])
    df.to_csv(os.path.join(a.saida, "radar_cenas.csv"), index=False, float_format="%.4f")
    print(f"radar_cenas.csv: {len(df)} linhas, {df['data'].nunique()} passagens, {len(erros)} com erro.")
    return 0 if not erros else 2


# ---------------------------------------------------------------- analisar

def fotos_boas(caminho):
    """Uma foto boa por dia e zona: Sentinel-2 antes do Landsat e, no mesmo satélite, a de mais área limpa."""
    df = pd.read_csv(caminho, parse_dates=["data"])
    df = df[(df["pixels_validos_pct"] >= MIN_VALIDOS) & df["ndvi"].notna()].copy()
    df["landsat"] = df["satelite"].astype(str).str.startswith("landsat")
    df = df.sort_values(["zona", "data", "landsat", "pixels_validos_pct"], ascending=[True, True, True, False])
    return df.drop_duplicates(["zona", "data"])[["zona", "data", "ndvi", "ndti", "satelite"]]


def chuva_diaria(caminho):
    if not os.path.exists(caminho):
        return None
    c = pd.read_csv(caminho, parse_dates=["data"]).set_index("data")["mm"].astype(float)
    return c.reindex(pd.date_range(c.index.min(), c.index.max()), fill_value=np.nan)


def soma_chuva(chuva, inicio, fim):
    """Chuva de inicio a fim (inclusive); nula se falta dia no meio."""
    if chuva is None or inicio < chuva.index[0] or fim > chuva.index[-1]:
        return np.nan
    trecho = chuva.loc[inicio:fim]
    return float(trecho.sum()) if trecho.notna().all() else np.nan


def normal_da_epoca(fotos, anos_fora):
    """Verde normal por dia do ano (mediana dos outros anos em janelas de um mês, suavizada), por zona."""
    base = fotos[~fotos["data"].dt.year.isin(anos_fora)]
    normal = {}
    for zona, g in base.groupby("zona"):
        doy = g["data"].dt.dayofyear.to_numpy()
        ndvi = g["ndvi"].to_numpy()
        curva = np.full(367, np.nan)
        for d in range(1, 367):
            dist = np.minimum(np.abs(doy - d), 366 - np.abs(doy - d))
            perto = ndvi[dist <= 15]
            if len(perto) >= 5:
                curva[d] = np.median(perto)
        normal[zona] = pd.Series(curva).interpolate(limit_direction="both").to_numpy()
    return normal


def montar_casos(fotos, radar, chuva):
    """Casos (zona, t0, t): última foto boa em t0, radar em t (com a foto de até 3 dias como verdade), radar em r0
    (até 6 dias de t0) para medir a mudança do radar."""
    casos = []
    for zona, rz in radar.groupby("zona"):
        fz = fotos[fotos["zona"] == zona].set_index("data").sort_index()
        if fz.empty:
            continue
        datas_foto = fz.index.to_numpy()
        rz = rz.set_index("data").sort_index()
        datas_radar = rz.index.to_numpy()
        for t, rt in rz.iterrows():
            # verdade: a foto boa mais perto do radar, até 3 dias
            dif = np.abs((datas_foto - np.datetime64(t)) / np.timedelta64(1, "D"))
            if dif.min() > DIAS_PAR:
                continue
            verdade = fz.iloc[int(dif.argmin())]
            dia_verdade = fz.index[int(dif.argmin())]
            # cada foto boa de 10 a 60 dias antes faz o papel da "última foto antes da nuvem"
            for t0 in fz.index[(fz.index <= t - pd.Timedelta(days=GAP_MIN)) & (fz.index >= t - pd.Timedelta(days=GAP_MAX))]:
                d0 = np.abs((datas_radar - np.datetime64(t0)) / np.timedelta64(1, "D"))
                if d0.min() > DIAS_RADAR_T0:
                    continue
                r0 = rz.iloc[int(d0.argmin())]
                casos.append({
                    "zona": zona, "t0": t0, "t": t, "dia_verdade": dia_verdade, "gap": (t - t0).days,
                    "ndvi_t0": fz.loc[t0, "ndvi"], "ndvi_t": verdade["ndvi"],
                    "vh_t": rt["vh_db"], "vv_t": rt["vv_db"], "razao_t": rt["razao_db"],
                    "d_vh": rt["vh_db"] - r0["vh_db"], "d_vv": rt["vv_db"] - r0["vv_db"],
                    "d_razao": rt["razao_db"] - r0["razao_db"],
                    "chuva_periodo": soma_chuva(chuva, t0 + pd.Timedelta(days=1), t - pd.Timedelta(days=1)),
                    "chuva_3d_t": soma_chuva(chuva, t - pd.Timedelta(days=3), t - pd.Timedelta(days=1)),
                    "chuva_3d_r0": soma_chuva(chuva, rz.index[int(d0.argmin())] - pd.Timedelta(days=3),
                                              rz.index[int(d0.argmin())] - pd.Timedelta(days=1)),
                })
    return pd.DataFrame(casos)


MODELOS = {
    "chuva": ["epoca", "chuva_log"],
    "radar": ["epoca", "d_vh", "d_razao"],
    "radar_chuva": ["epoca", "d_vh", "d_razao", "chuva_log", "chuva_3d_t_log", "chuva_3d_r0_log"],
}


def ajustar(treino, colunas):
    """Mínimos quadrados da mudança do verde (t - t0) com intercepto e uma leve regularização (ridge)."""
    x = np.column_stack([np.ones(len(treino))] + [treino[c].to_numpy() for c in colunas])
    y = (treino["ndvi_t"] - treino["ndvi_t0"]).to_numpy()
    reg = 1e-3 * np.eye(x.shape[1])
    reg[0, 0] = 0
    return np.linalg.solve(x.T @ x + reg * len(y), x.T @ y)


def prever(teste, colunas, coef):
    x = np.column_stack([np.ones(len(teste))] + [teste[c].to_numpy() for c in colunas])
    return teste["ndvi_t0"].to_numpy() + x @ coef


def teste_ano_a_ano(casos, fotos, modelos=None):
    """Cada ano testado com os modelos (e o normal da época) aprendidos só nos outros anos."""
    modelos = MODELOS if modelos is None else modelos
    casos = casos.copy()
    casos["ano"] = casos["t"].dt.year
    for col in {c for cols in modelos.values() for c in cols}:
        if col.endswith("_log") and col not in casos and col[:-4] in casos:
            casos[col] = np.log1p(casos[col[:-4]])  # chuva em log: 50 mm não vale 10 vezes 5 mm
    if "chuva_periodo" in casos:
        casos["chuva_log"] = np.log1p(casos["chuva_periodo"])
    saidas = []
    for ano in sorted(casos["ano"].unique()):
        teste = casos[casos["ano"] == ano].copy()
        treino = casos[casos["ano"] != ano].copy()
        normal = normal_da_epoca(fotos, [ano])
        for df in (teste, treino):
            df["epoca"] = [normal[z][t.dayofyear] - normal[z][t0.dayofyear] if z in normal else np.nan
                           for z, t, t0 in zip(df["zona"], df["t"], df["t0"])]
        teste["persistencia"] = teste["ndvi_t0"]
        teste["epoca_prev"] = teste["ndvi_t0"] + teste["epoca"]
        for nome, colunas in modelos.items():
            teste[nome] = np.nan
            for zona in teste["zona"].unique():
                tr = treino[(treino["zona"] == zona)].dropna(subset=colunas)
                te = teste[(teste["zona"] == zona)].dropna(subset=colunas)
                if len(tr) < 30 or te.empty:
                    continue
                teste.loc[te.index, nome] = prever(te, colunas, ajustar(tr, colunas))
        saidas.append(teste)
    return pd.concat(saidas, ignore_index=True).rename(columns={"epoca_prev": "epoca_modelo"})


NOMES = {"persistencia": "Nada mudou", "epoca_modelo": "Época", "chuva": "Época + chuva",
         "radar": "Época + radar", "radar_chuva": "Época + radar + chuva"}


def placar(res, filtro=None, nomes=None):
    """Erro médio (MAE) e acerto do sentido quando o verde mudou de verdade, nos casos que todos os modelos têm."""
    r = res if filtro is None else res[filtro]
    nomes = {c: n for c, n in (NOMES if nomes is None else nomes).items() if c in r and r[c].notna().any()}  # sem a chuva, ficam só os outros
    r = r.dropna(subset=list(nomes))
    linhas = []
    real = r["ndvi_t"] - r["ndvi_t0"]
    mudou = real.abs() >= MUDOU
    for col, nome in nomes.items():
        prev = r[col] - r["ndvi_t0"]
        sentido = (np.sign(prev[mudou]) == np.sign(real[mudou])).mean() if mudou.any() and col != "persistencia" else np.nan
        linhas.append({"modelo": nome, "casos": len(r), "erro_medio": float((r[col] - r["ndvi_t"]).abs().mean()),
                       "casos_que_mudaram": int(mudou.sum()), "acerto_do_sentido": sentido})
    return pd.DataFrame(linhas)


# Segundo teste: a umidade de hoje anuncia o verde de daqui a 10 a 30 dias? Parte de um dia com radar e foto boa
# (até 3 dias) e tenta adivinhar a foto boa de 10 a 30 dias depois. Só entra o que se sabe no dia do radar: a foto,
# a chuva até a véspera e o radar (o de hoje e a mudança desde a passagem anterior, que vem 6 a 12 dias antes).
ANTECIPA_MIN, ANTECIPA_MAX = 10, 30
DIAS_RADAR_ANTERIOR = 24

MODELOS_ANTECIPA = {
    "epoca_aj": ["epoca", "ndvi_t0"],
    "chuva": ["epoca", "ndvi_t0", "chuva_10d_log", "chuva_30d_log"],
    "umidade": ["epoca", "ndvi_t0", "vv_r", "d_vv", "d_vh"],
    "tudo": ["epoca", "ndvi_t0", "vv_r", "d_vv", "d_vh", "chuva_10d_log", "chuva_30d_log"],
}
NOMES_ANTECIPA = {"persistencia": "Nada mudou", "epoca_aj": "Época", "chuva": "Época + chuva",
                  "umidade": "Época + umidade do radar", "tudo": "Época + umidade + chuva"}


def montar_casos_antecipa(fotos, radar, chuva):
    casos = []
    for zona, rz in radar.groupby("zona"):
        fz = fotos[fotos["zona"] == zona].set_index("data").sort_index()
        if fz.empty:
            continue
        rz = rz.set_index("data").sort_index()
        anterior = rz.shift(1)
        dias_anterior = rz.index.to_series().diff().dt.days
        for r, rt in rz.iterrows():
            if not (dias_anterior[r] <= DIAS_RADAR_ANTERIOR):
                continue
            dif = np.abs((fz.index - r).days)
            if dif.min() > DIAS_PAR:
                continue
            b = fz.index[int(dif.argmin())]
            for f in fz.index[(fz.index >= b + pd.Timedelta(days=ANTECIPA_MIN)) & (fz.index <= b + pd.Timedelta(days=ANTECIPA_MAX))]:
                ra = anterior.loc[r]
                casos.append({
                    "zona": zona, "t0": b, "t": f, "radar": r, "gap": (f - b).days,
                    "ndvi_t0": fz.loc[b, "ndvi"], "ndvi_t": fz.loc[f, "ndvi"],
                    "vv_r": rt["vv_db"], "vh_r": rt["vh_db"],
                    "d_vv": rt["vv_db"] - ra["vv_db"], "d_vh": rt["vh_db"] - ra["vh_db"],
                    "chuva_10d": soma_chuva(chuva, r - pd.Timedelta(days=10), r - pd.Timedelta(days=1)),
                    "chuva_30d": soma_chuva(chuva, r - pd.Timedelta(days=30), r - pd.Timedelta(days=1)),
                })
    return pd.DataFrame(casos)


def placares_antecipa(res):
    chuvoso = res["t"].dt.month.isin([11, 12, 1, 2, 3, 4])
    linhas = []
    for zona in sorted(res["zona"].unique()):
        z = res["zona"] == zona
        for periodo, sel in (("ano todo", z), ("chuva (nov a abr)", z & chuvoso), ("seca (mai a out)", z & ~chuvoso),
                             ("chão molhou (VV subiu 1 dB ou mais)", z & (res["d_vv"] >= 1))):
            p = placar(res, sel, NOMES_ANTECIPA)
            p.insert(0, "periodo", periodo)
            p.insert(0, "zona", zona)
            linhas.append(p)
    return pd.concat(linhas, ignore_index=True)


def correlacoes(fotos, radar, chuva):
    """Radar x verde nos dias com foto boa até 3 dias do radar (sem modelo nenhum)."""
    linhas, pares = [], []
    for zona, rz in radar.groupby("zona"):
        fz = fotos[fotos["zona"] == zona].set_index("data").sort_index()
        for _, rt in rz.iterrows():
            dif = (fz.index - rt["data"]).days
            if len(dif) == 0 or np.abs(dif).min() > DIAS_PAR:
                continue
            f = fz.iloc[int(np.abs(dif).argmin())]
            pares.append({"zona": zona, "data": rt["data"], "ndvi": f["ndvi"], "ndti": f["ndti"], **{
                k: rt[k] for k in ("vv_db", "vh_db", "razao_db", "rvi")},
                "chuva_3d": soma_chuva(chuva, rt["data"] - pd.Timedelta(days=3), rt["data"] - pd.Timedelta(days=1))})
    pares = pd.DataFrame(pares)
    for zona, g in pares.groupby("zona"):
        for k in ("vh_db", "vv_db", "razao_db", "rvi"):
            linhas.append({"zona": zona, "radar": k, "pares": len(g),
                           "pearson_ndvi": g["ndvi"].corr(g[k]), "spearman_ndvi": g["ndvi"].corr(g[k], method="spearman"),
                           "pearson_ndti": g["ndti"].corr(g[k])})
    return pd.DataFrame(linhas), pares


def chao_molhado(pares):
    """O chão molhado engana o radar? Resíduo do VH contra o verde, nos dias com e sem chuva nos 3 dias antes."""
    linhas = []
    for zona, g in pares.dropna(subset=["chuva_3d"]).groupby("zona"):
        b, a = np.polyfit(g["ndvi"], g["vh_db"], 1)
        resid = g["vh_db"] - (a + b * g["ndvi"])
        for nome, sel in (("sem chuva (< 1 mm)", g["chuva_3d"] < 1), ("1 a 10 mm", (g["chuva_3d"] >= 1) & (g["chuva_3d"] < 10)),
                          ("10 mm ou mais", g["chuva_3d"] >= 10)):
            linhas.append({"zona": zona, "chuva_3_dias_antes": nome, "pares": int(sel.sum()),
                           "vh_acima_do_esperado_db": float(resid[sel].mean()) if sel.any() else np.nan})
    return pd.DataFrame(linhas)


def graficos(fotos, radar, saida):
    import matplotlib
    matplotlib.use("Agg")
    import matplotlib.pyplot as plt
    zonas = [z for z in ("area_aberta", "caatinga") if z in set(radar["zona"])]
    fig, eixos = plt.subplots(len(zonas), 1, figsize=(13, 4.2 * len(zonas)), sharex=True)
    eixos = np.atleast_1d(eixos)
    for ax, zona in zip(eixos, zonas):
        f = fotos[fotos["zona"] == zona]
        r = radar[radar["zona"] == zona]
        ax.plot(f["data"], f["ndvi"], ".", color="#2f6b2f", ms=4, label="Verde (NDVI) nas fotos boas")
        ax.set_ylabel("NDVI", color="#2f6b2f")
        ax2 = ax.twinx()
        ax2.plot(r["data"], r["vh_db"], "-", color="#7a4fb3", lw=0.9, alpha=0.8, label="Radar VH (dB)")
        ax2.set_ylabel("VH (dB)", color="#7a4fb3")
        ax.set_title({"area_aberta": "Área aberta", "caatinga": "Caatinga"}[zona])
        linhas = ax.get_legend_handles_labels()
        linhas2 = ax2.get_legend_handles_labels()
        ax.legend(linhas[0] + linhas2[0], linhas[1] + linhas2[1], loc="upper left", fontsize=8)
    fig.tight_layout()
    fig.savefig(os.path.join(saida, "radar_x_verde.png"), dpi=110)
    plt.close(fig)


def etapa_analisar(a):
    fotos = fotos_boas(os.path.join(a.saida, "serie_cenas.csv"))
    radar = pd.read_csv(os.path.join(a.saida, "radar_cenas.csv"), parse_dates=["data"])
    radar = radar[radar["zona"] != "fazenda"]
    fotos = fotos[fotos["zona"] != "fazenda"]
    chuva = chuva_diaria(os.path.join(a.saida, "serie_chuva.csv"))
    print(f"Fotos boas: {len(fotos)} (zona e dia); radar: {radar['data'].nunique()} passagens; "
          f"chuva: {'sem' if chuva is None else f'{chuva.index[0].date()} a {chuva.index[-1].date()}'}")

    corr, pares = correlacoes(fotos, radar, chuva)
    molhado = chao_molhado(pares)
    casos = montar_casos(fotos, radar, chuva)
    res = teste_ano_a_ano(casos, fotos)
    chuvoso = res["t"].dt.month.isin([11, 12, 1, 2, 3, 4])
    placares = []
    for zona in sorted(res["zona"].unique()):
        z = res["zona"] == zona
        for periodo, sel in (("ano todo", z), ("chuva (nov a abr)", z & chuvoso), ("seca (mai a out)", z & ~chuvoso)):
            p = placar(res, sel)
            p.insert(0, "periodo", periodo)
            p.insert(0, "zona", zona)
            placares.append(p)
        for faixa, (g0, g1) in (("10 a 20 dias", (10, 20)), ("21 a 40 dias", (21, 40)), ("41 a 60 dias", (41, 60))):
            p = placar(res, z & res["gap"].between(g0, g1))
            p.insert(0, "periodo", f"sem foto há {faixa}")
            p.insert(0, "zona", zona)
            placares.append(p)
    placares = pd.concat(placares, ignore_index=True)

    corr.to_csv(os.path.join(a.saida, "estudo_radar_correlacoes.csv"), index=False, float_format="%.3f")
    molhado.to_csv(os.path.join(a.saida, "estudo_radar_chao_molhado.csv"), index=False, float_format="%.3f")
    res.to_csv(os.path.join(a.saida, "estudo_radar_casos.csv"), index=False, float_format="%.4f")
    placares.to_csv(os.path.join(a.saida, "estudo_radar_placar.csv"), index=False, float_format="%.4f")
    graficos(fotos, radar, a.saida)

    antecipa = teste_ano_a_ano(montar_casos_antecipa(fotos, radar, chuva), fotos, MODELOS_ANTECIPA)
    placar_antecipa = placares_antecipa(antecipa)
    antecipa.to_csv(os.path.join(a.saida, "estudo_radar_antecipa_casos.csv"), index=False, float_format="%.4f")
    placar_antecipa.to_csv(os.path.join(a.saida, "estudo_radar_antecipa_placar.csv"), index=False, float_format="%.4f")

    pd.set_option("display.width", 200)
    print("\nRadar x verde (pares foto boa e radar até 3 dias):")
    print(corr.to_string(index=False, float_format=lambda v: f"{v:.2f}"))
    print("\nChão molhado (VH acima do esperado para o verde do dia):")
    print(molhado.to_string(index=False, float_format=lambda v: f"{v:.2f}"))
    print(f"\nCasos do teste (última foto boa de {GAP_MIN} a {GAP_MAX} dias antes do radar): {len(res)}")
    print(placares.to_string(index=False, float_format=lambda v: f"{v:.3f}"))
    print(f"\nA umidade de hoje anuncia o verde de {ANTECIPA_MIN} a {ANTECIPA_MAX} dias depois? Casos: {len(antecipa)}")
    print(placar_antecipa.to_string(index=False, float_format=lambda v: f"{v:.3f}"))
    return 0


def main():
    ap = argparse.ArgumentParser(description=__doc__.split("\n\n")[0])
    sub = ap.add_subparsers(dest="etapa", required=True)
    l = sub.add_parser("ler")
    l.add_argument("kml")
    l.add_argument("--inicio", default="2017-01-01")
    l.add_argument("--fim")
    l.add_argument("--saida", default="estudo")
    l.add_argument("--workers", type=int, default=6)
    n = sub.add_parser("analisar")
    n.add_argument("--saida", default="estudo")
    a = ap.parse_args()
    return etapa_ler(a) if a.etapa == "ler" else etapa_analisar(a)


if __name__ == "__main__":
    sys.exit(main())
