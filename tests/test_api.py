from datetime import date, timedelta

from fastapi.testclient import TestClient

from app.main import app
from app.referans import ILLER, il_bul, kalkinma_ajansi

client = TestClient(app)


def ids(yanit):
    return {s["program"]["id"] for s in yanit["uygun_programlar"]}


def test_81_il_ve_ajans():
    assert len(ILLER) == 81
    assert il_bul("sanliurfa") == "Şanlıurfa"
    assert il_bul("ISPARTA") == "Isparta"
    assert "MEVKA" in kalkinma_ajansi("konya")


def test_saglik_ve_programlar():
    assert client.get("/health").json()["durum"] == "ok"
    kosgeb = client.get("/api/programlar", params={"kurum": "kosgeb"}).json()
    assert kosgeb and all(p["kurum"] == "KOSGEB" for p in kosgeb)
    assert client.get("/api/programlar/tubitak-1507").status_code == 200
    assert client.get("/api/programlar/yok").status_code == 404


def test_yeni_imalat_kobisi():
    profil = {
        "basvuran_tipi": "limited", "il": "Konya", "sektor": "imalat",
        "calisan_sayisi": 12, "yillik_ciro_tl": 20_000_000,
        "kurulus_tarihi": str(date.today() - timedelta(days=200)),
        "ihtiyaclar": ["dijital", "makine", "kurulus"], "kosgeb_kaydi": True,
    }
    y = client.post("/api/eslestir", json=profil).json()
    bulunan = ids(y)
    assert {"kosgeb-girisimci", "kosgeb-is-gelistirme", "kosgeb-dijital"} <= bulunan
    assert y["kobi_mi"] is True
    assert "MEVKA" in y["kalkinma_ajansi"]
    # Deprem programı yalnızca 11 ilde
    assert "kosgeb-deprem" not in bulunan


def test_deprem_bolgesi_ve_yas_elemesi():
    profil = {
        "basvuran_tipi": "sahis", "il": "Hatay", "sektor": "ticaret",
        "calisan_sayisi": 3, "kurulus_tarihi": "2015-01-01", "ihtiyaclar": ["finansman"],
    }
    y = client.post("/api/eslestir", json=profil).json()
    assert "kosgeb-deprem" in ids(y)
    elenen = {e["id"]: e for e in y["uygun_olmayanlar"]}
    assert "kosgeb-girisimci" in elenen  # 0-1 yaş şartı


def test_buyuk_isletme_kobi_programlarina_giremez():
    profil = {
        "basvuran_tipi": "anonim", "il": "İstanbul", "sektor": "imalat",
        "calisan_sayisi": 800, "yillik_ciro_tl": 2_000_000_000, "ihtiyaclar": ["arge"],
    }
    y = client.post("/api/eslestir", json=profil).json()
    bulunan = ids(y)
    assert y["kobi_mi"] is False
    assert "tubitak-1501" in bulunan and "stb-arge-tasarim-merkezi" in bulunan
    assert "tubitak-1507" not in bulunan


def test_girisimci_adayi():
    profil = {"basvuran_tipi": "girisimci_adayi", "il": "İzmir", "sektor": "bilisim",
              "ihtiyaclar": ["kurulus", "patent"], "kadin_veya_genc_girisimci": True}
    y = client.post("/api/eslestir", json=profil).json()
    assert {"tubitak-1512", "kosgeb-girisimci", "tubitak-1602"} <= ids(y)


def test_gecersiz_il():
    r = client.post("/api/eslestir", json={"basvuran_tipi": "limited", "il": "Atlantis", "sektor": "imalat"})
    assert r.status_code == 422
