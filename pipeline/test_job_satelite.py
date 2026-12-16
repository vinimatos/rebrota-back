"""
Testes do job do satélite (job_satelite.py) com um banco de verdade e as cenas simuladas (sem internet).

Rodam com a variável REBROTA_TESTE_BANCO, a mesma dos testes do .NET (ex.:
Host=localhost;Username=pasto;Password=pasto_dev;Database=postgres): cada rodada cria um banco com todas as
migrations e o apaga no fim. Sem a variável, os testes do banco são pulados.

  cd pipeline && python -m pytest test_job_satelite.py
"""
import datetime as dt
import glob
import math
import os
import uuid

import pytest

import job_satelite as job
from carregar_sigmine import parametros_conexao

SERVIDOR = os.environ.get("REBROTA_TESTE_BANCO")
precisa_banco = pytest.mark.skipif(not SERVIDOR, reason="defina REBROTA_TESTE_BANCO para rodar os testes com o banco")
HOJE = dt.date(2026, 12, 11)


class Item:
    """O pedaço do item do STAC que o job usa."""

    def __init__(self, cena, dia, nuvem=5.0):
        self.id = cena
        self.datetime = dt.datetime(dia.year, dia.month, dia.day, 12, 50, tzinfo=dt.timezone.utc)
        self.properties = {"eo:cloud_cover": nuvem}


def cenas(*dias, nuvem=5.0):
    return [Item(f"S2B_24LUM_{d:%Y%m%d}_0_L2A", d, nuvem) for d in dias]


def processar_fixo(ndvi=0.5, ndti=0.1, pct=95.0, falhar=()):
    """Leitura simulada: o mesmo valor para toda área; as cenas em `falhar` dão erro. Guarda o que foi pedido."""
    pedidos = []

    def processar(itens, zonas):
        pedidos.append(([i.id for i in itens], sorted(z for z in zonas if z != "fazenda")))
        registros, falhas = [], {}
        for it in itens:
            if it.id in falhar:
                falhas[it] = "rede"
                continue
            for zona in zonas:
                registros.append({"data": it.datetime.date().isoformat(), "item": it.id, "satelite": "sentinel-2b",
                                  "nuvem_cena_pct": 5.0, "zona": zona, "pixels_zona": 100, "pixels_validos_pct": pct,
                                  "ndvi": ndvi, "ndti": ndti, "ndvi_p25": ndvi - 0.05, "ndvi_p75": ndvi + 0.05})
        return registros, falhas

    processar.pedidos = pedidos
    return processar


@pytest.fixture(autouse=True)
def buscas_landsat(monkeypatch):
    """Nos testes o catálogo do Landsat não responde nada (sem internet); guarda o início de cada busca."""
    inicios = []
    monkeypatch.setattr(job, "buscar_landsat", lambda geom, inicio, fim: inicios.append(inicio) or [])
    return inicios


# A reta usada para simular o Landsat: Sentinel-2 = A + B × Landsat
A_NDVI, B_NDVI, A_NDTI = -0.1, 1.1, -0.03


def landsat(*dias, nuvem=5.0):
    return [Item(f"LC08_L2SP_216068_{d:%Y%m%d}_02_T1", d, nuvem) for d in dias]


def verde_do_dia(dia, zona):
    """O verde que o Sentinel-2 vê: muda de dia para dia e de área para área (a reta precisa de variação)."""
    return round(0.25 + 0.05 * ((dia.toordinal() * 7) % 9) + (0.04 if zona.endswith(("1", "3", "5", "7", "9")) else 0), 4)


