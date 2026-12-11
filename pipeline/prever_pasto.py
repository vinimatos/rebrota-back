#!/usr/bin/env python3
"""
Previsão do pasto (entrega 6 do plano de ML): a faixa do verde (NDVI) e do capim seco em pé (NDTI) de cada área
daqui a 30, 60 e 90 dias, com o teste no passado e o portão 1 da base (ml_base.py).

Como o modelo pensa
- O alvo não é o índice cru: é o desvio da data alvo contra o normal daquele mês (mediana do mesmo mês nos anos
  anteriores). O normal já carrega a estação do ano; o modelo aprende quanto do "mais seco" ou "mais verde" de hoje
  continua até lá, e quanto a chuva dos últimos meses muda isso.
- Entradas, só com o que se sabe na data base: o índice de hoje e o desvio de hoje; os desvios de cerca de 16, 32 e
  64 dias antes; o outro índice; a chuva dos últimos 30, 60 e 90 dias (se o serie_chuva.csv vier); o mês alvo e o
  prazo. A chuva que ainda vai cair não entra: a previsão vale "se a chuva vier como nos outros anos".
- Um modelo para todas as zonas (LightGBM, meio da faixa pelo erro absoluto) e a faixa p10–p90 pelos erros numa
  parte separada do treino (conformal), para a faixa acertar perto de 8 em cada 10 vezes.
- Teste no passado ano a ano: para as datas base de um ano, o modelo é treinado só com casos cuja data alvo é
  anterior a 1º de janeiro daquele ano. Nada do futuro entra.

Uso:
  python prever_pasto.py resultado/serie_cenas.csv --chuva resultado/serie_chuva.csv --saida resultado

Gera previsoes.csv e avaliacao_modelo.csv (modelo pasto_lgbm_v1), para enviar em Resultado do script.
"""
from __future__ import annotations

import argparse
import os
import warnings

import lightgbm as lgb
import numpy as np
import pandas as pd

import ml_base

MODELO = "pasto_lgbm_v1"
HORIZONTES = (30, 60, 90)
LAGS = (16, 32, 64)
TOLERANCIA_LAG = 8
SEMENTE = 7

warnings.filterwarnings("ignore", category=UserWarning)


def ler_chuva(caminho: str | None) -> pd.Series | None:
    """serie_chuva.csv -> mm por dia (uma fonte só: a de nome menor, como o sistema)."""
    if not caminho:
        return None
    df = pd.read_csv(caminho, parse_dates=["data"])
    df = df.sort_values("fonte").drop_duplicates("data", keep="first")
    return df.set_index("data")["mm"].sort_index()


def normal_do_mes(historico: pd.DataFrame, alvo: str, mes: int, antes_do_ano: int, minimo: int = 1) -> float | None:
    """Mediana das medianas do mês nos anos anteriores (no treino basta 1 ano; o portão usa a referência com 3)."""
    mensal = ml_base.medianas_mensais(historico, alvo)
    valores = [v for (ano, m), v in mensal.items() if m == mes and ano < antes_do_ano]
    return float(np.median(valores)) if len(valores) >= minimo else None


def valor_antes(serie_zona: pd.DataFrame, alvo: str, data: pd.Timestamp) -> tuple[float, pd.Timestamp] | None:
    """A foto válida mais perto de 'data', sem passar dela, até TOLERANCIA_LAG dias antes."""
    antes = serie_zona[(serie_zona["data"] <= data) & (serie_zona["data"] >= data - pd.Timedelta(days=TOLERANCIA_LAG))]
    if antes.empty:
        return None
    linha = antes.iloc[-1]
    return float(linha[alvo]), linha["data"]


def caracteristicas(historico: pd.DataFrame, alvo: str, base: pd.Timestamp, h: int, chuva: pd.Series | None) -> dict | None:
    """As entradas do modelo na data base, só com o histórico até ela. None quando falta o normal do mês."""
    outro = "ndti" if alvo == "ndvi" else "ndvi"
    hoje = historico.iloc[-1]
    data_alvo = base + pd.Timedelta(days=h)
    normal_hoje = normal_do_mes(historico, alvo, base.month, base.year)
    normal_alvo = normal_do_mes(historico, alvo, data_alvo.month, data_alvo.year)
    normal_outro = normal_do_mes(historico, outro, base.month, base.year)
    if normal_hoje is None or normal_alvo is None or normal_outro is None:
        return None
    x = {
        "valor": float(hoje[alvo]),
        "desvio": float(hoje[alvo]) - normal_hoje,
        "desvio_outro": float(hoje[outro]) - normal_outro,
        "normal_alvo": normal_alvo,
        "mudanca_normal": normal_alvo - normal_hoje,
        "horizonte": h,
        "mes_sen": np.sin(2 * np.pi * data_alvo.month / 12),
        "mes_cos": np.cos(2 * np.pi * data_alvo.month / 12),
    }
    for lag in LAGS:
        achado = valor_antes(historico, alvo, base - pd.Timedelta(days=lag))
        normal_lag = normal_do_mes(historico, alvo, (base - pd.Timedelta(days=lag)).month, base.year)
        x[f"desvio_{lag}"] = achado[0] - normal_lag if achado and normal_lag is not None else np.nan
    if chuva is not None:
        for dias in (30, 60, 90):
            janela = chuva[(chuva.index > base - pd.Timedelta(days=dias)) & (chuva.index <= base)]
            x[f"chuva_{dias}"] = float(janela.sum()) if len(janela) >= dias * 0.8 else np.nan
    return x


