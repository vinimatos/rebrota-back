"""Teste da cópia do CAR com um GeoPackage pequeno montado aqui (o mesmo formato do oficial). python -m unittest test_gerar_copia_car -v"""

import gzip
import json
import sqlite3
import struct
import tempfile
import unittest
from pathlib import Path

from shapely.geometry import Polygon, MultiPolygon

import gerar_copia_car as g

CAMPOS = ["cod_imovel", "cod_estado", "municipio", "nom_tema", "des_condic", "ind_status", "num_area", "dat_criaca",
          "dat_atuali", "num_retific", "mod_fiscal", "ind_tipo"]


def blob(forma, envelope=True):
    """Desenho no formato do GeoPackage: "GP", versão, flags (little-endian e o retângulo xy), SRS, retângulo, WKB."""
    flags = 0b0001 | (0b0010 if envelope else 0)
    cabecalho = b"GP" + bytes([0, flags]) + struct.pack("<i", 4326)
    if envelope:
        x0, y0, x1, y1 = forma.bounds
        cabecalho += struct.pack("<dddd", x0, x1, y0, y1)
    return cabecalho + forma.wkb


def montar(pasta: Path, uf: str, linhas):
    c = sqlite3.connect(pasta / f"{uf}_AREA_IMOVEL.gpkg")
    c.execute("CREATE TABLE gpkg_geometry_columns (table_name TEXT, column_name TEXT, geometry_type_name TEXT, srs_id INT)")
    c.execute("INSERT INTO gpkg_geometry_columns VALUES ('AREA_IMOVEL', 'the_geom', 'MULTIPOLYGON', 4326)")
    c.execute(f"CREATE TABLE AREA_IMOVEL (id INTEGER PRIMARY KEY, the_geom BLOB, {', '.join(CAMPOS)})")
    for geom, valores in linhas:
        c.execute(f"INSERT INTO AREA_IMOVEL (the_geom, {', '.join(CAMPOS)}) VALUES (?, {', '.join('?' * len(CAMPOS))})",
                  [geom, *valores])
    c.commit()
    c.close()


def quadrado(x, y, lado=0.01):
    return Polygon([(x, y), (x + lado, y), (x + lado, y + lado), (x, y + lado)])


CAMAMU = "BA-2905800-A9B0081325BE42A9805892EDAC293EF1"
CAMAMU2 = "BA-2905800-DA38A5B92ECB4390B67BD5981D806BA6"
AGUA_FRIA = "BA-2900405-1B3C401CD1D6486C8CBBDEC3AAF58966"


def linha(codigo, municipio, area=128.7496):
    return [codigo, "BA", municipio, "Área do imóvel", "Aguardando análise", "AT", area, "2017-10-20", None, 0, 6.7, "IRU"]


class GerarCopiaCar(unittest.TestCase):
    def test_um_arquivo_por_municipio_com_os_nomes_do_servico_de_mapas(self):
        with tempfile.TemporaryDirectory() as t:
            entrada, saida = Path(t) / "entrada", Path(t) / "saida"
            entrada.mkdir()
            montar(entrada, "BA", [
                (blob(MultiPolygon([quadrado(-39.357123456789, -14.027)])), linha(CAMAMU, "Camamu")),
                (blob(quadrado(-39.34, -14.02), envelope=False), linha(CAMAMU2.lower(), "Camamu", 10)),
                (blob(quadrado(-38.5, -12.0)), linha(AGUA_FRIA, "Água Fria", 1.53)),
                (blob(quadrado(-38.5, -12.0)), linha("SE-2800100-1B3C401CD1D6486C8CBBDEC3AAF58966", "Outra UF")),
                (blob(quadrado(-38.5, -12.0)), linha("sem código", "Camamu")),
                (None, linha("BA-2905800-00000000000000000000000000000000", "Camamu")),
            ])
            versao = g.gerar(entrada, saida, "2026-12-13")

            self.assertEqual({"base_em": "2026-12-13", "imoveis": 3, "municipios": 2}, {k: versao["ufs"]["BA"][k] for k in ("base_em", "imoveis", "municipios")})
            camamu = json.loads(gzip.decompress((saida / "BA" / "2905800.geojson.gz").read_bytes()))
            self.assertEqual([CAMAMU, CAMAMU2], [f["properties"]["cod_imovel"] for f in camamu["features"]])
            p = camamu["features"][0]["properties"]
            self.assertEqual({"cod_imovel": CAMAMU, "uf": "BA", "idt_municipio": 2905800, "status_imovel": "AT",
                              "situacao_analise": "Aguardando análise", "nu_area_imovel": 128.7496, "municipio": "Camamu",
                              "modulos_rurais": 6.7, "tipo_imovel": "IRU", "dat_criacao": "2017-10-20", "dat_atualizacao": None,
                              "num_retificacao": 0, "fonte": "copia_car"}, p)
            geometria = camamu["features"][0]["geometry"]
            self.assertEqual("MultiPolygon", geometria["type"])
            self.assertEqual([-39.357123, -14.027], geometria["coordinates"][0][0][0])
            self.assertEqual([-39.357123, -14.027, -39.347123, -14.017], camamu["features"][0]["bbox"])
            # Polygon simples vira MultiPolygon
            self.assertEqual("MultiPolygon", camamu["features"][1]["geometry"]["type"])

            indice = json.loads((saida / "BA" / "municipios.json").read_text(encoding="utf-8"))
            self.assertEqual([2900405, 2905800], [m["ibge"] for m in indice["municipios"]])
            self.assertEqual([-39.357123, -14.027, -39.33, -14.01], indice["municipios"][1]["bbox"])
            self.assertEqual("Água Fria", indice["municipios"][0]["nome"])

    def test_arquivo_errado_ou_pasta_vazia(self):
        with tempfile.TemporaryDirectory() as t:
            entrada = Path(t)
            with self.assertRaises(ValueError):
                g.gerar(entrada, entrada / "saida", "2026-12-13")
            c = sqlite3.connect(entrada / "BA_AREA_IMOVEL.gpkg")
            c.execute("CREATE TABLE gpkg_geometry_columns (table_name TEXT, column_name TEXT, geometry_type_name TEXT, srs_id INT)")
            c.execute("INSERT INTO gpkg_geometry_columns VALUES ('APP', 'the_geom', 'MULTIPOLYGON', 4326)")
            c.commit()
            c.close()
            with self.assertRaisesRegex(ValueError, "AREA_IMOVEL"):
                g.gerar(entrada, entrada / "saida", "2026-12-13")
            self.assertEqual(2, g.main([str(entrada), "--base-em", "13/12/2026"]))


if __name__ == "__main__":
    unittest.main()