def processar_dois_satelites(falhar=()):
    """Sentinel-2 com o verde do dia; o Landsat do mesmo dia fora da escala, pela reta A + B × Landsat ao contrário."""
    pedidos = []

    def processar(itens, zonas):
        pedidos.append([i.id for i in itens])
        registros, falhas = [], {}
        for it in itens:
            if it.id in falhar:
                falhas[it] = "rede"
                continue
            dia = it.datetime.date()
            for zona in zonas:
                ndvi, ndti = verde_do_dia(dia, zona), 0.10 + verde_do_dia(dia, zona) / 4
                if it.id.startswith("LC08"):
                    ndvi, ndti = (ndvi - A_NDVI) / B_NDVI, ndti - A_NDTI
                registros.append({"data": dia.isoformat(), "item": it.id, "satelite": job.landsat.satelite(it.id),
                                  "nuvem_cena_pct": 5.0, "zona": zona, "pixels_zona": 100, "pixels_validos_pct": 95.0,
                                  "ndvi": ndvi, "ndti": ndti, "ndvi_p25": ndvi - 0.05, "ndvi_p75": ndvi + 0.05})
        return registros, falhas

    processar.pedidos = pedidos
    return processar


def dias(inicio, n, passo=10):
    return [inicio + dt.timedelta(days=passo * i) for i in range(n)]


@pytest.fixture
def con():
    import psycopg

    base = parametros_conexao(SERVIDOR)
    nome = f"pasto_job_{uuid.uuid4().hex}"
    with psycopg.connect(autocommit=True, **base) as admin:
        admin.execute(f"CREATE DATABASE {nome}")
    try:
        with psycopg.connect(autocommit=True, **{**base, "dbname": nome}) as c:
            pasta = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "db", "migrations")
            for script in sorted(glob.glob(os.path.join(pasta, "*.sql"))):
                with open(script, encoding="utf-8") as f:
                    c.execute(f.read())
            c.execute("ALTER TABLE fazenda DISABLE TRIGGER tg_fazenda_conferir_vizinhas")
            yield c
    finally:
        with psycopg.connect(autocommit=True, **base) as admin:
            admin.execute(f"DROP DATABASE IF EXISTS {nome} WITH (FORCE)")


def fazenda(c, areas=("Manga de baixo", "Manga de cima")):
    usuario = c.execute("INSERT INTO usuario (nome, login, senha_hash, perfil) VALUES ('Produtor', %s, 'x', 'produtor') "
                        "RETURNING id", (uuid.uuid4().hex,)).fetchone()[0]
    fid = c.execute("""INSERT INTO fazenda (nome, municipio, uf, usuario_id, geom)
                       VALUES ('Campo Formoso', 'Itaberaba', 'BA', %s,
                               ST_Multi(ST_MakeEnvelope(-39.75, -11.72, -39.73, -11.70, 4674))) RETURNING id""",
                    (usuario,)).fetchone()[0]
    ids = []
    for n, nome in enumerate(areas):
        x = -39.75 + n * 0.01
        ids.append(c.execute("""INSERT INTO area (fazenda_id, nome, nome_original, tipo, geom)
                                VALUES (%s, %s, %s, 'pasto', ST_Multi(ST_MakeEnvelope(%s, -11.72, %s, -11.70, 4674)))
                                RETURNING id""", (fid, nome, nome, x, x + 0.01)).fetchone()[0])
    return fid, ids


# ---------------------------------------------------------------- sem banco

def test_inicio_da_area():
    assert job.inicio_da_area(None, None) == dt.date(2018, 1, 1)
    assert job.inicio_da_area(dt.date(2026, 12, 1), None) == dt.date(2026, 11, 11)
    # sem "lido até", a última leitura que veio por arquivo
    assert job.inicio_da_area(None, dt.date(2026, 11, 30)) == dt.date(2026, 11, 10)
    assert job.inicio_da_area(dt.date(2018, 1, 5), None) == dt.date(2018, 1, 1)


