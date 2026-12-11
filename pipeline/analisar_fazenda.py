#!/usr/bin/env python3
"""
Histórico de vegetação de uma fazenda a partir do Sentinel-2 (e, com --landsat, do Landsat 8 e 9).

Lê o KML, separa as zonas, busca as cenas Sentinel-2 L2A no catálogo
público Earth Search (AWS), mascara nuvem/sombra pela banda SCL e calcula,
por cena e por zona:

  - NDVI = (NIR - Red) / (NIR + Red)          -> vigor do verde
  - NDTI = (SWIR1 - SWIR2) / (SWIR1 + SWIR2)  -> material seco (palha, capim seco)

Zonas, conforme o KML:
  - KML das áreas, baixado na área técnica ("Baixar KML das áreas"): cada figura
    traz a zona em ExtendedData (fazenda, area_aberta_1, caatinga...), inclusive as
    áreas que o produtor dividiu no mapa. É o KML a usar no dia a dia.
  - KML original da fazenda: fazenda inteira e, se houver uma linha de divisão,
    caatinga x área aberta.

Com --landsat, junta o Landsat 8 e 9 do Planetary Computer (landsat.py), desde abril de 2013, e o põe
na escala do Sentinel-2 com o ajuste medido na própria fazenda (harmonizar.py).

Saídas (na pasta --saida):
  serie_cenas.csv    um registro por cena e zona (o que vai para o sistema; Landsat já ajustado)
  cenas_brutas.csv   o mesmo antes do ajuste entre satélites (a próxima rodada reaproveita daqui)
  ajuste_sensores.csv, comparacao_sensores.png   com --landsat: a reta do ajuste e os pares
  serie_mensal.csv   mediana mensal por zona
  grafico_<zona>.png ano atual x faixa dos anos anteriores
  erros_cenas.csv    cenas que não foram lidas (só existe se houve erro)
  zonas_calculo.json marca das zonas usadas, para reaproveitar as cenas na próxima rodada

Cena que falha (internet caiu, servidor ocupado) é tentada de novo no fim, com menos
conexões. Rodando de novo com a mesma --saida, as cenas já lidas com as mesmas zonas são
reaproveitadas e só as que faltam são baixadas (--refazer calcula tudo de novo).

Observação: são índices, não kg de matéria seca. Biomassa exige calibração
com cortes de campo.

Uso:
  python analisar_fazenda.py campo_formoso_areas_2026-11-18.kml --inicio 2018-01-01 --saida resultado
  python analisar_fazenda.py FazCampoFormoso.kml --inicio 2018-01-01 --saida resultado
  python analisar_fazenda.py campo_formoso_areas_2026-11-18.kml --inicio 2013-01-01 --landsat --saida resultado
"""

import argparse
import datetime as dt
import hashlib
import json
import math
import os
import sys
import time
import xml.etree.ElementTree as ET
from concurrent.futures import ThreadPoolExecutor, as_completed

import numpy as np
import pandas as pd

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import harmonizar  # noqa: E402
import landsat  # noqa: E402

STAC_URL = "https://earth-search.aws.element84.com/v1"
COLECAO = "sentinel-2-l2a"
TAREFA_M2 = 4356.0  # tarefa baiana
# Valores de cada satélite antes do ajuste entre sensores: é deste arquivo que a próxima rodada reaproveita
ARQ_BRUTAS = "cenas_brutas.csv"
# Mude quando o cálculo de processar_cena mudar: as cenas guardadas de rodadas anteriores
# deixam de ser reaproveitadas e são calculadas de novo.
VERSAO_CALCULO = "1"

# SCL: 4 = vegetação, 5 = solo exposto. O resto (nuvem, sombra, água, etc.) sai.
SCL_VALIDOS = (4, 5)
# chave usada no cálculo -> nome do arquivo (asset) no catálogo; "mascara" é a da nuvem (no Landsat, a QA_PIXEL)
BANDAS = {"red": "red", "nir": "nir", "swir16": "swir16", "swir22": "swir22", "mascara": "scl"}

GDAL_ENV = dict(
    GDAL_DISABLE_READDIR_ON_OPEN="EMPTY_DIR",
    CPL_VSIL_CURL_ALLOWED_EXTENSIONS=".tif,.TIF,.tiff",
    GDAL_HTTP_MULTIRANGE="YES",
    GDAL_HTTP_MERGE_CONSECUTIVE_RANGES="YES",
    GDAL_HTTP_MAX_RETRY="4",
    GDAL_HTTP_RETRY_DELAY="2",
    VSI_CACHE="TRUE",
    AWS_NO_SIGN_REQUEST="YES",
)