def casos(serie: pd.DataFrame, alvo: str, chuva: pd.Series | None) -> pd.DataFrame:
    """Todos os casos (data base, prazo) com a foto da data alvo, para treinar: entradas + desvio que aconteceu."""
    linhas = []
    for zona, serie_zona in serie.groupby("zona"):
        for base in ml_base.datas_base(serie_zona, serie_zona["data"].min(), passo=ml_base.PASSO_DIAS):
            historico = serie_zona[serie_zona["data"] <= base]
            for h in HORIZONTES:
                data_alvo = base + pd.Timedelta(days=h)
                obs = ml_base.observacao(serie_zona, alvo, data_alvo)
                x = caracteristicas(historico, alvo, base, h, chuva) if obs is not None else None
                if x is None:
                    continue
                linhas.append({**x, "zona": zona, "base": base, "data_alvo": data_alvo, "y": obs - x["normal_alvo"]})
    return pd.DataFrame(linhas)


class ModeloPasto:
    """O previsor que o ml_base chama: treina por (alvo, ano da data base) com casos de data alvo anterior ao ano."""

    def __init__(self, serie: pd.DataFrame, chuva: pd.Series | None):
        self.chuva = chuva
        self.casos = {alvo: casos(serie, alvo, chuva) for alvo in ml_base.ALVOS}
        self.cache: dict = {}

    def colunas(self, alvo: str) -> list[str]:
        return [c for c in self.casos[alvo].columns if c not in ("zona", "base", "data_alvo", "y")]

    def treinar(self, alvo: str, corte: pd.Timestamp):
        chave = (alvo, corte)
        if chave in self.cache:
            return self.cache[chave]
        treino = self.casos[alvo]
        treino = treino[treino["data_alvo"] < corte].sort_values("base") if not treino.empty else treino
        if len(treino) < 40:
            self.cache[chave] = None
            return None
        # Os 25% mais recentes ficam de fora do ajuste, para medir o erro honesto e montar a faixa (conformal)
        corte_cal = int(len(treino) * 0.75)
        ajuste, calibra = treino.iloc[:corte_cal], treino.iloc[corte_cal:]
        cols = self.colunas(alvo)
        modelo = lgb.LGBMRegressor(objective="l1", n_estimators=300, learning_rate=0.03, num_leaves=7, min_child_samples=10,
                                   subsample=0.8, subsample_freq=1, colsample_bytree=0.8, random_state=SEMENTE, verbose=-1)
        modelo.fit(ajuste[cols], ajuste["y"])
        residuos = calibra["y"].to_numpy() - modelo.predict(calibra[cols])
        # Depois de medir a faixa, o modelo é ajustado de novo com tudo
        modelo.fit(treino[cols], treino["y"])
        faixa = (float(np.quantile(residuos, 0.10)), float(np.quantile(residuos, 0.90)))
        self.cache[chave] = (modelo, cols, faixa)
        return self.cache[chave]

    def __call__(self, historico: pd.DataFrame, zona: str, alvo: str, base: pd.Timestamp, h: int, corte: pd.Timestamp | None = None):
        treinado = self.treinar(alvo, corte if corte is not None else pd.Timestamp(year=base.year, month=1, day=1))
        x = caracteristicas(historico, alvo, base, h, self.chuva)
        if treinado is None or x is None:
            return None
        modelo, cols, (r10, r90) = treinado
        meio = float(modelo.predict(pd.DataFrame([x])[cols])[0])
        n = x["normal_alvo"]
        return n + meio + r10, n + meio, n + meio + r90


def main() -> None:
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("serie_cenas")
    ap.add_argument("--chuva", help="serie_chuva.csv do chuva_chirps.py (opcional, melhora o modelo)")
    ap.add_argument("--saida", default="resultado")
    ap.add_argument("--inicio-teste", default="2021-01-01")
    args = ap.parse_args()
    os.makedirs(args.saida, exist_ok=True)

    serie = ml_base.ler_serie(args.serie_cenas)
    chuva = ler_chuva(args.chuva)
    print(f"{len(serie)} fotos válidas em {serie['zona'].nunique()} zonas; chuva: {'sim' if chuva is not None else 'não'}")
    modelo = ModeloPasto(serie, chuva)
    avaliacoes = ml_base.backtest(serie, modelo, MODELO, HORIZONTES, args.inicio_teste)
    ml_base.resumo(avaliacoes)
    print(ml_base.escrever_avaliacao(avaliacoes, args.saida))

    # Previsão de hoje: treinada com tudo o que já tem a foto da data alvo
    amanha = serie["data"].max() + pd.Timedelta(days=1)
    def hoje(historico, zona, alvo, base, h):
        return modelo(historico, zona, alvo, base, h, corte=amanha)
    print(ml_base.escrever_previsoes(ml_base.previsoes_atuais(serie, hoje, MODELO, HORIZONTES), args.saida))


if __name__ == "__main__":
    main()