def test_montar_leituras_segue_a_regra_da_importacao():
    a = uuid.uuid4()
    base = {"data": "2026-12-01", "satelite": "sentinel-2b", "nuvem_cena_pct": 3.0, "pixels_zona": 10}
    regs = [
        {**base, "item": "C1", "zona": str(a), "pixels_validos_pct": 79.9, "ndvi": 0.4, "ndti": 0.1, "ndvi_p25": 0.3, "ndvi_p75": 0.5},
        {**base, "item": "C2", "zona": str(a), "pixels_validos_pct": 0.0, "ndvi": math.nan, "ndti": math.nan, "ndvi_p25": math.nan, "ndvi_p75": math.nan},
        {**base, "item": "C3", "zona": str(a), "pixels_validos_pct": 99.0, "ndvi": 1.3, "ndti": 0.1, "ndvi_p25": 0.3, "ndvi_p75": 0.5},
    ]
    imagens, leituras, recusadas, sem_pixel = job.montar_leituras(regs, [a])
    assert [i["cena"] for i in imagens] == ["C1"]
    assert len(leituras) == 1 and leituras[0]["valida"] is False and leituras[0]["area"] == a
    assert recusadas == ["C3"] and sem_pixel == 1


def test_passagens_contam_a_nuvem_mas_nao_o_erro():
    lida, coberta, com_erro, recusada = cenas(dt.date(2026, 12, 8), dt.date(2026, 12, 10), dt.date(2026, 12, 13),
                                              dt.date(2026, 12, 14))
    coberta.properties["eo:cloud_cover"] = 92.0
    sem_nuvem_informada = Item("S2C_24LUM_20261215_0_L2A", dt.date(2026, 12, 15), None)
    itens = [lida, coberta, com_erro, recusada, sem_nuvem_informada]

    # só a cena com até 60% de nuvem vale a leitura
    assert job.para_ler(itens) == [lida, com_erro, recusada]
    passagens = job.montar_passagens(itens, {com_erro: "rede"}, [recusada.id])
    assert [(p["data"], p["nuvem"]) for p in passagens] == [(dt.date(2026, 12, 8), 5.0), (dt.date(2026, 12, 10), 92.0)]
    assert passagens[0]["satelite"] == "sentinel-2b"


# ---------------------------------------------------------------- com banco

@precisa_banco
def test_area_nova_recebe_o_historico_e_a_rodada_seguinte_le_so_o_que_falta(con):
    fid, (a, b) = fazenda(con)
    buscas = []

    def buscar(geom, inicio, fim):
        buscas.append(inicio)
        return cenas(dt.date(2018, 3, 1), dt.date(2026, 12, 1))

    proc = processar_fixo()
    assert job.rodar(con, buscar=buscar, processar=proc, hoje=HOJE, forcar=True) == 0
    assert buscas == ["2018-01-01"]
    assert con.execute("SELECT count(*) FROM leitura").fetchone()[0] == 4
    assert con.execute("SELECT count(*) FROM imagem").fetchone()[0] == 2
    assert con.execute("SELECT count(*) FROM area WHERE satelite_lido_ate = %s", (HOJE,)).fetchone()[0] == 2
    status, novas, msg = con.execute("SELECT status, imagens_novas, mensagem FROM processamento").fetchone()
    assert status == "concluido" and novas == 2 and "histórico desde 2018" in msg

    # no dia seguinte: busca só desde a folga e não lê de novo o par que já está no banco
    proc2 = processar_fixo()
    job.rodar(con, buscar=lambda g, i, f: buscas.append(i) or cenas(dt.date(2026, 12, 1), dt.date(2026, 12, 11)),
              processar=proc2, hoje=HOJE + dt.timedelta(days=1), forcar=True)
    assert buscas[-1] == "2026-11-21"
    assert proc2.pedidos == [(["S2B_24LUM_20261211_0_L2A"], sorted([str(a), str(b)]))]
    assert con.execute("SELECT count(*) FROM leitura").fetchone()[0] == 6


@precisa_banco
def test_cena_com_erro_volta_na_proxima_rodada(con):
    fid, (a, b) = fazenda(con)
    falha = "S2B_24LUM_20261201_0_L2A"
    job.rodar(con, buscar=lambda g, i, f: cenas(dt.date(2026, 11, 1), dt.date(2026, 12, 1)),
              processar=processar_fixo(falhar={falha}), hoje=HOJE, forcar=True)
    assert con.execute("SELECT DISTINCT satelite_lido_ate FROM area").fetchall() == [(dt.date(2026, 11, 30),)]
    status, erros = con.execute("SELECT status, erros FROM processamento").fetchone()
    assert status == "concluido" and erros == 1


