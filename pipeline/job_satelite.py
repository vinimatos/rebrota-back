#!/usr/bin/env python3
"""
Job do satélite: lê as áreas no banco, busca as cenas Sentinel-2 e Landsat 8 e 9 que faltam e grava imagem e leitura
no banco.

É o mesmo cálculo do analisar_fazenda.py (processar_cena, máscara de nuvem pela banda SCL, NDVI e NDTI pela mediana
da área), sem KML e sem arquivo: os dois lados conversam só pelo banco (contrato no README). A faixa normal não é
calculada aqui: a aplicação recalcula a das áreas que ganharam leitura (RecalculoDaFaixaNormal, a mesma conta da
importação do arquivo).

Cada rodada:
  1. pega o pedido da fila ("Processar agora", divisão ou junção de pastos) ou, uma vez por dia, cria o agendado;
  2. para cada fazenda, lê as áreas ativas com a leitura liberada (menos as represas, que são do agua_represas.py);
     cada área é lida desde o dia em que parou (area.satelite_lido_ate, com 20 dias de folga para as cenas que o
     catálogo publica atrasadas) ou, sem nada lido, desde 1º de janeiro de 2018: área nova ou de desenho trocado recebe
     o histórico inteiro sozinha;
  3. lê só os pares (área, cena) que ainda não estão no banco e grava tudo da fazenda numa transação;
  4. faz o mesmo com o Landsat 8 e 9 (Planetary Computer, landsat.py), já na escala do Sentinel-2 pela reta da fazenda
     (ajuste_satelite). Fazenda sem reta: lê o Landsat desde 2018, mede a reta contra as leituras do Sentinel-2
     (harmonizar.py, a mesma conta do analisar_fazenda.py --landsat), grava a reta e as leituras. Com menos de 15
     pares, o Landsat fica de fora e a medida é tentada de novo depois de um mês;
  5. grava as passagens dos satélites sobre a fazenda (passagem_satelite), inclusive as que a nuvem cobriu: é com
     elas que a tela diz "Nas passagens de 10 e 13 de dezembro, as nuvens cobriram a fazenda";
  6. fecha o processamento com as imagens novas, as cenas com erro e o resumo.

Cena que falha não avança o "lido até" da área: é tentada de novo na próxima rodada. Se o catálogo do Landsat não
responde, o Sentinel-2 é gravado e o "lido até" não anda, para o Landsat daqueles dias vir na próxima rodada. Duas
rodadas ao mesmo tempo não acontecem (trava do banco).

Uso (o cron do Render roda o primeiro de hora em hora):
  export ConnectionStrings__Rebrota='postgresql://...'   # a mesma conexão da aplicação
  python job_satelite.py                 # o pedido da fila; sem pedido, o agendado do dia (a partir das 4h na Bahia)
  python job_satelite.py --agora         # roda o agendado já, mesmo que o de hoje tenha rodado
  python job_satelite.py --so-fila       # só atende pedido da fila
  python job_satelite.py --fazenda <id>  # só uma fazenda (teste), com --agora

Sai com 0 quando terminou (mesmo com cena a tentar de novo) ou não havia o que fazer, 1 quando não conseguiu rodar.
"""
from __future__ import annotations

import argparse
import datetime as dt
import json
import math
import os
import sys
import traceback
from zoneinfo import ZoneInfo

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import analisar_fazenda as af  # noqa: E402
import harmonizar  # noqa: E402
import landsat  # noqa: E402
from carregar_sigmine import conexao_da_aplicacao, descrever, parametros_conexao  # noqa: E402