# ---------------------------------------------------------------- KML / zonas

def ler_kml(caminho):
    """Retorna (poligonos, linhas): listas de (nome, [(lon, lat), ...])."""
    ns = {"k": "http://www.opengis.net/kml/2.2"}
    raiz = ET.parse(caminho).getroot()
    poligonos, linhas = [], []
    for pm in raiz.iter("{http://www.opengis.net/kml/2.2}Placemark"):
        nome_el = pm.find("k:name", ns)
        nome = nome_el.text.strip() if nome_el is not None and nome_el.text else "sem_nome"
        for coords_el in pm.iter("{http://www.opengis.net/kml/2.2}coordinates"):
            pts = []
            for tok in coords_el.text.split():
                partes = tok.split(",")
                pts.append((float(partes[0]), float(partes[1])))
            if len(pts) < 2:
                continue
            fechado = len(pts) >= 4 and math.isclose(pts[0][0], pts[-1][0], abs_tol=1e-9) \
                and math.isclose(pts[0][1], pts[-1][1], abs_tol=1e-9)
            (poligonos if fechado else linhas).append((nome, pts))
    return poligonos, linhas


KML_NS = "{http://www.opengis.net/kml/2.2}"


def ler_zonas_do_sistema(caminho):
    """KML das áreas gerado pelo sistema: {zona: geometria} pelas figuras com
    <Data name="zona">, respeitando buracos e várias partes. None se o KML não
    tem nenhuma (é o KML original da fazenda)."""
    import shapely
    from shapely.geometry import Polygon, MultiPolygon

    def anel(el):
        c = el.find(f".//{KML_NS}coordinates") if el is not None else None
        if c is None or not c.text:
            return []
        return [(float(t.split(",")[0]), float(t.split(",")[1])) for t in c.text.split()]

    zonas, rotulos = {}, {}
    for pm in ET.parse(caminho).getroot().iter(f"{KML_NS}Placemark"):
        zona = None
        for d in pm.iter(f"{KML_NS}Data"):
            if d.get("name") == "zona":
                v = d.find(f"{KML_NS}value")
                zona = v.text.strip() if v is not None and v.text else None
        if not zona:
            continue
        partes = []
        for pol in pm.iter(f"{KML_NS}Polygon"):
            externo = anel(pol.find(f"{KML_NS}outerBoundaryIs"))
            internos = [anel(i) for i in pol.findall(f"{KML_NS}innerBoundaryIs")]
            if len(externo) >= 4:
                partes.append(Polygon(externo, [i for i in internos if len(i) >= 4]))
        if not partes:
            print(f"Aviso: a zona '{zona}' não tem polígono; ignorada.")
            continue
        if zona in zonas:
            sys.exit(f"A zona '{zona}' aparece duas vezes no KML. Baixe o KML das áreas de novo.")
        g = partes[0] if len(partes) == 1 else MultiPolygon(partes)
        # o arredondamento do KML pode juntar dois pontos vizinhos num só
        g = shapely.remove_repeated_points(g)
        zonas[zona] = g if g.is_valid else g.buffer(0)
        nome = pm.find(f"{KML_NS}name")
        rotulos[zona] = nome.text.strip() if nome is not None and nome.text else zona
    if not zonas:
        return None
    if "fazenda" not in zonas:
        from shapely.ops import unary_union
        zonas["fazenda"] = unary_union(list(zonas.values()))
        rotulos["fazenda"] = "Fazenda inteira"
    # o contorno primeiro: processar_cena recorta a imagem por ele
    return {"fazenda": zonas.pop("fazenda"), **zonas}, rotulos