@precisa_banco
def test_passagem_coberta_de_nuvem_fica_gravada_sem_leitura(con):
    fid, (a, b) = fazenda(con)
    limpa, coberta = cenas(dt.date(2026, 12, 8)) + cenas(dt.date(2026, 12, 10), nuvem=90.0)
    falha = Item("S2B_24LUM_20261213_0_L2A", dt.date(2026, 12, 13))
    proc = processar_fixo(falhar={falha.id})
    job.rodar(con, buscar=lambda g, i, f: [limpa, coberta, falha], processar=proc, hoje=HOJE, forcar=True)

    # a cena com 90% de nuvem não é lida; a com erro é tentada de novo e ainda não conta como passagem
    assert all(coberta.id not in ids for ids, _ in proc.pedidos)
    assert con.execute("SELECT count(*) FROM imagem WHERE cena_id = %s", (coberta.id,)).fetchone()[0] == 0
    assert con.execute("SELECT data, nuvem_cena FROM passagem_satelite WHERE fazenda_id = %s ORDER BY data",
                       (fid,)).fetchall() == [(dt.date(2026, 12, 8), 5.0), (dt.date(2026, 12, 10), 90.0)]

    # na rodada seguinte a cena volta sem erro e vira passagem; as outras não se repetem
    job.rodar(con, buscar=lambda g, i, f: [limpa, coberta, falha], processar=processar_fixo(),
              hoje=HOJE + dt.timedelta(days=1), forcar=True)
    assert con.execute("SELECT count(*) FROM passagem_satelite WHERE fazenda_id = %s", (fid,)).fetchone()[0] == 3


@precisa_banco
def test_pedido_da_fila_e_agendado_uma_vez_por_dia(con):
    fazenda(con)
    vazio = dict(buscar=lambda g, i, f: [], processar=processar_fixo())
    con.execute("INSERT INTO processamento (origem, status) VALUES ('manual', 'pendente')")
    job.rodar(con, hoje=HOJE, forcar=False, **vazio)
    assert con.execute("SELECT origem, status FROM processamento").fetchall() == [("manual", "concluido")]
    # o agendado do dia roda uma vez só (a hora de começar é conferida só no dia de hoje)
    job.rodar(con, hoje=HOJE, **vazio)
    # o agendado é gravado com a hora real (now()): fica no dia HOJE, para o teste não depender do dia em que roda
    con.execute("UPDATE processamento SET pedido_em = %s WHERE origem = 'agendado'",
                (dt.datetime.combine(HOJE, dt.time(10), job.FUSO),))
    job.rodar(con, hoje=HOJE, **vazio)
    assert con.execute("SELECT count(*) FROM processamento WHERE origem = 'agendado'").fetchone()[0] == 1
    # --so-fila não cria o agendado
    job.rodar(con, hoje=HOJE + dt.timedelta(days=1), agendar=False, **vazio)
    assert con.execute("SELECT count(*) FROM processamento").fetchone()[0] == 2


@precisa_banco
def test_desenho_trocado_volta_ao_historico_desde_2018(con):
    fid, (a, b) = fazenda(con)
    job.rodar(con, buscar=lambda g, i, f: cenas(dt.date(2026, 12, 1)), processar=processar_fixo(), hoje=HOJE, forcar=True)
    con.execute("UPDATE area SET geom = ST_Multi(ST_MakeEnvelope(-39.75, -11.72, -39.745, -11.70, 4674)) WHERE id = %s", (a,))
    lido, faixa = con.execute("SELECT satelite_lido_ate, faixa_calculada_em FROM area WHERE id = %s", (a,)).fetchone()
    assert lido is None and faixa is None
    assert con.execute("SELECT count(*) FROM leitura WHERE area_id = %s", (a,)).fetchone()[0] == 0
    areas = {x["id"]: x["desde"] for f in job.fazendas_com_areas(con) for x in f["areas"]}
    assert areas[a] == dt.date(2018, 1, 1) and areas[b] == dt.date(2026, 11, 21)