FUSO = ZoneInfo("America/Bahia")
INICIO_HISTORICO = dt.date(2018, 1, 1)
FOLGA_DIAS = 20          # o catálogo às vezes publica a cena dias depois da passagem
HORA_AGENDADO = 4        # o agendado do dia começa a partir desta hora (Bahia)
MINIMO_LIMPA = 80.0      # leitura válida: 80% ou mais da área sem nuvem (o banco também exige)
NUVEM_MAXIMA = 60.0      # nuvem máxima da cena inteira para ler a cena, como no analisar_fazenda.py
TODAS_AS_CENAS = 101.0   # a busca traz as cenas com qualquer nuvem: as de mais de NUVEM_MAXIMA só viram passagem
HORAS_TRAVADO = 6        # "executando" mais velho que isso é rodada que caiu no meio
TRAVA = 4_127_331        # número da trava do banco (pg_try_advisory_lock) deste job
REMEDIR_DIAS = 30        # fazenda sem reta do Landsat (poucos pares): tenta medir de novo depois deste tempo


def hoje_na_bahia(agora: dt.datetime | None = None) -> dt.date:
    return (agora or dt.datetime.now(dt.timezone.utc)).astimezone(FUSO).date()


# ---------------------------------------------------------------- fila

def liberar_travados(con) -> int:
    """Rodada que caiu no meio (máquina reiniciada, tempo esgotado) deixa o processamento em "executando"."""
    cur = con.execute(
        """UPDATE processamento SET status = 'erro', fim = now(),
                  mensagem = 'A rodada parou no meio (sem resposta por mais de ' || %s || ' horas). A próxima lê o que faltou.'
           WHERE status = 'executando' AND origem IN ('agendado', 'manual', 'divisao')
             AND inicio < now() - make_interval(hours => %s)""", (HORAS_TRAVADO, HORAS_TRAVADO))
    return cur.rowcount


def pegar_pedido(con, hoje: dt.date, agendar: bool, forcar: bool):
    """O pedido da fila, já em "executando"; sem pedido, o agendado do dia (se ainda não rodou). None: nada a fazer."""
    linha = con.execute(
        """UPDATE processamento SET status = 'executando', inicio = now()
           WHERE id = (SELECT id FROM processamento WHERE status = 'pendente' ORDER BY pedido_em LIMIT 1 FOR UPDATE SKIP LOCKED)
           RETURNING id, origem, fazenda_id""").fetchone()
    if linha:
        return {"id": linha[0], "origem": linha[1], "fazenda_id": linha[2]}
    if not agendar:
        return None
    if not forcar:
        agora = dt.datetime.now(dt.timezone.utc).astimezone(FUSO)
        if agora.date() == hoje and agora.hour < HORA_AGENDADO:
            return None
        ja = con.execute(
            """SELECT 1 FROM processamento WHERE origem = 'agendado'
               AND (pedido_em AT TIME ZONE 'America/Bahia')::date = %s AND status <> 'erro' LIMIT 1""", (hoje,)).fetchone()
        if ja:
            return None
    linha = con.execute(
        """INSERT INTO processamento (origem, status, inicio) VALUES ('agendado', 'executando', now())
           RETURNING id, origem, fazenda_id""").fetchone()
    return {"id": linha[0], "origem": linha[1], "fazenda_id": linha[2]}


def finalizar(con, pedido_id: int, status: str, imagens_novas: int, erros: int, mensagem: str):
    con.execute(
        """UPDATE processamento SET status = %s, fim = now(), imagens_novas = %s, erros = %s, mensagem = %s
           WHERE id = %s""", (status, imagens_novas, erros, mensagem[:2000], pedido_id))


# ---------------------------------------------------------------- áreas