def montar_zonas(caminho_kml):
    """Zonas em WGS84 (shapely) e o nome de cada uma para os gráficos.
    KML das áreas (do sistema): uma zona por figura. KML original: se houver uma
    linha cortando o polígono, a parte menor vira 'caatinga' e a maior 'area_aberta'."""
    from shapely.geometry import Polygon, LineString
    from shapely.ops import split, snap

    do_sistema = ler_zonas_do_sistema(caminho_kml)
    if do_sistema is not None:
        return do_sistema

    poligonos, linhas = ler_kml(caminho_kml)
    if not poligonos:
        sys.exit("Nenhum polígono fechado encontrado no KML.")

    # o maior polígono é a fazenda
    fazenda = max((Polygon(p) for _, p in poligonos), key=lambda g: g.area)
    if not fazenda.is_valid:
        fazenda = fazenda.buffer(0)
    zonas = {"fazenda": fazenda}

    for nome, pts in linhas:
        linha = LineString(pts)
        # prolonga levemente as pontas para garantir que cruza o limite
        linha = _prolongar(linha, 1e-5)
        linha = snap(linha, fazenda.boundary, 1e-6)
        partes = [g for g in split(fazenda, linha).geoms if g.area > 0]
        if len(partes) == 2:
            menor, maior = sorted(partes, key=lambda g: g.area)
            zonas["caatinga"] = menor
            zonas["area_aberta"] = maior
            break
        print(f"Aviso: a linha '{nome}' não dividiu a fazenda em duas partes; ignorada.")
    return zonas, {"fazenda": "Fazenda inteira", "caatinga": "Caatinga", "area_aberta": "Área aberta"}


def _prolongar(linha, d):
    from shapely.geometry import LineString
    c = list(linha.coords)

    def estende(a, b):
        dx, dy = a[0] - b[0], a[1] - b[1]
        n = math.hypot(dx, dy) or 1.0
        return (a[0] + dx / n * d, a[1] + dy / n * d)

    c[0] = estende(c[0], c[1])
    c[-1] = estende(c[-1], c[-2])
    return LineString(c)


def area_m2(geom_wgs84):
    from pyproj import Geod
    a, _ = Geod(ellps="WGS84").geometry_area_perimeter(geom_wgs84)
    return abs(a)


# ---------------------------------------------------------------- cenas

def buscar_cenas(geom, inicio, fim, nuvem_max):
    from pystac_client import Client
    cli = Client.open(STAC_URL)
    busca = cli.search(
        collections=[COLECAO],
        # o contorno convexo basta para achar as cenas e o catálogo recusa ponto repetido ou cerca muito detalhada
        intersects=geom.convex_hull.__geo_interface__,
        datetime=f"{inicio}/{fim}",
        query={"eo:cloud_cover": {"lt": nuvem_max}},
        max_items=None,
    )
    return list(busca.items())


def escala_offset(item, chave):
    """Converte DN em reflectância.
    A partir do baseline 04.00 (2022) a ESA soma 1000 aos valores. O Earth Search
    já desconta esse offset nos arquivos quando earthsearch:boa_offset_applied
    é true; nesse caso o offset de raster:bands não pode ser aplicado de novo
    (aplicar duas vezes deixa o vermelho negativo e o NDVI passa de 1)."""
    asset = item.assets[chave]
    rb = asset.extra_fields.get("raster:bands")
    escala = 1e-4
    if rb and isinstance(rb, list) and rb[0].get("scale") is not None:
        escala = float(rb[0]["scale"])
    if item.properties.get("earthsearch:boa_offset_applied") is True:
        return escala, 0.0
    try:
        b = float(str(item.properties.get("s2:processing_baseline", "00.00")))
    except ValueError:
        b = 0.0
    return escala, (-0.1 if b >= 4.0 else 0.0)


def epsg_do_item(item):
    for k in ("proj:epsg", "proj:code"):
        v = item.properties.get(k)
        if v:
            return int(str(v).split(":")[-1])
    v = item.assets["red"].extra_fields.get("proj:epsg")
    if v:
        return int(v)
    raise ValueError(f"sem EPSG em {item.id}")


def validos_scl(scl):
    return np.isin(scl, SCL_VALIDOS)


