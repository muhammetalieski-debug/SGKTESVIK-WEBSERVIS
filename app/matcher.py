"""Kural tabanlı eşleştirme: firma profilini her programın kriterleriyle karşılaştırır.

Sert kriterler (başvuran tipi, sektör, il, yaş, KOBİ, çalışan sayısı, yatırım tutarı)
sağlanmazsa program elenir. Sağlanırsa ihtiyaç örtüşmesine göre puanlanır.
"""
from __future__ import annotations

import json
from datetime import date
from pathlib import Path
from typing import Optional

from .models import (
    ElenenProgram, EslesmeSonucu, EslestirmeYaniti, FirmaProfili, Program,
)
from .referans import KOBI_MAX_CALISAN, KOBI_MAX_CIRO_TL, il_bul, kalkinma_ajansi

VERI_DOSYASI = Path(__file__).parent / "data" / "programlar.json"

YASAL_UYARI = (
    "Bu sonuçlar ön değerlendirmedir ve resmî bir uygunluk kararı değildir. "
    "Destek tutarları, şartlar ve çağrı tarihleri değişebilir; başvurmadan önce "
    "programın resmî sayfasını kontrol edin."
)

SEKTOR_ETIKET = {
    "imalat": "İmalat", "bilisim": "Bilişim", "arge_hizmet": "Ar-Ge hizmetleri",
    "tarim": "Tarım", "turizm": "Turizm", "ticaret": "Ticaret", "hizmet": "Hizmet",
    "enerji": "Enerji", "saglik": "Sağlık", "insaat": "İnşaat", "lojistik": "Lojistik",
    "egitim": "Eğitim", "diger": "Diğer",
}
TIP_ETIKET = {
    "girisimci_adayi": "Girişimci adayı", "sahis": "Şahıs işletmesi", "limited": "Limited şirket",
    "anonim": "Anonim şirket", "kooperatif": "Kooperatif", "universite": "Üniversite/araştırmacı",
    "kamu": "Kamu kurumu", "stk": "Dernek/vakıf/oda",
}
IHTIYAC_ETIKET = {
    "finansman": "finansman", "makine": "makine-teçhizat", "dijital": "dijital dönüşüm",
    "arge": "Ar-Ge", "ihracat": "ihracat", "yesil": "yeşil dönüşüm", "istihdam": "istihdam",
    "egitim": "eğitim/danışmanlık", "patent": "patent", "yatirim": "yatırım", "kurulus": "iş kurma",
}


def programlari_yukle(dosya: Path = VERI_DOSYASI) -> list[Program]:
    veri = json.loads(dosya.read_text(encoding="utf-8"))
    return [Program.model_validate(p) for p in veri["programlar"]]


def kobi_mi(p: FirmaProfili) -> bool:
    tip = p.basvuran_tipi.value
    if tip == "girisimci_adayi":
        return True   # kurulacak işletme KOBİ sayılır
    if tip in ("universite", "kamu", "stk"):
        return False  # işletme değil
    return p.calisan_sayisi <= KOBI_MAX_CALISAN and p.yillik_ciro_tl <= KOBI_MAX_CIRO_TL


