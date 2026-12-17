import { api, type PanelOzeti, type SayimSatiri, type TesvikAnalizOzeti } from '../api'
import { UYARI_METNI, donemMetni, sayi, tl, zaman } from '../bicim'
import { Bos, Hata, Kart, Rozet, Yukleniyor } from '../ortak'
import { useVeri } from '../veri'
import { UyumKarti } from './Uyum'
import { git } from '../yonlendirme'

function Gosterge({ etiket, deger, metin, alt, ton, hedef }: { etiket: string; deger?: number; metin?: string; alt?: string; ton?: string; hedef?: string }) {
  const icerik = (
    <>
      <span className="gosterge-etiket">{etiket}</span>
      <strong className={`gosterge-deger ${ton ?? ''}`}>{metin ?? sayi(deger ?? 0)}</strong>
      {alt && <span className="gosterge-alt">{alt}</span>}
    </>
  )
  return hedef ? (
    <button className="gosterge tiklanir" onClick={() => git(hedef)}>
      {icerik}
    </button>
  ) : (
    <div className="gosterge">{icerik}</div>
  )
}

/** Yatay çubuklarla dağılım; renk yerine uzunluk ve sayı okunur. */
function Dagilim({ satirlar, bos }: { satirlar: SayimSatiri[]; bos: string }) {
  if (satirlar.length === 0) return <Bos>{bos}</Bos>
  const enBuyuk = Math.max(...satirlar.map((s) => s.sayi))
  return (
    <ul className="dagilim">
      {satirlar.map((s) => (
        <li key={s.anahtar}>
          <span className="dagilim-etiket" title={s.etiket}>
            {s.etiket}
          </span>
          <span className="dagilim-cubuk">
            <span style={{ width: `${(s.sayi / enBuyuk) * 100}%` }} />
          </span>
          <span className="dagilim-sayi">{sayi(s.sayi)}</span>
        </li>
      ))}
    </ul>
  )
}

/** Vizite bağlantı durumunu tek yığılmış çubukta gösterir (toplam = işyeri sayısı). */
function BaglantiCubugu({ o }: { o: PanelOzeti }) {
  const parcalar = [
    { ad: 'Başarılı', n: o.vizite.basarili, s: 'iyi' },
    { ad: 'Şifre hatalı', n: o.vizite.hataliKimlik, s: 'kotu' },
    { ad: 'Diğer hata', n: o.vizite.digerHata, s: 'uyari' },
    { ad: 'Denenmedi', n: o.vizite.denenmedi, s: 'notr' },
  ]
  const toplam = Math.max(1, parcalar.reduce((a, p) => a + p.n, 0))
  return (
    <>
      <div className="yigin" role="img" aria-label={parcalar.map((p) => `${p.ad} ${p.n}`).join(', ')}>
        {parcalar.map((p) => p.n > 0 && <span key={p.ad} className={`yigin-${p.s}`} style={{ flexGrow: p.n / toplam }} />)}
      </div>
      <ul className="lejant">
        {parcalar.map((p) => (
          <li key={p.ad}>
            <span className={`nokta yigin-${p.s}`} /> {p.ad} <b>{sayi(p.n)}</b>
          </li>
        ))}
      </ul>
    </>
  )
}