def processar_cena(hrefs, escalas, epsg, zonas_wgs84, validos=validos_scl, recuo_m=0.0, min_pixels=1):
    """Lê as bandas só sobre a fazenda e devolve {zona: dict de métricas}.
    hrefs/escalas: dicionários por chave em BANDAS. validos: máscara de nuvem -> pixels que valem.
    recuo_m: só contam os pixels a essa distância da borda para dentro (Landsat: meio pixel, para o
    pixel caber inteiro na área); zona com menos de min_pixels assim fica sem leitura (0% limpa)."""
    import rasterio
    from rasterio.windows import from_bounds
    from rasterio.enums import Resampling
    from rasterio.features import geometry_mask
    import shapely
    from pyproj import Transformer

    tr = Transformer.from_crs(4326, epsg, always_xy=True)

    def para_utm(coords):
        x, y = tr.transform(coords[:, 0], coords[:, 1])
        return np.column_stack([x, y])

    zonas = {n: shapely.transform(g, para_utm) for n, g in zonas_wgs84.items()}
    minx, miny, maxx, maxy = zonas["fazenda"].buffer(30).bounds

    with rasterio.Env(**GDAL_ENV):
        # grade definida pela banda red (10 m no Sentinel-2, 30 m no Landsat)
        with rasterio.open(hrefs["red"]) as ds:
            if ds.crs is None or ds.transform.is_identity:
                # cabeçalho do arquivo não veio inteiro (conexão ruim): melhor falhar e tentar de novo
                raise IOError("arquivo sem georreferência (leitura incompleta)")
            win = from_bounds(minx, miny, maxx, maxy, ds.transform).round_offsets().round_lengths()
            red = ds.read(1, window=win).astype("float32")
            transform = ds.window_transform(win)
            forma = red.shape
            bounds = rasterio.windows.bounds(win, ds.transform)

        def ler(chave, reamostragem):
            with rasterio.open(hrefs[chave]) as ds:
                w = from_bounds(*bounds, ds.transform)
                return ds.read(1, window=w, out_shape=forma, resampling=reamostragem,
                               boundless=True, fill_value=0).astype("float32")

        nir = ler("nir", Resampling.nearest)
        sw1 = ler("swir16", Resampling.bilinear)
        sw2 = ler("swir22", Resampling.bilinear)
        mascara = ler("mascara", Resampling.nearest)

    def refl(arr, chave):
        s, o = escalas[chave]
        out = arr * s + o
        out[arr == 0] = np.nan  # nodata
        return out

    red, nir, sw1, sw2 = refl(red, "red"), refl(nir, "nir"), refl(sw1, "swir16"), refl(sw2, "swir22")
    with np.errstate(divide="ignore", invalid="ignore"):
        ndvi = (nir - red) / (nir + red)
        ndti = (sw1 - sw2) / (sw1 + sw2)
    fisico = (red > 0) & (nir > 0) & (sw1 > 0) & (sw2 > 0)  # reflectância negativa = pixel inválido
    valido = validos(mascara) & fisico & np.isfinite(ndvi) & np.isfinite(ndti)

    resultado = {}
    for nome, g in zonas.items():
        dentro = geometry_mask([g.__geo_interface__], out_shape=forma, transform=transform, invert=True)
        total = int(dentro.sum())
        if total == 0:
            # a zona está inteira dentro do recorte, então tem pixel; zero é máscara que falhou
            # (já apareceu um NotGeoreferencedWarning no rasterize). Falha para tentar de novo.
            raise IOError(f"máscara vazia na zona {nome}")
        if recuo_m:
            # pixels_zona continua o da zona inteira; o % limpo é sobre os pixels que cabem inteiros nela
            interna = g.buffer(-recuo_m)
            dentro = (np.zeros(forma, dtype=bool) if interna.is_empty else
                      geometry_mask([interna.__geo_interface__], out_shape=forma, transform=transform, invert=True))
        base = int(dentro.sum())
        if base < min_pixels:
            # área pequena demais para o pixel deste satélite: sem leitura
            resultado[nome] = {"pixels_zona": total, "pixels_validos_pct": 0.0, "ndvi": np.nan, "ndti": np.nan,
                               "ndvi_p25": np.nan, "ndvi_p75": np.nan}
            continue
        ok = dentro & valido
        n = int(ok.sum())
        resultado[nome] = {
            "pixels_zona": total,
            "pixels_validos_pct": round(100.0 * n / base, 1),
            "ndvi": float(np.nanmedian(ndvi[ok])) if n else np.nan,
            "ndti": float(np.nanmedian(ndti[ok])) if n else np.nan,
            "ndvi_p25": float(np.nanpercentile(ndvi[ok], 25)) if n else np.nan,
            "ndvi_p75": float(np.nanpercentile(ndvi[ok], 75)) if n else np.nan,
        }
    return resultado


def _tarefa(item, zonas):
    if landsat.e_landsat(item.id):
        # o token do link vence em minutos: assina na hora de ler (e de novo a cada tentativa)
        hrefs = {k: landsat.assinar(item.assets[v].href) for k, v in landsat.BANDAS.items()}
        escalas = {k: landsat.escala_offset(item, v) for k, v in landsat.BANDAS.items() if k != "mascara"}
        r = processar_cena(hrefs, escalas, epsg_do_item(item), zonas, validos=landsat.validos,
                           recuo_m=landsat.RECUO_M, min_pixels=landsat.MIN_PIXELS)
    else:
        hrefs = {k: item.assets[v].href for k, v in BANDAS.items()}
        escalas = {k: escala_offset(item, v) for k, v in BANDAS.items() if k != "mascara"}
        r = processar_cena(hrefs, escalas, epsg_do_item(item), zonas)
    data = item.datetime.date() if item.datetime else dt.date.fromisoformat(item.properties["datetime"][:10])
    linhas = []
    for zona, m in r.items():
        linhas.append({"data": data.isoformat(), "item": item.id, "satelite": landsat.satelite(item.id),
                       "nuvem_cena_pct": item.properties.get("eo:cloud_cover"), "zona": zona, **m})
    return linhas