def fazendas_com_areas(con, fazenda_id=None):
    """[{id, nome, contorno (shapely), areas: [{id, nome, geom, desde}]}] das fazendas com desenho e área a ler."""
    from shapely.geometry import shape

    filtro, parametros = ("AND f.id = %s", (fazenda_id,)) if fazenda_id else ("", ())
    linhas = con.execute(
        f"""SELECT f.id, f.nome, ST_AsGeoJSON(f.geom), a.id, a.nome, ST_AsGeoJSON(a.geom), a.satelite_lido_ate,
                   (SELECT max(i.data) FROM leitura l JOIN imagem i ON i.id = l.imagem_id WHERE l.area_id = a.id)
            FROM fazenda f JOIN area a ON a.fazenda_id = f.id
            WHERE f.geom IS NOT NULL AND a.ativa AND a.leitura_liberada AND a.tipo <> 'represa' {filtro}
            ORDER BY f.nome, a.nome""", parametros).fetchall()
    fazendas = {}
    for fid, fnome, fgeo, aid, anome, ageo, lido_ate, ultima in linhas:
        f = fazendas.setdefault(fid, {"id": fid, "nome": fnome, "contorno": _valida(shape(json.loads(fgeo))), "areas": []})
        f["areas"].append({"id": aid, "nome": anome, "geom": _valida(shape(json.loads(ageo))),
                           "desde": inicio_da_area(lido_ate, ultima)})
    return list(fazendas.values())


def _valida(g):
    return g if g.is_valid else g.buffer(0)


def inicio_da_area(lido_ate: dt.date | None, ultima_leitura: dt.date | None) -> dt.date:
    """Desde quando ler: do "lido até" (ou da última leitura que veio por arquivo) com a folga; sem nada, 2018."""
    base = lido_ate or ultima_leitura
    if base is None:
        return INICIO_HISTORICO
    return max(INICIO_HISTORICO, base - dt.timedelta(days=FOLGA_DIAS))


def pares_existentes(con, areas_ids) -> set[tuple]:
    """(área, cena) que já estão no banco, válidas ou não: não são lidos de novo."""
    return {(a, c) for a, c in con.execute(
        "SELECT l.area_id, i.cena_id FROM leitura l JOIN imagem i ON i.id = l.imagem_id WHERE l.area_id = ANY(%s)",
        (list(areas_ids),)).fetchall()}


def data_do_item(item) -> dt.date:
    return item.datetime.date() if item.datetime else dt.date.fromisoformat(item.properties["datetime"][:10])


def planejar(itens, areas, existentes):
    """Agrupa as cenas pelas áreas que cada uma ainda precisa ler: {(ids das áreas): [itens]}."""
    grupos = {}
    for item in itens:
        dia = data_do_item(item)
        precisa = tuple(sorted((a["id"] for a in areas
                                if a["desde"] <= dia and (a["id"], item.id) not in existentes), key=str))
        if precisa:
            grupos.setdefault(precisa, []).append(item)
    return grupos


# ---------------------------------------------------------------- leituras

def _numero(v):
    return None if v is None or (isinstance(v, float) and math.isnan(v)) else float(v)


def montar_leituras(registros, area_ids):
    """Linhas do processar_itens → (imagens, leituras, recusadas, sem_pixel), com as regras da importação do arquivo
    (ResultadoDoScript.Planejar): índice fora de −1 a 1 derruba a cena inteira; área sem pixel limpo fica sem leitura;
    válida com 80% ou mais limpa."""
    ids = {str(a): a for a in area_ids}
    recusadas = {r["item"] for r in registros
                 if any(v is not None and not -1 <= v <= 1
                        for v in (_numero(r.get(k)) for k in ("ndvi", "ndti", "ndvi_p25", "ndvi_p75")))}
    leituras, sem_pixel = {}, 0
    for r in registros:
        area = ids.get(str(r["zona"]))
        if area is None or r["item"] in recusadas:
            continue
        ndvi, ndti = _numero(r.get("ndvi")), _numero(r.get("ndti"))
        if ndvi is None or ndti is None:
            sem_pixel += 1
            continue
        pct = min(100.0, max(0.0, float(r["pixels_validos_pct"])))
        leitura = {"area": area, "cena": r["item"], "ndvi": ndvi, "ndti": ndti, "p25": _numero(r.get("ndvi_p25")),
                   "p75": _numero(r.get("ndvi_p75")), "pct": pct, "valida": pct >= MINIMO_LIMPA}
        anterior = leituras.get((area, r["item"]))
        if anterior is None or pct > anterior["pct"]:
            leituras[(area, r["item"])] = leitura
    usadas = {l["cena"] for l in leituras.values()}
    imagens = {}
    for r in registros:
        if r["item"] in usadas and r["item"] not in imagens:
            nuvem = _numero(r.get("nuvem_cena_pct"))
            imagens[r["item"]] = {"cena": r["item"], "data": dt.date.fromisoformat(str(r["data"])[:10]),
                                  "satelite": r.get("satelite") or "sentinel-2",
                                  "nuvem": None if nuvem is None else min(100.0, max(0.0, nuvem))}
    return list(imagens.values()), list(leituras.values()), sorted(recusadas), sem_pixel


