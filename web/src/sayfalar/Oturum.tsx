import { useState, type FormEvent } from 'react'
import { api, type GirisSonucu, type OturumBilgisi } from '../api'
import { Hata } from '../ortak'
import { hataMetni } from '../veri'

export function Giris({ tamam }: { tamam: (o: OturumBilgisi) => void }) {
  const [eposta, setEposta] = useState('')
  const [parola, setParola] = useState('')
  const [kod, setKod] = useState('')
  const [kurtarma, setKurtarma] = useState(false)
  const [adim, setAdim] = useState<'parola' | 'totp'>('parola')
  const [hata, setHata] = useState<string>()
  const [bekle, setBekle] = useState(false)

  async function gonder(e: FormEvent) {
    e.preventDefault()
    setHata(undefined)
    setBekle(true)
    try {
      const s =
        adim === 'parola'
          ? await api.post<GirisSonucu>('/api/v1/auth/giris', { eposta, parola })
          : await api.post<GirisSonucu>('/api/v1/auth/totp', { kod, kurtarmaKodu: kurtarma })
      setParola('')
      if (s.durum === 'TotpGerekli') setAdim('totp')
      else if (s.oturum) tamam(s.oturum)
    } catch (err) {
      setHata(hataMetni(err))
    } finally {
      setBekle(false)
    }
  }

  return (
    <div className="giris-zemin">
      <form className="giris-kart" onSubmit={gonder}>
        <div className="marka buyuk">
          <span className="marka-isaret">D</span>
          <div>
            <strong>DORUK</strong>
            <span>SGK Teşvik ve Vizite</span>
          </div>
        </div>
        {adim === 'parola' ? (
          <>
            <label>
              E-posta
              <input type="email" autoComplete="username" required value={eposta} onChange={(e) => setEposta(e.target.value)} autoFocus />
            </label>
            <label>
              Parola
              <input type="password" autoComplete="current-password" required value={parola} onChange={(e) => setParola(e.target.value)} />
            </label>
          </>
        ) : (
          <>
            <p className="soluk">Doğrulama uygulamanızdaki 6 haneli kodu girin.</p>
            <label>
              {kurtarma ? 'Kurtarma kodu' : 'Doğrulama kodu'}
              <input
                inputMode={kurtarma ? 'text' : 'numeric'}
                autoComplete="one-time-code"
                required
                value={kod}
                onChange={(e) => setKod(e.target.value)}
                autoFocus
              />
            </label>
            <label className="satir">
              <input type="checkbox" checked={kurtarma} onChange={(e) => setKurtarma(e.target.checked)} /> Kurtarma kodu kullan
            </label>
          </>
        )}
        <Hata mesaj={hata} />
        <button type="submit" disabled={bekle}>
          {bekle ? 'Kontrol ediliyor…' : adim === 'parola' ? 'Giriş yap' : 'Doğrula'}
        </button>
      </form>
    </div>
  )
}

/** İlk girişte zorunlu adımlar: parola değişimi ve (gerekiyorsa) iki aşamalı doğrulama kurulumu. */
export function KisitliOturum({ oturum, yenile, cikis }: { oturum: OturumBilgisi; yenile: () => void; cikis: () => void }) {
  const parolaGerekli = oturum.kisitlar.includes('parola_degisimi')
  return (
    <div className="giris-zemin">
      <div className="giris-kart genis">
        <h1>Hesap kurulumu</h1>
        <p className="soluk">Devam etmeden önce aşağıdaki adımları tamamlayın.</p>
        {parolaGerekli ? <ParolaDegistir tamam={yenile} /> : <TotpKurulum tamam={yenile} />}
        <button className="baglanti" onClick={cikis}>
          Çıkış yap
        </button>
      </div>
    </div>
  )
}

function ParolaDegistir({ tamam }: { tamam: () => void }) {
  const [mevcut, setMevcut] = useState('')
  const [yeni, setYeni] = useState('')
  const [tekrar, setTekrar] = useState('')
  const [hata, setHata] = useState<string>()

  async function gonder(e: FormEvent) {
    e.preventDefault()
    if (yeni !== tekrar) return setHata('Yeni parolalar aynı değil.')
    try {
      await api.post('/api/v1/auth/parola-degistir', { mevcutParola: mevcut, yeniParola: yeni })
      tamam()
    } catch (err) {
      setHata(hataMetni(err))
    }
  }

  return (
    <form onSubmit={gonder} className="dikey">
      <h2>1. Parolanızı değiştirin</h2>
      <label>
        Mevcut (geçici) parola
        <input type="password" autoComplete="current-password" required value={mevcut} onChange={(e) => setMevcut(e.target.value)} />
      </label>
      <label>
        Yeni parola <span className="soluk kucuk">(en az 12 karakter; büyük harf, küçük harf ve rakam)</span>
        <input type="password" autoComplete="new-password" required value={yeni} onChange={(e) => setYeni(e.target.value)} />
      </label>
      <label>
        Yeni parola (tekrar)
        <input type="password" autoComplete="new-password" required value={tekrar} onChange={(e) => setTekrar(e.target.value)} />
      </label>
      <Hata mesaj={hata} />
      <button type="submit">Parolayı kaydet</button>
    </form>
  )
}

function TotpKurulum({ tamam }: { tamam: () => void }) {
  const [anahtar, setAnahtar] = useState<string>()
  const [kod, setKod] = useState('')
  const [kurtarmaKodlari, setKurtarmaKodlari] = useState<string[]>()
  const [hata, setHata] = useState<string>()

  async function baslat() {
    try {
      const r = await api.post<{ paylasilanAnahtar: string }>('/api/v1/auth/totp/kurulum')
      setAnahtar(r.paylasilanAnahtar)
    } catch (err) {
      setHata(hataMetni(err))
    }
  }

  async function etkinlestir(e: FormEvent) {
    e.preventDefault()
    try {
      const r = await api.post<{ kurtarmaKodlari: string[] }>('/api/v1/auth/totp/etkinlestir', { kod })
      setKurtarmaKodlari(r.kurtarmaKodlari)
    } catch (err) {
      setHata(hataMetni(err))
    }
  }

  if (kurtarmaKodlari)
    return (
      <div className="dikey">
        <h2>Kurtarma kodlarınız</h2>
        <p>Telefonunuzu kaybederseniz bu kodlarla giriş yapabilirsiniz. Güvenli bir yere yazın; bir daha gösterilmeyecek.</p>
        <pre className="kodlar">{kurtarmaKodlari.join('\n')}</pre>
        <button onClick={tamam}>Kodları sakladım, devam et</button>
      </div>
    )

  return (
    <div className="dikey">
      <h2>2. İki aşamalı doğrulamayı kurun</h2>
      <p>
        Telefonunuza Google Authenticator veya Microsoft Authenticator kurun. Uygulamada <b>Anahtar gir</b> seçeneğini kullanın.
      </p>
      {!anahtar ? (
        <button onClick={baslat}>Anahtar oluştur</button>
      ) : (
        <form onSubmit={etkinlestir} className="dikey">
          <label>
            Uygulamaya girilecek anahtar (hesap adı: DORUK SGK, tür: zamana dayalı)
            <code className="anahtar">{anahtar.match(/.{1,4}/g)?.join(' ')}</code>
          </label>
          <label>
            Uygulamanın gösterdiği 6 haneli kod
            <input inputMode="numeric" autoComplete="one-time-code" required value={kod} onChange={(e) => setKod(e.target.value)} />
          </label>
          <button type="submit">Doğrula ve etkinleştir</button>
        </form>
      )}
      <Hata mesaj={hata} />
    </div>
  )
}
