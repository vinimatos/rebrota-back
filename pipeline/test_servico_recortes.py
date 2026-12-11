"""Testes do serviço de recortes com mapas sintéticos sobre o contorno real do imóvel de Camamu (BA).

Só a biblioteca padrão (unittest) e o que já está em requirements-recortes.txt; o pytest também roda este arquivo.
Rodar, de dentro de pipeline/:  python -m unittest test_servico_recortes -v   (ou: python -m pytest test_servico_recortes.py)
"""

from __future__ import annotations

import http.client
import json
import os
import tempfile
import threading
import unittest
from http.server import ThreadingHTTPServer
from pathlib import Path

import numpy as np
import rasterio
from rasterio.transform import from_origin
from shapely.geometry import shape

import servico_recortes as sr

CAMAMU = Path(__file__).resolve().parent.parent / "tests" / "Rebrota.Core.Tests" / "Dados" / "car_sicar_camamu.json"
VARIAVEIS = ("RECORTES_CHAVE", "RECORTES_PASTAGEM_IDADE_URL", "RECORTES_PASTAGEM_VIGOR_URL", "RECORTES_PASTAGEM_ANO",
             "RECORTES_PASTAGEM_REFERENCIA")


def imovel_camamu() -> dict:
    with open(CAMAMU, encoding="utf-8") as arquivo:
        return json.load(arquivo)["features"][0]["geometry"]


def gravar_mapa(caminho: str, geometria: dict, valor_por_coluna) -> None:
    """Mapa de classes em graus (EPSG:4674, pixel de ~30 m) cobrindo o imóvel com folga; 0 = sem dado."""
    minx, miny, maxx, maxy = shape(geometria).bounds
    passo = 0.00025
    folga = 0.002
    colunas = int((maxx - minx + 2 * folga) / passo) + 1
    linhas = int((maxy - miny + 2 * folga) / passo) + 1
    dados = np.zeros((linhas, colunas), dtype=np.uint8)
    for coluna in range(colunas):
        dados[:, coluna] = valor_por_coluna(coluna / colunas)
    with rasterio.open(caminho, "w", driver="GTiff", width=colunas, height=linhas, count=1, dtype="uint8", nodata=0,
                       crs="EPSG:4674", transform=from_origin(minx - folga, maxy + folga, passo, passo)) as ds:
        ds.write(dados, 1)


class Pastagem(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.pasta = tempfile.TemporaryDirectory()
        cls.geometria = imovel_camamu()
        cls.idade = os.path.join(cls.pasta.name, "idade.tif")
        cls.vigor = os.path.join(cls.pasta.name, "vigor.tif")
        # Metade oeste pastagem velha (41 anos = desde 1985), um terço novo (4 anos) e o resto sem pastagem
        gravar_mapa(cls.idade, cls.geometria, lambda x: 41 if x < 0.5 else (4 if x < 0.8 else 0))
        gravar_mapa(cls.vigor, cls.geometria, lambda x: 1 if x < 0.3 else (2 if x < 0.6 else (3 if x < 0.8 else 0)))

    @classmethod
    def tearDownClass(cls):
        cls.pasta.cleanup()

    def setUp(self):
        self.antes = {v: os.environ.get(v) for v in VARIAVEIS}
        for v in VARIAVEIS:
            os.environ.pop(v, None)
        os.environ["RECORTES_PASTAGEM_IDADE_URL"] = self.idade  # sem {uf}: o endereço fica como está
        os.environ["RECORTES_PASTAGEM_ANO"] = "2025"

    def tearDown(self):
        for v, valor in self.antes.items():
            if valor is None:
                os.environ.pop(v, None)
            else:
                os.environ[v] = valor

    def test_sem_vigor_configurado_devolve_a_idade_e_vigor_vazio(self):
        resposta = sr.pastagem({"geometria": self.geometria, "uf": "BA"})
        self.assertEqual(resposta["vigor"], [])
        self.assertEqual(sorted(c["classe"] for c in resposta["idade"]), [4, 41])
        self.assertEqual(resposta["ano"], 2025)
        imovel = shape(self.geometria)
        for c in resposta["idade"]:
            self.assertTrue(shape(c["geometria"]).intersects(imovel))

    def test_com_vigor_configurado_devolve_as_tres_classes(self):
        os.environ["RECORTES_PASTAGEM_VIGOR_URL"] = self.vigor
        resposta = sr.pastagem({"geometria": self.geometria, "uf": "BA"})
        self.assertEqual(sorted(c["classe"] for c in resposta["vigor"]), [1, 2, 3])
        self.assertEqual(sorted(c["classe"] for c in resposta["idade"]), [4, 41])

    def test_vigor_configurado_que_nao_responde_e_falha_nao_vigor_vazio(self):
        os.environ["RECORTES_PASTAGEM_VIGOR_URL"] = os.path.join(self.pasta.name, "nao_existe.tif")
        with self.assertRaises(sr.Falha) as falha:
            sr.pastagem({"geometria": self.geometria, "uf": "BA"})
        self.assertIn("vigor da pastagem", falha.exception.motivo)

    def test_sem_idade_configurada_continua_falhando(self):
        os.environ.pop("RECORTES_PASTAGEM_IDADE_URL")
        with self.assertRaises(sr.Falha) as falha:
            sr.pastagem({"geometria": self.geometria, "uf": "BA"})
        self.assertEqual(falha.exception.codigo, 503)

    def test_http_pastagem_sem_vigor_com_chave(self):
        os.environ["RECORTES_CHAVE"] = "chave-de-teste"
        servidor = ThreadingHTTPServer(("127.0.0.1", 0), sr.Pedido)
        threading.Thread(target=servidor.serve_forever, daemon=True).start()
        try:
            corpo = json.dumps({"geometria": self.geometria, "uf": "BA"})
            for chave, esperado in (("errada", 401), ("chave-de-teste", 200)):
                conexao = http.client.HTTPConnection("127.0.0.1", servidor.server_address[1], timeout=30)
                conexao.request("POST", "/pastagem", corpo, {"Content-Type": "application/json", "X-Chave": chave})
                resposta = conexao.getresponse()
                dados = json.loads(resposta.read())
                conexao.close()
                self.assertEqual(resposta.status, esperado)
            self.assertEqual(dados["vigor"], [])
            self.assertEqual(len(dados["idade"]), 2)
        finally:
            servidor.shutdown()
            servidor.server_close()


if __name__ == "__main__":
    unittest.main()
