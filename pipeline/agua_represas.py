#!/usr/bin/env python3
"""
Espelho d'água das represas da fazenda pelo Sentinel-2.

Em cada cena sem nuvem sobre a fazenda, marca como água o pixel com MNDWI > 0
(MNDWI = (verde - SWIR1) / (verde + SWIR1), que separa bem água de solo e
vegetação, inclusive água barrenta). Com todas as cenas:

  1. Acha as represas (além das desenhadas no KML com "represa", "açude",
     "aguada" ou "barreiro" no nome): pixels que estiveram com água em pelo menos 25% das
     fotos limpas (água que fica, não chão molhado de uma chuva). A represa é
     a mancha onde já houve água (5% das fotos ou mais) em volta desse miolo:
     o tamanho dela cheia. Manchas menores que 500 m² são ignoradas (5 pixels).
  2. Mede, em cada cena, quanto da represa estava com água.

Saídas (na pasta --saida):
  represas.csv     nome, área cheia (m²) e o desenho (WKT, lon/lat). Rodadas
                   seguintes reaproveitam este arquivo para os nomes não
                   mudarem; apague-o (ou use --detectar) para achar de novo.
  serie_agua.csv   um registro por cena e represa: pixels da represa, % sem
                   nuvem, pixels com água e área de água (m²).

O satélite vê a superfície, não a profundidade: o volume é estimado no sistema,
com a profundidade que o produtor informa.

Uso:
  python agua_represas.py FazCampoFormoso.kml --inicio 2018-01-01 --saida resultado
  python agua_represas.py FazCampoFormoso.kml --margem 500     # também até 500 m fora do desenho
"""

import argparse
import csv
import datetime as dt
import os
import sys
from concurrent.futures import ThreadPoolExecutor, as_completed

import numpy as np

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from analisar_fazenda import GDAL_ENV, buscar_cenas, escala_offset, ler_kml, montar_zonas, pular_cenas_pagas  # noqa: E402

# Polígono do KML com uma destas palavras no nome é represa (o sistema faz o mesmo ao importar o KML)
PALAVRAS_REPRESA = ("represa", "acude", "aguada", "barreiro", "barragem", "lagoa", "tanque")

PIXEL_M = 10.0
BANDAS_AGUA = ("green", "swir16", "scl")
# SCL inválido: sem dado, saturado, sombra de nuvem, nuvem média/alta, cirro, neve
SCL_INVALIDOS = (0, 1, 3, 8, 9, 10, 11)
LIMIAR_MNDWI = 0.0
FREQ_MIOLO = 0.25
FREQ_EXTENSAO = 0.05
MIN_OBSERVACOES = 10
AREA_MINIMA_M2 = 500.0


