import { useState, type FormEvent } from 'react'
import { api, sorguDizesi, type BaglantiTestiSonucu, type IsyeriDurumu, type Sayfa } from '../api'
import { sayi, zaman } from '../bicim'
import { Bos, Hata, Kart, Rozet, Sayfalama, SonucRozeti, Yukleniyor } from '../ortak'
import { hataMetni, useVeri } from '../veri'
import { git } from '../yonlendirme'

const filtreler = [
  ['Tumu', 'Tümü'],
  ['KimlikEksik', 'Bilgisi eksik'],
  ['Basarili', 'Bağlanan'],
  ['Hatali', 'Hatalı'],
  ['Denenmedi', 'Denenmedi'],
  ['Kilitli', 'Durdurulan'],
] as const

export default function Isyerleri({ parametreler }: { parametreler: URLSearchParams }) {
  const durum = parametreler.get('durum') ?? 'Tumu'
  const [ara, setAra] = useState('')
  const [aranan, setAranan] = useState('')
  const [sayfa, setSayfa] = useState(1)
  const [secili, setSecili] = useState<IsyeriDurumu>()
  const [test, setTest] = useState<Record<string, BaglantiTestiSonucu | string>>({})

  const { veri, hata, yukleniyor, yenile } = useVeri(
    () => api.get<Sayfa<IsyeriDurumu>>(`/api/v1/panel/isyerleri${sorguDizesi({ durum, ara: aranan, sayfa, boyut: 50 })}`),
    [durum, aranan, sayfa],
  )

  async function baglantiTesti(i: IsyeriDurumu) {
    setTest((t) => ({ ...t, [i.id]: 'deneniyor' }))
    try {
      const r = await api.post<BaglantiTestiSonucu>(`/api/v1/isyerleri/${i.id}/baglanti-testi`, { servis: 'Vizite' })
      setTest((t) => ({ ...t, [i.id]: r }))
      yenile()
    } catch (e) {
      setTest((t) => ({ ...t, [i.id]: hataMetni(e) }))
    }
  }

  return (
    <div className="dikey">
      <Kart
        baslik="İşyerleri"
        sag={
          <div className="yatay">
            <button className="ikincil" onClick={() => git('ice-aktarma')}>
              Excel'den yükle
            </button>
          </div>
        }
      >
        <div className="arac-cubugu">
          <div className="sekmeler" role="tablist">
            {filtreler.map(([k, ad]) => (
              <button
                key={k}
                role="tab"
                aria-selected={durum === k}
                className={durum === k ? 'sekme secili' : 'sekme'}
                onClick={() => {
                  setSayfa(1)
                  git(k === 'Tumu' ? 'isyerleri' : `isyerleri?durum=${k}`)
                }}
              >
                {ad}
              </button>
            ))}
          </div>
          <form
            className="arama"
            onSubmit={(e) => {
              e.preventDefault()
              setSayfa(1)
              setAranan(ara)
            }}
          >
            <input type="search" placeholder="Unvan, şirket veya sicil no ara" value={ara} onChange={(e) => setAra(e.target.value)} />
            <button type="submit" className="ikincil">
              Ara
            </button>
          </form>
        </div>

        <Hata mesaj={hata} />
        {yukleniyor && !veri && <Yukleniyor />}
        {veri && veri.kayitlar.length === 0 && <Bos>Bu filtreye uyan işyeri yok.</Bos>}
        {veri && veri.kayitlar.length > 0 && (
          <div className="tablo-kap">
            <table>
              <thead>
                <tr>
                  <th>İşyeri</th>
                  <th>Sicil no</th>
                  <th>Giriş bilgileri</th>
                  <th>Vizite durumu</th>
                  <th className="sag">Rapor</th>
                  <th />
                </tr>
              </thead>
              <tbody>
                {veri.kayitlar.map((i) => {
                  const t = test[i.id]
                  return (
                    <tr key={i.id} className={i.aktif ? '' : 'pasif'}>
                      <td>
                        <div className="kalin">{i.unvan}</div>
                        <div className="soluk kucuk">{i.sirketUnvan}</div>
                      </td>
                      <td className="mono kucuk">{i.sicilNo}</td>
                      <td>
                        <AlanRozetleri i={i} />
                      </td>
                      <td>
                        {i.kilitli ? (
                          <Rozet ton="kotu" title="Arka arkaya hatalı şifre: şifre düzeltilene kadar sorgulanmaz">
                            Durduruldu
                          </Rozet>
                        ) : (
                          <SonucRozeti sonuc={i.viziteSonuc} kod={i.viziteHataKodu} />
                        )}
                        <div className="soluk kucuk">{i.viziteSonDeneme ? zaman(i.viziteSonDeneme) : ''}</div>
                        {typeof t === 'string' && t !== 'deneniyor' && <div className="kotu-metin kucuk">{t}</div>}
                        {t && typeof t !== 'string' && <div className="kucuk">{t.mesaj}</div>}
                      </td>
                      <td className="sag">
                        {i.raporSayisi > 0 ? (
                          <button className="baglanti" onClick={() => git(`vizite?isyeri=${i.id}`)}>
                            {sayi(i.raporSayisi)}
                          </button>
                        ) : (
                          '–'
                        )}
                      </td>
                      <td className="sag bosluksuz">
                        <button className="ikincil kucuk-dugme" onClick={() => setSecili(i)}>
                          Bilgileri gir
                        </button>{' '}
                        <button className="ikincil kucuk-dugme" disabled={!i.kimlikTamam || t === 'deneniyor'} onClick={() => baglantiTesti(i)}>
                          {t === 'deneniyor' ? 'Deneniyor…' : 'Bağlantıyı dene'}
                        </button>
                      </td>
                    </tr>
                  )
                })}
              </tbody>
            </table>
          </div>
        )}
        {veri && <Sayfalama sayfa={sayfa} boyut={veri.boyut} toplam={veri.toplam} degistir={setSayfa} />}
      </Kart>

      {secili && (
        <KimlikPenceresi
          isyeri={secili}
          kapat={(kaydedildi) => {
            setSecili(undefined)
            if (kaydedildi) yenile()
          }}
        />
      )}
    </div>
  )
}

