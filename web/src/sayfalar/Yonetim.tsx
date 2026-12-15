import { useState, type FormEvent } from 'react'
import { api, sorguDizesi, type Bildirim, type Kiraci, type OturumBilgisi, type Sayfa } from '../api'
import { zaman } from '../bicim'
import { Bos, Hata, Kart, Rozet, Yukleniyor } from '../ortak'
import { hataMetni, useVeri } from '../veri'

type Kullanici = {
  id: string
  eposta: string
  adSoyad: string
  kiraciId: string | null
  roller: string[]
  aktif: boolean
  kilitli: boolean
  totpEtkin: boolean
  sonGirisZamani: string | null
}

const rolAdi: Record<string, string> = {
  SuperYonetici: 'Süper yönetici',
  KiraciYoneticisi: 'Firma yöneticisi',
  Uzman: 'Uzman',
  Onaylayici: 'Onaylayıcı',
  Goruntuleyici: 'Görüntüleyici',
}

/** Kullanıcı ve (süper yönetici için) firma yönetimi. */
export default function Yonetim({ oturum }: { oturum: OturumBilgisi }) {
  const superYonetici = oturum.roller.includes('SuperYonetici')
  const [kiraciId, setKiraciId] = useState<string | undefined>(oturum.kiraciId ?? undefined)
  return (
    <div className="dikey">
      {superYonetici && <Kiracilar secili={kiraciId} sec={setKiraciId} />}
      {(kiraciId || !superYonetici) && <Kullanicilar kiraciId={kiraciId} superYonetici={superYonetici} />}
    </div>
  )
}

function Kiracilar({ secili, sec }: { secili?: string; sec: (id: string) => void }) {
  const { veri, hata, yukleniyor, yenile } = useVeri(() => api.get<Sayfa<Kiraci>>('/api/v1/kiracilar?boyut=200'), [])
  const [ad, setAd] = useState('')
  const [tip, setTip] = useState('MaliMusavirBurosu')
  const [islemHata, setIslemHata] = useState<string>()

  async function ekle(e: FormEvent) {
    e.preventDefault()
    try {
      const k = await api.post<Kiraci>('/api/v1/kiracilar', { ad, tip, totpZorunlu: true })
      setAd('')
      yenile()
      sec(k.id)
    } catch (err) {
      setIslemHata(hataMetni(err))
    }
  }

  return (
    <Kart baslik="Firmalar (kiracılar)">
      <p className="soluk">
        Süper yönetici hesabı firma verisini görmez. İşyerlerini yüklemek ve Vizite sorgusu yapmak için bir firma oluşturup ona <b>firma yöneticisi</b>{' '}
        kullanıcısı ekleyin, sonra o kullanıcıyla giriş yapın.
      </p>
      <Hata mesaj={hata} />
      {yukleniyor && !veri && <Yukleniyor />}
      {veri && (
        <ul className="secim-listesi">
          {veri.kayitlar.map((k) => (
            <li key={k.id}>
              <button className={secili === k.id ? 'secim secili' : 'secim'} onClick={() => sec(k.id)}>
                <span className="kalin">{k.ad}</span> <span className="soluk kucuk">{zaman(k.olusturmaZamani)}</span>
              </button>
            </li>
          ))}
        </ul>
      )}
      <form className="yatay" onSubmit={ekle}>
        <input required placeholder="Yeni firma adı" value={ad} onChange={(e) => setAd(e.target.value)} />
        <select value={tip} onChange={(e) => setTip(e.target.value)}>
          <option value="MaliMusavirBurosu">Mali müşavir bürosu</option>
          <option value="SirketGrubu">Şirket grubu</option>
          <option value="AltIsveren">Alt işveren</option>
          <option value="Diger">Diğer</option>
        </select>
        <button type="submit">Firma ekle</button>
      </form>
      <Hata mesaj={islemHata} />
    </Kart>
  )
}