def arquivos_publicos(item, bandas=tuple(BANDAS.values())):
    """True se todas as bandas estão nos COGs públicos (https). Algumas cenas reprocessadas
    pela ESA (baseline 05, ..._1_L2A de 2018 em diante) só existem no bucket pago
    s3://sentinel-s2-l2a, em JPEG2000: não dá para ler sem conta da AWS."""
    return all(v in item.assets and item.assets[v].href.startswith("https://") for v in bandas)


def pular_cenas_pagas(itens, bandas=tuple(BANDAS.values())):
    """Tira as cenas que só existem no armazenamento pago (não contam como erro) e avisa se
    outra versão do mesmo dia entra no lugar."""
    sem_arquivo = [it for it in itens if not arquivos_publicos(it, bandas)]
    if not sem_arquivo:
        return itens
    itens = [it for it in itens if arquivos_publicos(it, bandas)]
    datas_ok = {str(it.datetime.date()) for it in itens if it.datetime}
    print(f"  {len(sem_arquivo)} cenas puladas: só existem no armazenamento pago da AWS")
    for it in sem_arquivo:
        outra = "outra versão do mesmo dia entra" if it.datetime and str(it.datetime.date()) in datas_ok \
            else "sem outra versão no dia"
        print(f"    {it.id} ({outra})")
    return itens


def _tarefa_com_espera(item, zonas, tentativas=2, espera=5):
    """Tenta a cena de novo depois de uma pausa curta: tropeço de rede costuma passar."""
    for n in range(tentativas):
        try:
            return _tarefa(item, zonas)
        except Exception:
            if n == tentativas - 1:
                raise
            time.sleep(espera)