def nuvem_da_cena(item) -> float | None:
    return _numero((item.properties or {}).get("eo:cloud_cover"))


def para_ler(itens) -> list:
    """As cenas que valem a leitura: nuvem da cena inteira abaixo de NUVEM_MAXIMA (a regra do analisar_fazenda.py)."""
    return [it for it in itens if (n := nuvem_da_cena(it)) is not None and n < NUVEM_MAXIMA]


def montar_passagens(itens, falhas, recusadas) -> list[dict]:
    """As passagens do satélite que o job conferiu: lidas sem erro (agora ou antes) ou com nuvem demais para ler.
    Cena com erro ou recusada pela trava de sanidade fica de fora: o aviso das nuvens não pode culpar a nuvem por ela.
    Cena sem a nuvem informada também (não foi lida nem se sabe se estava coberta)."""
    fora = {it.id for it in falhas} | set(recusadas)
    passagens = {}
    for it in itens:
        nuvem = nuvem_da_cena(it)
        if it.id in fora or nuvem is None:
            continue
        passagens[it.id] = {"cena": it.id, "data": data_do_item(it), "satelite": af.landsat.satelite(it.id),
                            "nuvem": min(100.0, max(0.0, nuvem))}
    return list(passagens.values())


def gravar(con, imagens, leituras, lido_ate: dict, fazenda_id=None, passagens=(), ajuste=None) -> int:
    """Imagens, leituras, o "lido até" de cada área, as passagens e a reta do Landsat da fazenda numa transação.
    Devolve as imagens novas."""
    novas = 0
    with con.transaction():
        if ajuste is not None:
            for _, l in ajuste.iterrows():
                con.execute(
                    """INSERT INTO ajuste_satelite (fazenda_id, grupo, indice, a, b, pares, erro_antes, erro_depois, usado)
                       VALUES (%s, %s, %s, %s, %s, %s, %s, %s, %s)
                       ON CONFLICT (fazenda_id, grupo, indice) DO UPDATE SET a = excluded.a, b = excluded.b,
                         pares = excluded.pares, erro_antes = excluded.erro_antes, erro_depois = excluded.erro_depois,
                         usado = excluded.usado, medido_em = now()""",
                    (fazenda_id, l["grupo"], l["indice"], float(l["a"]), float(l["b"]), int(l["pares"]),
                     _numero(l.get("erro_antes")), _numero(l.get("erro_depois")), bool(l["usado"])))
        for im in imagens:
            nova = con.execute(
                """INSERT INTO imagem (data, satelite, cena_id, nuvem_cena) VALUES (%s, %s, %s, %s)
                   ON CONFLICT (cena_id) DO UPDATE SET nuvem_cena = coalesce(excluded.nuvem_cena, imagem.nuvem_cena)
                   RETURNING (xmax = 0)""", (im["data"], im["satelite"], im["cena"], im["nuvem"])).fetchone()[0]
            novas += bool(nova)
        for l in leituras:
            con.execute(
                """INSERT INTO leitura (area_id, imagem_id, ndvi, ndti, ndvi_p25, ndvi_p75, pct_limpa, valida)
                   SELECT %s, i.id, %s, %s, %s, %s, %s, %s FROM imagem i WHERE i.cena_id = %s
                   ON CONFLICT (area_id, imagem_id) DO UPDATE SET
                     ndvi = excluded.ndvi, ndti = excluded.ndti, ndvi_p25 = excluded.ndvi_p25, ndvi_p75 = excluded.ndvi_p75,
                     pct_limpa = excluded.pct_limpa, valida = excluded.valida""",
                (l["area"], l["ndvi"], l["ndti"], l["p25"], l["p75"], l["pct"], l["valida"], l["cena"]))
        for area, dia in lido_ate.items():
            con.execute("UPDATE area SET satelite_lido_ate = %s WHERE id = %s", (dia, area))
        for p in passagens:
            con.execute(
                """INSERT INTO passagem_satelite (fazenda_id, cena_id, data, satelite, nuvem_cena) VALUES (%s, %s, %s, %s, %s)
                   ON CONFLICT (fazenda_id, cena_id) DO NOTHING""",
                (fazenda_id, p["cena"], p["data"], p["satelite"], p["nuvem"]))
    return novas