function Kullanicilar({ kiraciId, superYonetici }: { kiraciId?: string; superYonetici: boolean }) {
  const { veri, hata, yukleniyor, yenile } = useVeri(
    () => api.get<Sayfa<Kullanici>>(`/api/v1/kullanicilar${sorguDizesi({ kiraciId: superYonetici ? kiraciId : undefined, boyut: 200 })}`),
    [kiraciId],
  )
  const [f, setF] = useState({ eposta: '', adSoyad: '', rol: 'KiraciYoneticisi', geciciParola: '' })
  const [islemHata, setIslemHata] = useState<string>()
  const [bilgi, setBilgi] = useState<string>()

  async function ekle(e: FormEvent) {
    e.preventDefault()
    setIslemHata(undefined)
    try {
      await api.post('/api/v1/kullanicilar', {
        eposta: f.eposta,
        adSoyad: f.adSoyad,
        roller: [f.rol],
        geciciParola: f.geciciParola,
        kiraciId: superYonetici ? kiraciId : null,
      })
      setBilgi(`${f.eposta} oluşturuldu. İlk girişte parolasını değiştirip iki aşamalı doğrulamayı kuracak.`)
      setF({ eposta: '', adSoyad: '', rol: 'KiraciYoneticisi', geciciParola: '' })
      yenile()
    } catch (err) {
      setIslemHata(hataMetni(err))
    }
  }

  return (
    <Kart baslik="Kullanıcılar">
      <Hata mesaj={hata} />
      {yukleniyor && !veri && <Yukleniyor />}
      {veri && veri.kayitlar.length === 0 && <Bos>Kullanıcı yok.</Bos>}
      {veri && veri.kayitlar.length > 0 && (
        <div className="tablo-kap">
          <table>
            <thead>
              <tr>
                <th>Ad soyad</th>
                <th>E-posta</th>
                <th>Rol</th>
                <th>Durum</th>
                <th>Son giriş</th>
              </tr>
            </thead>
            <tbody>
              {veri.kayitlar.map((k) => (
                <tr key={k.id}>
                  <td>{k.adSoyad}</td>
                  <td>{k.eposta}</td>
                  <td>{k.roller.map((r) => rolAdi[r] ?? r).join(', ')}</td>
                  <td>
                    {!k.aktif ? <Rozet ton="notr">Pasif</Rozet> : k.kilitli ? <Rozet ton="kotu">Kilitli</Rozet> : <Rozet ton="iyi">Aktif</Rozet>}{' '}
                    {k.totpEtkin && <Rozet ton="bilgi">2FA</Rozet>}
                  </td>
                  <td className="kucuk">{zaman(k.sonGirisZamani)}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
      <h3>Yeni kullanıcı</h3>
      <form className="izgara-form" onSubmit={ekle}>
        <label>
          Ad soyad
          <input required value={f.adSoyad} onChange={(e) => setF({ ...f, adSoyad: e.target.value })} />
        </label>
        <label>
          E-posta
          <input type="email" required value={f.eposta} onChange={(e) => setF({ ...f, eposta: e.target.value })} />
        </label>
        <label>
          Rol
          <select value={f.rol} onChange={(e) => setF({ ...f, rol: e.target.value })}>
            {['KiraciYoneticisi', 'Uzman', 'Onaylayici', 'Goruntuleyici'].map((r) => (
              <option key={r} value={r}>
                {rolAdi[r]}
              </option>
            ))}
          </select>
        </label>
        <label>
          Geçici parola
          <input type="password" autoComplete="new-password" required value={f.geciciParola} onChange={(e) => setF({ ...f, geciciParola: e.target.value })} />
        </label>
        <button type="submit">Kullanıcı ekle</button>
      </form>
      <Hata mesaj={islemHata} />
      {bilgi && <p className="uyari-kutu iyi">{bilgi}</p>}
    </Kart>
  )
}

export function Bildirimler({ degisti }: { degisti: () => void }) {
  const { veri, hata, yukleniyor, yenile } = useVeri(() => api.get<Sayfa<Bildirim>>('/api/v1/bildirimler?boyut=100'), [])

  async function okundu(id: string) {
    await api.post(`/api/v1/bildirimler/${id}/okundu`)
    yenile()
    degisti()
  }

  return (
    <Kart baslik="Bildirimler">
      <Hata mesaj={hata} />
      {yukleniyor && !veri && <Yukleniyor />}
      {veri && veri.kayitlar.length === 0 && <Bos>Bildirim yok.</Bos>}
      {veri && (
        <ul className="bildirimler">
          {veri.kayitlar.map((b) => (
            <li key={b.id} className={b.okunmaZamani ? 'okundu' : ''}>
              <div>
                <div className="kalin">{b.baslik}</div>
                <div>{b.mesaj}</div>
                <div className="soluk kucuk">{zaman(b.olusturmaZamani)}</div>
              </div>
              {!b.okunmaZamani && (
                <button className="ikincil kucuk-dugme" onClick={() => okundu(b.id)}>
                  Okundu
                </button>
              )}
            </li>
          ))}
        </ul>
      )}
    </Kart>
  )
}
