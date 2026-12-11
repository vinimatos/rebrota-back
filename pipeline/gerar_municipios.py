"""Gera a migration que carrega os municípios (a sede de cada um) na tabela municipio (0077_deslocamento.sql).

A ida à fazenda usa o município para o ponto de saída do caminho. A base vem do IBGE: a camada de cidades
(sedes municipais) da Base Cartográfica Contínua do Brasil 1:250.000 (BC250), `lml_cidade_p`, em shapefile,
baixada de geoftp.ibge.gov.br. Também aceita um CSV com as colunas codigo;nome;longitude;latitude.

Uso:
    pip install -r requirements-sigmine.txt   # só o pyshp é usado
    python gerar_municipios.py lml_cidade_p.shp ../db/migrations/0078_municipios.sql
    python gerar_municipios.py municipios.csv ../db/migrations/0078_municipios.sql

A UF sai dos dois primeiros dígitos do código do IBGE. Ponto fora do Brasil, código repetido ou sem nome é deixado
de fora e contado no fim. A migration gerada é nova (nunca editar uma já aplicada) e pode rodar de novo sem duplicar.
"""

from __future__ import annotations

import argparse
import csv
import sys
from pathlib import Path

# Código do IBGE da UF (os dois primeiros dígitos do município) → sigla
UF_POR_CODIGO = {
    "11": "RO", "12": "AC", "13": "AM", "14": "RR", "15": "PA", "16": "AP", "17": "TO",
    "21": "MA", "22": "PI", "23": "CE", "24": "RN", "25": "PB", "26": "PE", "27": "AL", "28": "SE", "29": "BA",
    "31": "MG", "32": "ES", "33": "RJ", "35": "SP",
    "41": "PR", "42": "SC", "43": "RS",
    "50": "MS", "51": "MT", "52": "GO", "53": "DF",
}

CAMPOS_CODIGO = ("geocodigo", "cd_mun", "cod_ibge", "codigo_ibge", "codigo", "geocodig_m")
CAMPOS_NOME = ("nome", "nm_mun", "nm_municip", "nome_munic")


def _campo(nomes: list[str], candidatos: tuple[str, ...]) -> str:
    minusculos = {n.lower(): n for n in nomes}
    for c in candidatos:
        if c in minusculos:
            return minusculos[c]
    raise SystemExit(f"Não achei a coluna ({', '.join(candidatos)}) entre: {', '.join(nomes)}")


def ler_shapefile(caminho: Path):
    import shapefile  # pyshp

    with shapefile.Reader(str(caminho), encoding="utf-8") as leitor:
        nomes = [f[0] for f in leitor.fields[1:]]
        campo_codigo, campo_nome = _campo(nomes, CAMPOS_CODIGO), _campo(nomes, CAMPOS_NOME)
        for registro in leitor.iterShapeRecords():
            pontos = registro.shape.points
            if not pontos:
                continue
            lon, lat = pontos[0][0], pontos[0][1]
            yield str(registro.record[campo_codigo]), str(registro.record[campo_nome]), lon, lat


def ler_csv(caminho: Path):
    with caminho.open(encoding="utf-8-sig", newline="") as arquivo:
        for linha in csv.DictReader(arquivo, delimiter=";"):
            yield linha["codigo"], linha["nome"], float(linha["longitude"].replace(",", ".")), float(linha["latitude"].replace(",", "."))


def _sql(texto: str) -> str:
    return "'" + texto.replace("'", "''") + "'"


def gerar(entrada: Path, saida: Path) -> None:
    linhas = ler_csv(entrada) if entrada.suffix.lower() == ".csv" else ler_shapefile(entrada)
    vistos: dict[str, tuple[str, str, float, float]] = {}
    fora = 0
    for codigo, nome, lon, lat in linhas:
        codigo = "".join(ch for ch in codigo if ch.isdigit())[:7]
        nome = " ".join(nome.split())
        uf = UF_POR_CODIGO.get(codigo[:2])
        if len(codigo) != 7 or uf is None or not (2 <= len(nome) <= 80) or not (-34 <= lat <= 6 and -74 <= lon <= -28) or codigo in vistos:
            fora += 1
            continue
        vistos[codigo] = (nome, uf, lon, lat)
    if not vistos:
        raise SystemExit("Nenhum município lido.")

    valores = ",\n".join(
        f"  ({_sql(c)}, {_sql(n)}, {_sql(uf)}, ST_SetSRID(ST_MakePoint({lon:.6f}, {lat:.6f}), 4674))"
        for c, (n, uf, lon, lat) in sorted(vistos.items())
    )
    saida.write_text(
        "-- Municípios do IBGE (a sede de cada um), para o ponto de saída da ida à fazenda (0077).\n"
        f"-- Gerado por pipeline/gerar_municipios.py a partir de {entrada.name}: {len(vistos)} municípios.\n"
        "--\n-- Para desfazer: DELETE FROM municipio (antes de algum caminho usar).\n\n"
        "INSERT INTO municipio (codigo_ibge, nome, uf, sede) VALUES\n"
        f"{valores}\n"
        "ON CONFLICT (codigo_ibge) DO UPDATE SET nome = EXCLUDED.nome, uf = EXCLUDED.uf, sede = EXCLUDED.sede;\n",
        encoding="utf-8",
    )
    print(f"{len(vistos)} municípios em {saida}; {fora} linhas deixadas de fora.", file=sys.stderr)


if __name__ == "__main__":
    argumentos = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    argumentos.add_argument("entrada", type=Path, help="lml_cidade_p.shp (BC250 do IBGE) ou CSV codigo;nome;longitude;latitude")
    argumentos.add_argument("saida", type=Path, help="a migration nova, ex.: ../db/migrations/0078_municipios.sql")
    a = argumentos.parse_args()
    gerar(a.entrada, a.saida)