def lido_ate_por_area(areas, grupos, falhas, hoje: dt.date) -> dict:
    """Até onde cada área ficou lida: hoje, ou a véspera da cena mais antiga que falhou para ela."""
    resultado = {}
    for a in areas:
        falhou = [data_do_item(it) for ids, itens in grupos.items() if a["id"] in ids for it in itens if it in falhas]
        resultado[a["id"]] = min(falhou) - dt.timedelta(days=1) if falhou else hoje
    return resultado


# ---------------------------------------------------------------- Landsat

def buscar_sentinel2(geom, inicio, fim):
    return af.pular_cenas_pagas(af.buscar_cenas(geom, inicio, fim, TODAS_AS_CENAS))


def buscar_landsat(geom, inicio, fim):
    return landsat.buscar_cenas(geom, inicio, fim, TODAS_AS_CENAS)


def ajuste_da_fazenda(con, fazenda_id, agora=None):
    """(reta usada ou None, pode medir agora). Sem linha: mede. Medida sem pares suficientes: só depois de um mês."""
    import pandas as pd

    linhas = con.execute(
        "SELECT grupo, indice, a, b, pares, usado, medido_em FROM ajuste_satelite WHERE fazenda_id = %s",
        (fazenda_id,)).fetchall()
    if not linhas:
        return None, True
    if all(l[5] for l in linhas) and {l[1] for l in linhas} == set(harmonizar.INDICES):
        return pd.DataFrame(linhas, columns=["grupo", "indice", "a", "b", "pares", "usado", "medido_em"]), False
    agora = agora or dt.datetime.now(dt.timezone.utc)
    return None, max(l[6] for l in linhas) < agora - dt.timedelta(days=REMEDIR_DIAS)


def reta_serve(ajuste) -> bool:
    """A reta vale com os dois índices, pares suficientes e sem inclinação absurda (o banco confere o mesmo)."""
    if ajuste is None or ajuste.empty or set(ajuste["indice"]) != set(harmonizar.INDICES):
        return False
    return bool(ajuste["usado"].all() and ajuste["b"].between(0.5, 2).all() and ajuste["a"].between(-0.5, 0.5).all())


def medir_ajuste(sentinel2, landsat_bruto):
    """A reta da fazenda (harmonizar.ajustar) com o Sentinel-2 do banco e da rodada contra o Landsat sem ajuste.
    Sem par nenhum, uma linha por índice com 0 pares (para o job não tentar de novo todo dia)."""
    import pandas as pd

    colunas = ["data", "item", "zona", "pixels_validos_pct", "ndvi", "ndti"]
    bruto = pd.DataFrame([{c: r.get(c) for c in colunas} for r in [*sentinel2, *landsat_bruto]], columns=colunas)
    for c in ("pixels_validos_pct", "ndvi", "ndti"):
        bruto[c] = pd.to_numeric(bruto[c], errors="coerce")
    ajuste = harmonizar.ajustar(bruto) if landsat_bruto else pd.DataFrame()
    ajuste = ajuste[ajuste["grupo"] == "oli"] if not ajuste.empty else ajuste
    if ajuste.empty or set(ajuste["indice"]) != set(harmonizar.INDICES):
        ajuste = pd.DataFrame([{"grupo": "oli", "indice": i, "a": 0.0, "b": 1.0, "pares": 0, "erro_antes": None,
                                "erro_depois": None, "usado": False} for i in harmonizar.INDICES])
    ajuste = ajuste.copy()
    ajuste["usado"] = reta_serve(ajuste)
    return ajuste