def processar_itens(itens, zonas, workers, rodadas_extras=3):
    """Processa as cenas em paralelo. As que falham voltam para o fim, em novas rodadas
    com menos conexões e uma pausa antes (internet que caiu pode voltar).
    Devolve (registros, falhas) com falhas = {item: mensagem do último erro}."""
    registros, falhas = [], {}
    pendentes = list(itens)
    for rodada in range(rodadas_extras + 1):
        if rodada:
            pausa = 30 * rodada
            workers = max(1, workers // 2)
            print(f"\n  {len(pendentes)} cenas falharam; tentando de novo em {pausa} s "
                  f"({workers} por vez, rodada {rodada} de {rodadas_extras})...")
            time.sleep(pausa)
        falhas = {}
        with ThreadPoolExecutor(max_workers=workers) as ex:
            futuros = {ex.submit(_tarefa_com_espera, it, zonas): it for it in pendentes}
            for i, f in enumerate(as_completed(futuros), 1):
                it = futuros[f]
                try:
                    registros.extend(f.result())
                except Exception as e:  # cena com problema não derruba a série
                    falhas[it] = str(e)
                    if len(falhas) <= 5:
                        print(f"  erro em {it.id}: {e}")
                    elif len(falhas) == 6:
                        print("  (mais erros; a lista sai em erros_cenas.csv)")
                if i % 25 == 0 or i == len(futuros):
                    print(f"  {i}/{len(futuros)} cenas processadas, {len(falhas)} com erro")
        if not falhas:
            break
        pendentes = list(falhas)
    return registros, falhas


# ---------------------------------------------------------------- reaproveitar rodadas anteriores

def marcas_das_zonas(zonas):
    """Uma marca por zona: muda se o desenho da zona ou o cálculo mudar."""
    return {n: hashlib.sha1(f"{VERSAO_CALCULO}|{g.wkb_hex}".encode()).hexdigest()[:16]
            for n, g in zonas.items()}


def carregar_anteriores(pasta, marcas):
    """Linhas da rodada anterior que podem ser reaproveitadas: {item: [linhas]}, com os valores de cada
    satélite antes do ajuste (cenas_brutas.csv). Só entra a cena que tem todas as zonas atuais, cada uma
    com o mesmo desenho de antes. Pasta de versão antiga (sem cenas_brutas.csv): o serie_cenas.csv dela
    só tinha Sentinel-2, que não passa por ajuste; dele só o Sentinel-2 é reaproveitado."""
    csv = os.path.join(pasta, ARQ_BRUTAS)
    so_sentinel = False
    if not os.path.exists(csv):
        csv, so_sentinel = os.path.join(pasta, "serie_cenas.csv"), True
    meta = os.path.join(pasta, "zonas_calculo.json")
    if not os.path.exists(csv):
        return {}
    if not os.path.exists(meta):
        print("  serie_cenas.csv anterior sem zonas_calculo.json (versão antiga do script): calculando tudo.")
        return {}
    try:
        with open(meta, encoding="utf-8") as fh:
            antigas = json.load(fh).get("zonas", {})
        df = pd.read_csv(csv, dtype={"data": str, "item": str, "zona": str})
    except (OSError, ValueError) as e:
        print(f"  não deu para ler a rodada anterior ({e}): calculando tudo.")
        return {}
    iguais = {n for n, m in marcas.items() if antigas.get(n) == m}
    if iguais != set(marcas):
        mudaram = sorted(set(marcas) - iguais)
        print(f"  zonas novas ou redesenhadas ({', '.join(mudaram)}): calculando tudo.")
        return {}
    df = df[df["zona"].isin(iguais)]
    if so_sentinel:
        df = df[~df["item"].map(landsat.e_landsat)]
    if "satelite" not in df.columns:
        df["satelite"] = df["item"].map(landsat.satelite)
    guardadas = {}
    for item, g in df.groupby("item"):
        # pixels_zona 0 é máscara que falhou numa versão anterior: essa cena é calculada de novo
        if set(g["zona"]) == iguais and (g["pixels_zona"] > 0).all():
            guardadas[item] = g.to_dict("records")
    return guardadas


def gravar_marcas(pasta, marcas):
    with open(os.path.join(pasta, "zonas_calculo.json"), "w", encoding="utf-8") as fh:
        json.dump({"versao_calculo": VERSAO_CALCULO, "zonas": marcas}, fh, ensure_ascii=False, indent=2)


# ---------------------------------------------------------------- séries e gráficos

def consolidar(df, min_validos):
    """Filtra cenas com pouca área limpa e remove duplicatas do mesmo dia
    (tiles sobrepostos / reprocessamentos / dois satélites), ficando com uma só."""
    df = df[df["pixels_validos_pct"] >= min_validos].copy()
    # No mesmo dia, o Sentinel-2 (pixel de 10 m) vem antes do Landsat; entre os do mesmo satélite, a mais limpa.
    # Desempate fixo: com a mesma área limpa, fica a cena de menor id (_0 antes de _1). Sem isso a escolha
    # dependia da ordem em que as threads terminavam, e o sistema web não conseguia repetir a mesma mediana.
    df["_landsat"] = df["item"].map(landsat.e_landsat)
    df = (df.sort_values(["_landsat", "pixels_validos_pct", "item"], ascending=[True, False, True], kind="mergesort")
            .drop_duplicates(["data", "zona"]).drop(columns="_landsat"))
    df["data"] = pd.to_datetime(df["data"])
    df = df.sort_values(["zona", "data"])
    df["ano"] = df["data"].dt.year
    df["mes"] = df["data"].dt.month
    mensal = (df.groupby(["zona", "ano", "mes"])
                .agg(ndvi=("ndvi", "median"), ndti=("ndti", "median"), cenas=("ndvi", "size"))
                .reset_index())
    return df, mensal


def graficos(mensal, pasta, ano_atual, titulo_fazenda, rotulos):
    import matplotlib
    matplotlib.use("Agg")
    import matplotlib.pyplot as plt

    meses = ["Jan", "Fev", "Mar", "Abr", "Mai", "Jun", "Jul", "Ago", "Set", "Out", "Nov", "Dez"]
    arquivos = []
    for zona in mensal["zona"].unique():
        z = mensal[mensal["zona"] == zona]
        hist = z[z["ano"] < ano_atual]
        atual = z[z["ano"] == ano_atual].set_index("mes")
        if hist.empty:
            continue
        anos = f"{int(hist['ano'].min())}–{int(hist['ano'].max())}"
        fig, eixos = plt.subplots(2, 1, figsize=(9, 7), sharex=True)
        for ax, ind, nome in ((eixos[0], "ndvi", "NDVI · verde"), (eixos[1], "ndti", "NDTI · material seco")):
            g = hist.groupby("mes")[ind]
            q25, med, q75 = g.quantile(0.25), g.median(), g.quantile(0.75)
            ax.fill_between(q25.index, q25.values, q75.values, color="#9DB9D6", alpha=0.45,
                            label=f"Faixa normal {anos} (25–75%)")
            ax.plot(med.index, med.values, color="#3E6E96", lw=1.6, ls="--", label=f"Mediana {anos}")
            if not atual.empty:
                ax.plot(atual.index, atual[ind].values, color="#B5541B", lw=2.4, marker="o", label=str(ano_atual))
            ax.set_ylabel(nome)
            ax.grid(alpha=0.25)
            ax.spines[["top", "right"]].set_visible(False)
        eixos[1].set_xticks(range(1, 13), meses)
        eixos[0].legend(loc="upper right", fontsize=8, frameon=False)
        fig.suptitle(f"{titulo_fazenda} · {rotulos.get(zona, zona)}", fontsize=12, x=0.02, ha="left")
        fig.tight_layout()
        arq = os.path.join(pasta, f"grafico_{zona}.png")
        fig.savefig(arq, dpi=140)
        plt.close(fig)
        arquivos.append(arq)
    return arquivos


def resumo_texto(mensal, ano_atual):
    """Compara o último mês com dados do ano atual contra o histórico do mesmo mês."""
    linhas = []
    for zona in mensal["zona"].unique():
        z = mensal[mensal["zona"] == zona]
        atual = z[z["ano"] == ano_atual]
        if atual.empty:
            continue
        ult = atual.sort_values("mes").iloc[-1]
        hist = z[(z["ano"] < ano_atual) & (z["mes"] == ult["mes"])]
        if hist.empty:
            continue
        med = hist["ndvi"].median()
        dif = 100.0 * (ult["ndvi"] - med) / med if med else float("nan")
        pior = (hist["ndvi"] < ult["ndvi"]).sum()
        linhas.append(f"- {zona}: NDVI de {int(ult['mes']):02d}/{ano_atual} = {ult['ndvi']:.2f}, "
                      f"mediana histórica do mês = {med:.2f} ({dif:+.0f}%). "
                      f"Em {pior} de {len(hist)} anos anteriores esse mês teve NDVI menor.")
    return "\n".join(linhas)


# ---------------------------------------------------------------- main

def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("kml")
    ap.add_argument("--inicio", default="2018-01-01")
    ap.add_argument("--fim", default=dt.date.today().isoformat())
    ap.add_argument("--nuvem", type=float, default=60, help="nuvem máxima da cena inteira (%%)")
    ap.add_argument("--min-validos", type=float, default=80, help="%% mínimo da zona sem nuvem")
    ap.add_argument("--landsat", action="store_true",
                    help="junta o Landsat 8 e 9 (desde abril de 2013), passado para a escala do Sentinel-2 "
                         "com o ajuste medido na própria fazenda (ajuste_sensores.csv)")
    ap.add_argument("--workers", type=int, default=8)
    ap.add_argument("--refazer", action="store_true",
                    help="calcula todas as cenas de novo, sem reaproveitar a rodada anterior da --saida")
    ap.add_argument("--saida", default="resultado")
    ap.add_argument("--so-zonas", action="store_true", help="só mostra as zonas e áreas, sem baixar imagens")
    ap.add_argument("--diagnostico", action="store_true", help="mostra os metadados de conversão das 5 primeiras cenas")
    a = ap.parse_args()

    os.makedirs(a.saida, exist_ok=True)
    zonas, rotulos = montar_zonas(a.kml)
    titulo = os.path.splitext(os.path.basename(a.kml))[0]

    print("Zonas:")
    for n, g in zonas.items():
        m2 = area_m2(g)
        nome = f" ({rotulos[n]})" if rotulos.get(n, n) != n else ""
        print(f"  {n:12s} {m2 / 1e4:8.1f} ha  {m2 / TAREFA_M2:8.1f} tarefas{nome}")
    if a.so_zonas:
        return

    print(f"Buscando cenas {a.inicio} → {a.fim} (nuvem < {a.nuvem}%)...")
    itens = buscar_cenas(zonas["fazenda"], a.inicio, a.fim, a.nuvem)
    print(f"  {len(itens)} cenas encontradas")

    itens = pular_cenas_pagas(itens)

    if a.landsat:
        print(f"Buscando cenas Landsat {a.inicio} → {a.fim} (nuvem < {a.nuvem}%, só Tier 1)...")
        itens_landsat = landsat.buscar_cenas(zonas["fazenda"], a.inicio, a.fim, a.nuvem)
        por_sat = pd.Series([landsat.satelite(it.id) for it in itens_landsat], dtype=str).value_counts().sort_index()
        print("  " + (", ".join(f"{sat}: {n}" for sat, n in por_sat.items()) or "nenhuma"))
        itens += itens_landsat

    if a.diagnostico:
        for it in [it for it in itens if not landsat.e_landsat(it.id)][:5]:
            rb = it.assets["red"].extra_fields.get("raster:bands")
            print(f"  {it.id}: baseline={it.properties.get('s2:processing_baseline')} "
                  f"offset_aplicado={it.properties.get('earthsearch:boa_offset_applied')} "
                  f"raster:bands={rb} -> usado={escala_offset(it, 'red')}")

    marcas = marcas_das_zonas(zonas)
    guardadas = {} if a.refazer else carregar_anteriores(a.saida, marcas)
    registros = [linha for it in itens for linha in guardadas.get(it.id, [])]
    faltam = [it for it in itens if it.id not in guardadas]
    if len(faltam) < len(itens):
        print(f"  {len(itens) - len(faltam)} cenas reaproveitadas da rodada anterior; faltam {len(faltam)}")

    novos, falhas = processar_itens(faltam, zonas, a.workers) if faltam else ([], {})
    registros.extend(novos)

    if not registros:
        sys.exit("Nenhuma cena processada. Confira a internet e rode de novo.")

    bruto = pd.DataFrame(registros).sort_values(["zona", "data", "item"])
    bruto.to_csv(os.path.join(a.saida, ARQ_BRUTAS), index=False)
    gravar_marcas(a.saida, marcas)
    serie, ajuste, avisos = harmonizar.montar_serie(bruto, a.min_validos)
    arq_ajuste = os.path.join(a.saida, "ajuste_sensores.csv")
    arqs_ajuste = []
    if ajuste is not None:
        ajuste.to_csv(arq_ajuste, index=False)
        arqs_ajuste = [arq_ajuste] + harmonizar.grafico(bruto, ajuste, a.saida, a.min_validos)
    elif os.path.exists(arq_ajuste):
        os.remove(arq_ajuste)
    serie.to_csv(os.path.join(a.saida, "serie_cenas.csv"), index=False)
    arq_erros = os.path.join(a.saida, "erros_cenas.csv")
    if falhas:
        pd.DataFrame([{"item": it.id, "data": str(it.datetime.date()) if it.datetime else "", "erro": msg}
                      for it, msg in falhas.items()]).sort_values("item").to_csv(arq_erros, index=False)
    elif os.path.exists(arq_erros):
        os.remove(arq_erros)
    df, mensal = consolidar(serie, a.min_validos)
    mensal.to_csv(os.path.join(a.saida, "serie_mensal.csv"), index=False)

    ano_atual = int(a.fim[:4])
    arqs = graficos(mensal, a.saida, ano_atual, titulo, rotulos)
    print(f"\nCenas úteis: {df['data'].nunique()} datas (de {len(itens)}), erros: {len(falhas)}")
    por_ano = df.drop_duplicates("data").groupby("ano").size()
    print("Datas úteis por ano: " + ", ".join(f"{ano}: {n}" for ano, n in por_ano.items()))
    if a.landsat:
        por_sat = df.drop_duplicates("data")["item"].map(landsat.satelite).value_counts().sort_index()
        print("Datas úteis por satélite: " + ", ".join(f"{sat}: {n}" for sat, n in por_sat.items()))
        print(harmonizar.resumo(ajuste))
    for aviso in avisos:
        print(f"ATENÇÃO: {aviso}")
    if (df["ndvi"] > 1).any() or (df["ndvi"] < -1).any():
        print("ATENÇÃO: há NDVI fora de [-1, 1]; rode de novo com --diagnostico e me mande a saída.")
    print(resumo_texto(mensal, ano_atual))
    print("\nArquivos:", ", ".join([os.path.join(a.saida, f) for f in ("serie_cenas.csv", "serie_mensal.csv")] + arqs + arqs_ajuste))
    if falhas:
        print(f"\nATENÇÃO: {len(falhas)} de {len(itens)} cenas não foram lidas (lista em {arq_erros}).\n"
              "O histórico está incompleto e a comparação acima pode estar errada. Rode o mesmo comando de novo:\n"
              "as cenas já lidas são reaproveitadas e só as que faltam são baixadas. Envie ao sistema depois disso.")
        sys.exit(2)


if __name__ == "__main__":
    main()