export default function Panel() {
  const { veri: o, hata, yukleniyor } = useVeri(() => api.get<PanelOzeti>('/api/v1/panel/ozet'), [])

  if (hata) return <Hata mesaj={hata} />
  if (yukleniyor && !o) return <Yukleniyor />
  if (!o) return null

  const s = o.sonSorgu
  const ilk = o.isyeriSayisi === 0

  return (
    <div className="dikey">
      {ilk && (
        <Kart baslik="Başlayalım">
          <p>Henüz işyeri yok. İşyerlerinizi ve SGK giriş bilgilerini Excel dosyasından toplu olarak ekleyebilirsiniz.</p>
          <button onClick={() => git('ice-aktarma')}>Excel'den işyeri yükle</button>
        </Kart>
      )}

      <div className="gostergeler">
        <Gosterge etiket="İşyeri" deger={o.isyeriSayisi} alt={`${sayi(o.sirketSayisi)} şirket`} hedef="isyerleri" />
        <Gosterge
          etiket="Giriş bilgisi tam"
          deger={o.kimlikTamam}
          alt={o.kimlikEksik > 0 ? `${sayi(o.kimlikEksik)} işyerinde eksik` : 'Tümü tam'}
          ton={o.kimlikEksik > 0 ? 'uyari' : 'iyi'}
          hedef="isyerleri?durum=KimlikEksik"
        />
        <Gosterge etiket="Vizite'ye bağlanan" deger={o.vizite.basarili} alt={`${sayi(o.vizite.hataliKimlik)} şifre hatalı`} hedef="isyerleri?durum=Hatali" />
        <Gosterge etiket="Açık rapor" deger={o.raporSayisi} hedef="vizite" />
        <Gosterge
          etiket="İşbaşı kontrolü"
          deger={o.kontrolBugun + o.kontrolYediGun}
          alt={`Bugün ${sayi(o.kontrolBugun)} · 7 gün içinde ${sayi(o.kontrolYediGun)}`}
          ton={o.kontrolBugun > 0 ? 'uyari' : undefined}
          hedef="vizite?kontrol=7"
        />
      </div>

      <div className="izgara-2">
        <Kart
          baslik="Son toplu Vizite sorgusu"
          sag={
            <button className="ikincil" onClick={() => git('vizite')}>
              Vizite ekranı
            </button>
          }
        >
          {!s ? (
            <Bos>Henüz toplu sorgu yapılmadı.</Bos>
          ) : (
            <dl className="ozet-liste">
              <dt>Durum</dt>
              <dd>
                {s.durum === 'Tamamlandi' ? (
                  <Rozet ton="iyi">Tamamlandı</Rozet>
                ) : (
                  <Rozet ton="bilgi">
                    Devam ediyor {s.biten}/{s.toplam}
                  </Rozet>
                )}
              </dd>
              <dt>Başlangıç</dt>
              <dd>{zaman(s.olusturmaZamani)}</dd>
              <dt>Bitiş</dt>
              <dd>{zaman(s.bitisZamani)}</dd>
              <dt>İşyeri</dt>
              <dd>
                {sayi(s.basarili)} başarılı, {sayi(s.hatali)} hatalı / {sayi(s.toplam)}
              </dd>
              <dt>Okunan rapor</dt>
              <dd>{sayi(s.raporSayisi)}</dd>
            </dl>
          )}
        </Kart>

        <Kart baslik="Vizite bağlantı durumu">
          <BaglantiCubugu o={o} />
          {o.vizite.kilitli > 0 && (
            <p className="uyari-kutu uyari">
              {sayi(o.vizite.kilitli)} işyerinde arka arkaya hatalı şifre nedeniyle sorgu durduruldu. Şifreyi düzeltince yeniden denenir.{' '}
              <button className="baglanti" onClick={() => git('isyerleri?durum=Kilitli')}>
                Listele
              </button>
            </p>
          )}
        </Kart>

        <Kart baslik="Son sorgudaki hatalar">
          <Dagilim satirlar={o.hataDagilimi} bos="Son sorguda hata yok." />
        </Kart>

        <Kart baslik="Raporların vaka türü">
          <Dagilim satirlar={o.vakaDagilimi} bos="Okunmuş rapor yok." />
        </Kart>
      </div>

      <TesvikKarti />

      <UyumKarti />

      {o.kontrolGecmis > 0 && (
        <p className="soluk kucuk">İşbaşı kontrol tarihi geçmiş {sayi(o.kontrolGecmis)} rapor var (Vizite'de hâlâ açık görünüyor).</p>
      )}
    </div>
  )
}

function TesvikKarti() {
  const { veri: a, hata } = useVeri(async () => (await api.get<TesvikAnalizOzeti | undefined>('/api/v1/tesvik/analizler/son')) ?? null, [])
  return (
    <Kart
      baslik="Teşvikler"
      sag={
        <button className="ikincil" onClick={() => git('tesvik')}>
          Teşvik analizi
        </button>
      }
    >
      <Hata mesaj={hata} />
      {a === null && (
        <>
          <Bos>Henüz teşvik analizi yapılmadı. Hizmet listesini (MUHSGK) yükleyip analizi çalıştırın.</Bos>
          <button onClick={() => git('aphb')}>Hizmet listesi yükle</button>
        </>
      )}
      {a && (
        <div className="gostergeler">
          <Gosterge etiket={`Mevcut teşvik (${donemMetni(a.donem)})`} metin={tl(a.mevcutToplam)} alt={`${sayi(a.tesvikliPersonel)} / ${sayi(a.personelSayisi)} personel`} hedef="tesvik" />
          <Gosterge
            etiket="Kaçırılan teşvik"
            metin={tl(a.kacirilanToplam)}
            alt={`${sayi(a.uygunSayisi)} personel`}
            ton={a.kacirilanToplam > 0 ? 'iyi' : undefined}
            hedef="tesvik?durum=Uygun&kazanc=1"
          />
          <Gosterge
            etiket="Kontrol bekleyen"
            deger={a.kontrolBekleyen}
            alt={`Olası ${tl(a.bekleyenPotansiyel)}`}
            ton={a.kontrolBekleyen > 0 ? 'uyari' : undefined}
            hedef="tesvik?durum=KontrolBekliyor"
          />
          <Gosterge etiket="İşyeri destekleri" metin={tl(a.isyeriDestekToplami)} alt="Asgari ücret desteği, 4447 Ek 4" hedef="tesvik?sekme=isyeri" />
        </div>
      )}
      <p className="kucuk soluk" style={{ marginTop: '0.75rem' }}>
        Yüklenen hizmet listesinden hesaplanır (SGK'dan canlı sorgu değil). {a && `Son analiz ${zaman(a.zaman)}.`} {UYARI_METNI}
      </p>
    </Kart>
  )
}
