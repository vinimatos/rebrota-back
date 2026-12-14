"""
Cópia dos perímetros do CAR em arquivos, um por município: o plano B da busca do imóvel quando o serviço de mapas do CAR
(consulta.car.gov.br/geoserver) não responde. Nada vai para o banco; os arquivos ficam num bucket privado.

Entrada: os GeoPackage oficiais de "Perímetros dos Imóveis" (consulta.car.gov.br/geoservices, um por UF, baixados à mão:
o site pede o "Não sou um robô"), com nomes como BA_AREA_IMOVEL.gpkg, todos numa pasta.

Saída (na pasta de saída, pronta para subir ao bucket privado):
  {UF}/{ibge}.geojson.gz   os imóveis do município (FeatureCollection, EPSG:4674, coordenadas com 6 casas, ~10 cm),
                           com os mesmos nomes de campo do serviço de mapas (o leitor da API é o mesmo) e o "bbox" de
                           cada imóvel (a busca pelo GPS filtra por ele antes de abrir o desenho)
  {UF}/municipios.json     o retângulo de cada município e quantos imóveis tem (a busca pelo GPS escolhe os arquivos)
  versao.json              a data da base de cada UF e quando a cópia foi gerada

A UF e o município saem do código do CAR (BA-2905800-...: 2905800 é o código do IBGE). O GeoPackage vem em EPSG:4326;
a diferença para o SIRGAS 2000 (EPSG:4674) é de centímetros, e a cópia é marcada como 4674, como o resto do Rebrota.

Uso:
  pip install -r requirements-copia-car.txt
  python gerar_copia_car.py ~/Downloads/car-2026-12 --base-em 2026-12-13            # gera em ./copia-car
  python gerar_copia_car.py ~/Downloads/car-2026-12 --base-em 2026-12-13 --saida /tmp/copia
  python gerar_copia_car.py ~/Downloads/car-2026-12 --base-em 2026-12-13 --enviar s3://rebrota-car

--base-em: a "Última atualização" que o site mostra na linha do tema (vai para o versao.json).
--enviar: depois de gerar, sobe a pasta com o AWS CLI (aws s3 sync --delete, objetos privados). O bucket é privado: só a
API lê, com a chave dela (ConsultaCar__ChaveCopiaCar e ConsultaCar__SegredoCopiaCar no servidor). A chave de quem envia fica
no "aws configure" ou nas variáveis AWS_ACCESS_KEY_ID e AWS_SECRET_ACCESS_KEY (nunca no repositório). Para o bucket do
Lightsail, informe também --endpoint se ele não for o padrão da região.

Saída: 0 tudo gerado (e enviado); 2 erro nos argumentos, arquivo que não é o esperado ou falha no envio.
"""

from __future__ import annotations

import argparse
import datetime as dt
import gzip
import json
import os
import re
import sqlite3
import subprocess
import sys
from pathlib import Path

try:
    from shapely import wkb
except ModuleNotFoundError:
    sys.exit("Falta o shapely. Rode: pip install -r requirements-copia-car.txt")

CASAS = 6
CODIGO = re.compile(r"^([A-Z]{2})-(\d{7})-[0-9A-F]{32}$")
ARQUIVO = re.compile(r"^([A-Z]{2})_AREA_IMOVEL\.gpkg$", re.IGNORECASE)

# Campo do GeoPackage oficial -> nome no serviço de mapas (camadas mv_iru/mv_ast/mv_pct), que é o que a API lê
CAMPOS = {
    "ind_status": "status_imovel",
    "des_condic": "situacao_analise",
    "num_area": "nu_area_imovel",
    "municipio": "municipio",
    "mod_fiscal": "modulos_rurais",
    "ind_tipo": "tipo_imovel",
    "dat_criaca": "dat_criacao",
    "dat_atuali": "dat_atualizacao",
    "num_retific": "num_retificacao",
}

# Tamanho do retângulo no cabeçalho do desenho do GeoPackage, pelo indicador dos bits 1 a 3 das flags
ENVELOPE = {0: 0, 1: 32, 2: 48, 3: 48, 4: 64}


def desenho(blob: bytes):
    """O desenho de um GeoPackage: cabeçalho "GP" (versão, flags, SRS e o retângulo opcional) seguido do WKB."""
    if blob is None or len(blob) < 8 or blob[:2] != b"GP":
        raise ValueError("desenho sem o cabeçalho do GeoPackage")
    flags = blob[3]
    if flags & 0b10000:  # desenho vazio
        return None
    indicador = (flags >> 1) & 0b111
    if indicador not in ENVELOPE:
        raise ValueError(f"retângulo do cabeçalho desconhecido ({indicador})")
    return wkb.loads(bytes(blob[8 + ENVELOPE[indicador]:]))


