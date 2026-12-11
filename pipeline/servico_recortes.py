"""Serviço de recortes do Rebrota: recorta mapas raster (COG) pelo contorno de um imóvel.

A aplicação web não processa imagem (AGENTS.md): na consulta por CAR ela manda o contorno do imóvel para este
serviço, ao mesmo tempo que busca as outras fontes, com tempo limite. Este serviço só lê arquivos COG públicos por
janela (rasterio) e devolve, para cada classe, o desenho dos pixels que tocam o imóvel. Não acessa o banco nem a
tela. O recorte exato pelo contorno e a área de cada classe (geodésica, como no resto do sistema) saem do PostGIS,
quando a aplicação grava a consulta.

Camadas:
- POST /relevo     Copernicus DEM GLO-30 (COG público na AWS): altitude mínima, máxima e média, declividade média
                   (%) e as classes de declividade da Embrapa.
- POST /cobertura  MapBiomas, cobertura e uso da terra (COG exportado do Earth Engine, ver exportar_mapbiomas.py).
- POST /pastagem   MapBiomas, idade e vigor da pastagem (idem).
- GET  /saude      responde "ok" (verificação do Render).

Corpo do POST: {"geometria": <GeoJSON do imóvel, EPSG:4674>, "uf": "BA"}. Resposta 200 em JSON; falha volta com
código de erro e {"erro": "motivo em palavras"} (a aplicação mostra "Não foi possível consultar ... agora").

Variáveis de ambiente:
  PORT                                 porta (padrão 8080)
  RECORTES_CHAVE                       se definida, o pedido precisa do cabeçalho X-Chave com o mesmo valor
  RECORTES_MAXIMO_HA                   maior imóvel aceito (padrão 50000)
  RECORTES_DEM_URL                     modelo do endereço do DEM ({nome} = nome do quadro de 1 grau)
  RECORTES_DEM_REFERENCIA              texto da referência do DEM
  RECORTES_COBERTURA_URL               modelo do COG de cobertura ({uf} = sigla em minúsculas); vazio = não configurado
  RECORTES_COBERTURA_ANO               ano do mapa de cobertura (ex.: 2025)
  RECORTES_COBERTURA_REFERENCIA        ex.: "MapBiomas Coleção 11"
  RECORTES_PASTAGEM_IDADE_URL          modelo do COG da idade da pastagem ({uf})
  RECORTES_PASTAGEM_VIGOR_URL          modelo do COG do vigor da pastagem ({uf}); vazio = devolve "vigor": [] (o relatório avisa)
  RECORTES_PASTAGEM_ANO                ano dos mapas de pastagem
  RECORTES_PASTAGEM_REFERENCIA         ex.: "MapBiomas Coleção 11, módulo Pastagem"

Rodar: python servico_recortes.py   (ou com PORT=8090)
Testar: python servico_recortes.py --testar imovel.geojson relevo
"""

from __future__ import annotations

import json
import logging
import math
import os
import sys
import time
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer

import numpy as np
import rasterio
from pyproj import Geod
from rasterio.errors import RasterioIOError
from rasterio.features import geometry_mask, shapes
from rasterio.merge import merge
from rasterio.warp import transform_geom
from rasterio.windows import from_bounds
from shapely.geometry import mapping, shape
from shapely.ops import unary_union

# Leitura de COG pela rede: só o arquivo pedido (sem listar a pasta), com tempo limite e duas tentativas
os.environ.setdefault("GDAL_DISABLE_READDIR_ON_OPEN", "EMPTY_DIR")
os.environ.setdefault("CPL_VSIL_CURL_ALLOWED_EXTENSIONS", ".tif,.tiff,.vrt")
os.environ.setdefault("GDAL_HTTP_TIMEOUT", "20")
os.environ.setdefault("GDAL_HTTP_MAX_RETRY", "2")
os.environ.setdefault("GDAL_HTTP_RETRY_DELAY", "1")
os.environ.setdefault("VSI_CACHE", "TRUE")

GEOD = Geod(ellps="GRS80")  # SIRGAS 2000
LOG = logging.getLogger("recortes")

