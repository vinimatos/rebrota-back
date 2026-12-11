#!/usr/bin/env python3
"""
Chuva diária da fazenda pelo CHIRPS 3.0 (UCSB), para o app aprender quanta chuva faz cada área
verdejar.

Lê só o pixel da fazenda (cerca de 5 km) em cada arquivo diário, sem baixar o mapa inteiro. O
servidor da UCSB limita o número de pedidos: a primeira rodada desde 2018 demora (como o script do
Sentinel); as próximas leem o que já está em --saida/serie_chuva.csv e buscam só os dias que faltam.

Versão "sat" (padrão): chuva do dia distribuída pelo satélite (IMERG), melhor para as trovoadas
isoladas do semiárido. A outra é "rnl" (reanálise ERA5).

Saída: --saida/serie_chuva.csv com data, mm e fonte. Envie na área técnica, em "Resultado do
script", junto com os outros CSV (ou sozinho).

Uso:
  python chuva_chirps.py FazCampoFormoso.kml --inicio 2018-01-01 --saida resultado
  python chuva_chirps.py --ponto -10.43,-39.33 --inicio 2024-01-01
"""

import argparse
import csv
import datetime as dt
import os
import sys
import time
from concurrent.futures import ThreadPoolExecutor, as_completed

BASE = "https://data.chc.ucsb.edu/products/CHIRPS/v3.0/daily/final/{versao}/{ano}/chirps-v3.0.{versao}.{ano}.{mes:02d}.{dia:02d}.tif"
CABECALHO = ["data", "mm", "fonte"]

GDAL_ENV = dict(
    GDAL_DISABLE_READDIR_ON_OPEN="EMPTY_DIR",
    CPL_VSIL_CURL_ALLOWED_EXTENSIONS=".tif",
    GDAL_HTTP_MAX_RETRY="2",
    GDAL_HTTP_RETRY_DELAY="5",
)


def ponto_da_fazenda(args):
    """(lon, lat) de um ponto dentro da fazenda: do --ponto (lat,lon) ou do KML."""
    if args.ponto:
        lat, lon = (float(v) for v in args.ponto.split(","))
        return lon, lat
    if not args.kml:
        sys.exit("Informe o KML da fazenda ou --ponto lat,lon.")
    sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
    from analisar_fazenda import montar_zonas
    p = montar_zonas(args.kml)[0]["fazenda"].representative_point()
    return p.x, p.y


def ler_existente(caminho):
    """Dias já baixados: {data: (mm, fonte)}."""
    if not os.path.exists(caminho):
        return {}
    with open(caminho, newline="", encoding="utf-8") as f:
        return {linha["data"]: (linha["mm"], linha["fonte"]) for linha in csv.DictReader(f)}


def ler_dia(dia, lon, lat, versao, tentativas=6):
    """mm do dia no pixel, None se o arquivo ainda não foi publicado. Espera e tenta de novo quando o
    servidor pede calma (429)."""
    import rasterio

    url = BASE.format(versao=versao, ano=dia.year, mes=dia.month, dia=dia.day)
    espera = 10
    for tentativa in range(tentativas):
        try:
            with rasterio.Env(**GDAL_ENV), rasterio.open("/vsicurl/" + url) as ds:
                valor = float(next(ds.sample([(lon, lat)]))[0])
                # Valores negativos são "sem dado" (mar, fora da cobertura)
                return None if valor < 0 or valor != valor else round(valor, 1)
        except Exception as erro:  # noqa: BLE001 - o GDAL devolve tudo como RasterioIOError
            texto = str(erro)
            if "404" in texto or "No such file" in texto:
                return None
            if tentativa == tentativas - 1:
                raise
            time.sleep(espera)
            espera = min(espera * 2, 120)
    return None


def salvar(caminho, todos):
    """Grava o CSV inteiro (também no meio da rodada, para não perder o que já veio se cair)."""
    temporario = caminho + ".tmp"
    with open(temporario, "w", newline="", encoding="utf-8") as f:
        escrita = csv.writer(f)
        escrita.writerow(CABECALHO)
        for data in sorted(todos):
            escrita.writerow([data, *todos[data]])
    os.replace(temporario, caminho)


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("kml", nargs="?")
    ap.add_argument("--ponto", help="lat,lon de um ponto da fazenda (no lugar do KML)")
    ap.add_argument("--inicio", default="2018-01-01")
    ap.add_argument("--fim", default=dt.date.today().isoformat())
    ap.add_argument("--versao", choices=["sat", "rnl"], default="sat")
    ap.add_argument("--workers", type=int, default=3, help="pedidos em paralelo (o servidor limita; não passe de 4)")
    ap.add_argument("--saida", default="resultado")
    args = ap.parse_args()

    lon, lat = ponto_da_fazenda(args)
    os.makedirs(args.saida, exist_ok=True)
    caminho = os.path.join(args.saida, "serie_chuva.csv")
    fonte = f"chirps_v3_{args.versao}"
    existentes = ler_existente(caminho)

    inicio, fim = dt.date.fromisoformat(args.inicio), dt.date.fromisoformat(args.fim)
    dias = [inicio + dt.timedelta(d) for d in range((fim - inicio).days + 1)]
    faltam = [d for d in dias if d.isoformat() not in existentes]
    print(f"Ponto {lat:.4f}, {lon:.4f} · {len(dias)} dias, {len(faltam)} para baixar ({fonte}).")

    novos, sem_arquivo, falhas = {}, [], []

    def guardar(dia, mm):
        if mm is None:
            sem_arquivo.append(dia)
        else:
            novos[dia.isoformat()] = (f"{mm:.1f}", fonte)

    with ThreadPoolExecutor(max_workers=max(1, min(args.workers, 4))) as fila:
        tarefas = {fila.submit(ler_dia, d, lon, lat, args.versao): d for d in faltam}
        for i, tarefa in enumerate(as_completed(tarefas), 1):
            dia = tarefas[tarefa]
            try:
                guardar(dia, tarefa.result())
            except Exception:  # noqa: BLE001 - o servidor pediu calma (429): tenta de novo no fim
                falhas.append(dia)
            if i % 50 == 0:
                print(f"  {i}/{len(faltam)}")
                salvar(caminho, {**existentes, **novos})

    # Os dias que o servidor recusou: de novo, um por vez e com pausa, para não ser recusado outra vez
    if falhas:
        print(f"Tentando de novo {len(falhas)} dias que o servidor recusou, um por vez...")
        ainda = []
        for dia in sorted(falhas):
            time.sleep(3)
            try:
                guardar(dia, ler_dia(dia, lon, lat, args.versao, tentativas=8))
            except Exception as erro:  # noqa: BLE001
                print(f"  {dia}: não foi possível ler ({erro}); fica para a próxima rodada.")
                ainda.append(dia)
        falhas = ainda

    todos = {**existentes, **novos}
    salvar(caminho, todos)

    print(f"{len(novos)} dias novos; {len(todos)} no total em {caminho}.")
    if falhas:
        print(f"{len(falhas)} dias ficaram sem resposta do servidor: rode o mesmo comando de novo mais tarde para completar.")
    if sem_arquivo:
        # O CHIRPS final sai com algumas semanas de atraso: os dias recentes chegam nas próximas rodadas
        print(f"{len(sem_arquivo)} dias ainda sem arquivo publicado (o mais recente: {max(sem_arquivo)}).")


if __name__ == "__main__":
    main()
