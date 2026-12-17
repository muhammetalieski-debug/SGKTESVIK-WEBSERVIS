import { useCallback, useEffect, useState } from 'react'
import { api, oturumDustu, type Bildirim, type OturumBilgisi, type Sayfa, type SistemSurumu } from './api'
import { UYARI_METNI } from './bicim'
import { Yukleniyor } from './ortak'
import AphbYukle from './sayfalar/AphbYukle'
import IceAktarma from './sayfalar/IceAktarma'
import Isyerleri from './sayfalar/Isyerleri'
import { Giris, KisitliOturum } from './sayfalar/Oturum'
import Mevzuat from './sayfalar/Mevzuat'
import Panel from './sayfalar/Panel'
import Tesvik from './sayfalar/Tesvik'
import { Borclar, Ek4, IsKazalari } from './sayfalar/Uyum'
import Vizite from './sayfalar/Vizite'
import Yonetim, { Bildirimler } from './sayfalar/Yonetim'
import { git, useKonum } from './yonlendirme'

const menu = [
  { k: 'panel', ad: 'Ana sayfa', ikon: '▦' },
  { k: 'isyerleri', ad: 'İşyerleri', ikon: '▤' },
  { k: 'tesvik', ad: 'Teşvik analizi', ikon: '₺' },
  { k: 'ek4', ad: 'Ek Madde 4', ikon: '④' },
  { k: 'borclar', ad: 'SGK borçları', ikon: '≋' },
  { k: 'is-kazalari', ad: 'İş kazaları', ikon: '⚠' },
  { k: 'vizite', ad: 'Vizite raporları', ikon: '✚' },
  { k: 'ice-aktarma', ad: 'Excel’den yükle', ikon: '⇪' },
  { k: 'aphb', ad: 'Hizmet listesi yükle', ikon: '⇡' },
  { k: 'mevzuat', ad: 'Mevzuat', ikon: '§' },
  { k: 'bildirimler', ad: 'Bildirimler', ikon: '◔' },
  { k: 'yonetim', ad: 'Kullanıcılar', ikon: '◎', yonetici: true },
]

const basliklar: Record<string, string> = {
  panel: 'Ana sayfa',
  isyerleri: 'İşyerleri',
  tesvik: 'Teşvik analizi',
  ek4: '4447 Ek Madde 4 (çok tehlikeli işyerleri)',
  borclar: 'SGK borçları (ana işveren ve alt işverenler)',
  'is-kazalari': 'İş kazaları ve bildirim süreleri',
  vizite: 'Vizite raporları',
  'ice-aktarma': 'Excel’den yükle',
  aphb: 'Hizmet listesi yükle (MUHSGK)',
  mevzuat: 'Mevzuat ve teşvik kataloğu',
  bildirimler: 'Bildirimler',
  yonetim: 'Kullanıcılar ve firmalar',
}

export default function App() {
  const [oturum, setOturum] = useState<OturumBilgisi | null>()

  const oturumuYukle = useCallback(() => {
    api
      .get<OturumBilgisi>('/api/v1/auth/ben')
      .then(setOturum)
      .catch(() => setOturum(null))
  }, [])

  useEffect(() => {
    oturumuYukle()
    const dinle = () => setOturum(null)
    oturumDustu.addEventListener('dustu', dinle)
    return () => oturumDustu.removeEventListener('dustu', dinle)
  }, [oturumuYukle])

  async function cikis() {
    await api.post('/api/v1/auth/cikis').catch(() => undefined)
    setOturum(null)
    git('panel')
  }

  if (oturum === undefined) return <Yukleniyor />
  if (oturum === null) return <Giris tamam={setOturum} />
  if (oturum.kisitlar.length > 0) return <KisitliOturum oturum={oturum} yenile={oturumuYukle} cikis={cikis} />
  return <Kabuk oturum={oturum} cikis={cikis} />
}

function Kabuk({ oturum, cikis }: { oturum: OturumBilgisi; cikis: () => void }) {
  const { sayfa, parametreler } = useKonum()
  const [okunmamis, setOkunmamis] = useState(0)
  const [surum, setSurum] = useState<SistemSurumu>()
  const yonetici = oturum.roller.some((r) => r === 'SuperYonetici' || r === 'KiraciYoneticisi')
  const kiraciYok = !oturum.kiraciId

  const bildirimSay = useCallback(() => {
    if (kiraciYok) return
    api
      .get<Sayfa<Bildirim>>('/api/v1/bildirimler?okunmamis=true&boyut=1')
      .then((s) => setOkunmamis(s.toplam))
      .catch(() => undefined)
  }, [kiraciYok])

  useEffect(() => {
    bildirimSay()
    api.get<SistemSurumu>('/api/v1/sistem/surum').then(setSurum).catch(() => undefined)
    const z = window.setInterval(bildirimSay, 60_000)
    return () => window.clearInterval(z)
  }, [bildirimSay])

  // Süper yönetici firma verisi görmez; yalnızca yönetim ekranı.
  const etkinSayfa = kiraciYok ? 'yonetim' : sayfa in basliklar ? sayfa : 'panel'

  return (
    <div className="kabuk">
      <aside className="yan">
        <div className="marka">
          <span className="marka-isaret">D</span>
          <div>
            <strong>DORUK</strong>
            <span>SGK Teşvik ve Vizite</span>
          </div>
        </div>
        <nav>
          {menu
            .filter((m) => (kiraciYok ? m.k === 'yonetim' : !m.yonetici || yonetici))
            .map((m) => (
              <a key={m.k} href={`#/${m.k}`} className={etkinSayfa === m.k ? 'etkin' : ''} aria-current={etkinSayfa === m.k ? 'page' : undefined}>
                <span className="ikon" aria-hidden>
                  {m.ikon}
                </span>
                {m.ad}
                {m.k === 'bildirimler' && okunmamis > 0 && <span className="sayac">{okunmamis}</span>}
              </a>
            ))}
        </nav>
        <div className="yan-alt">
          <div className="kalin">{oturum.adSoyad || oturum.eposta}</div>
          <div className="soluk kucuk">{oturum.eposta}</div>
          <button className="baglanti" onClick={cikis}>
            Çıkış yap
          </button>
          {surum && (
            <div className="soluk kucuk">
              Sürüm {surum.surum.split('+')[0]}
            </div>
          )}
        </div>
      </aside>
      <main className="icerik">
        <header className="ust">
          <h1>{basliklar[etkinSayfa]}</h1>
        </header>
        {etkinSayfa === 'panel' && <Panel />}
        {etkinSayfa === 'isyerleri' && <Isyerleri parametreler={parametreler} />}
        {etkinSayfa === 'tesvik' && <Tesvik parametreler={parametreler} />}
        {etkinSayfa === 'aphb' && <AphbYukle />}
        {etkinSayfa === 'mevzuat' && <Mevzuat />}
        {etkinSayfa === 'ek4' && <Ek4 />}
        {etkinSayfa === 'borclar' && <Borclar />}
        {etkinSayfa === 'is-kazalari' && <IsKazalari parametreler={parametreler} />}
        {etkinSayfa === 'vizite' && <Vizite parametreler={parametreler} />}
        {etkinSayfa === 'ice-aktarma' && <IceAktarma />}
        {etkinSayfa === 'bildirimler' && <Bildirimler degisti={bildirimSay} />}
        {etkinSayfa === 'yonetim' && <Yonetim oturum={oturum} />}
        <footer className="alt-bilgi">{UYARI_METNI}</footer>
      </main>
    </div>
  )
}
