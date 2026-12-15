"""İl listesi, kalkınma ajansları ve KOBİ eşiği gibi sabit referans verileri."""
from __future__ import annotations

# KOBİ tanımı (KOBİ Yönetmeliği): 250 kişiden az çalışan ve yıllık net satış
# hasılatı veya mali bilançosu eşiği aşmayan işletme. Eşik zaman zaman
# güncellenir; kullanmadan önce yürürlükteki değeri doğrulayın.
KOBI_MAX_CALISAN = 249
KOBI_MAX_CIRO_TL = 500_000_000

KALKINMA_AJANSLARI: dict[str, list[str]] = {
    "İstanbul Kalkınma Ajansı (İSTKA)": ["İstanbul"],
    "Ankara Kalkınma Ajansı (ANKARAKA)": ["Ankara"],
    "İzmir Kalkınma Ajansı (İZKA)": ["İzmir"],
    "Bursa Eskişehir Bilecik Kalkınma Ajansı (BEBKA)": ["Bursa", "Eskişehir", "Bilecik"],
    "Doğu Marmara Kalkınma Ajansı (MARKA)": ["Kocaeli", "Sakarya", "Düzce", "Bolu", "Yalova"],
    "Trakya Kalkınma Ajansı (TRAKYAKA)": ["Tekirdağ", "Edirne", "Kırklareli"],
    "Güney Marmara Kalkınma Ajansı (GMKA)": ["Balıkesir", "Çanakkale"],
    "Zafer Kalkınma Ajansı (ZAFER)": ["Afyonkarahisar", "Kütahya", "Manisa", "Uşak"],
    "Güney Ege Kalkınma Ajansı (GEKA)": ["Aydın", "Denizli", "Muğla"],
    "Batı Akdeniz Kalkınma Ajansı (BAKA)": ["Antalya", "Isparta", "Burdur"],
    "Mevlana Kalkınma Ajansı (MEVKA)": ["Konya", "Karaman"],
    "Ahiler Kalkınma Ajansı (AHİKA)": ["Kırıkkale", "Aksaray", "Niğde", "Nevşehir", "Kırşehir"],
    "Orta Anadolu Kalkınma Ajansı (ORAN)": ["Kayseri", "Sivas", "Yozgat"],
    "Çukurova Kalkınma Ajansı (ÇKA)": ["Adana", "Mersin"],
    "Doğu Akdeniz Kalkınma Ajansı (DOĞAKA)": ["Hatay", "Kahramanmaraş", "Osmaniye"],
    "İpekyolu Kalkınma Ajansı (İKA)": ["Gaziantep", "Adıyaman", "Kilis"],
    "Karacadağ Kalkınma Ajansı (KARACADAĞ)": ["Şanlıurfa", "Diyarbakır"],
    "Dicle Kalkınma Ajansı (DİKA)": ["Mardin", "Batman", "Şırnak", "Siirt"],
    "Doğu Anadolu Kalkınma Ajansı (DAKA)": ["Van", "Muş", "Bitlis", "Hakkari"],
    "Fırat Kalkınma Ajansı (FKA)": ["Malatya", "Elazığ", "Bingöl", "Tunceli"],
    "Kuzeydoğu Anadolu Kalkınma Ajansı (KUDAKA)": ["Erzurum", "Erzincan", "Bayburt"],
    "Serhat Kalkınma Ajansı (SERKA)": ["Kars", "Ağrı", "Iğdır", "Ardahan"],
    "Doğu Karadeniz Kalkınma Ajansı (DOKA)": ["Trabzon", "Ordu", "Giresun", "Rize", "Artvin", "Gümüşhane"],
    "Orta Karadeniz Kalkınma Ajansı (OKA)": ["Samsun", "Tokat", "Çorum", "Amasya"],
    "Kuzey Anadolu Kalkınma Ajansı (KUZKA)": ["Kastamonu", "Çankırı", "Sinop"],
    "Batı Karadeniz Kalkınma Ajansı (BAKKA)": ["Zonguldak", "Karabük", "Bartın"],
}

# 6 Şubat 2023 depremlerinden etkilenen ve afet bölgesi ilan edilen 11 il
DEPREM_BOLGESI = [
    "Adana", "Adıyaman", "Diyarbakır", "Elazığ", "Gaziantep", "Hatay",
    "Kahramanmaraş", "Kilis", "Malatya", "Osmaniye", "Şanlıurfa",
]

_TR_MAP = str.maketrans({
    "İ": "i", "I": "ı", "Ş": "ş", "Ğ": "ğ", "Ü": "ü", "Ö": "ö", "Ç": "ç",
})
_ASCII_MAP = str.maketrans({
    "ı": "i", "ş": "s", "ğ": "g", "ü": "u", "ö": "o", "ç": "c", "â": "a", "î": "i", "û": "u",
})


def normalize(metin: str) -> str:
    """Türkçe karakter ve büyük/küçük harf farklarını yok sayan karşılaştırma anahtarı."""
    return metin.strip().translate(_TR_MAP).lower().translate(_ASCII_MAP)


_TR_ALFABE = "abcçdefgğhıijklmnoöprsştuüvyz"


def _tr_sirala_anahtari(s: str) -> list[int]:
    kucuk = s.translate(_TR_MAP).lower()
    return [_TR_ALFABE.find(c) if c in _TR_ALFABE else 100 + ord(c) for c in kucuk]


ILLER: list[str] = sorted(
    (il for iller in KALKINMA_AJANSLARI.values() for il in iller),
    key=_tr_sirala_anahtari,
)
_IL_ANAHTAR = {normalize(il): il for il in ILLER}


def il_bul(il: str) -> str | None:
    """Kullanıcının yazdığı il adını resmî yazımına çevirir (ör. 'sanliurfa' -> 'Şanlıurfa')."""
    return _IL_ANAHTAR.get(normalize(il))


def kalkinma_ajansi(il: str) -> str | None:
    resmi = il_bul(il)
    for ajans, iller in KALKINMA_AJANSLARI.items():
        if resmi in iller:
            return ajans
    return None
