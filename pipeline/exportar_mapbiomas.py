"""
Exporta do Google Earth Engine, por UF, os mapas do MapBiomas que o serviço de recortes lê (COG no Cloud Storage).

O serviço de recortes (servico_recortes.py) lê só uma janela do arquivo para cada imóvel. Ele precisa de um GeoTIFF
otimizado para a nuvem (COG) por UF e por mapa:
  cobertura_{uf}.tif         cobertura e uso da terra (código da legenda do MapBiomas; 0 = sem dado)
  pastagem_idade_{uf}.tif    idade da pastagem em anos (0 = não é pastagem)
  pastagem_vigor_{uf}.tif    vigor (qualidade) da pastagem: 1 baixo, 2 médio, 3 alto (0 = não é pastagem)

Padrão: Coleção 11 do MapBiomas (série 1985 a 2025), ano de 2025. Cada ativo é uma imagem com uma banda por ano
(classification_2025). Os IDs mudam a cada coleção: confira na página "Assets no Google Earth Engine" do MapBiomas
Brasil e passe --ativo e --ano quando sair a próxima.

A idade da pastagem vem do MapBiomas codificada (100 = já era pastagem em 1985; 200 + N = N anos seguidos como
pastagem). O script grava em anos, como o serviço de recortes e o relatório esperam (100 vira o número de anos desde
1985 até o ano escolhido, 41 em 2025).

Uso (precisa de conta no Earth Engine, um projeto do Google Cloud e um bucket público para leitura):
  pip install earthengine-api
  earthengine authenticate
  python exportar_mapbiomas.py cobertura --projeto meu-projeto --bucket rebrota-mapas --todas
  python exportar_mapbiomas.py pastagem_idade --projeto meu-projeto --bucket rebrota-mapas --todas
  python exportar_mapbiomas.py pastagem_vigor --projeto meu-projeto --bucket rebrota-mapas --todas

No fim, o script mostra o valor da variável do serviço de recortes (RECORTES_COBERTURA_URL etc.).
Estado grande pode sair em mais de um arquivo (o Earth Engine divide). Nesse caso junte com
  gdalbuildvrt cobertura_pa.vrt cobertura_pa-*.tif
publique o .vrt no mesmo lugar e use .vrt no modelo da variável (o serviço lê .vrt também).
"""

from __future__ import annotations

import argparse
import sys
import time
import unicodedata

import ee

UFS = {
    "AC": "Acre", "AL": "Alagoas", "AM": "Amazonas", "AP": "Amapa", "BA": "Bahia", "CE": "Ceara", "DF": "Distrito Federal",
    "ES": "Espirito Santo", "GO": "Goias", "MA": "Maranhao", "MG": "Minas Gerais", "MS": "Mato Grosso Do Sul",
    "MT": "Mato Grosso", "PA": "Para", "PB": "Paraiba", "PE": "Pernambuco", "PI": "Piaui", "PR": "Parana",
    "RJ": "Rio De Janeiro", "RN": "Rio Grande Do Norte", "RO": "Rondonia", "RR": "Roraima", "RS": "Rio Grande Do Sul",
    "SC": "Santa Catarina", "SE": "Sergipe", "SP": "Sao Paulo", "TO": "Tocantins",
}
CAMADAS = {"cobertura": "RECORTES_COBERTURA_URL", "pastagem_idade": "RECORTES_PASTAGEM_IDADE_URL",
           "pastagem_vigor": "RECORTES_PASTAGEM_VIGOR_URL"}
# Coleção 11 do MapBiomas (agosto de 2026), página "Assets no Google Earth Engine"
_C11 = "projects/mapbiomas-public/assets/brazil/lulc/collection11/mapbiomas_brazil_collection11_"
ATIVOS = {"cobertura": _C11 + "coverage_v3", "pastagem_idade": _C11 + "pasture_age_v1",
          "pastagem_vigor": _C11 + "pasture_vigor_v1"}
ANO_PADRAO = 2025
REFERENCIAS = {"cobertura": "MapBiomas Coleção 11", "pastagem_idade": "MapBiomas Coleção 11, módulo Pastagem",
               "pastagem_vigor": "MapBiomas Coleção 11, módulo Pastagem"}
ANO_E_REFERENCIA = {"cobertura": ("RECORTES_COBERTURA_ANO", "RECORTES_COBERTURA_REFERENCIA"),
                    "pastagem_idade": ("RECORTES_PASTAGEM_ANO", "RECORTES_PASTAGEM_REFERENCIA"),
                    "pastagem_vigor": ("RECORTES_PASTAGEM_ANO", "RECORTES_PASTAGEM_REFERENCIA")}
# Limites estaduais (FAO GAUL, público no Earth Engine), com folga para o imóvel na divisa
LIMITES = "FAO/GAUL/2015/level1"
FOLGA_M = 5000


def imagem(ativo: str, filtros: list[str], banda: str) -> ee.Image:
    """O ativo pode ser uma imagem ou uma coleção (filtrada por propriedade=valor até sobrar uma)."""
    tipo = ee.data.getAsset(ativo)["type"]
    if tipo == "IMAGE":
        return ee.Image(ativo).select(banda)
    colecao = ee.ImageCollection(ativo)
    for filtro in filtros:
        nome, valor = filtro.split("=", 1)
        try:
            valor = float(valor) if "." in valor else int(valor)
        except ValueError:
            pass
        colecao = colecao.filter(ee.Filter.eq(nome, valor))
    quantas = colecao.size().getInfo()
    if quantas == 0:
        raise SystemExit(f"Nenhuma imagem em {ativo} com {filtros}")
    if quantas > 1:
        print(f"Atenção: {quantas} imagens em {ativo} com {filtros}; juntando com mosaic()", file=sys.stderr)
    return colecao.mosaic().select(banda)