def sentinel2_do_banco(con, areas_ids) -> list[dict]:
    """As leituras válidas do Sentinel-2 das áreas, no formato do processar_itens, para medir a reta."""
    return [{"data": d.isoformat(), "item": cena, "zona": str(area), "pixels_validos_pct": pct, "ndvi": ndvi, "ndti": ndti}
            for d, cena, area, pct, ndvi, ndti in con.execute(
                """SELECT i.data, i.cena_id, l.area_id, l.pct_limpa, l.ndvi, l.ndti
                   FROM leitura l JOIN imagem i ON i.id = l.imagem_id
                   WHERE l.area_id = ANY(%s) AND l.valida AND i.satelite NOT LIKE 'landsat%%'""",
                (list(areas_ids),)).fetchall()]


def aplicar_ajuste(registros, ajuste) -> list[dict]:
    """O Landsat na escala do Sentinel-2 (o NDVI também nos percentis), como no serie_cenas.csv do script."""
    import pandas as pd

    if not registros:
        return []
    df = harmonizar.aplicar(pd.DataFrame(registros), ajuste)
    return df.astype(object).where(df.notna(), None).to_dict("records")


def ler_landsat(con, fazenda, hoje, buscar, processar, existentes, sentinel2_da_rodada):
    """O Landsat da fazenda já ajustado. Devolve {itens, grupos, registros, falhas, ajuste (para gravar), nota}."""
    nada = {"itens": [], "grupos": {}, "registros": [], "falhas": {}, "ajuste": None, "nota": None}
    areas = fazenda["areas"]
    ajuste, pode_medir = ajuste_da_fazenda(con, fazenda["id"])
    if ajuste is None and not pode_medir:
        return {**nada, "nota": "Landsat de fora: poucas fotos dos dois satélites para medir o ajuste (mede de novo em até um mês)"}
    medir = ajuste is None
    # para medir a reta, o Landsat desde 2018 em todas as áreas (os pares precisam do valor sem ajuste)
    areas_l = [{**a, "desde": INICIO_HISTORICO} for a in areas] if medir else areas
    itens = buscar(fazenda["contorno"], min(a["desde"] for a in areas_l).isoformat(), hoje.isoformat())
    grupos = planejar(para_ler(itens), areas_l, set() if medir else existentes)
    registros, falhas = ler_grupos(grupos, fazenda, processar)
    novo, nota = None, None
    if medir:
        novo = medir_ajuste(sentinel2_do_banco(con, [a["id"] for a in areas]) + sentinel2_da_rodada, registros)
        pares = int(novo["pares"].min())
        if not novo["usado"].all():
            if falhas:  # medida incompleta: amanhã lê de novo, sem gravar nada
                return {**nada, "falhas": falhas, "nota": "Landsat: medida do ajuste interrompida por cenas com erro"}
            return {**nada, "ajuste": novo,
                    "nota": f"Landsat de fora: {pares} pares de fotos dos dois satélites (precisa de {harmonizar.MIN_PARES})"}
        ajuste, nota = novo, f"Landsat ajustado ao Sentinel-2 com {pares} pares de fotos dos dois satélites"
        # o que já está no banco (o Landsat do arquivo do script) não é trocado
        ja = {(str(a), c) for a, c in existentes}
        registros = [r for r in registros if (r["zona"], r["item"]) not in ja]
    return {"itens": itens, "grupos": grupos, "registros": aplicar_ajuste(registros, ajuste), "falhas": falhas,
            "ajuste": novo, "nota": nota}


# ---------------------------------------------------------------- uma fazenda

