"""
Landsat (USGS/NASA) para o analisar_fazenda.py: busca, acesso e máscara de nuvem.

De onde vem: Landsat Collection 2 Level-2 (reflectância de superfície) no catálogo público do
Planetary Computer (Microsoft). No Earth Search o Landsat aponta para o bucket do USGS, que cobra de
quem baixa; no Planetary Computer o acesso é de graça, com um token anônimo que vale alguns minutos
(pedido aqui mesmo, sem cadastro e sem pacote novo).

Qual Landsat entra: só o 8 e o 9 (sensor OLI), de abril de 2013 em diante, e só cenas Tier 1 (geometria e
calibração boas). Eles entram na série depois do ajuste para a escala do Sentinel-2 (harmonizar.py).

O Landsat 5 e o 7 (sensores TM e ETM+, de 1984 a 2013) ficaram de fora, pelo que foi medido na Campo
Formoso (dezembro de 2026):
  - o Landsat 7 tem listras sem dado desde maio de 2003 (o corretor de linhas, SLC, quebrou): mesmo em
    dia sem nuvem a área fica abaixo de 80% limpa (78% na área aberta), então quase nunca dá leitura válida;
  - o TM/ETM+ não fica na mesma escala do OLI: contra o Sentinel-2, o NDVI do Landsat 7 saiu igual e o do
    Landsat 8, 0,077 acima. O ajuste do OLI não serve para ele, e houve só 2 a 9 dias com o Landsat 7 e o
    Sentinel-2 juntos para medir um ajuste próprio. Os coeficientes publicados (Roy et al. 2016) são da
    Collection 1 e não batem com o medido aqui.
  Pôr na faixa normal um histórico com ajuste que não dá para medir mudaria a base dos avisos.

O pixel é de 30 m (0,09 ha, cerca de 0,2 tarefa). Para não misturar a cerca, a estrada e o pasto
vizinho, o pixel só conta se cabe inteiro na área (recuo de meio pixel da borda), e área com menos de
MIN_PIXELS pixels inteiros fica sem leitura Landsat.
"""

import datetime as dt
import json
import re
import threading
import time
import urllib.request

import numpy as np

STAC_URL = "https://planetarycomputer.microsoft.com/api/stac/v1"
COLECAO = "landsat-c2-l2"
URL_TOKEN = f"https://planetarycomputer.microsoft.com/api/sas/v1/token/{COLECAO}"

# Primeira cena do Landsat 8 em operação normal
INICIO_OLI = dt.date(2013, 4, 11)
OLI = ("landsat-8", "landsat-9")

# chave usada no cálculo -> nome do arquivo (asset) no catálogo
BANDAS = {"red": "red", "nir": "nir08", "swir16": "swir16", "swir22": "swir22", "mascara": "qa_pixel"}

PIXEL_M = 30.0
RECUO_M = PIXEL_M / 2   # o centro do pixel a meio pixel da borda: o pixel inteiro fica dentro da área
MIN_PIXELS = 10         # 0,9 ha (cerca de 2 tarefas) de pixels inteiros, no mínimo

# QA_PIXEL (Collection 2): bit 0 sem dado, 1 nuvem dilatada, 2 cirro, 3 nuvem, 4 sombra de nuvem,
# 5 neve, 6 limpo, 7 água. Vale o pixel limpo, sem nenhum dos outros (água sai, como no SCL do Sentinel-2).
_LIMPO = 1 << 6
_INVALIDOS = (1 << 0) | (1 << 1) | (1 << 2) | (1 << 3) | (1 << 4) | (1 << 5) | (1 << 7)

_PREFIXO = re.compile(r"^L[CTEO]0(\d)_", re.IGNORECASE)


def e_landsat(item_id):
    return _PREFIXO.match(str(item_id)) is not None


def satelite(item_id):
    """"LC08_L2SP_216068_20240910_02_T1" -> "landsat-8"; "S2B_24LUM_..." -> "sentinel-2b"."""
    m = _PREFIXO.match(str(item_id))
    if m:
        return f"landsat-{m.group(1)}"
    m = re.match(r"^S2([A-Z])_", str(item_id), re.IGNORECASE)
    return f"sentinel-2{m.group(1).lower()}" if m else "sentinel-2"


def grupo(item_id):
    """Grupo de sensor para o ajuste: "oli" (Landsat 8 e 9), "tm_etm" (Landsat 5 e 7) ou "sentinel-2"."""
    sat = satelite(item_id)
    if sat in OLI:
        return "oli"
    if sat.startswith("landsat"):
        return "tm_etm"
    return "sentinel-2"


def validos(qa):
    qa = np.asarray(qa).astype("uint16")
    return ((qa & _LIMPO) != 0) & ((qa & _INVALIDOS) == 0)


def escala_offset(item, chave):
    """DN -> reflectância pelo raster:bands do catálogo (Collection 2: DN x 0,0000275 - 0,2)."""
    rb = item.assets[chave].extra_fields.get("raster:bands")
    escala, offset = 2.75e-05, -0.2
    if rb and isinstance(rb, list):
        if rb[0].get("scale") is not None:
            escala = float(rb[0]["scale"])
        if rb[0].get("offset") is not None:
            offset = float(rb[0]["offset"])
    return escala, offset


# ---------------------------------------------------------------- acesso (token anônimo)

class _Token:
    """Token do Planetary Computer, pedido de novo quando faltam menos de 5 minutos para vencer."""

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
    if "?" in href:
        href = href.split("?", 1)[0]
    return f"{href}?{_token.atual()}"


# ---------------------------------------------------------------- busca

def _buscar(cli, geom, inicio, fim, plataformas, nuvem_max):
    if inicio > fim:
        return []
    busca = cli.search(
        collections=[COLECAO],
        intersects=geom.convex_hull.__geo_interface__,
        datetime=f"{inicio.isoformat()}/{fim.isoformat()}",
        query={"platform": {"in": list(plataformas)},
               "landsat:collection_category": {"eq": "T1"},
               "eo:cloud_cover": {"lt": nuvem_max}},
        max_items=None,
    )
    return list(busca.items())


def buscar_cenas(geom, inicio, fim, nuvem_max):
    """Cenas do Landsat 8 e 9 sobre a fazenda entre inicio e fim (datas ou AAAA-MM-DD), a partir de INICIO_OLI."""
    from pystac_client import Client
    inicio = dt.date.fromisoformat(str(inicio)[:10])
    fim = dt.date.fromisoformat(str(fim)[:10])
    vistos, unicos = set(), []
    for it in _buscar(Client.open(STAC_URL), geom, max(inicio, INICIO_OLI), fim, OLI, nuvem_max):
        if it.id not in vistos:
            vistos.add(it.id)
            unicos.append(it)
    return unicos