DEM_URL = os.environ.get(
    "RECORTES_DEM_URL", "https://copernicus-dem-30m.s3.amazonaws.com/{nome}/{nome}.tif")
DEM_REFERENCIA = os.environ.get("RECORTES_DEM_REFERENCIA", "Copernicus DEM GLO-30 (versão 2021, dados de 2011 a 2015)")
MAXIMO_HA = float(os.environ.get("RECORTES_MAXIMO_HA", "50000"))

# Classes de relevo da Embrapa (declividade em %): limite superior de cada uma
CLASSES_RELEVO = [
    ("plano", 3.0),
    ("suave_ondulado", 8.0),
    ("ondulado", 20.0),
    ("forte_ondulado", 45.0),
    ("montanhoso", 75.0),
    ("escarpado", math.inf),
]


class Falha(Exception):
    """Falha com o motivo em palavras e o código HTTP da resposta."""

    def __init__(self, motivo: str, codigo: int = 502):
        super().__init__(motivo)
        self.motivo = motivo
        self.codigo = codigo


# ---------------------------------------------------------------------------------------------------------------
# Geometria do imóvel
# ---------------------------------------------------------------------------------------------------------------

def ler_imovel(corpo: dict):
    """Contorno do imóvel (GeoJSON em graus, SIRGAS 2000) já corrigido, com a área geodésica em hectares."""
    if not isinstance(corpo, dict) or not isinstance(corpo.get("geometria"), dict):
        raise Falha("pedido sem o contorno do imóvel", 400)
    try:
        geometria = shape(corpo["geometria"])
    except Exception as erro:  # noqa: BLE001 - qualquer GeoJSON torto vira 400
        raise Falha(f"contorno inválido ({erro})", 400) from erro
    if geometria.geom_type not in ("Polygon", "MultiPolygon") or geometria.is_empty:
        raise Falha("o contorno precisa ser um polígono", 400)
    if not geometria.is_valid:
        geometria = geometria.buffer(0)
    area_ha = abs(GEOD.geometry_area_perimeter(geometria)[0]) / 10_000
    if area_ha > MAXIMO_HA:
        raise Falha(f"imóvel grande demais para o recorte (mais de {MAXIMO_HA:,.0f} ha)".replace(",", "."), 413)
    uf = str(corpo.get("uf") or "").strip().lower()
    return geometria, area_ha, uf


def poligonos_por_classe(classes: np.ndarray, transformacao, crs_raster) -> list[dict]:
    """Um desenho por classe (valor > 0): os pixels juntados, devolvidos em graus (EPSG:4674)."""
    juntos: dict[int, list] = {}
    for geom, valor in shapes(classes, mask=classes > 0, transform=transformacao, connectivity=4):
        juntos.setdefault(int(valor), []).append(shape(geom))
    saida = []
    for valor, partes in sorted(juntos.items()):
        uniao = unary_union(partes)
        geojson = mapping(uniao)
        if crs_raster is not None and str(crs_raster).upper() not in ("EPSG:4326", "EPSG:4674"):
            geojson = transform_geom(crs_raster, "EPSG:4674", geojson)
        saida.append({"classe": valor, "geometria": geojson})
    return saida


def no_crs(geometria, crs_raster):
    """O contorno no sistema do raster (os COGs do MapBiomas e o DEM estão em graus; outro sistema é transformado)."""
    if crs_raster is None or str(crs_raster).upper() in ("EPSG:4326", "EPSG:4674"):
        return geometria
    return shape(transform_geom("EPSG:4674", crs_raster, mapping(geometria)))


# ---------------------------------------------------------------------------------------------------------------
# Relevo (Copernicus DEM GLO-30)
# ---------------------------------------------------------------------------------------------------------------

