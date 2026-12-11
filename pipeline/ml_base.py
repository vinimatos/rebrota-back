#!/usr/bin/env python3
"""
Base de ML do Rebrota: o que todo modelo de previsão usa (entrega 2 do plano).

- Lê o serie_cenas.csv do analisar_fazenda.py (só fotos com 80% ou mais da zona limpa, uma por dia e zona).
- Teste no passado (backtest): para cada data base, o modelo só vê as fotos até ela e prevê a faixa
  (p10, p50, p90) do índice dali a N dias; a previsão é conferida com a foto que veio depois.
- Compara com a referência simples, a mesma do portão 1 do sistema: a mediana das medianas mensais do mesmo
  mês nos anos anteriores (a "faixa normal" do mês).
- Grava os dois arquivos que a área técnica importa em Resultado do script:
    previsoes.csv         modelo,alvo,zona,data_base,horizonte_dias,p10,p50,p90
    avaliacao_modelo.csv  modelo,alvo,zona,horizonte_dias,testes,erro_modelo,erro_referencia,cobertura,inicio,fim

O sistema só mostra ao produtor a previsão que passa no portão 1 (PortaoDoModelo no Core): pelo menos 20
testes, erro do modelo até 95% do erro da referência e faixa que acerta entre 70% e 90% das vezes.

Rodado direto, é um teste de fumaça com o modelo de referência (referencia_v1): a faixa do mesmo mês nos anos
anteriores. Ele não passa no portão por definição (é a própria referência) e serve para conferir o caminho
inteiro, do CSV até a tela da área técnica:

  python ml_base.py resultado/serie_cenas.csv --saida resultado
"""
from __future__ import annotations

import argparse
import csv
import datetime as dt
import os
from dataclasses import dataclass
from typing import Callable, Iterable

import numpy as np
import pandas as pd

ALVOS = ("ndvi", "ndti")
MIN_VALIDOS = 80.0          # % da zona sem nuvem (a mesma regra do sistema)
TOLERANCIA_DIAS = 8         # a foto que confere a previsão pode cair até 8 dias antes ou depois da data alvo
PASSO_DIAS = 8          # datas base espaçadas: fotos de dias seguidos dariam testes quase repetidos
MIN_ANOS_REFERENCIA = 3     # anos anteriores com o mesmo mês, no mínimo, para a referência valer

# Previsão: (p10, p50, p90) ou None quando o modelo não tem como prever
Faixa = tuple[float, float, float]
Previsor = Callable[[pd.DataFrame, str, str, pd.Timestamp, int], "Faixa | None"]


def ler_serie(caminho: str, min_validos: float = MIN_VALIDOS) -> pd.DataFrame:
    """serie_cenas.csv -> data, zona, ndvi, ndti. Uma foto por dia e zona, só as válidas: o Sentinel-2 antes
    do Landsat (que já vem na escala do Sentinel-2) e, no mesmo satélite, a mais limpa; empate, a de menor id."""
    df = pd.read_csv(caminho, parse_dates=["data"])
    df = df[(df["pixels_validos_pct"] >= min_validos) & df["ndvi"].notna() & df["ndti"].notna()].copy()
    df["_landsat"] = df["item"].astype(str).str.match(r"^L[CTEO]0\d_")
    df = (df.sort_values(["_landsat", "pixels_validos_pct", "item"], ascending=[True, False, True], kind="mergesort")
            .drop_duplicates(["data", "zona"]))
    return df[["data", "zona", "ndvi", "ndti"]].sort_values(["zona", "data"]).reset_index(drop=True)


def observacao(serie_zona: pd.DataFrame, alvo: str, data: pd.Timestamp, tolerancia: int = TOLERANCIA_DIAS) -> float | None:
    """O índice da foto mais perto da data, dentro da tolerância; None sem foto boa perto."""
    distancia = (serie_zona["data"] - data).abs()
    if distancia.empty or distancia.min() > pd.Timedelta(days=tolerancia):
        return None
    return float(serie_zona.loc[distancia.idxmin(), alvo])


