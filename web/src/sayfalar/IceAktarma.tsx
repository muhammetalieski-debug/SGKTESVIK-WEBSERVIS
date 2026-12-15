import { useState } from 'react'
import { api, type IceAktarmaSonucu } from '../api'
import { sayi } from '../bicim'
import { Hata, Kart, Rozet } from '../ortak'
import { hataMetni } from '../veri'
import { git } from '../yonlendirme'

export default function IceAktarma() {
  const [dosya, setDosya] = useState<File>()
  const [sonuc, setSonuc] = useState<IceAktarmaSonucu>()
  const [hata, setHata] = useState<string>()
  const [bekle, setBekle] = useState(false)

  async function gonder(kaydet: boolean) {
    if (!dosya) return
    setHata(undefined)
    setBekle(true)
    try {
      const f = new FormData()
      f.append('dosya', dosya)
      setSonuc(await api.post<IceAktarmaSonucu>(`/api/v1/ice-aktarma/isyerleri?kaydet=${kaydet}`, f))
    } catch (e) {
      setHata(hataMetni(e))
    } finally {
      setBekle(false)
    }
  }

  return (
    <div className="dikey">
      <Kart baslik="Excel'den işyeri ve şifre yükleme">
        <ol className="adimlar">
          <li>
            <a href="/api/v1/ice-aktarma/isyerleri/sablon" download>
              Şablonu indirin
            </a>{' '}
            ve Excel'de doldurun. Sicil no sütununu <b>Metin</b> biçiminde tutun (yoksa Excel numarayı bozar).
          </li>
          <li>Dosyayı seçip önizleyin. Hatalı satır varsa hiçbir şey kaydedilmez; düzeltip tekrar yükleyin.</li>
          <li>Önizleme temizse Kaydet'e basın. Şifreler kasada şifrelenir; dosya sunucuda saklanmaz.</li>
        </ol>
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
              <button onClick={() => git('isyerleri')}>İşyerlerine git</button>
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
              <span className="gosterge-etiket">Yeni şirket</span>
              <strong className="gosterge-deger">{sayi(sonuc.yeniSirket)}</strong>
            </div>
            <div className="gosterge">
              <span className="gosterge-etiket">Yeni / güncellenen işyeri</span>
              <strong className="gosterge-deger">
                {sayi(sonuc.yeniIsyeri)} / {sayi(sonuc.guncellenenIsyeri)}
              </strong>
            </div>
            <div className="gosterge">
              <span className="gosterge-etiket">Şifresi yazılan işyeri</span>
              <strong className="gosterge-deger">{sayi(sonuc.kimlikYazilanIsyeri)}</strong>
            </div>
          </div>
          {sonuc.hataliSatir > 0 && <p className="uyari-kutu kotu">Hatalı satırları düzeltip dosyayı yeniden yükleyin. Hiçbir kayıt yapılmadı.</p>}
          <div className="tablo-kap">
            <table>
              <thead>
                <tr>
                  <th className="sag">Satır</th>
                  <th>Şirket</th>
                  <th>İşyeri</th>
                  <th>Sicil no</th>
                  <th>İşlem</th>
                  <th>Girilen bilgiler</th>
                  <th>Hata</th>
                </tr>
              </thead>
              <tbody>
                {[...sonuc.satirlar]
                  .sort((a, b) => b.hatalar.length - a.hatalar.length || a.satirNo - b.satirNo)
                  .map((s) => (
                    <tr key={s.satirNo} className={s.hatalar.length ? 'hatali-satir' : ''}>
                      <td className="sag">{s.satirNo}</td>
                      <td>
                        {s.sirketUnvan}
                        <div className="soluk kucuk mono">{s.vergiNo}</div>
                      </td>
                      <td>{s.isyeriUnvan}</td>
                      <td className="mono kucuk">{s.sicilNo}</td>
                      <td>
                        <Rozet ton={s.hatalar.length ? 'kotu' : 'bilgi'}>{s.islem}</Rozet>
                      </td>
                      <td className="kucuk">{s.girilenAlanlar.join(', ') || '–'}</td>
                      <td className="kotu-metin kucuk">{s.hatalar.join(' ')}</td>
                    </tr>
                  ))}
              </tbody>
            </table>
          </div>
        </Kart>
      )}
    </div>
  )
}