@precisa_banco
def test_represa_e_area_travada_ficam_de_fora(con):
    fid, (a, b) = fazenda(con)
    con.execute("UPDATE area SET tipo = 'represa' WHERE id = %s", (a,))
    con.execute("UPDATE area SET leitura_liberada = false WHERE id = %s", (b,))
    assert job.fazendas_com_areas(con) == []


@precisa_banco
def test_outra_rodada_em_andamento_nao_faz_nada(con):
    import psycopg

    fazenda(con)
    info = con.info
    with psycopg.connect(autocommit=True, host=info.host, port=info.port, user=info.user, password=info.password,
                         dbname=info.dbname) as outra:
        outra.execute("SELECT pg_advisory_lock(%s)", (job.TRAVA,))
        assert job.rodar(con, buscar=lambda g, i, f: [], processar=processar_fixo(), hoje=HOJE, forcar=True) == 0
    assert con.execute("SELECT count(*) FROM processamento").fetchone()[0] == 0


# ---------------------------------------------------------------- Landsat

@precisa_banco
def test_landsat_mede_a_reta_da_fazenda_e_entra_na_escala_do_sentinel2(con, buscas_landsat):
    fid, (a, b) = fazenda(con)
    s2 = dias(dt.date(2018, 2, 1), 12)
    l8 = s2[:9] + [dt.date(2019, 6, 3)]          # 9 dias com os dois satélites (18 pares nas duas áreas) e um só do Landsat
    buscas_landsat_itens = landsat(*l8)
    job.rodar(con, buscar=lambda g, i, f: cenas(*s2), buscar_l=lambda g, i, f: buscas_landsat.append(i) or buscas_landsat_itens,
              processar=processar_dois_satelites(), hoje=HOJE, forcar=True)

    assert buscas_landsat == ["2018-01-01"]
    reta = {i: (round(a_, 3), round(b_, 3), n, u) for i, a_, b_, n, u in con.execute(
        "SELECT indice, a, b, pares, usado FROM ajuste_satelite WHERE fazenda_id = %s", (fid,)).fetchall()}
    assert reta == {"ndvi": (A_NDVI, B_NDVI, 18, True), "ndti": (A_NDTI, 1.0, 18, True)}
    # o Landsat foi gravado já na escala do Sentinel-2: o verde do dia, igual ao que o Sentinel-2 vê
    for area in (a, b):
        ndvi = con.execute("""SELECT l.ndvi FROM leitura l JOIN imagem i ON i.id = l.imagem_id
                              WHERE l.area_id = %s AND i.cena_id = %s""", (area, buscas_landsat_itens[-1].id)).fetchone()[0]
        assert ndvi == pytest.approx(verde_do_dia(dt.date(2019, 6, 3), str(area)), abs=1e-6)
    assert con.execute("SELECT count(*) FROM imagem WHERE satelite = 'landsat-8'").fetchone()[0] == 10
    assert con.execute("SELECT count(*) FROM passagem_satelite WHERE satelite = 'landsat-8'").fetchone()[0] == 10
    assert "Landsat ajustado ao Sentinel-2 com 18 pares" in con.execute("SELECT mensagem FROM processamento").fetchone()[0]

    # no dia seguinte: o Landsat só desde a folga, com a reta guardada
    novo = landsat(dt.date(2026, 12, 10))
    proc = processar_dois_satelites()
    job.rodar(con, buscar=lambda g, i, f: [], buscar_l=lambda g, i, f: buscas_landsat.append(i) or novo,
              processar=proc, hoje=HOJE + dt.timedelta(days=1), forcar=True)
    assert buscas_landsat[-1] == "2026-11-21" and proc.pedidos == [[novo[0].id]]
    ndvi = con.execute("""SELECT l.ndvi FROM leitura l JOIN imagem i ON i.id = l.imagem_id
                          WHERE l.area_id = %s AND i.cena_id = %s""", (a, novo[0].id)).fetchone()[0]
    assert ndvi == pytest.approx(verde_do_dia(dt.date(2026, 12, 10), str(a)), abs=1e-6)


