"""Veri modelleri: firma profili, destek programı ve eşleştirme sonucu."""
from __future__ import annotations

from datetime import date
from enum import Enum
from typing import Optional

from pydantic import BaseModel, Field


class BasvuranTipi(str, Enum):
    girisimci_adayi = "girisimci_adayi"   # henüz şirketi olmayan kişi
    sahis = "sahis"                       # şahıs işletmesi
    limited = "limited"
    anonim = "anonim"
    kooperatif = "kooperatif"
    universite = "universite"             # üniversite / araştırmacı
    kamu = "kamu"                         # kamu kurumu, belediye
    stk = "stk"                           # dernek, vakıf, oda, birlik


class Sektor(str, Enum):
    imalat = "imalat"                     # NACE C
    bilisim = "bilisim"                   # NACE 58.2, 61, 62, 63
    arge_hizmet = "arge_hizmet"           # NACE 72
    tarim = "tarim"                       # NACE A ve tarıma dayalı sanayi
    turizm = "turizm"
    ticaret = "ticaret"
    hizmet = "hizmet"
    enerji = "enerji"
    saglik = "saglik"
    insaat = "insaat"
    lojistik = "lojistik"
    egitim = "egitim"
    diger = "diger"


class Ihtiyac(str, Enum):
    finansman = "finansman"               # işletme sermayesi / kredi
    makine = "makine"                     # makine-teçhizat yatırımı
    dijital = "dijital"                   # dijital dönüşüm, yazılım
    arge = "arge"                         # Ar-Ge / inovasyon projesi
    ihracat = "ihracat"                   # yurt dışı pazar, fuar
    yesil = "yesil"                       # enerji verimliliği, yeşil dönüşüm
    istihdam = "istihdam"                 # personel alımı
    egitim = "egitim"                     # eğitim / danışmanlık
    patent = "patent"                     # fikri mülkiyet
    yatirim = "yatirim"                   # yeni tesis / kapasite yatırımı
    kurulus = "kurulus"                   # iş kurma


class FirmaProfili(BaseModel):
    basvuran_tipi: BasvuranTipi
    il: str = Field(..., description="İl adı, ör. 'Konya'")
    sektor: Sektor
    calisan_sayisi: int = Field(0, ge=0)
    yillik_ciro_tl: float = Field(0, ge=0, description="Yıllık net satış hasılatı (TL)")
    kurulus_tarihi: Optional[date] = Field(None, description="Girişimci adayı için boş bırakın")
    ihtiyaclar: list[Ihtiyac] = Field(default_factory=list)
    kosgeb_kaydi: Optional[bool] = None
    ihracat_yapiyor: bool = False
    kadin_veya_genc_girisimci: bool = False
    yatirim_tutari_tl: float = Field(0, ge=0, description="Planlanan yatırım tutarı (TL), varsa")

    def yas_yil(self, bugun: Optional[date] = None) -> Optional[float]:
        if not self.kurulus_tarihi:
            return None
        bugun = bugun or date.today()
        return (bugun - self.kurulus_tarihi).days / 365.25


class Kriterler(BaseModel):
    basvuran_tipleri: list[BasvuranTipi] = Field(default_factory=list)  # boş = hepsi
    sektorler: list[Sektor] = Field(default_factory=list)                # boş = hepsi
    iller: list[str] = Field(default_factory=list)                       # boş = tüm Türkiye
    kobi_gerekli: bool = False
    min_yas: Optional[float] = None
    max_yas: Optional[float] = None
    min_calisan: Optional[int] = None
    max_calisan: Optional[int] = None
    kosgeb_kaydi_gerekli: bool = False
    ihracatci_gerekli: bool = False
    min_yatirim_tl: Optional[float] = None


class Program(BaseModel):
    id: str
    ad: str
    kurum: str
    ozet: str
    destek_unsurlari: list[str] = Field(default_factory=list)
    ihtiyaclar: list[Ihtiyac] = Field(default_factory=list)
    kriterler: Kriterler = Field(default_factory=Kriterler)
    notlar: list[str] = Field(default_factory=list)
    kadin_genc_avantaji: bool = False
    url: str
    basvuru_turu: str = "Sürekli açık"   # "Sürekli açık" | "Çağrı dönemlerinde"


class EslesmeSonucu(BaseModel):
    program: Program
    puan: int
    nedenler: list[str]
    uyarilar: list[str]


class ElenenProgram(BaseModel):
    id: str
    ad: str
    kurum: str
    elenme_nedenleri: list[str]


class EslestirmeYaniti(BaseModel):
    kobi_mi: bool
    kalkinma_ajansi: Optional[str]
    uygun_programlar: list[EslesmeSonucu]
    uygun_olmayanlar: list[ElenenProgram]
    uyari: str