def arredondar(coordenadas):
    if isinstance(coordenadas[0], (int, float)):
        return [round(coordenadas[0], CASAS), round(coordenadas[1], CASAS)]
    return [arredondar(c) for c in coordenadas]


def geojson(geometria) -> dict | None:
    """MultiPolygon do imóvel (Polygon vira MultiPolygon, como o serviço de mapas entrega)."""
    if geometria is None or geometria.is_empty:
        return None
    mapa = geometria.__geo_interface__
    if mapa["type"] == "Polygon":
        return {"type": "MultiPolygon", "coordinates": [arredondar(mapa["coordinates"])]}
    if mapa["type"] == "MultiPolygon":
        return {"type": "MultiPolygon", "coordinates": arredondar(mapa["coordinates"])}
    return None


def valor(v):
    if isinstance(v, bytes):
        return v.decode("utf-8", "replace")
    if isinstance(v, str):
        v = v.strip()
        return v or None
    return v


def ler_uf(arquivo: Path, uf: str, saida: Path) -> dict:
    """Gera os arquivos dos municípios da UF. Devolve o resumo (imóveis, municípios, ignorados e bytes)."""
    conexao = sqlite3.connect(f"file:{arquivo}?mode=ro", uri=True)
    try:
        tabelas = conexao.execute(
            "SELECT table_name, column_name FROM gpkg_geometry_columns WHERE upper(table_name) = 'AREA_IMOVEL'").fetchall()
        if not tabelas:
            raise ValueError(f"{arquivo.name}: não tem a camada AREA_IMOVEL (é o tema \"Perímetros dos Imóveis\"?)")
        tabela, coluna = tabelas[0]
        existentes = {r[1] for r in conexao.execute(f'PRAGMA table_info("{tabela}")')}
        faltam = {"cod_imovel", *CAMPOS} - existentes
        if faltam:
            raise ValueError(f"{arquivo.name}: faltam os campos {sorted(faltam)} (o formato do arquivo oficial mudou?)")

        # 1ª passada, leve: só o código, para agrupar por município sem carregar os desenhos
        por_municipio: dict[int, list[int]] = {}
        ignorados = 0
        for rowid, codigo in conexao.execute(f'SELECT rowid, cod_imovel FROM "{tabela}"'):
            achado = CODIGO.match((codigo or "").strip().upper())
            if not achado or achado.group(1) != uf:
                ignorados += 1
                continue
            por_municipio.setdefault(int(achado.group(2)), []).append(rowid)

        pasta = saida / uf
        pasta.mkdir(parents=True, exist_ok=True)
        for velho in pasta.glob("*.geojson.gz"):
            velho.unlink()
        colunas = ", ".join(f'"{c}"' for c in ["cod_imovel", *CAMPOS, coluna])
        municipios = []
        imoveis = 0
        tamanho = 0
        for ibge in sorted(por_municipio):
            feicoes = []
            limites = [180.0, 90.0, -180.0, -90.0]
            ids = por_municipio[ibge]
            for i in range(0, len(ids), 900):  # o SQLite aceita no máximo 999 parâmetros por consulta
                lote = ids[i:i + 900]
                consulta = f'SELECT {colunas} FROM "{tabela}" WHERE rowid IN ({",".join("?" * len(lote))})'
                for linha in conexao.execute(consulta, lote):
                    try:
                        forma = desenho(linha[-1])
                    except Exception:  # desenho corrompido: o imóvel fica de fora e entra na contagem
                        forma = None
                    mapa = geojson(forma)
                    if mapa is None:
                        ignorados += 1
                        continue
                    x0, y0, x1, y1 = (round(n, CASAS) for n in forma.bounds)
                    propriedades = {"cod_imovel": linha[0].strip().upper(), "uf": uf, "idt_municipio": ibge}
                    for campo, nome in zip(CAMPOS.keys(), linha[1:-1]):
                        propriedades[CAMPOS[campo]] = valor(nome)
                    propriedades["fonte"] = "copia_car"
                    feicoes.append({"type": "Feature", "bbox": [x0, y0, x1, y1], "geometry": mapa, "properties": propriedades})
                    limites = [min(limites[0], x0), min(limites[1], y0), max(limites[2], x1), max(limites[3], y1)]
            if not feicoes:
                continue
            corpo = json.dumps({"type": "FeatureCollection", "features": feicoes}, ensure_ascii=False, separators=(",", ":"))
            destino = pasta / f"{ibge}.geojson.gz"
            with gzip.open(destino, "wb", compresslevel=9) as f:
                f.write(corpo.encode("utf-8"))
            bytes_ = destino.stat().st_size
            municipios.append({"ibge": ibge, "nome": feicoes[0]["properties"].get("municipio"), "bbox": limites,
                               "imoveis": len(feicoes), "bytes": bytes_})
            imoveis += len(feicoes)
            tamanho += bytes_

        (pasta / "municipios.json").write_text(
            json.dumps({"uf": uf, "municipios": municipios}, ensure_ascii=False, separators=(",", ":")), encoding="utf-8")
        return {"imoveis": imoveis, "municipios": len(municipios), "ignorados": ignorados, "bytes": tamanho}
    finally:
        conexao.close()