@precisa_banco
def test_landsat_com_poucos_pares_fica_de_fora_e_mede_de_novo_depois_de_um_mes(con, buscas_landsat):
    fid, (a, b) = fazenda(con)
    s2 = dias(dt.date(2018, 2, 1), 12)
    itens_l = landsat(*s2[:5])                    # 10 pares: precisa de 15
    buscar_l = lambda g, i, f: buscas_landsat.append(i) or itens_l  # noqa: E731
    job.rodar(con, buscar=lambda g, i, f: cenas(*s2), buscar_l=buscar_l, processar=processar_dois_satelites(),
              hoje=HOJE, forcar=True)
    assert con.execute("SELECT count(*) FROM imagem WHERE satelite LIKE 'landsat%'").fetchone()[0] == 0
    assert con.execute("SELECT count(*) FROM passagem_satelite WHERE satelite LIKE 'landsat%'").fetchone()[0] == 0
    assert con.execute("SELECT DISTINCT pares, usado FROM ajuste_satelite").fetchall() == [(10, False)]
    assert "Landsat de fora: 10 pares" in con.execute("SELECT mensagem FROM processamento").fetchone()[0]

    # no dia seguinte não busca o Landsat de novo; um mês depois, mede de novo desde 2018
    job.rodar(con, buscar=lambda g, i, f: [], buscar_l=buscar_l, processar=processar_dois_satelites(),
              hoje=HOJE + dt.timedelta(days=1), forcar=True)
    assert buscas_landsat == ["2018-01-01"]
    con.execute("UPDATE ajuste_satelite SET medido_em = now() - interval '31 days'")
    job.rodar(con, buscar=lambda g, i, f: [], buscar_l=buscar_l, processar=processar_dois_satelites(),
              hoje=HOJE + dt.timedelta(days=2), forcar=True)
    assert buscas_landsat == ["2018-01-01", "2018-01-01"]


@precisa_banco
def test_landsat_com_erro_na_medida_nao_grava_a_reta(con):
    fid, _ = fazenda(con)
    s2 = dias(dt.date(2018, 2, 1), 12)
    itens_l = landsat(*s2[:9])
    job.rodar(con, buscar=lambda g, i, f: cenas(*s2), buscar_l=lambda g, i, f: itens_l,
              processar=processar_dois_satelites(falhar={it.id for it in itens_l[:3]}), hoje=HOJE, forcar=True)
    # 6 dias lidos (12 pares) não bastam, mas foi erro de rede: amanhã mede de novo, sem esperar um mês
    assert con.execute("SELECT count(*) FROM ajuste_satelite").fetchone()[0] == 0
    assert con.execute("SELECT count(*) FROM leitura").fetchone()[0] == 24


@precisa_banco
def test_catalogo_do_landsat_fora_do_ar_grava_o_sentinel2_e_nao_avanca_o_lido_ate(con):
    fid, (a, b) = fazenda(con)

    def fora_do_ar(g, i, f):
        raise OSError("planetarycomputer.microsoft.com: 503")

    job.rodar(con, buscar=lambda g, i, f: cenas(dt.date(2026, 12, 1)), buscar_l=fora_do_ar,
              processar=processar_dois_satelites(), hoje=HOJE, forcar=True)
    assert con.execute("SELECT count(*) FROM leitura").fetchone()[0] == 2
    assert con.execute("SELECT DISTINCT satelite_lido_ate FROM area").fetchall() == [(None,)]
    status, erros, msg = con.execute("SELECT status, erros, mensagem FROM processamento").fetchone()
    assert status == "concluido" and erros == 1 and "Landsat: o catálogo não respondeu" in msg