def ler_grupos(grupos, fazenda, processar):
    por_id = {a["id"]: a for a in fazenda["areas"]}
    registros, falhas = [], {}
    for ids, itens_do_grupo in grupos.items():
        zonas = {"fazenda": fazenda["contorno"], **{str(i): por_id[i]["geom"] for i in ids}}
        r, f = processar(itens_do_grupo, zonas)
        # cada cena só vale para as áreas que precisavam dela (a zona "fazenda" é só o recorte)
        registros.extend(x for x in r if x["zona"] != "fazenda")
        falhas.update(f)
    return registros, falhas


def processar_fazenda(con, fazenda, hoje, buscar=None, processar=None, workers=4, buscar_l=None):
    """Lê e grava uma fazenda. buscar, buscar_l (Landsat) e processar trocam a busca nos catálogos e a leitura das
    cenas (testes)."""
    buscar = buscar or buscar_sentinel2
    buscar_l = buscar_l or buscar_landsat
    processar = processar or (lambda itens, zonas: af.processar_itens(itens, zonas, workers, rodadas_extras=2))
    areas = fazenda["areas"]
    inicio = min(a["desde"] for a in areas)
    itens = buscar(fazenda["contorno"], inicio.isoformat(), hoje.isoformat())
    existentes = pares_existentes(con, [a["id"] for a in areas])
    grupos = planejar(para_ler(itens), areas, existentes)
    registros, falhas = ler_grupos(grupos, fazenda, processar)

    erro_landsat = None
    try:
        l = ler_landsat(con, fazenda, hoje, buscar_l, processar, existentes, registros)
    except Exception as e:  # catálogo do Landsat fora do ar: o Sentinel-2 é gravado e o Landsat vem na próxima
        erro_landsat = str(e)
        l = {"itens": [], "grupos": {}, "registros": [], "falhas": {}, "ajuste": None,
             "nota": f"Landsat: o catálogo não respondeu ({e}); vem na próxima rodada"}
        traceback.print_exc()

    todos_grupos = {}
    for g in (grupos, l["grupos"]):
        for ids, its in g.items():
            todos_grupos.setdefault(ids, []).extend(its)
    todas_falhas = {**falhas, **l["falhas"]}
    imagens, leituras, recusadas, sem_pixel = montar_leituras(registros + l["registros"], [a["id"] for a in areas])
    passagens = montar_passagens(itens + l["itens"], todas_falhas, recusadas)
    lido_ate = {} if erro_landsat else lido_ate_por_area(areas, todos_grupos, todas_falhas, hoje)
    novas = gravar(con, imagens, leituras, lido_ate, fazenda["id"], passagens, l["ajuste"])
    landsat_lidas = {it.id for g in l["grupos"].values() for it in g}
    return {"cenas": len({it.id for g in todos_grupos.values() for it in g}), "landsat": len(landsat_lidas),
            "imagens_novas": novas, "leituras": len(leituras), "falhas": len(todas_falhas) + bool(erro_landsat),
            "recusadas": len(recusadas), "sem_pixel": sem_pixel, "passagens": len(passagens),
            "historico": sum(1 for a in areas if a["desde"] == INICIO_HISTORICO), "nota_landsat": l["nota"]}


def resumo(nome, r) -> str:
    landsat_lidas = f" ({r['landsat']} do Landsat)" if r.get("landsat") else ""
    partes = [f"{nome}: {r['cenas']} cenas lidas{landsat_lidas}, {r['imagens_novas']} imagens novas, "
              f"{r['leituras']} leituras gravadas"]
    if r["historico"]:
        partes.append(f"{r['historico']} {'área' if r['historico'] == 1 else 'áreas'} com o histórico desde 2018")
    if r["falhas"]:
        partes.append(f"{r['falhas']} cenas com erro (tentadas de novo na próxima rodada)")
    if r["recusadas"]:
        partes.append(f"{r['recusadas']} cenas recusadas pela trava de sanidade (índice fora de −1 a 1)")
    if r.get("nota_landsat"):
        partes.append(r["nota_landsat"])
    return ", ".join(partes) + "."