def tamanho(bytes_: int) -> str:
    return f"{bytes_ / 1024 / 1024:,.1f} MB".replace(",", "X").replace(".", ",").replace("X", ".")


def gerar(entrada: Path, saida: Path, base_em: str) -> dict:
    arquivos = sorted((ARQUIVO.match(a.name).group(1).upper(), a) for a in entrada.iterdir() if ARQUIVO.match(a.name))
    if not arquivos:
        raise ValueError(f"nenhum arquivo UF_AREA_IMOVEL.gpkg em {entrada}")
    saida.mkdir(parents=True, exist_ok=True)
    versao_arquivo = saida / "versao.json"
    versao = json.loads(versao_arquivo.read_text(encoding="utf-8")) if versao_arquivo.exists() else {"ufs": {}}
    total = 0
    for uf, arquivo in arquivos:
        print(f"{uf}: lendo {arquivo.name}...", flush=True)
        resumo = ler_uf(arquivo, uf, saida)
        total += resumo["bytes"]
        imoveis = f"{resumo['imoveis']:,}".replace(",", ".")
        print(f"{uf}: {imoveis} imóveis em {resumo['municipios']} municípios, {tamanho(resumo['bytes'])}"
              f" ({resumo['ignorados']} sem código válido ou sem desenho)", flush=True)
        versao["ufs"][uf] = {"base_em": base_em, "imoveis": resumo["imoveis"], "municipios": resumo["municipios"],
                             "bytes": resumo["bytes"]}
    versao["gerado_em"] = dt.datetime.now(dt.timezone.utc).isoformat(timespec="seconds")
    versao_arquivo.write_text(json.dumps(versao, ensure_ascii=False, indent=1), encoding="utf-8")
    print(f"Pronto: {len(arquivos)} UF(s), {tamanho(total)} nesta rodada, em {saida}")
    return versao


def enviar(saida: Path, destino: str, endpoint: str | None) -> None:
    comando = ["aws", "s3", "sync", str(saida), destino, "--delete", "--acl", "private", "--only-show-errors"]
    if endpoint:
        comando += ["--endpoint-url", endpoint]
    print("Enviando:", " ".join(comando), flush=True)
    subprocess.run(comando, check=True)
    print("Enviado.")


def main(argv: list[str] | None = None) -> int:
    p = argparse.ArgumentParser(description="Gera a cópia dos perímetros do CAR, um arquivo por município.")
    p.add_argument("entrada", type=Path, help="pasta com os UF_AREA_IMOVEL.gpkg")
    p.add_argument("--base-em", required=True, help="data da base no site (AAAA-MM-DD)")
    p.add_argument("--saida", type=Path, default=Path("copia-car"), help="pasta de saída (padrão: ./copia-car)")
    p.add_argument("--enviar", metavar="s3://bucket[/pasta]", help="sobe a pasta de saída com o AWS CLI")
    p.add_argument("--endpoint", default=os.environ.get("AWS_ENDPOINT_URL"), help="endpoint do S3 (opcional)")
    a = p.parse_args(argv)
    try:
        dt.date.fromisoformat(a.base_em)
    except ValueError:
        print("--base-em deve ser uma data AAAA-MM-DD (a \"Última atualização\" do site).", file=sys.stderr)
        return 2
    if not a.entrada.is_dir():
        print(f"{a.entrada} não é uma pasta.", file=sys.stderr)
        return 2
    try:
        gerar(a.entrada, a.saida, a.base_em)
        if a.enviar:
            enviar(a.saida, a.enviar, a.endpoint)
    except (ValueError, sqlite3.DatabaseError) as erro:
        print(f"Erro: {erro}", file=sys.stderr)
        return 2
    except (subprocess.CalledProcessError, FileNotFoundError) as erro:
        print(f"Falha no envio (o AWS CLI está instalado e com a chave?): {erro}", file=sys.stderr)
        return 2
    return 0


if __name__ == "__main__":
    sys.exit(main())