def _degerlendir(program: Program, p: FirmaProfili, kobi: bool, yas: Optional[float]):
    k = program.kriterler
    elenme: list[str] = []
    nedenler: list[str] = []
    uyarilar: list[str] = []

    if k.basvuran_tipleri and p.basvuran_tipi not in k.basvuran_tipleri:
        uygunlar = ", ".join(TIP_ETIKET[t.value] for t in k.basvuran_tipleri)
        elenme.append(f"Başvuran tipi uygun değil (uygun olanlar: {uygunlar}).")

    if k.sektorler and p.sektor not in k.sektorler:
        uygunlar = ", ".join(SEKTOR_ETIKET[s.value] for s in k.sektorler)
        elenme.append(f"Sektör kapsam dışı (kapsamdaki sektörler: {uygunlar}).")
    elif k.sektorler:
        nedenler.append(f"Sektörünüz ({SEKTOR_ETIKET[p.sektor.value]}) kapsamda.")

    if k.iller:
        if il_bul(p.il) in k.iller:
            nedenler.append(f"{il_bul(p.il)} programın uygulandığı iller arasında.")
        else:
            elenme.append("Program yalnızca belirli illerde uygulanıyor; iliniz kapsamda değil.")

    if k.kobi_gerekli and not kobi:
        elenme.append("Program KOBİ'lere yönelik; işletmeniz KOBİ eşiğini aşıyor.")

    sirket_var = p.basvuran_tipi.value != "girisimci_adayi"
    if k.max_yas is not None and sirket_var:
        if yas is None:
            uyarilar.append(f"İşletme yaşı en fazla {k.max_yas:g} yıl olmalı; kuruluş tarihinizi girin.")
        elif yas > k.max_yas:
            elenme.append(f"İşletme yaşı {yas:.1f} yıl; program en fazla {k.max_yas:g} yaşındaki işletmeler için.")
        else:
            nedenler.append(f"İşletme yaşınız ({yas:.1f} yıl) uygun.")
    if k.min_yas is not None and sirket_var and yas is not None and yas < k.min_yas:
        elenme.append(f"İşletme en az {k.min_yas:g} yaşında olmalı.")

    if k.min_calisan is not None and sirket_var and p.calisan_sayisi < k.min_calisan:
        elenme.append(f"En az {k.min_calisan} çalışan gerekiyor (sizde {p.calisan_sayisi}).")
    if k.max_calisan is not None and p.calisan_sayisi > k.max_calisan:
        elenme.append(f"En fazla {k.max_calisan} çalışan sınırı aşılıyor.")

    if k.ihracatci_gerekli and not p.ihracat_yapiyor:
        elenme.append("Program ihracat yapan işletmelere yönelik.")

    if k.min_yatirim_tl is not None:
        if p.yatirim_tutari_tl <= 0:
            uyarilar.append(f"Asgari yatırım tutarı aranıyor (yaklaşık {k.min_yatirim_tl:,.0f} TL ve üzeri).".replace(",", "."))
        elif p.yatirim_tutari_tl < k.min_yatirim_tl:
            elenme.append("Planlanan yatırım tutarı asgari eşiğin altında.")
        else:
            nedenler.append("Planlanan yatırım tutarı asgari eşiği karşılıyor.")

    if k.kosgeb_kaydi_gerekli:
        if p.kosgeb_kaydi is False:
            uyarilar.append("Başvurudan önce KOSGEB Veri Tabanına kayıt olup İşletme Beyanı vermeniz gerekir.")
        elif p.kosgeb_kaydi is None:
            uyarilar.append("KOSGEB Veri Tabanı kaydı ve güncel İşletme Beyanı gerekir.")

    return elenme, nedenler, uyarilar


def eslestir(p: FirmaProfili, programlar: list[Program], bugun: Optional[date] = None) -> EslestirmeYaniti:
    kobi = kobi_mi(p)
    yas = p.yas_yil(bugun)
    ajans = kalkinma_ajansi(p.il)
    uygun: list[EslesmeSonucu] = []
    elenen: list[ElenenProgram] = []

    for prog in programlar:
        elenme, nedenler, uyarilar = _degerlendir(prog, p, kobi, yas)
        if elenme:
            elenen.append(ElenenProgram(id=prog.id, ad=prog.ad, kurum=prog.kurum, elenme_nedenleri=elenme))
            continue

        ortak = [i for i in p.ihtiyaclar if i in prog.ihtiyaclar]
        if p.ihtiyaclar and not ortak:
            elenen.append(ElenenProgram(
                id=prog.id, ad=prog.ad, kurum=prog.kurum,
                elenme_nedenleri=["Seçtiğiniz ihtiyaçlarla örtüşmüyor."],
            ))
            continue

        puan = 40
        if ortak:
            puan += min(40, 20 * len(ortak))
            nedenler.insert(0, "İhtiyaçlarınızı karşılıyor: " + ", ".join(IHTIYAC_ETIKET[i.value] for i in ortak) + ".")
        if prog.kriterler.sektorler:
            puan += 5
        if prog.kriterler.iller:
            puan += 10
        if prog.kadin_genc_avantaji and p.kadin_veya_genc_girisimci:
            puan += 5
            nedenler.append("Kadın/genç girişimcilere ek avantaj sağlıyor.")
        if prog.basvuru_turu == "Sürekli açık":
            puan += 5
        puan -= 5 * len(uyarilar)

        prog_kopya = prog
        if prog.id == "kalkinma-ajansi" and ajans:
            prog_kopya = prog.model_copy(update={"kurum": ajans})
            nedenler.append(f"İliniz {ajans} bölgesinde.")

        uygun.append(EslesmeSonucu(
            program=prog_kopya, puan=max(0, min(100, puan)), nedenler=nedenler, uyarilar=uyarilar,
        ))

    uygun.sort(key=lambda s: (-s.puan, s.program.ad))
    return EslestirmeYaniti(
        kobi_mi=kobi, kalkinma_ajansi=ajans,
        uygun_programlar=uygun, uygun_olmayanlar=elenen, uyari=YASAL_UYARI,
    )
