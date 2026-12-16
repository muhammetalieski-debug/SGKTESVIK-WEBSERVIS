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
      {(kiraciId || !superYonetici) && <Kullanicilar kiraciId={kiraciId} superYonetici={superYonetici} benimId={oturum.kullaniciId} />}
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

function Kullanicilar({ kiraciId, superYonetici, benimId }: { kiraciId?: string; superYonetici: boolean; benimId: string }) {
  const { veri, hata, yukleniyor, yenile } = useVeri(
    () => api.get<Sayfa<Kullanici>>(`/api/v1/kullanicilar${sorguDizesi({ kiraciId: superYonetici ? kiraciId : undefined, boyut: 200 })}`),
    [kiraciId],
  )
  const bosForm = { eposta: '', adSoyad: '', rol: 'KiraciYoneticisi', geciciParola: '', parolaTekrar: '' }
  const [f, setF] = useState(bosForm)
  const [duzenlenen, setDuzenlenen] = useState<Kullanici>()
  const [islemHata, setIslemHata] = useState<string>()
  const [bilgi, setBilgi] = useState<string>()

  async function ekle(e: FormEvent) {
    e.preventDefault()
    setIslemHata(undefined)
    if (f.geciciParola !== f.parolaTekrar) return setIslemHata('Geçici parola ile tekrarı aynı değil.')
    try {
      await api.post('/api/v1/kullanicilar', {
        eposta: f.eposta,
        adSoyad: f.adSoyad,
        roller: [f.rol],
        geciciParola: f.geciciParola,
        kiraciId: superYonetici ? kiraciId : null,
      })
      setBilgi(`${f.eposta} oluşturuldu. İlk girişte parolasını değiştirip iki aşamalı doğrulamayı kuracak.`)
      setF(bosForm)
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
                <th></th>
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
                  <td>
                    <button className="ikincil kucuk-dugme" onClick={() => setDuzenlenen(k)}>
                      Düzenle
                    </button>
                  </td>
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
        <label>
          Geçici parola (tekrar)
          <input type="password" autoComplete="new-password" required value={f.parolaTekrar} onChange={(e) => setF({ ...f, parolaTekrar: e.target.value })} />
        </label>
        <button type="submit">Kullanıcı ekle</button>
      </form>
      <p className="kucuk soluk">{PAROLA_KURALI}</p>
      <Hata mesaj={islemHata} />
      {bilgi && <p className="uyari-kutu iyi">{bilgi}</p>}
      {duzenlenen && (
        <KullaniciPenceresi
          kullanici={duzenlenen}
          kendisi={duzenlenen.id === benimId}
          kapat={(mesaj) => {
            setDuzenlenen(undefined)
            if (mesaj) {
              setBilgi(mesaj)
              yenile()
            }
          }}
        />
      )}
    </Kart>
  )
}

const PAROLA_KURALI = 'Parola en az 12 karakter olmalı; büyük harf, küçük harf ve rakam içermeli. Kullanıcı ilk girişte kendi parolasını belirler.'

/** Kullanıcıyı düzenleme, kilit açma, parola ve iki aşamalı doğrulama sıfırlama. */
function KullaniciPenceresi({ kullanici, kendisi, kapat }: { kullanici: Kullanici; kendisi: boolean; kapat: (mesaj?: string) => void }) {
  const [d, setD] = useState({ adSoyad: kullanici.adSoyad, eposta: kullanici.eposta, rol: kullanici.roller[0] ?? 'Goruntuleyici', aktif: kullanici.aktif })
  const [parola, setParola] = useState({ yeni: '', tekrar: '' })
  const [totpOnay, setTotpOnay] = useState(false)
  const [hata, setHata] = useState<string>()
  const [bekle, setBekle] = useState(false)
  const superHesap = kullanici.roller.includes('SuperYonetici')

  async function calistir(is: () => Promise<unknown>, mesaj: string) {
    setHata(undefined)
    setBekle(true)
    try {
      await is()
      kapat(mesaj)
    } catch (err) {
      setHata(hataMetni(err))
    } finally {
      setBekle(false)
    }
  }

  function kaydet(e: FormEvent) {
    e.preventDefault()
    void calistir(
      () =>
        api.put(`/api/v1/kullanicilar/${kullanici.id}`, {
          adSoyad: d.adSoyad,
          eposta: d.eposta,
          roller: superHesap ? kullanici.roller : [d.rol],
          aktif: d.aktif,
        }),
      `${d.eposta} güncellendi.`,
    )
  }

  function parolaSifirla(e: FormEvent) {
    e.preventDefault()
    if (parola.yeni !== parola.tekrar) return setHata('Yeni parola ile tekrarı aynı değil.')
    void calistir(
      () => api.post(`/api/v1/kullanicilar/${kullanici.id}/parola-sifirla`, { geciciParola: parola.yeni }),
      `${kullanici.eposta} için yeni geçici parola belirlendi. Kullanıcı bu parolayla girip kendi parolasını belirleyecek.`,
    )
  }

  return (
    <div className="perde" onClick={() => kapat()}>
      <div className="pencere" onClick={(e) => e.stopPropagation()}>
        <h2>Kullanıcıyı düzenle</h2>
        <form className="dikey" onSubmit={kaydet}>
          <label>
            Ad soyad
            <input required value={d.adSoyad} onChange={(e) => setD({ ...d, adSoyad: e.target.value })} />
          </label>
          <label>
            E-posta (giriş adı)
            <input type="email" required disabled={kendisi} value={d.eposta} onChange={(e) => setD({ ...d, eposta: e.target.value })} />
          </label>
          {!superHesap && (
            <label>
              Rol
              <select disabled={kendisi} value={d.rol} onChange={(e) => setD({ ...d, rol: e.target.value })}>
                {['KiraciYoneticisi', 'Uzman', 'Onaylayici', 'Goruntuleyici'].map((r) => (
                  <option key={r} value={r}>
                    {rolAdi[r]}
                  </option>
                ))}
              </select>
            </label>
          )}
          {!kendisi && (
            <label className="satir">
              <input type="checkbox" checked={d.aktif} onChange={(e) => setD({ ...d, aktif: e.target.checked })} /> Hesap etkin
            </label>
          )}
          <div className="yatay sag-hizala">
            <button type="submit" disabled={bekle}>
              Kaydet
            </button>
          </div>
        </form>

        {kendisi ? (
          <p className="kucuk soluk">Kendi parolanızı ve iki aşamalı doğrulamanızı buradan sıfırlayamazsınız.</p>
        ) : (
          <>
            {kullanici.kilitli && kullanici.aktif && (
              <div className="yatay">
                <span className="kucuk">Hesap çok sayıda hatalı deneme nedeniyle kilitli.</span>
                <button
                  type="button"
                  className="ikincil kucuk-dugme"
                  disabled={bekle}
                  onClick={() => void calistir(() => api.post(`/api/v1/kullanicilar/${kullanici.id}/kilit-ac`), `${kullanici.eposta} kilidi açıldı.`)}
                >
                  Kilidi aç
                </button>
              </div>
            )}
            <h3>Parolayı sıfırla</h3>
            <form className="dikey" onSubmit={parolaSifirla}>
              <label>
                Yeni geçici parola
                <input type="password" autoComplete="new-password" required value={parola.yeni} onChange={(e) => setParola({ ...parola, yeni: e.target.value })} />
              </label>
              <label>
                Yeni geçici parola (tekrar)
                <input type="password" autoComplete="new-password" required value={parola.tekrar} onChange={(e) => setParola({ ...parola, tekrar: e.target.value })} />
              </label>
              <p className="kucuk soluk">{PAROLA_KURALI} Hesap kilitliyse kilidi de açılır.</p>
              <div className="yatay sag-hizala">
                <button type="submit" className="ikincil" disabled={bekle}>
                  Parolayı sıfırla
                </button>
              </div>
            </form>
            {kullanici.totpEtkin && (
              <>
                <h3>İki aşamalı doğrulama</h3>
                <p className="kucuk soluk">Telefon değiştiyse veya doğrulayıcı kaydı silindiyse sıfırlayın. Kullanıcı bir sonraki girişte yeniden kurar.</p>
                <div className="yatay sag-hizala">
                  {totpOnay ? (
                    <>
                      <button type="button" className="ikincil" onClick={() => setTotpOnay(false)}>
                        Vazgeç
                      </button>
                      <button
                        type="button"
                        disabled={bekle}
                        onClick={() =>
                          void calistir(
                            () => api.post(`/api/v1/kullanicilar/${kullanici.id}/iki-asamali-sifirla`),
                            `${kullanici.eposta} için iki aşamalı doğrulama sıfırlandı.`,
                          )
                        }
                      >
                        Evet, sıfırla
                      </button>
                    </>
                  ) : (
                    <button type="button" className="ikincil" onClick={() => setTotpOnay(true)}>
                      İki aşamalı doğrulamayı sıfırla
                    </button>
                  )}
                </div>
              </>
            )}
          </>
        )}
        <Hata mesaj={hata} />
        <div className="yatay sag-hizala">
          <button type="button" className="ikincil" onClick={() => kapat()}>
            Kapat
          </button>
        </div>
      </div>
    </div>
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