# ---------------------------------------------------------------- rodada

def rodar(con, agendar=True, forcar=False, fazenda_id=None, buscar=None, processar=None, workers=4, hoje=None,
          buscar_l=None) -> int:
    hoje = hoje or hoje_na_bahia()
    if not con.execute("SELECT pg_try_advisory_lock(%s)", (TRAVA,)).fetchone()[0]:
        print("Outra rodada do job está em andamento; esta termina sem fazer nada.")
        return 0
    try:
        if n := liberar_travados(con):
            print(f"{n} rodada(s) que pararam no meio marcadas com erro.")
        pedido = pegar_pedido(con, hoje, agendar, forcar)
        if pedido is None:
            print("Nada a fazer: nenhum pedido na fila e o agendado de hoje já rodou (ou ainda não é hora).")
            return 0
        print(f"Processamento {pedido['id']} ({pedido['origem']}).")
        # a divisão e a junção pedem uma fazenda; o "Processar agora" e o agendado leem todas
        alvo = fazenda_id or (pedido["fazenda_id"] if pedido["origem"] != "manual" else None)
        mensagens, novas, erros = [], 0, 0
        try:
            fazendas = fazendas_com_areas(con, alvo)
            if not fazendas:
                mensagens.append("Nenhuma fazenda com área para ler.")
            for f in fazendas:
                try:
                    r = processar_fazenda(con, f, hoje, buscar, processar, workers, buscar_l)
                    novas += r["imagens_novas"]
                    erros += r["falhas"]
                    mensagens.append(resumo(f["nome"], r))
                    print("  " + mensagens[-1])
                except Exception as e:  # uma fazenda com problema não derruba as outras
                    erros += 1
                    mensagens.append(f"{f['nome']}: não foi possível ler ({e}). Nada foi gravado desta fazenda.")
                    print("  " + mensagens[-1], file=sys.stderr)
                    traceback.print_exc()
            falhou_tudo = bool(fazendas) and all("não foi possível ler" in m for m in mensagens)
            finalizar(con, pedido["id"], "erro" if falhou_tudo else "concluido", novas, erros, " ".join(mensagens))
            return 0
        except Exception as e:
            finalizar(con, pedido["id"], "erro", novas, erros + 1, f"A rodada parou: {e}")
            raise
    finally:
        con.execute("SELECT pg_advisory_unlock(%s)", (TRAVA,))


def main() -> int:
    ap = argparse.ArgumentParser(description="Job do satélite do Rebrota: lê as áreas no banco e grava as leituras.")
    ap.add_argument("--agora", action="store_true", help="roda o agendado já, mesmo que o de hoje tenha rodado")
    ap.add_argument("--so-fila", action="store_true", help="só atende pedido da fila")
    ap.add_argument("--fazenda", help="só esta fazenda (id)")
    ap.add_argument("--workers", type=int, default=4)
    a = ap.parse_args()

    banco, de_onde = conexao_da_aplicacao()
    if not banco:
        print("Defina ConnectionStrings__Rebrota com a conexão do banco, a mesma da aplicação.", file=sys.stderr)
        return 1
    try:
        parametros = parametros_conexao(banco)
    except ValueError as erro:
        print(f"A conexão {de_onde} não é válida: {erro}", file=sys.stderr)
        return 1
    print(f"Banco: {descrever(parametros)} ({de_onde})")
    import psycopg
    try:
        con = psycopg.connect(autocommit=True, **parametros)
    except psycopg.Error as erro:
        print(f"Não foi possível conectar ao banco: {erro}", file=sys.stderr)
        return 1
    with con:
        try:
            return rodar(con, agendar=not a.so_fila, forcar=a.agora, fazenda_id=a.fazenda, workers=a.workers)
        except Exception:
            traceback.print_exc()
            return 1


if __name__ == "__main__":
    sys.exit(main())