def medianas_mensais(historico: pd.DataFrame, alvo: str) -> pd.Series:
    """Mediana de cada mês de cada ano, indexada por (ano, mês)."""
    return historico.groupby([historico["data"].dt.year, historico["data"].dt.month])[alvo].median()


def referencia(historico: pd.DataFrame, alvo: str, data_alvo: pd.Timestamp) -> float | None:
    """A mediana das medianas do mesmo mês nos anos anteriores ao da data alvo (só com o que se sabia na data base)."""
    mensal = medianas_mensais(historico, alvo)
    mesmo_mes = [v for (ano, mes), v in mensal.items() if mes == data_alvo.month and ano < data_alvo.year]
    return float(np.median(mesmo_mes)) if len(mesmo_mes) >= MIN_ANOS_REFERENCIA else None


def prever_referencia(historico: pd.DataFrame, zona: str, alvo: str, base: pd.Timestamp, horizonte: int) -> Faixa | None:
    """
    Modelo de referência (referencia_v1): o meio é a própria referência do portão e a faixa vai do p10 ao p90 dos
    valores do mesmo mês nos anos anteriores. Erra igual à referência, então nunca passa no portão.
    """
    alvo_data = base + pd.Timedelta(days=horizonte)
    meio = referencia(historico, alvo, alvo_data)
    if meio is None:
        return None
    valores = historico[(historico["data"].dt.month == alvo_data.month) & (historico["data"].dt.year < alvo_data.year)][alvo]
    p10, p90 = np.percentile(valores, [10, 90])
    return float(min(p10, meio)), meio, float(max(p90, meio))


@dataclass
class Avaliacao:
    modelo: str
    alvo: str
    zona: str
    horizonte_dias: int
    testes: int
    erro_modelo: float
    erro_referencia: float
    cobertura: float
    inicio: dt.date
    fim: dt.date


def datas_base(serie_zona: pd.DataFrame, inicio: pd.Timestamp, passo: int = PASSO_DIAS) -> list[pd.Timestamp]:
    """Fotos válidas a partir de 'inicio', com pelo menos 'passo' dias entre uma e outra."""
    datas: list[pd.Timestamp] = []
    for d in serie_zona.loc[serie_zona["data"] >= inicio, "data"]:
        if not datas or (d - datas[-1]).days >= passo:
            datas.append(d)
    return datas


def backtest(serie: pd.DataFrame, prever: Previsor, modelo: str, horizontes: Iterable[int], inicio: str = "2021-01-01",
             alvos: Iterable[str] = ALVOS) -> list[Avaliacao]:
    """Teste no passado: o modelo só vê as fotos até a data base; erro e acerto da faixa contra a foto que veio depois."""
    resultado: list[Avaliacao] = []
    for zona, serie_zona in serie.groupby("zona"):
        bases = datas_base(serie_zona, pd.Timestamp(inicio))
        for alvo in alvos:
            for h in horizontes:
                erros, erros_ref, dentro, usadas = [], [], 0, []
                for base in bases:
                    historico = serie_zona[serie_zona["data"] <= base]
                    data_alvo = base + pd.Timedelta(days=h)
                    obs = observacao(serie_zona, alvo, data_alvo)
                    ref = referencia(historico, alvo, data_alvo)
                    faixa = prever(historico, zona, alvo, base, h) if obs is not None and ref is not None else None
                    if faixa is None:
                        continue
                    p10, p50, p90 = sorted(faixa)
                    erros.append(abs(p50 - obs))
                    erros_ref.append(abs(ref - obs))
                    dentro += p10 <= obs <= p90
                    usadas.append(base)
                if usadas:
                    resultado.append(Avaliacao(modelo, alvo, zona, h, len(usadas), float(np.mean(erros)), float(np.mean(erros_ref)),
                                               dentro / len(usadas), min(usadas).date(), max(usadas).date()))
    return resultado


