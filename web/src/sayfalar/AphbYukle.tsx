import { useState } from 'react'
import { api, type AphbIceAktarmaSonucu } from '../api'
import { donemMetni, sayi } from '../bicim'
import { Hata, Kart } from '../ortak'
import { hataMetni } from '../veri'
import { git } from '../yonlendirme'

export default function AphbYukle() {
  const [dosya, setDosya] = useState<File>()
  const [sonuc, setSonuc] = useState<AphbIceAktarmaSonucu>()
  const [hata, setHata] = useState<string>()
  const [bekle, setBekle] = useState(false)

  async function gonder(kaydet: boolean) {
    if (!dosya) return
    setHata(undefined)
    setBekle(true)
    try {
      const f = new FormData()
      f.append('dosya', dosya)
      setSonuc(await api.post<AphbIceAktarmaSonucu>(`/api/v1/tesvik/aphb?kaydet=${kaydet}`, f))
    } catch (e) {
      setHata(hataMetni(e))
    } finally {
      setBekle(false)
    }
  }

  return (
    <div className="dikey">
      <Kart baslik="Hizmet listesi yükleme (MUHSGK / e-Bildirge)">
        <ol className="adimlar">
          <li>
            <a href="/api/v1/tesvik/aphb/sablon" download>
              Şablonu indirin
            </a>{' '}
            veya bordro programınızın Muhtasar ve Prim Hizmet Beyannamesi (MUHSGK) için ürettiği hizmet listesini ya da e-Bildirge V2'den aldığınız listeyi kullanın. Sütunlar başlık adından tanınır (İşyeri Sicil
            No, Dönem, TC Kimlik No, Ad, Soyad, Belge Türü, Kanun No, Prim Günü, PEK, İşe Giriş …).
          </li>
          <li>
            Ortalama sigortalı sayısı (ilave istihdam) için analiz döneminden önceki <b>en az 6 ayı</b> da yükleyin. Aynı satır tekrar
            yüklenirse güncellenir, çift kayıt oluşmaz.
          </li>
          <li>Önizlemede hata yoksa Kaydet'e basın. TC kimlik no ve ad soyad şifrelenerek saklanır; dosyanın kendisi saklanmaz.</li>
        </ol>
        <p className="uyari-kutu bilgi kucuk">
          e-Bildirge V2 ve bordro programlarının dışa aktarma biçimleri DOĞRULANMADI. Sütun adı tanınmazsa önizleme hangi başlığın eksik olduğunu yazar; başlığı
          şablondaki adla değiştirip yeniden yükleyin.
        </p>
        <div className="yatay">
          <input
            type="file"
            accept=".xlsx,.csv"
            onChange={(e) => {
              setDosya(e.target.files?.[0])
              setSonuc(undefined)
            }}
          />
          <button disabled={!dosya || bekle} onClick={() => gonder(false)}>
            {bekle && !sonuc ? 'Okunuyor…' : 'Önizle'}
          </button>
        </div>
        <Hata mesaj={hata} />
      </Kart>

      {sonuc && (
        <Kart
          baslik={sonuc.kaydedildi ? 'Kaydedildi' : 'Önizleme'}
          sag={
            sonuc.kaydedildi ? (
              <button onClick={() => git('tesvik')}>Teşvik analizine git</button>
            ) : (
              <button disabled={sonuc.hataliSatir > 0 || bekle} onClick={() => gonder(true)}>
                {bekle ? 'Kaydediliyor…' : `${sayi(sonuc.satirSayisi)} satırı kaydet`}
              </button>
            )
          }
        >
          <div className="gostergeler kucuk-gosterge">
            <div className="gosterge">
              <span className="gosterge-etiket">Satır</span>
              <strong className="gosterge-deger">{sayi(sonuc.satirSayisi)}</strong>
            </div>
            <div className="gosterge">
              <span className="gosterge-etiket">Hatalı satır</span>
              <strong className={`gosterge-deger ${sonuc.hataliSatir > 0 ? 'kotu' : 'iyi'}`}>{sayi(sonuc.hataliSatir)}</strong>
            </div>
            <div className="gosterge">
              <span className="gosterge-etiket">İşyeri / personel</span>
              <strong className="gosterge-deger">
                {sayi(sonuc.isyeriSayisi)} / {sayi(sonuc.personelSayisi)}
              </strong>
            </div>
            {sonuc.kaydedildi && (
              <div className="gosterge">
                <span className="gosterge-etiket">Yeni personel / yeni / güncellenen satır</span>
                <strong className="gosterge-deger">
                  {sayi(sonuc.yeniPersonel)} / {sayi(sonuc.yeniHizmet)} / {sayi(sonuc.guncellenenHizmet)}
                </strong>
              </div>
            )}
          </div>
          {sonuc.donemler.length > 0 && <p className="kucuk">Dönemler: {sonuc.donemler.map(donemMetni).join(', ')}</p>}
          {sonuc.hataliSatir > 0 && (
            <>
              <p className="uyari-kutu kotu">Hatalı satırları düzeltip dosyayı yeniden yükleyin. Hiçbir kayıt yapılmadı.</p>
              <div className="tablo-kap">
                <table>
                  <thead>
                    <tr>
                      <th className="sag">Satır</th>
                      <th>Hata</th>
                    </tr>
                  </thead>
                  <tbody>
                    {sonuc.hatalar.map((h) => (
                      <tr key={`${h.satirNo}-${h.mesaj}`} className="hatali-satir">
                        <td className="sag">{h.satirNo}</td>
                        <td className="kotu-metin kucuk">{h.mesaj}</td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
              {sonuc.hatalar.length < sonuc.hataliSatir && <p className="kucuk soluk">İlk {sayi(sonuc.hatalar.length)} hata gösteriliyor.</p>}
            </>
          )}
        </Kart>
      )}
    </div>
  )
}