def idade_em_anos(codigo: ee.Image, ano: int) -> ee.Image:
    """Código do MapBiomas para anos: 100 = desde 1985 (ano - 1984 anos); 200 + N = N anos; o resto = não é pastagem."""
    desde_1985 = codigo.eq(100).multiply(ano - 1984)
    depois = codigo.gt(200).multiply(codigo.subtract(200))
    return desde_1985.add(depois).rename("idade")


def _simples(nome: str) -> str:
    return unicodedata.normalize("NFKD", nome).encode("ascii", "ignore").decode().lower().strip()


_NOMES_GAUL: dict[str, str] = {}


def limite_da_uf(uf: str) -> ee.Geometry:
    """Limite da UF com folga. O nome no GAUL pode vir com ou sem acento: compara sem acento e sem caixa."""
    estados = ee.FeatureCollection(LIMITES).filter(ee.Filter.eq("ADM0_NAME", "Brazil"))
    if not _NOMES_GAUL:
        for nome in estados.aggregate_array("ADM1_NAME").distinct().getInfo():
            _NOMES_GAUL[_simples(nome)] = nome
    nome = _NOMES_GAUL.get(_simples(UFS[uf]))
    if nome is None:
        raise SystemExit(f"UF {uf} não encontrada em {LIMITES} ({UFS[uf]}); nomes de lá: {sorted(_NOMES_GAUL.values())}")
    return estados.filter(ee.Filter.eq("ADM1_NAME", nome)).geometry().buffer(FOLGA_M, 100)


def main() -> int:
    a = argparse.ArgumentParser(description="Exporta mapas do MapBiomas por UF como COG para o serviço de recortes.")
    a.add_argument("camada", choices=sorted(CAMADAS))
    a.add_argument("ufs", nargs="*")
    a.add_argument("--todas", action="store_true")
    a.add_argument("--projeto", required=True, help="projeto do Google Cloud com o Earth Engine")
    a.add_argument("--bucket", required=True, help="bucket do Cloud Storage (leitura pública)")
    a.add_argument("--prefixo", default="mapbiomas", help="pasta dentro do bucket")
    a.add_argument("--ativo", help="ID do ativo (imagem ou coleção) no Earth Engine; padrão: o da Coleção 11")
    a.add_argument("--filtro", action="append", default=[], help="propriedade=valor para escolher a imagem da coleção")
    a.add_argument("--ano", type=int, default=ANO_PADRAO, help=f"ano do mapa (padrão {ANO_PADRAO})")
    a.add_argument("--banda", help="banda do ano (padrão: classification_<ano>)")
    a.add_argument("--referencia", help="texto da fonte no relatório (padrão: o da Coleção 11)")
    a.add_argument("--esperar", action="store_true", help="espera as tarefas terminarem")
    args = a.parse_args()

    ufs = sorted(UFS) if args.todas else [u.upper() for u in args.ufs]
    if not ufs or any(u not in UFS for u in ufs):
        a.error("informe as UFs (ex.: BA) ou --todas")

    ee.Initialize(project=args.projeto)
    ativo = args.ativo or ATIVOS[args.camada]
    banda = args.banda or f"classification_{args.ano}"
    mapa = imagem(ativo, args.filtro, banda)
    if args.camada == "pastagem_idade":
        mapa = idade_em_anos(mapa.unmask(0), args.ano)
    print(f"{ativo} · {banda}")
    tarefas = []
    for uf in ufs:
        regiao = limite_da_uf(uf)
        nome = f"{args.camada}_{uf.lower()}"
        tarefa = ee.batch.Export.image.toCloudStorage(
            image=mapa.unmask(0).clip(regiao).toUint8(),
            description=f"rebrota_{nome}",
            bucket=args.bucket,
            fileNamePrefix=f"{args.prefixo}/{nome}",
            region=regiao.bounds(),
            scale=30,
            crs="EPSG:4326",
            maxPixels=1e13,
            fileFormat="GeoTIFF",
            fileDimensions=65536,
            formatOptions={"cloudOptimized": True, "noData": 0},
        )
        tarefa.start()
        tarefas.append((uf, tarefa))
        print(f"{uf}: exportação iniciada ({tarefa.id})")

    variavel_ano, variavel_referencia = ANO_E_REFERENCIA[args.camada]
    print("\nNo serviço de recortes (rebrota-recortes → Environment):")
    print(f"  {CAMADAS[args.camada]}=https://storage.googleapis.com/{args.bucket}/{args.prefixo}/{args.camada}_{{uf}}.tif")
    print(f"  {variavel_ano}={args.ano}")
    print(f"  {variavel_referencia}={args.referencia or REFERENCIAS[args.camada]}")
    if not args.esperar:
        print("Acompanhe em https://code.earthengine.google.com/tasks")
        return 0
    falhas = 0
    pendentes = dict(tarefas)
    while pendentes:
        time.sleep(60)
        for uf, tarefa in list(pendentes.items()):
            estado = tarefa.status()
            if estado["state"] in ("COMPLETED", "FAILED", "CANCELLED"):
                del pendentes[uf]
                print(f"{uf}: {estado['state']} {estado.get('error_message', '')}")
                falhas += estado["state"] != "COMPLETED"
    return 2 if falhas else 0


if __name__ == "__main__":
    sys.exit(main())
