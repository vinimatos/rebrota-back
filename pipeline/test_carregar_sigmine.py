"""
Testes da rotina diária da base da ANM (carregar_sigmine.py --das-fazendas) com um banco de verdade e o download
simulado (sem internet). Mesma variável e mesmo banco descartável dos testes do job do satélite:

  cd pipeline && REBROTA_TESTE_BANCO='Host=localhost;Username=pasto;Password=pasto_dev;Database=postgres' \
      python -m pytest test_carregar_sigmine.py
"""
import json
import sys
import uuid

import carregar_sigmine as sig
from test_job_satelite import con, fazenda, precisa_banco  # noqa: F401 - o banco descartável e a fazenda da Bahia


def processo(numero):
    quadrado = [[-39.75, -11.72], [-39.74, -11.72], [-39.74, -11.71], [-39.75, -11.71], [-39.75, -11.72]]
    return {"processo": numero, "fase": "AUTORIZAÇÃO DE PESQUISA", "substancia": "GRANITO", "titular": "MINERAÇÃO X LTDA",
            "uso": "Construção civil", "ultimo_evento": "", "area_declarada_ha": 10,
            "geometria": json.dumps({"type": "Polygon", "coordinates": [quadrado]})}


def carregar(c, uf, n, dias_atras=0):
    sig.gravar(c, uf, [processo(f"{i}/2020") for i in range(n)], "teste", forcar=True)
    c.execute("UPDATE base_carga SET carregado_em = now() - make_interval(days => %s) WHERE uf = %s", (dias_atras, uf))


def fazenda_em(c, uf):
    usuario = c.execute("INSERT INTO usuario (nome, login, senha_hash, perfil) VALUES ('Produtor', %s, 'x', 'produtor') "
                        "RETURNING id", (uuid.uuid4().hex,)).fetchone()[0]
    c.execute("""INSERT INTO fazenda (nome, municipio, uf, usuario_id, geom)
                 VALUES ('Outra', 'Montes Claros', %s, %s, ST_Multi(ST_MakeEnvelope(-43.9, -16.8, -43.8, -16.7, 4674)))""",
              (uf, usuario))


def rodar_das_fazendas(c, monkeypatch):
    """O main com --das-fazendas no banco do teste; devolve as UFs que ele baixou."""
    baixadas = []
    info = c.info
    monkeypatch.setenv("ConnectionStrings__Rebrota", f"Host={info.host};Port={info.port};Username={info.user};"
                                                     f"Password={info.password};Database={info.dbname}")
    monkeypatch.setattr(sig, "baixar", lambda url: baixadas.append(url.rsplit("/", 1)[-1][:2]) or b"zip")
    monkeypatch.setattr(sig, "ler_zip", lambda conteudo: [processo(f"{i}/2021") for i in range(3)])
    monkeypatch.setattr(sys, "argv", ["carregar_sigmine.py", "--das-fazendas"])
    assert sig.main() == 0
    return baixadas


def por_uf(c):
    return dict(c.execute("SELECT uf, count(*) FROM base_mineracao_processo GROUP BY uf").fetchall())


@precisa_banco
def test_uf_sem_base_carrega_e_a_em_dia_fica(con):
    fazenda(con)                       # Bahia
    fazenda_em(con, "MG")
    carregar(con, "BA", 2, dias_atras=2)
    carregar_agora, em_dia = sig.ufs_para_carregar(con, ["BA", "MG"])
    assert carregar_agora == ["MG"] and list(em_dia) == ["BA"]
    # com 7 dias a base da Bahia vence
    con.execute("UPDATE base_carga SET carregado_em = now() - interval '7 days 1 minute' WHERE uf = 'BA'")
    assert sig.ufs_para_carregar(con, ["BA", "MG"])[0] == ["BA", "MG"]


@precisa_banco
def test_rodada_diaria_carrega_o_estado_novo_e_tira_o_sem_fazenda(con, monkeypatch):
    fazenda(con)                       # Bahia, já carregada ontem
    carregar(con, "BA", 2, dias_atras=1)
    carregar(con, "SP", 4, dias_atras=1)   # o Brasil inteiro carregado um dia: SP não tem fazenda
    fazenda_em(con, "MG")              # fazenda nova de Minas, ainda sem base

    assert rodar_das_fazendas(con, monkeypatch) == ["MG"]
    assert por_uf(con) == {"BA": 2, "MG": 3}
    assert con.execute("SELECT count(*) FROM base_carga WHERE uf = 'SP'").fetchone()[0] == 0

    # no dia seguinte não há o que baixar
    assert rodar_das_fazendas(con, monkeypatch) == []
    assert por_uf(con) == {"BA": 2, "MG": 3}