function AlanRozetleri({ i }: { i: IsyeriDurumu }) {
  const alanlar: [string, boolean][] = [
    ['Kullanıcı kodu', i.kullaniciKoduVar],
    ['Ek kod', i.ekKodVar],
    ['İşyeri şifresi', i.isyeriSifresiVar],
    ['Sistem şifresi', i.sistemSifresiVar],
  ]
  return (
    <div className="alanlar">
      {alanlar.map(([ad, var_]) => (
        <span key={ad} className={var_ ? 'alan var' : 'alan yok'} title={var_ ? `${ad} kayıtlı` : `${ad} girilmemiş`}>
          {var_ ? '✓' : '·'} {ad}
        </span>
      ))}
    </div>
  )
}

/** Giriş bilgilerini kasaya yazar. Boş bırakılan alan değişmez; mevcut değerler hiçbir zaman gösterilmez. */
function KimlikPenceresi({ isyeri, kapat }: { isyeri: IsyeriDurumu; kapat: (kaydedildi: boolean) => void }) {
  const [d, setD] = useState({ kullaniciAdi: '', ekKullaniciKodu: '', isyeriSifresi: '', sistemSifresi: '' })
  const [hata, setHata] = useState<string>()
  const [bekle, setBekle] = useState(false)

  async function kaydet(e: FormEvent) {
    e.preventDefault()
    const govde = Object.fromEntries(Object.entries(d).map(([k, v]) => [k, v.trim() === '' ? null : v.trim()]))
    if (Object.values(govde).every((v) => v === null)) return setHata('En az bir alan girin.')
    setBekle(true)
    try {
      await api.put(`/api/v1/isyerleri/${isyeri.id}/sgk-kimlik`, govde)
      kapat(true)
    } catch (err) {
      setHata(hataMetni(err))
    } finally {
      setBekle(false)
    }
  }

  const alan = (k: keyof typeof d, ad: string, varMi: boolean, sifre: boolean) => (
    <label>
      {ad} {varMi && <span className="soluk kucuk">(kayıtlı; değiştirmek için yenisini yazın)</span>}
      <input
        type={sifre ? 'password' : 'text'}
        autoComplete="off"
        value={d[k]}
        onChange={(e) => setD({ ...d, [k]: e.target.value })}
        placeholder={varMi ? '••••••' : ''}
      />
    </label>
  )

  return (
    <div className="perde" onClick={() => kapat(false)}>
      <form className="pencere" onClick={(e) => e.stopPropagation()} onSubmit={kaydet}>
        <h2>SGK giriş bilgileri</h2>
        <p className="soluk">
          {isyeri.unvan} · <span className="mono">{isyeri.sicilNo}</span>
        </p>
        {alan('kullaniciAdi', 'Kullanıcı kodu', isyeri.kullaniciKoduVar, false)}
        {alan('ekKullaniciKodu', 'Ek kod', isyeri.ekKodVar, false)}
        {alan('isyeriSifresi', 'İşyeri şifresi', isyeri.isyeriSifresiVar, true)}
        {alan('sistemSifresi', 'Sistem şifresi', isyeri.sistemSifresiVar, true)}
        <p className="kucuk soluk">Bilgiler şifrelenerek kasada saklanır ve bir daha ekranda gösterilmez. Vizite için ilk üçü yeterlidir.</p>
        <Hata mesaj={hata} />
        <div className="yatay sag-hizala">
          <button type="button" className="ikincil" onClick={() => kapat(false)}>
            Vazgeç
          </button>
          <button type="submit" disabled={bekle}>
            Kaydet
          </button>
        </div>
      </form>
    </div>
  )
}
