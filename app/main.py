"""Devlet Destek ve Hibe Bulucu – FastAPI web servisi.

Çalıştırma:  uvicorn app.main:app --reload
Arayüz:      http://127.0.0.1:8000/
API belgesi: http://127.0.0.1:8000/docs
"""
from __future__ import annotations

from pathlib import Path
from typing import Optional

from fastapi import FastAPI, HTTPException, Query
from fastapi.responses import FileResponse
from fastapi.staticfiles import StaticFiles

from .matcher import IHTIYAC_ETIKET, SEKTOR_ETIKET, TIP_ETIKET, eslestir, programlari_yukle
from .models import EslestirmeYaniti, FirmaProfili, Ihtiyac, Program
from .referans import ILLER, KALKINMA_AJANSLARI, KOBI_MAX_CALISAN, KOBI_MAX_CIRO_TL, il_bul, normalize

STATIC = Path(__file__).parent / "static"

app = FastAPI(
    title="Teşvik Bulucu API",
    description="Firmanıza uygun KOSGEB, TÜBİTAK, bakanlık ve kalkınma ajansı desteklerini bulan web servisi.",
    version="1.0.0",
)
app.mount("/static", StaticFiles(directory=STATIC), name="static")

PROGRAMLAR: list[Program] = programlari_yukle()


@app.get("/", include_in_schema=False)
def arayuz():
    return FileResponse(STATIC / "index.html")


@app.get("/health", tags=["sistem"])
def saglik():
    return {"durum": "ok", "program_sayisi": len(PROGRAMLAR)}


@app.get("/api/secenekler", tags=["referans"])
def secenekler():
    """Formda kullanılan seçenek listeleri ve KOBİ eşikleri."""
    return {
        "iller": ILLER,
        "basvuran_tipleri": TIP_ETIKET,
        "sektorler": SEKTOR_ETIKET,
        "ihtiyaclar": IHTIYAC_ETIKET,
        "kobi_esigi": {"max_calisan": KOBI_MAX_CALISAN, "max_ciro_tl": KOBI_MAX_CIRO_TL},
    }


@app.get("/api/kalkinma-ajanslari", tags=["referans"])
def kalkinma_ajanslari():
    return KALKINMA_AJANSLARI


@app.get("/api/programlar", response_model=list[Program], tags=["programlar"])
def program_listesi(
    kurum: Optional[str] = Query(None, description="Kurum adında geçen metin, ör. 'KOSGEB'"),
    ihtiyac: Optional[Ihtiyac] = None,
    ara: Optional[str] = Query(None, description="Ad veya özette arama"),
):
    sonuc = PROGRAMLAR
    if kurum:
        sonuc = [p for p in sonuc if normalize(kurum) in normalize(p.kurum)]
    if ihtiyac:
        sonuc = [p for p in sonuc if ihtiyac in p.ihtiyaclar]
    if ara:
        a = normalize(ara)
        sonuc = [p for p in sonuc if a in normalize(p.ad) or a in normalize(p.ozet)]
    return sonuc


@app.get("/api/programlar/{program_id}", response_model=Program, tags=["programlar"])
def program_detay(program_id: str):
    for p in PROGRAMLAR:
        if p.id == program_id:
            return p
    raise HTTPException(404, "Program bulunamadı")


@app.post("/api/eslestir", response_model=EslestirmeYaniti, tags=["eşleştirme"])
def eslestir_endpoint(profil: FirmaProfili):
    """Firma profilini alır, uygun programları puanlı ve gerekçeli olarak döndürür."""
    if not il_bul(profil.il):
        raise HTTPException(422, f"Geçersiz il: {profil.il}")
    return eslestir(profil, PROGRAMLAR)