def quadros_dem(minx: float, miny: float, maxx: float, maxy: float) -> list[str]:
    """Endereços dos quadros de 1 grau do Copernicus DEM que cobrem o retângulo (nome pelo canto sudoeste)."""
    urls = []
    for lat in range(math.floor(miny), math.floor(maxy) + 1):
        for lon in range(math.floor(minx), math.floor(maxx) + 1):
            ns = "N" if lat >= 0 else "S"
            ew = "E" if lon >= 0 else "W"
            nome = f"Copernicus_DSM_COG_10_{ns}{abs(lat):02d}_00_{ew}{abs(lon):03d}_00_DEM"
            urls.append(DEM_URL.format(nome=nome))
    return urls


def declividade_pct(z: np.ndarray, transformacao) -> np.ndarray:
    """Declividade em % pelo método de Horn, com o tamanho do pixel em metros medido no elipsoide linha a linha."""
    res_x = abs(transformacao.a)
    res_y = abs(transformacao.e)
    linhas, colunas = z.shape
    p = np.pad(z, 1, mode="edge")
    a, b, c = p[:-2, :-2], p[:-2, 1:-1], p[:-2, 2:]
    d, f = p[1:-1, :-2], p[1:-1, 2:]
    g, h, i = p[2:, :-2], p[2:, 1:-1], p[2:, 2:]
    dzdx_num = (c + 2 * f + i) - (a + 2 * d + g)
    dzdy_num = (g + 2 * h + i) - (a + 2 * b + c)
    # Metros por pixel em cada linha (a longitude encolhe com a latitude)
    lats = transformacao.f - (np.arange(linhas) + 0.5) * res_y
    dx = np.array([GEOD.inv(0, lat, res_x, lat)[2] for lat in lats])[:, None]
    dy = np.array([GEOD.inv(0, lat - res_y / 2, 0, lat + res_y / 2)[2] for lat in lats])[:, None]
    gx = dzdx_num / (8 * dx)
    gy = dzdy_num / (8 * dy)
    return np.hypot(gx, gy) * 100.0


def relevo(corpo: dict) -> dict:
    geometria, _, _ = ler_imovel(corpo)
    minx, miny, maxx, maxy = geometria.bounds
    folga = 3 / 3600  # 3 pixels em volta, para a declividade da borda ter vizinhos
    limites = (minx - folga, miny - folga, maxx + folga, maxy + folga)
    abertos = []
    try:
        for url in quadros_dem(*limites):
            try:
                abertos.append(rasterio.open(url))
            except RasterioIOError as erro:
                # Quadro que não existe é mar: só falha se nenhum quadro abrir
                LOG.info("quadro do DEM não abriu: %s (%s)", url, erro)
        if not abertos:
            raise Falha("o modelo de elevação não respondeu ou não cobre o local")
        try:
            mosaico, transformacao = merge(abertos, bounds=limites, nodata=np.nan, dtype="float64")
        except RasterioIOError as erro:
            raise Falha(f"não deu para ler o modelo de elevação ({erro})") from erro
        crs = abertos[0].crs
    finally:
        for ds in abertos:
            ds.close()

    z = mosaico[0]
    z = np.where(z < -1000, np.nan, z)  # sem dado
    dentro = geometry_mask([mapping(geometria)], out_shape=z.shape, transform=transformacao, invert=True, all_touched=False)
    if not dentro.any():  # imóvel menor que um pixel: vale o pixel que ele toca
        dentro = geometry_mask([mapping(geometria)], out_shape=z.shape, transform=transformacao, invert=True, all_touched=True)
    validos = dentro & np.isfinite(z)
    if not validos.any():
        raise Falha("o modelo de elevação não tem dado para o imóvel")

    decl = declividade_pct(np.where(np.isfinite(z), z, np.nanmean(z)), transformacao)
    # Classes nos pixels que tocam o imóvel (o PostGIS recorta pelo contorno e mede a área)
    toca = geometry_mask([mapping(geometria)], out_shape=z.shape, transform=transformacao, invert=True, all_touched=True)
    classes = np.zeros(z.shape, dtype=np.uint8)
    inferior = -math.inf
    for indice, (_, superior) in enumerate(CLASSES_RELEVO, start=1):
        classes[toca & np.isfinite(z) & (decl >= inferior) & (decl < superior)] = indice
        inferior = superior
    poligonos = poligonos_por_classe(classes, transformacao, crs)
    for p in poligonos:
        p["classe"] = CLASSES_RELEVO[p["classe"] - 1][0]
    return {
        "referencia": DEM_REFERENCIA,
        "altitude_minima_m": round(float(np.nanmin(z[validos])), 1),
        "altitude_maxima_m": round(float(np.nanmax(z[validos])), 1),
        "altitude_media_m": round(float(np.nanmean(z[validos])), 1),
        "declividade_media_pct": round(float(np.nanmean(decl[validos])), 1),
        "classes": poligonos,
    }


