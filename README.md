# Teşvik Bulucu – Devlet Destek ve Hibe Eşleştirme

Firmanızın bilgilerini (başvuran tipi, il, sektör, çalışan sayısı, ciro, kuruluş tarihi, ihtiyaçlar)
alıp KOSGEB, TÜBİTAK, Sanayi ve Teknoloji Bakanlığı, Ticaret Bakanlığı, İŞKUR/SGK, TKDK ve
kalkınma ajansı desteklerinden uygun olanları **puanlı ve gerekçeli** listeleyen Python web uygulaması.

- Tarayıcı arayüzü: `http://127.0.0.1:8000/`
![Ekran görüntüsü](docs/ekran-goruntusu.png)

- REST API ve otomatik belge (Swagger): `http://127.0.0.1:8000/docs`

## Kurulum

```bash
python -m venv .venv && source .venv/bin/activate   # Windows: .venv\Scripts\activate
pip install -r requirements.txt
uvicorn app.main:app --reload
```

Docker ile:

```bash
docker build -t tesvik-bulucu . && docker run -p 8000:8000 tesvik-bulucu
```

## API

| Yöntem | Yol | Açıklama |
|---|---|---|
| POST | `/api/eslestir` | Firma profiline göre uygun programlar ve elenenlerin nedenleri |
| GET | `/api/programlar?kurum=&ihtiyac=&ara=` | Program listesi ve filtreleme |
| GET | `/api/programlar/{id}` | Program detayı |
| GET | `/api/secenekler` | İller, sektörler, ihtiyaçlar, KOBİ eşikleri |
| GET | `/api/kalkinma-ajanslari` | 26 kalkınma ajansı ve illeri |
| GET | `/health` | Sağlık kontrolü |

Örnek istek:

```bash
curl -X POST localhost:8000/api/eslestir -H "Content-Type: application/json" -d '{
  "basvuran_tipi": "limited", "il": "Konya", "sektor": "imalat",
  "calisan_sayisi": 12, "yillik_ciro_tl": 20000000, "kurulus_tarihi": "2025-03-01",
  "ihtiyaclar": ["dijital", "makine"], "kosgeb_kaydi": true }'
```

## Nasıl çalışır

`app/matcher.py` kural tabanlıdır:
1. **Sert kriterler** (başvuran tipi, sektör, il, işletme yaşı, KOBİ olma, çalışan sayısı, ihracat, asgari yatırım)
   sağlanmazsa program elenir ve nedeni yazılır.
2. Kalan programlar seçilen ihtiyaçlarla örtüşmeye göre **0-100 arası puanlanır**; eksik bilgi veya
   ön koşullar (ör. KOSGEB kaydı) uyarı olarak gösterilir.

## Veriyi güncelleme

Programlar `app/data/programlar.json` dosyasındadır; yeni program eklemek veya şartları güncellemek için
yalnızca bu dosyayı düzenleyip uygulamayı yeniden başlatın. KOBİ eşiği `app/referans.py` içindedir.

## Testler

```bash
pip install -r requirements-dev.txt && pytest
```

## Önemli uyarı

Sonuçlar ön değerlendirmedir, resmî uygunluk kararı değildir. Destek tutarları, şartlar ve çağrı
tarihleri sık değişir; başvurmadan önce programın resmî sayfasını kontrol edin.