def previsoes_atuais(serie: pd.DataFrame, prever: Previsor, modelo: str, horizontes: Iterable[int],
                     alvos: Iterable[str] = ALVOS) -> list[dict]:
    """A previsão de hoje: a partir da foto válida mais recente de cada zona."""
    linhas = []
    for zona, serie_zona in serie.groupby("zona"):
        base = serie_zona["data"].max()
        for alvo in alvos:
            for h in horizontes:
                faixa = prever(serie_zona, zona, alvo, base, h)
                if faixa is not None:
                    linhas.append({"modelo": modelo, "alvo": alvo, "zona": zona, "data_base": base.date(), "horizonte_dias": h, "faixa": faixa})
    return linhas


def _indice(v: float) -> str:
    return f"{min(1.0, max(-1.0, v)):.6f}"


def escrever_previsoes(linhas: list[dict], pasta: str) -> str:
    caminho = os.path.join(pasta, "previsoes.csv")
    with open(caminho, "w", newline="", encoding="utf-8") as f:
        w = csv.writer(f)
        w.writerow(["modelo", "alvo", "zona", "data_base", "horizonte_dias", "p10", "p50", "p90"])
        for l in linhas:
            p10, p50, p90 = sorted(l["faixa"])
            w.writerow([l["modelo"], l["alvo"], l["zona"], l["data_base"].isoformat(), l["horizonte_dias"], _indice(p10), _indice(p50), _indice(p90)])
    return caminho


def escrever_avaliacao(avaliacoes: list[Avaliacao], pasta: str) -> str:
    caminho = os.path.join(pasta, "avaliacao_modelo.csv")
    with open(caminho, "w", newline="", encoding="utf-8") as f:
        w = csv.writer(f)
        w.writerow(["modelo", "alvo", "zona", "horizonte_dias", "testes", "erro_modelo", "erro_referencia", "cobertura", "inicio", "fim"])
        for a in avaliacoes:
            w.writerow([a.modelo, a.alvo, a.zona, a.horizonte_dias, a.testes, f"{a.erro_modelo:.6f}", f"{a.erro_referencia:.6f}",
                        f"{a.cobertura:.4f}", a.inicio.isoformat(), a.fim.isoformat()])
    return caminho


def resumo(avaliacoes: list[Avaliacao]) -> None:
    """No terminal: o mesmo portão do sistema, para saber antes de enviar."""
    for a in avaliacoes:
        passa = a.testes >= 20 and a.erro_modelo <= 0.95 * a.erro_referencia and 0.70 <= a.cobertura <= 0.90
        print(f"  {a.zona:<16} {a.alvo} {a.horizonte_dias:>3}d  testes {a.testes:>3}  erro {a.erro_modelo:.3f} x ref {a.erro_referencia:.3f}"
              f"  faixa {a.cobertura:.0%}  {'PASSA' if passa else 'não passa'}")


def main() -> None:
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("serie_cenas")
    ap.add_argument("--saida", default="resultado")
    ap.add_argument("--horizontes", default="30,60,90")
    ap.add_argument("--inicio-teste", default="2021-01-01", help="primeira data base do teste no passado")
    args = ap.parse_args()
    horizontes = [int(h) for h in args.horizontes.split(",")]
    os.makedirs(args.saida, exist_ok=True)

    serie = ler_serie(args.serie_cenas)
    print(f"{len(serie)} fotos válidas em {serie['zona'].nunique()} zonas ({serie['data'].min().date()} a {serie['data'].max().date()})")
    avaliacoes = backtest(serie, prever_referencia, "referencia_v1", horizontes, args.inicio_teste)
    resumo(avaliacoes)
    print(escrever_avaliacao(avaliacoes, args.saida))
    print(escrever_previsoes(previsoes_atuais(serie, prever_referencia, "referencia_v1", horizontes), args.saida))


if __name__ == "__main__":
    main()