# ---------------------------------------------------------------------------------------------------------------
# MapBiomas (COG exportado do Earth Engine)
# ---------------------------------------------------------------------------------------------------------------

def ler_classes(url_modelo: str, geometria, uf: str, nome: str) -> list[dict]:
    """Os pixels de um mapa de classes (inteiros; 0 = sem dado) que tocam o imóvel, juntados por classe."""
    if not url_modelo:
        raise Falha(f"o mapa de {nome} não está configurado no serviço", 503)
    url = url_modelo.format(uf=uf, UF=uf.upper())
    try:
        with rasterio.open(url) as ds:
            alvo = no_crs(geometria, ds.crs)
            minx, miny, maxx, maxy = alvo.bounds
            esquerda, baixo, direita, cima = ds.bounds
            if maxx < esquerda or minx > direita or maxy < baixo or miny > cima:
                raise Falha(f"o mapa de {nome} não cobre o local", 422)
            bruta = from_bounds(minx, miny, maxx, maxy, ds.transform)
            # Arredonda para fora, com uma coluna e uma linha a mais, para o pixel da borda entrar inteiro
            coluna, linha = math.floor(bruta.col_off), math.floor(bruta.row_off)
            janela = rasterio.windows.Window(
                coluna, linha, math.ceil(bruta.col_off + bruta.width) - coluna + 1, math.ceil(bruta.row_off + bruta.height) - linha + 1
            ).intersection(rasterio.windows.Window(0, 0, ds.width, ds.height))
            dados = ds.read(1, window=janela)
            transformacao = ds.window_transform(janela)
            nodata = ds.nodata
            crs = ds.crs
    except RasterioIOError as erro:
        raise Falha(f"o mapa de {nome} não respondeu ({erro})") from erro
    toca = geometry_mask([mapping(alvo)], out_shape=dados.shape, transform=transformacao, invert=True, all_touched=True)
    classes = np.where(toca, dados, 0).astype(np.int32)
    if nodata is not None:
        classes[dados == nodata] = 0
    classes[classes < 0] = 0
    return poligonos_por_classe(classes, transformacao, crs)


def cobertura(corpo: dict) -> dict:
    geometria, _, uf = ler_imovel(corpo)
    classes = ler_classes(os.environ.get("RECORTES_COBERTURA_URL", ""), geometria, uf, "cobertura")
    return {
        "referencia": os.environ.get("RECORTES_COBERTURA_REFERENCIA", "MapBiomas"),
        "ano": int(os.environ.get("RECORTES_COBERTURA_ANO", "0") or 0) or None,
        "classes": classes,
    }


def pastagem(corpo: dict) -> dict:
    geometria, _, uf = ler_imovel(corpo)
    idade = ler_classes(os.environ.get("RECORTES_PASTAGEM_IDADE_URL", ""), geometria, uf, "idade da pastagem")
    # O vigor só sai pelo Earth Engine: sem mapa configurado, a idade vai sozinha e o relatório diz que o vigor faltou.
    # Configurado e sem resposta continua sendo falha (nunca vira "sem vigor").
    url_vigor = os.environ.get("RECORTES_PASTAGEM_VIGOR_URL", "")
    vigor = ler_classes(url_vigor, geometria, uf, "vigor da pastagem") if url_vigor else []
    return {
        "referencia": os.environ.get("RECORTES_PASTAGEM_REFERENCIA", "MapBiomas Pastagem"),
        "ano": int(os.environ.get("RECORTES_PASTAGEM_ANO", "0") or 0) or None,
        "idade": idade,
        "vigor": vigor,
    }