def grade_da_fazenda(fazenda_wgs84, margem_m=0.0):
    """Grade fixa de 10 m em UTM sobre a fazenda (+ margem + 50 m), igual para todas as cenas e tiles."""
    import shapely
    from pyproj import CRS, Transformer
    from rasterio.transform import from_origin

    lon, lat = fazenda_wgs84.centroid.x, fazenda_wgs84.centroid.y
    zona = int((lon + 180) // 6) + 1
    crs = CRS.from_epsg((32700 if lat < 0 else 32600) + zona)
    tr = Transformer.from_crs(4326, crs, always_xy=True)
    utm = shapely.transform(fazenda_wgs84, lambda c: np.column_stack(tr.transform(c[:, 0], c[:, 1])))
    minx, miny, maxx, maxy = utm.buffer(margem_m + 50).bounds
    minx, miny = np.floor(minx / PIXEL_M) * PIXEL_M, np.floor(miny / PIXEL_M) * PIXEL_M
    largura, altura = int(np.ceil((maxx - minx) / PIXEL_M)), int(np.ceil((maxy - miny) / PIXEL_M))
    transform = from_origin(minx, miny + altura * PIXEL_M, PIXEL_M, PIXEL_M)
    return crs, transform, (altura, largura), utm, tr


def ler_cena(item, crs, transform, forma):
    """(valido, agua) na grade da fazenda, ou None se a cena não cobre a fazenda."""
    import rasterio
    from rasterio.enums import Resampling
    from rasterio.vrt import WarpedVRT

    def ler(chave, reamostragem):
        with rasterio.open(item.assets[chave].href) as ds, WarpedVRT(
                ds, crs=crs, transform=transform, width=forma[1], height=forma[0], resampling=reamostragem) as vrt:
            return vrt.read(1).astype("float32")

    with rasterio.Env(**GDAL_ENV):
        verde = ler("green", Resampling.bilinear)
        swir = ler("swir16", Resampling.bilinear)
        scl = ler("scl", Resampling.nearest)

    (sv, ov), (ss, os_) = escala_offset(item, "green"), escala_offset(item, "swir16")
    sem_dado = (verde == 0) | (swir == 0)
    verde, swir = verde * sv + ov, swir * ss + os_
    with np.errstate(divide="ignore", invalid="ignore"):
        mndwi = (verde - swir) / (verde + swir)
    valido = ~sem_dado & ~np.isin(scl, SCL_INVALIDOS) & np.isfinite(mndwi) & (verde > 0) & (swir > 0)
    if not valido.any():
        return None
    return valido, valido & (mndwi > LIMIAR_MNDWI)


def poligonos(mascara, transform):
    """Polígonos (UTM) das manchas da máscara."""
    from rasterio.features import shapes
    from shapely.geometry import shape
    return [shape(g) for g, v in shapes(mascara.astype("uint8"), mask=mascara, transform=transform, connectivity=8) if v == 1]


def detectar(cenas, dentro, transform):
    """Represas pela frequência de água: [(poligono_utm, area_m2)] da maior para a menor."""
    validos = np.zeros(dentro.shape, dtype="int32")
    aguas = np.zeros(dentro.shape, dtype="int32")
    for _, _, _, valido, agua in cenas:
        validos += valido
        aguas += agua
    with np.errstate(divide="ignore", invalid="ignore"):
        freq = np.where(validos >= MIN_OBSERVACOES, aguas / np.maximum(validos, 1), 0.0)
    miolos = poligonos(dentro & (freq >= FREQ_MIOLO), transform)
    represas = []
    for mancha in poligonos(dentro & (freq >= FREQ_EXTENSAO), transform):
        if mancha.area >= AREA_MINIMA_M2 and any(mancha.intersects(m) for m in miolos):
            represas.append((mancha.buffer(0), mancha.area))
    return sorted(represas, key=lambda r: -r[1])


def salvar_represas(caminho, represas_utm, crs, fazenda_utm):
    """
    represas.csv com o desenho em lon/lat (WGS84 ≈ SIRGAS 2000 nesta escala). As de dentro do desenho da fazenda
    vêm primeiro (represa_1, represa_2...); as achadas só por causa da --margem, fora da cerca, ficam como
    represa_fora_1... (o sistema importa essas desativadas). Devolve [(nome, área m², distância da cerca em m)].
    """
    import shapely
    from pyproj import Transformer
    tr = Transformer.from_crs(crs, 4326, always_xy=True)
    dentro = [(g, a) for g, a in represas_utm if g.intersects(fazenda_utm)]
    fora = [(g, a) for g, a in represas_utm if not g.intersects(fazenda_utm)]
    nomes = [(f"represa_{i}", g, a) for i, (g, a) in enumerate(dentro, 1)] + [(f"represa_fora_{i}", g, a) for i, (g, a) in enumerate(fora, 1)]
    with open(caminho, "w", newline="", encoding="utf-8") as f:
        escrita = csv.writer(f)
        escrita.writerow(["nome", "area_cheia_m2", "wkt"])
        for nome, g, area in nomes:
            lonlat = shapely.transform(g, lambda c: np.column_stack(tr.transform(c[:, 0], c[:, 1])))
            escrita.writerow([nome, round(area), shapely.to_wkt(lonlat, rounding_precision=7)])
    return [(nome, area, g.distance(fazenda_utm)) for nome, g, area in nomes]


def ler_represas(caminho, tr_utm):
    import shapely
    represas = []
    with open(caminho, newline="", encoding="utf-8") as f:
        for linha in csv.DictReader(f):
            g = shapely.from_wkt(linha["wkt"])
            utm = shapely.transform(g, lambda c: np.column_stack(tr_utm.transform(c[:, 0], c[:, 1])))
            represas.append((linha["nome"], utm, float(linha["area_cheia_m2"])))
    return represas


def margem_das_represas(represas, fazenda_utm):
    """Quantos metros fora da cerca vai o ponto mais distante das represas (0 se todas ficam dentro), com folga de um pixel."""
    from shapely.geometry import Point
    longe = 0.0
    for _, g, _ in represas:
        if fazenda_utm.contains(g):
            continue
        for parte in getattr(g, "geoms", [g]):
            longe = max(longe, max(Point(c).distance(fazenda_utm) for c in parte.exterior.coords))
    return float(np.ceil(longe + PIXEL_M)) if longe > 0 else 0.0


def nome_de_zona(nome):
    """"Açude do Meio" → "acude_do_meio", como o sistema compara os nomes."""
    import re
    import unicodedata
    sem_acento = "".join(c for c in unicodedata.normalize("NFD", nome.strip().lower()) if unicodedata.category(c) != "Mn")
    return re.sub("[^a-z0-9]+", "_", sem_acento).strip("_")


def represas_do_kml(caminho_kml, tr_utm):
    """Represas desenhadas no KML (pelo nome do polígono): [(nome, poligono_utm, area_m2)]."""
    import shapely
    from shapely.geometry import Polygon
    represas = []
    for nome, pts in ler_kml(caminho_kml)[0]:
        zona = nome_de_zona(nome)
        if any(p in zona for p in PALAVRAS_REPRESA):
            g = Polygon(pts)
            utm = shapely.transform(g if g.is_valid else g.buffer(0), lambda c: np.column_stack(tr_utm.transform(c[:, 0], c[:, 1])))
            represas.append((zona, utm, utm.area))
    return represas


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("kml")
    ap.add_argument("--inicio", default="2018-01-01")
    ap.add_argument("--fim", default=dt.date.today().isoformat())
    ap.add_argument("--nuvem", type=float, default=60, help="nuvem máxima da cena inteira (%%)")
    ap.add_argument("--workers", type=int, default=8)
    ap.add_argument("--saida", default="resultado")
    ap.add_argument("--detectar", action="store_true", help="acha as represas de novo, mesmo com represas.csv na pasta")
    ap.add_argument("--margem", type=float, default=0, help="procura represas também até tantos metros fora do desenho da fazenda "
                    "(aguada vizinha onde o gado bebe)")
    a = ap.parse_args()

    from rasterio.features import geometry_mask

    os.makedirs(a.saida, exist_ok=True)
    fazenda = montar_zonas(a.kml)[0]["fazenda"]
    crs, transform, forma, fazenda_utm, tr_utm = grade_da_fazenda(fazenda, a.margem)
    caminho_represas = os.path.join(a.saida, "represas.csv")
    # Reaproveitando o represas.csv: a grade precisa alcançar todas as represas dele, inclusive a achada com --margem
    # numa rodada anterior. Sem isso a represa fora do alcance fica com zero pixels.
    if not a.detectar and os.path.exists(caminho_represas):
        precisa = margem_das_represas(ler_represas(caminho_represas, tr_utm), fazenda_utm)
        if precisa > a.margem:
            print(f"As represas de {caminho_represas} vão até {precisa:.0f} m fora da cerca: usando --margem {precisa:.0f}.")
            a.margem = precisa
            crs, transform, forma, fazenda_utm, tr_utm = grade_da_fazenda(fazenda, a.margem)
    dentro = geometry_mask([fazenda_utm.buffer(a.margem).__geo_interface__], out_shape=forma, transform=transform, invert=True)

    print(f"Buscando cenas {a.inicio} → {a.fim} (nuvem < {a.nuvem}%)...")
    itens = buscar_cenas(fazenda, a.inicio, a.fim, a.nuvem)
    print(f"  {len(itens)} cenas encontradas")
    itens = pular_cenas_pagas(itens, BANDAS_AGUA)

    porDia, erros = {}, 0
    with ThreadPoolExecutor(max_workers=a.workers) as ex:
        futuros = {ex.submit(ler_cena, it, crs, transform, forma): it for it in itens}
        for i, f in enumerate(as_completed(futuros), 1):
            it = futuros[f]
            try:
                r = f.result()
            except Exception as e:  # noqa: BLE001 - cena com problema não derruba a série
                erros += 1
                if erros <= 5:
                    print(f"  erro em {it.id}: {e}")
                r = None
            if r is not None:
                valido, agua = r
                data = (it.datetime.date() if it.datetime else dt.date.fromisoformat(it.properties["datetime"][:10])).isoformat()
                # Mesmo dia (duas versões ou dois tiles): fica a de mais área limpa e, empatando, a de menor id
                chave = (int((valido & dentro).sum()), [-ord(c) for c in it.id])
                if data not in porDia or chave > porDia[data][0]:
                    porDia[data] = (chave, (data, it.id, it.properties.get("eo:cloud_cover"), valido & dentro, agua & dentro))
            if i % 25 == 0 or i == len(futuros):
                print(f"  {i}/{len(futuros)} cenas processadas")
    cenas = [v[1] for _, v in sorted(porDia.items())]
    if not cenas:
        sys.exit("Nenhuma cena processada.")

    if a.detectar or not os.path.exists(caminho_represas):
        achadas = salvar_represas(caminho_represas, detectar(cenas, dentro, transform), crs, fazenda_utm)
        print(f"{len(achadas)} represa(s) achada(s) e gravada(s) em {caminho_represas}.")
        for nome, area, distancia in achadas:
            if distancia > 0:
                print(f"  ATENÇÃO: {nome} ({area / 1e4:.2f} ha) fica fora da fazenda, a {distancia:.0f} m da cerca (achada pela --margem).")
        if achadas and all(d > 0 for _, _, d in achadas):
            print("  Dentro da fazenda o satélite não achou água parada. Represa pequena ou coberta de mato: desenhe no KML "
                  "com \"represa\" ou \"açude\" no nome.")
    else:
        print(f"Usando as represas de {caminho_represas} (use --detectar para achar de novo).")
    represas = ler_represas(caminho_represas, tr_utm)
    # As desenhadas no KML entram também (a represa pequena ou coberta de mato, que o satélite não acha sozinho)
    nomes = {n for n, _, _ in represas}
    represas += [r for r in represas_do_kml(a.kml, tr_utm) if r[0] not in nomes]
    for nome, _, area in represas:
        print(f"  {nome}: {area / 1e4:.2f} ha cheia")

    mascaras = {nome: geometry_mask([g.buffer(PIXEL_M).__geo_interface__], out_shape=forma, transform=transform, invert=True) & dentro
                for nome, g, _ in represas}
    caminho_serie = os.path.join(a.saida, "serie_agua.csv")
    with open(caminho_serie, "w", newline="", encoding="utf-8") as f:
        escrita = csv.writer(f)
        escrita.writerow(["data", "item", "nuvem_cena_pct", "represa", "pixels_represa", "pixels_validos_pct", "pixels_agua", "area_agua_m2"])
        for data, item, nuvem, valido, agua in cenas:
            for nome, m in mascaras.items():
                total = int(m.sum())
                n_validos = int((m & valido).sum())
                n_agua = int((m & agua).sum())
                escrita.writerow([data, item, nuvem, nome, total, round(100.0 * n_validos / total, 1) if total else 0.0,
                                  n_agua, round(n_agua * PIXEL_M * PIXEL_M)])
    print(f"\nCenas: {len(cenas)} datas (de {len(itens)}), erros: {erros}. Arquivos: {caminho_represas}, {caminho_serie}")


if __name__ == "__main__":
    main()