ROTAS = {"/relevo": relevo, "/cobertura": cobertura, "/pastagem": pastagem}


# ---------------------------------------------------------------------------------------------------------------
# HTTP
# ---------------------------------------------------------------------------------------------------------------

class Pedido(BaseHTTPRequestHandler):
    server_version = "RebrotaRecortes/1.0"

    def _responder(self, codigo: int, corpo: dict) -> None:
        dados = json.dumps(corpo, ensure_ascii=False, separators=(",", ":")).encode("utf-8")
        self.send_response(codigo)
        self.send_header("Content-Type", "application/json; charset=utf-8")
        self.send_header("Content-Length", str(len(dados)))
        self.end_headers()
        self.wfile.write(dados)

    def do_GET(self) -> None:  # noqa: N802
        if self.path == "/saude":
            self._responder(200, {"situacao": "ok"})
        else:
            self._responder(404, {"erro": "endereço desconhecido"})

    def do_POST(self) -> None:  # noqa: N802
        rota = ROTAS.get(self.path)
        if rota is None:
            self._responder(404, {"erro": "endereço desconhecido"})
            return
        chave = os.environ.get("RECORTES_CHAVE")
        if chave and self.headers.get("X-Chave") != chave:
            self._responder(401, {"erro": "chave do serviço de recortes não confere"})
            return
        inicio = time.monotonic()
        try:
            tamanho = int(self.headers.get("Content-Length") or 0)
            if tamanho <= 0 or tamanho > 20_000_000:
                raise Falha("pedido vazio ou grande demais", 400)
            corpo = json.loads(self.rfile.read(tamanho))
            resposta = rota(corpo)
            self._responder(200, resposta)
            LOG.info("%s ok em %.1f s", self.path, time.monotonic() - inicio)
        except Falha as falha:
            LOG.warning("%s falhou: %s", self.path, falha.motivo)
            self._responder(falha.codigo, {"erro": falha.motivo})
        except json.JSONDecodeError:
            self._responder(400, {"erro": "o pedido não é JSON"})
        except Exception as erro:  # noqa: BLE001 - nunca derruba o serviço; a aplicação mostra o motivo
            LOG.exception("%s erro inesperado", self.path)
            self._responder(500, {"erro": f"erro no recorte ({type(erro).__name__})"})

    def log_message(self, formato: str, *args) -> None:  # o LOG acima já registra
        return


def testar(caminho: str, camada: str) -> None:
    """Roda uma camada sobre um GeoJSON (Feature, FeatureCollection ou geometria) e imprime o resumo."""
    with open(caminho, encoding="utf-8") as arquivo:
        dado = json.load(arquivo)
    if dado.get("type") == "FeatureCollection":
        dado = dado["features"][0]
    geometria = dado.get("geometry", dado)
    uf = (dado.get("properties") or {}).get("uf", "")
    inicio = time.monotonic()
    resposta = ROTAS["/" + camada]({"geometria": geometria, "uf": uf})
    imovel = shape(geometria)
    for chave in ("classes", "idade", "vigor"):
        for c in resposta.get(chave, []) or []:
            parte = shape(c["geometria"]).intersection(imovel)
            c["area_ha"] = round(abs(GEOD.geometry_area_perimeter(parte)[0]) / 10_000, 2)
            del c["geometria"]
    print(json.dumps(resposta, ensure_ascii=False, indent=1))
    print(f"({time.monotonic() - inicio:.1f} s)")


def main() -> None:
    logging.basicConfig(level=logging.INFO, format="%(asctime)s %(levelname)s %(message)s")
    if len(sys.argv) >= 4 and sys.argv[1] == "--testar":
        testar(sys.argv[2], sys.argv[3])
        return
    porta = int(os.environ.get("PORT", "8080"))
    servidor = ThreadingHTTPServer(("0.0.0.0", porta), Pedido)
    LOG.info("serviço de recortes na porta %d", porta)
    servidor.serve_forever()


if __name__ == "__main__":
    main()
