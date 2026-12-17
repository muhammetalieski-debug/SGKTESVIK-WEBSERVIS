import { useState } from 'react'
import { api, sorguDizesi, type Sayfa } from '../api'
import { bugunIso, donemMetni, sayi, tarih, tesvikDurumEtiketi, tesvikDurumTonu, tl, zaman, type Ton } from '../bicim'
import { Bos, Hata, Kart, Pencere, Rozet, Yukleniyor } from '../ortak'
import { hataMetni, useVeri } from '../veri'
import { git } from '../yonlendirme'

// ---- Ortak ----

type IsyeriSecimi = { id: string; sirketUnvan: string; unvan: string; altIsverenMi: boolean; aktif: boolean }

/** Yetkili olunan bütün işyerleri (sayfa başına en çok 200). */
async function tumIsyerleri() {
  const liste: IsyeriSecimi[] = []
  for (let sayfa = 1; sayfa <= 25; sayfa++) {
    const s = await api.get<Sayfa<IsyeriSecimi>>(`/api/v1/isyerleri?boyut=200&sayfa=${sayfa}`)
    liste.push(...s.kayitlar)
    if (liste.length >= s.toplam || s.kayitlar.length === 0) break
  }
  return liste
}

function IsyeriSec({ isyerleri, deger, degistir, hepsi }: { isyerleri?: IsyeriSecimi[]; deger: string; degistir: (v: string) => void; hepsi?: boolean }) {
  return (
    <select value={deger} onChange={(e) => degistir(e.target.value)}>
      {hepsi ? <option value="">Tüm işyerleri</option> : <option value="">Seçin…</option>}
      {isyerleri?.map((w) => (
        <option key={w.id} value={w.id}>
          {w.sirketUnvan} · {w.unvan}
          {w.altIsverenMi ? ' (alt işveren)' : ''}
        </option>
      ))}
    </select>
  )
}

const sicilKisa = (s: string) => `${s.slice(0, 1)} ${s.slice(1, 5)} … ${s.slice(9, 16)} ${s.slice(16, 19)} ${s.slice(23)}`

// ---- 4447 Ek Madde 4 ----

type Ek4Ay = { ay: number; calisan: number | null; sartSaglandi: boolean | null }
type Ek4Isyeri = {
  isyeriId: string
  unvan: string
  sicilNo: string
  altIsveren: boolean
  durum: string
  gerekceler: string[]
  agirKazaSayisi: number
  yilPek: number
  tahminiYillikKazanc: number
  onerilenBaslangic: string
  onerilenBitis: string
  kayitliBaslangic: string | null
}
type Ek4Sirket = {
  sirketId: string
  sirketUnvan: string
  cokTehlikeliIsyeri: number
  tehlikesiBilinmeyenIsyeri: number
  aylikSart: string
  aylar: Ek4Ay[]
  isyerleri: Ek4Isyeri[]
}
type Ek4Raporu = { yil: number; asgariCalisan: number; sureYil: number; indirimPuani: number; dogrulama: string; notlar: string[]; sirketler: Ek4Sirket[] }

const buYil = new Date().getFullYear()
const aylar = ['Oca', 'Şub', 'Mar', 'Nis', 'May', 'Haz', 'Tem', 'Ağu', 'Eyl', 'Eki', 'Kas', 'Ara']

export function Ek4() {
  const [yil, setYil] = useState(buYil - 1)
  const [surum, setSurum] = useState(0)
  const [mesaj, setMesaj] = useState<string>()
  const [hata, setHata] = useState<string>()
  const r = useVeri(() => api.get<Ek4Raporu>(`/api/v1/tesvik/ek4?yil=${yil}`), [yil, surum])

  async function baslangicKaydet(i: Ek4Isyeri) {
    setHata(undefined)
    setMesaj(undefined)
    try {
      const s = await api.post<{ baslangic: string }>(`/api/v1/tesvik/ek4/isyerleri/${i.isyeriId}/baslangic?yil=${yil}`)
      setMesaj(`${i.unvan}: Ek 4 başlangıcı ${tarih(s.baslangic)} olarak işyeri bilgilerine yazıldı. SGK'daki teşvik tanımlamasını ayrıca yapmanız gerekir.`)
      setSurum((x) => x + 1)
    } catch (e) {
      setHata(hataMetni(e))
    }
  }

  const toplamKazanc = r.veri?.sirketler.flatMap((s) => s.isyerleri).filter((i) => i.durum === 'Uygun').reduce((a, i) => a + i.tahminiYillikKazanc, 0) ?? 0

  return (
    <div className="dikey">
      <Kart
        baslik="Değerlendirme yılı"
        sag={
          <div className="yatay">
            <button className="ikincil" onClick={() => setYil((y) => y - 1)}>
              ‹ {yil - 1}
            </button>
            <strong>{yil}</strong>
            <button className="ikincil" disabled={yil >= buYil} onClick={() => setYil((y) => y + 1)}>
              {yil + 1} ›
            </button>
          </div>
        }
      >
        <p>
          {yil} yılında şartları sağlayan çok tehlikeli işyerlerinde işsizlik sigortası işveren payı <b>{yil + 1}–{yil + (r.veri?.sureYil ?? 3)}</b> yıllarında
          1 puan düşük ödenir (4447 s.K. Ek Madde 4). Şartlar: şirketin çok tehlikeli işyerlerinde her ay {r.veri?.asgariCalisan ?? 10}'dan fazla çalışan, son 3
          yılda ölümlü veya sürekli iş göremezlikle sonuçlanan iş kazası olmaması ve İSG-KATİP'te onaylı, devam eden sözleşme.
        </p>
        <p className="uyari-kutu bilgi kucuk">
          Çalışan sayıları yüklediğiniz hizmet listesinden, ağır kazalar <a href="#/is-kazalari">İş kazaları</a> ekranından, tehlike sınıfı ve İSG-KATİP bilgisi
          işyeri teşvik profilinden alınır. Bu bir SGK sorgusu değildir; teşvik SGK'da tanımlanmadan uygulanmaz.
        </p>
        <Hata mesaj={hata} />
        {mesaj && <p className="uyari-kutu iyi">{mesaj}</p>}
      </Kart>

      <Hata mesaj={r.hata} />
      {r.yukleniyor && !r.veri && <Yukleniyor />}
      {r.veri && r.veri.sirketler.length === 0 && (
        <Kart>
          <Bos>
            Tehlike sınıfı "çok tehlikeli" girilmiş işyeri yok. Teşvik analizi ekranında işyeri profilinden tehlike sınıfını girin.
          </Bos>
          <button onClick={() => git('tesvik?sekme=isyeri')}>İşyeri profillerine git</button>
        </Kart>
      )}
      {r.veri && toplamKazanc > 0 && (
        <div className="gostergeler">
          <div className="gosterge">
            <span className="gosterge-etiket">Uygun işyerlerinde tahmini yıllık kazanç</span>
            <strong className="gosterge-deger iyi">{tl(toplamKazanc)}</strong>
            <span className="gosterge-alt">{yil} PEK'i üzerinden, yaklaşık</span>
          </div>
        </div>
      )}
      {r.veri?.sirketler.map((s) => (
        <Kart
          key={s.sirketId}
          baslik={s.sirketUnvan}
          sag={
            <Rozet ton={tesvikDurumTonu(s.aylikSart)} title="Her ay çalışan şartı">
              Aylık şart: {tesvikDurumEtiketi[s.aylikSart]}
            </Rozet>
          }
        >
          <div className="tablo-kap">
            <table className="ay-tablosu">
              <thead>
                <tr>
                  <th>Çok tehlikeli işyerlerinde çalışan</th>
                  {aylar.map((a) => (
                    <th key={a} className="sag">
                      {a}
                    </th>
                  ))}
                </tr>
              </thead>
              <tbody>
                <tr>
                  <td className="kucuk soluk">{sayi(s.cokTehlikeliIsyeri)} işyeri</td>
                  {s.aylar.map((a) => (
                    <td
                      key={a.ay}
                      className={`sag ${a.sartSaglandi === false ? 'kotu-metin' : a.sartSaglandi === null ? 'soluk' : ''}`}
                      title={a.calisan === null ? 'Hizmet listesi yüklenmemiş' : undefined}
                    >
                      {a.calisan === null ? '?' : sayi(a.calisan)}
                    </td>
                  ))}
                </tr>
              </tbody>
            </table>
          </div>
          {s.tehlikesiBilinmeyenIsyeri > 0 && (
            <p className="kucuk uyari-metin">
              {sayi(s.tehlikesiBilinmeyenIsyeri)} işyerinin tehlike sınıfı girilmemiş; çok tehlikeli olanlar varsa sayıya katılmadı.
            </p>
          )}
          <div className="tablo-kap">
            <table>
              <thead>
                <tr>
                  <th>İşyeri</th>
                  <th>Durum</th>
                  <th>Gerekçe</th>
                  <th className="sag">Tahmini yıllık</th>
                  <th />
                </tr>
              </thead>
              <tbody>
                {s.isyerleri.map((i) => (
                  <tr key={i.isyeriId}>
                    <td>
                      <div className="kalin">{i.unvan}</div>
                      <div className="kucuk soluk">
                        {sicilKisa(i.sicilNo)}
                        {i.altIsveren ? ' · alt işveren' : ''}
                      </div>
                    </td>
                    <td>
                      <Rozet ton={tesvikDurumTonu(i.durum)}>{tesvikDurumEtiketi[i.durum]}</Rozet>
                    </td>
                    <td>
                      <ul className="gerekce-listesi kucuk">
                        {i.gerekceler.map((g) => (
                          <li key={g}>{g}</li>
                        ))}
                      </ul>
                    </td>
                    <td className="para">{i.durum === 'UygunDegil' ? '–' : tl(i.tahminiYillikKazanc)}</td>
                    <td>
                      {i.durum === 'Uygun' && i.kayitliBaslangic !== i.onerilenBaslangic && (
                        <button className="ikincil" onClick={() => baslangicKaydet(i)} title="Analizde kullanılmak üzere işyeri profiline yazar; SGK'ya bir şey göndermez.">
                          Başlangıcı kaydet ({tarih(i.onerilenBaslangic)})
                        </button>
                      )}
                      {i.kayitliBaslangic === i.onerilenBaslangic && <span className="kucuk iyi-metin">Kayıtlı</span>}
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </Kart>
      ))}
      {r.veri && (
        <ul className="kucuk soluk">
          {r.veri.notlar.map((n) => (
            <li key={n}>{n}</li>
          ))}
        </ul>
      )}
    </div>
  )
}

// ---- SGK borçları ----

type Borc = {
  id: string
  isyeriId: string
  isyeriUnvan: string
  sicilNo: string
  altIsveren: boolean
  anaIsverenAnahtari: string
  tur: string
  donem: number | null
  tutar: number
  vade: string
  yapilandirildi: boolean
  odemeTarihi: string | null
  durum: string
  aciklama: string | null
  kaynak: string
}
type BorcOzetSatiri = {
  anaIsverenAnahtari: string
  anaIsverenUnvan: string
  sirketUnvan: string
  isyeriSayisi: number
  altIsverenSayisi: number
  acikToplam: number
  vadesiGecen: number
  yapilandirilan: number
  altIsverenAcik: number
  acikKayit: number
}
type BorcOzeti = { acikToplam: number; vadesiGecen: number; yapilandirilan: number; altIsverenAcik: number; acikKayit: number; satirlar: BorcOzetSatiri[] }
type BorcIceAktarma = { kaydedildi: boolean; satirSayisi: number; hataliSatir: number; toplam: number; hatalar: { satirNo: number; mesaj: string }[] }

const borcTurleri: Record<string, string> = {
  Prim: 'Prim',
  IssizlikPrimi: 'İşsizlik primi',
  GecikmeCezasi: 'Gecikme cezası / zammı',
  IdariParaCezasi: 'İdari para cezası',
  Diger: 'Diğer',
}
const borcDurumlari: Record<string, [string, Ton]> = {
  Acik: ['Açık', 'bilgi'],
  VadesiGecti: ['Vadesi geçti', 'kotu'],
  Yapilandirildi: ['Yapılandırıldı', 'uyari'],
  Odendi: ['Ödendi', 'iyi'],
}

export function Borclar() {
  const [isyeriId, setIsyeriId] = useState('')
  const [sadeceAcik, setSadeceAcik] = useState(true)
  const [surum, setSurum] = useState(0)
  const [duzenle, setDuzenle] = useState<Borc | 'yeni'>()
  const [iceAktar, setIceAktar] = useState(false)
  const isyerleri = useVeri(tumIsyerleri, [])
  const ozet = useVeri(() => api.get<BorcOzeti>('/api/v1/tesvik/borclar/ozet'), [surum])
  const liste = useVeri(() => api.get<Borc[]>(`/api/v1/tesvik/borclar${sorguDizesi({ isyeriId, sadeceAcik })}`), [isyeriId, sadeceAcik, surum])
  const yenile = () => setSurum((s) => s + 1)
  const o = ozet.veri

  return (
    <div className="dikey">
      <p className="uyari-kutu bilgi kucuk">
        Borçlar elle veya Excel'den girilir. SGK'dan canlı borç sorgusu henüz YOK (İşveren Sistemi bağlantısı sizin bilgisayarınızda doğrulanmadı); tutarlar SGK
        kayıtlarıyla karşılaştırılmalıdır. Alt işverenler (taşeronlar) ana işverene sicil numarasının ilk 23 hanesiyle bağlanır.
      </p>
      {o && (
        <div className="gostergeler">
          <div className="gosterge">
            <span className="gosterge-etiket">Açık borç</span>
            <strong className="gosterge-deger">{tl(o.acikToplam)}</strong>
            <span className="gosterge-alt">{sayi(o.acikKayit)} kayıt</span>
          </div>
          <div className="gosterge">
            <span className="gosterge-etiket">Vadesi geçen</span>
            <strong className={`gosterge-deger ${o.vadesiGecen > 0 ? 'kotu' : 'iyi'}`}>{tl(o.vadesiGecen)}</strong>
            <span className="gosterge-alt">Teşvikleri durdurabilir</span>
          </div>
          <div className="gosterge">
            <span className="gosterge-etiket">Yapılandırılmış</span>
            <strong className="gosterge-deger">{tl(o.yapilandirilan)}</strong>
          </div>
          <div className="gosterge">
            <span className="gosterge-etiket">Alt işverenlerin açık borcu</span>
            <strong className={`gosterge-deger ${o.altIsverenAcik > 0 ? 'uyari' : ''}`}>{tl(o.altIsverenAcik)}</strong>
          </div>
        </div>
      )}

      <Kart baslik="Ana işveren ve alt işverenler">
        <Hata mesaj={ozet.hata} />
        {o && o.satirlar.length === 0 && <Bos>Açık borç kaydı yok.</Bos>}
        {o && o.satirlar.length > 0 && (
          <div className="tablo-kap">
            <table>
              <thead>
                <tr>
                  <th>Ana işveren</th>
                  <th className="sag">İşyeri / alt işveren</th>
                  <th className="sag">Açık</th>
                  <th className="sag">Vadesi geçen</th>
                  <th className="sag">Yapılandırılmış</th>
                  <th className="sag">Alt işverenlerde</th>
                </tr>
              </thead>
              <tbody>
                {o.satirlar.map((s) => (
                  <tr key={s.anaIsverenAnahtari}>
                    <td>
                      <div className="kalin">{s.anaIsverenUnvan}</div>
                      <div className="kucuk soluk">{s.sirketUnvan}</div>
                    </td>
                    <td className="sag">
                      {sayi(s.isyeriSayisi)} / {sayi(s.altIsverenSayisi)}
                    </td>
                    <td className="para">{tl(s.acikToplam)}</td>
                    <td className={`para ${s.vadesiGecen > 0 ? 'kotu-metin' : ''}`}>{tl(s.vadesiGecen)}</td>
                    <td className="para">{tl(s.yapilandirilan)}</td>
                    <td className="para">{tl(s.altIsverenAcik)}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </Kart>

      <Kart
        baslik="Borç kayıtları"
        sag={
          <div className="yatay">
            <button className="ikincil" onClick={() => setIceAktar(true)}>
              Excel'den yükle
            </button>
            <button onClick={() => setDuzenle('yeni')}>Borç ekle</button>
          </div>
        }
      >
        <div className="yatay">
          <IsyeriSec isyerleri={isyerleri.veri} deger={isyeriId} degistir={setIsyeriId} hepsi />
          <label className="satir">
            <input type="checkbox" checked={sadeceAcik} onChange={(e) => setSadeceAcik(e.target.checked)} /> Yalnız ödenmemişler
          </label>
        </div>
        <Hata mesaj={liste.hata} />
        {liste.veri && liste.veri.length === 0 && <Bos>Kayıt yok.</Bos>}
        {liste.veri && liste.veri.length > 0 && (
          <div className="tablo-kap">
            <table>
              <thead>
                <tr>
                  <th>İşyeri</th>
                  <th>Tür</th>
                  <th>Dönem</th>
                  <th>Vade</th>
                  <th className="sag">Tutar</th>
                  <th>Durum</th>
                  <th>Kaynak</th>
                </tr>
              </thead>
              <tbody>
                {liste.veri.map((b) => (
                  <tr key={b.id} className="tiklanir" onClick={() => setDuzenle(b)}>
                    <td>
                      <div>{b.isyeriUnvan}</div>
                      {b.altIsveren && <div className="kucuk soluk">alt işveren</div>}
                    </td>
                    <td>{borcTurleri[b.tur] ?? b.tur}</td>
                    <td>{b.donem ? donemMetni(String(b.donem)) : '–'}</td>
                    <td>{tarih(b.vade)}</td>
                    <td className="para">{tl(b.tutar)}</td>
                    <td>
                      <Rozet ton={borcDurumlari[b.durum]?.[1] ?? 'notr'}>{borcDurumlari[b.durum]?.[0] ?? b.durum}</Rozet>
                      {b.odemeTarihi && <div className="kucuk soluk">{tarih(b.odemeTarihi)}</div>}
                    </td>
                    <td className="kucuk soluk" title="SGK'dan doğrulanmadı">
                      {b.kaynak === 'EXCEL' ? 'Excel' : 'Elle'}
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </Kart>

      {duzenle && (
        <BorcPenceresi
          borc={duzenle === 'yeni' ? undefined : duzenle}
          isyerleri={isyerleri.veri}
          kapat={() => setDuzenle(undefined)}
          tamam={() => {
            setDuzenle(undefined)
            yenile()
          }}
        />
      )}
      {iceAktar && (
        <BorcIceAktar
          kapat={() => setIceAktar(false)}
          tamam={() => {
            setIceAktar(false)
            yenile()
          }}
        />
      )}
    </div>
  )
}

function BorcPenceresi({ borc, isyerleri, kapat, tamam }: { borc?: Borc; isyerleri?: IsyeriSecimi[]; kapat: () => void; tamam: () => void }) {
  const [f, setF] = useState({
    isyeriId: borc?.isyeriId ?? '',
    tur: borc?.tur ?? 'Prim',
    tutar: borc ? String(borc.tutar).replace('.', ',') : '',
    vade: borc?.vade ?? bugunIso(),
    donem: borc?.donem ? donemMetni(String(borc.donem)) : '',
    yapilandirildi: borc?.yapilandirildi ?? false,
    odemeTarihi: borc?.odemeTarihi ?? '',
    aciklama: borc?.aciklama ?? '',
  })
  const [hata, setHata] = useState<string>()
  const [bekle, setBekle] = useState(false)
  const set = (k: keyof typeof f, v: string | boolean) => setF((x) => ({ ...x, [k]: v }))

  async function kaydet() {
    setHata(undefined)
    const tutar = Number(f.tutar.replace(/\./g, '').replace(',', '.'))
    if (!f.isyeriId || !Number.isFinite(tutar) || tutar <= 0) {
      setHata('İşyeri ve sıfırdan büyük tutar girin.')
      return
    }
    if (f.donem && !/^\d{4}\/\d{2}$/.test(f.donem)) {
      setHata('Dönem YYYY/AA biçiminde olmalı.')
      return
    }
    const govde = {
      isyeriId: f.isyeriId,
      tur: f.tur,
      tutar,
      vade: f.vade,
      donem: f.donem ? Number(f.donem.replace('/', '')) : null,
      yapilandirildi: f.yapilandirildi,
      odemeTarihi: f.odemeTarihi || null,
      aciklama: f.aciklama || null,
    }
    setBekle(true)
    try {
      if (borc) await api.put(`/api/v1/tesvik/borclar/${borc.id}`, govde)
      else await api.post('/api/v1/tesvik/borclar', govde)
      tamam()
    } catch (e) {
      setHata(hataMetni(e))
    } finally {
      setBekle(false)
    }
  }

  async function sil() {
    if (!borc || !window.confirm('Bu borç kaydı silinsin mi?')) return
    try {
      await api.sil(`/api/v1/tesvik/borclar/${borc.id}`)
      tamam()
    } catch (e) {
      setHata(hataMetni(e))
    }
  }

  return (
    <Pencere baslik={borc ? 'Borç kaydı' : 'Yeni borç'} kapat={kapat}>
      <div className="izgara-form">
        <label>
          İşyeri
          {borc ? <input value={borc.isyeriUnvan} disabled /> : <IsyeriSec isyerleri={isyerleri} deger={f.isyeriId} degistir={(v) => set('isyeriId', v)} />}
        </label>
        <label>
          Tür
          <select value={f.tur} onChange={(e) => set('tur', e.target.value)}>
            {Object.entries(borcTurleri).map(([k, v]) => (
              <option key={k} value={k}>
                {v}
              </option>
            ))}
          </select>
        </label>
        <label>
          Tutar (₺)
          <input value={f.tutar} onChange={(e) => set('tutar', e.target.value)} placeholder="15.250,40" inputMode="decimal" />
        </label>
        <label>
          Vade
          <input type="date" value={f.vade} onChange={(e) => set('vade', e.target.value)} />
        </label>
        <label>
          Dönem (isteğe bağlı)
          <input value={f.donem} onChange={(e) => set('donem', e.target.value)} placeholder="2026/10" />
        </label>
        <label>
          Ödeme tarihi
          <input type="date" value={f.odemeTarihi} onChange={(e) => set('odemeTarihi', e.target.value)} />
        </label>
        <label className="satir">
          <input type="checkbox" checked={f.yapilandirildi} onChange={(e) => set('yapilandirildi', e.target.checked)} /> Yapılandırıldı / taksitle düzenli ödeniyor
        </label>
        <label>
          Açıklama
          <input value={f.aciklama} onChange={(e) => set('aciklama', e.target.value)} maxLength={500} />
        </label>
      </div>
      <Hata mesaj={hata} />
      <div className="yatay sag-hizala">
        {borc && (
          <button className="tehlike" onClick={sil}>
            Sil
          </button>
        )}
        <button className="ikincil" onClick={kapat}>
          Vazgeç
        </button>
        <button disabled={bekle} onClick={kaydet}>
          Kaydet
        </button>
      </div>
    </Pencere>
  )
}

function BorcIceAktar({ kapat, tamam }: { kapat: () => void; tamam: () => void }) {
  const [dosya, setDosya] = useState<File>()
  const [sonuc, setSonuc] = useState<BorcIceAktarma>()
  const [hata, setHata] = useState<string>()
  const [bekle, setBekle] = useState(false)

  async function gonder(kaydet: boolean) {
    if (!dosya) return
    setHata(undefined)
    setBekle(true)
    try {
      const f = new FormData()
      f.append('dosya', dosya)
      const s = await api.post<BorcIceAktarma>(`/api/v1/tesvik/borclar/ice-aktar?kaydet=${kaydet}`, f)
      setSonuc(s)
      if (s.kaydedildi) tamam()
    } catch (e) {
      setHata(hataMetni(e))
    } finally {
      setBekle(false)
    }
  }

  return (
    <Pencere baslik="Borçları Excel'den yükle" kapat={kapat} genis>
      <p className="kucuk">
        <a href="/api/v1/tesvik/borclar/sablon" download>
          Şablonu indirin
        </a>
        . Sütunlar: İşyeri Sicil No, Borç Türü (Prim, İşsizlik primi, Gecikme cezası, İdari para cezası, Diğer), Dönem, Tutar, Vade, Yapılandırıldı, Ödeme
        Tarihi, Açıklama. Önce önizlenir; hatalı satır varsa hiçbir kayıt yapılmaz.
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
          Önizle
        </button>
        {sonuc && !sonuc.kaydedildi && (
          <button disabled={sonuc.hataliSatir > 0 || sonuc.satirSayisi === 0 || bekle} onClick={() => gonder(true)}>
            {sayi(sonuc.satirSayisi)} satırı kaydet ({tl(sonuc.toplam)})
          </button>
        )}
      </div>
      <Hata mesaj={hata} />
      {sonuc && sonuc.hatalar.length > 0 && (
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
      )}
    </Pencere>
  )
}

// ---- İş kazaları ----

type IsKazasi = {
  id: string
  isyeriId: string
  isyeriUnvan: string
  sicilNo: string
  personelId: string | null
  personelAdi: string | null
  tcSonHaneler: string | null
  kazaZamani: string
  sonuc: string
  agir: boolean
  sonBildirimGunu: string
  bildirimTarihi: string | null
  bildirimNo: string | null
  durum: string
  kalanIsGunu: number | null
  aciklama: string | null
}
type PersonelSecimi = { id: string; adSoyad: string | null; tcSonHaneler: string }

const kazaSonuclari: Record<string, string> = {
  Yaralanma: 'Yaralanma (iş göremezlik yok)',
  GeciciIsGoremezlik: 'Geçici iş göremezlik',
  SurekliIsGoremezlik: 'Sürekli iş göremezlik',
  Olum: 'Ölüm',
}
const kazaDurumlari: Record<string, [string, Ton]> = {
  Bildirildi: ['Süresinde bildirildi', 'iyi'],
  GecBildirildi: ['Geç bildirildi', 'uyari'],
  Bekliyor: ['Bildirim bekliyor', 'bilgi'],
  SuresiGecti: ['Süresi geçti', 'kotu'],
}

export function IsKazalari({ parametreler }: { parametreler: URLSearchParams }) {
  const [isyeriId, setIsyeriId] = useState('')
  const [sadeceBekleyen, setSadeceBekleyen] = useState(parametreler.get('bekleyen') === '1')
  const [surum, setSurum] = useState(0)
  const [duzenle, setDuzenle] = useState<IsKazasi | 'yeni'>()
  const isyerleri = useVeri(tumIsyerleri, [])
  const liste = useVeri(() => api.get<IsKazasi[]>(`/api/v1/tesvik/is-kazalari${sorguDizesi({ isyeriId, sadeceBekleyen })}`), [isyeriId, sadeceBekleyen, surum])

  return (
    <div className="dikey">
      <p className="uyari-kutu bilgi kucuk">
        İş kazası işveren tarafından kazadan sonraki <b>3 iş günü</b> içinde SGK'ya bildirilmelidir (5510 s.K. m.13). Son gün hesabında cumartesi ve pazar
        atlanır; resmî tatiller düşülmez, bu yüzden son gün olduğundan erken görünebilir. DORUK SGK'ya bildirim göndermez: bildirimi SGK e-Bildirim'den yapıp
        tarihini ve numarasını buraya girin. Ölümlü ve sürekli iş göremezlikli kazalar Ek Madde 4 değerlendirmesinde kullanılır.
      </p>
      <Kart baslik="İş kazaları" sag={<button onClick={() => setDuzenle('yeni')}>Kaza kaydı ekle</button>}>
        <div className="yatay">
          <IsyeriSec isyerleri={isyerleri.veri} deger={isyeriId} degistir={setIsyeriId} hepsi />
          <label className="satir">
            <input type="checkbox" checked={sadeceBekleyen} onChange={(e) => setSadeceBekleyen(e.target.checked)} /> Yalnız bildirilmemişler
          </label>
        </div>
        <Hata mesaj={liste.hata} />
        {liste.yukleniyor && !liste.veri && <Yukleniyor />}
        {liste.veri && liste.veri.length === 0 && <Bos>Kayıt yok.</Bos>}
        {liste.veri && liste.veri.length > 0 && (
          <div className="tablo-kap">
            <table>
              <thead>
                <tr>
                  <th>Kaza zamanı</th>
                  <th>İşyeri</th>
                  <th>Kazazede</th>
                  <th>Sonuç</th>
                  <th>Son bildirim günü</th>
                  <th>Bildirim</th>
                </tr>
              </thead>
              <tbody>
                {liste.veri.map((k) => (
                  <tr key={k.id} className="tiklanir" onClick={() => setDuzenle(k)}>
                    <td>{zaman(k.kazaZamani)}</td>
                    <td>{k.isyeriUnvan}</td>
                    <td>{k.personelId ? `${k.personelAdi ?? 'Ad yok'} (…${k.tcSonHaneler})` : <span className="soluk">Seçilmedi</span>}</td>
                    <td>
                      {kazaSonuclari[k.sonuc] ?? k.sonuc}
                      {k.agir && (
                        <div>
                          <Rozet ton="kotu">Ağır kaza</Rozet>
                        </div>
                      )}
                    </td>
                    <td>{tarih(k.sonBildirimGunu)}</td>
                    <td>
                      <Rozet ton={kazaDurumlari[k.durum]?.[1] ?? 'notr'}>{kazaDurumlari[k.durum]?.[0] ?? k.durum}</Rozet>
                      <div className="kucuk soluk">
                        {k.bildirimTarihi ? `${tarih(k.bildirimTarihi)}${k.bildirimNo ? ` · ${k.bildirimNo}` : ''}` : k.kalanIsGunu !== null ? `${k.kalanIsGunu} iş günü kaldı` : ''}
                      </div>
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </Kart>
      {duzenle && (
        <KazaPenceresi
          kaza={duzenle === 'yeni' ? undefined : duzenle}
          isyerleri={isyerleri.veri}
          kapat={() => setDuzenle(undefined)}
          tamam={() => {
            setDuzenle(undefined)
            setSurum((s) => s + 1)
          }}
        />
      )}
    </div>
  )
}

/** "2026-12-16T09:30:00+03:00" → datetime-local değeri (yerel saat). */
function yerelZaman(iso: string) {
  const d = new Date(iso)
  const p = (n: number) => String(n).padStart(2, '0')
  return `${d.getFullYear()}-${p(d.getMonth() + 1)}-${p(d.getDate())}T${p(d.getHours())}:${p(d.getMinutes())}`
}

function KazaPenceresi({ kaza, isyerleri, kapat, tamam }: { kaza?: IsKazasi; isyerleri?: IsyeriSecimi[]; kapat: () => void; tamam: () => void }) {
  const [f, setF] = useState(() => ({
    isyeriId: kaza?.isyeriId ?? '',
    personelId: kaza?.personelId ?? '',
    kazaZamani: kaza ? yerelZaman(kaza.kazaZamani) : yerelZaman(new Date().toISOString()),
    sonuc: kaza?.sonuc ?? 'GeciciIsGoremezlik',
    bildirimTarihi: kaza?.bildirimTarihi ?? '',
    bildirimNo: kaza?.bildirimNo ?? '',
    aciklama: kaza?.aciklama ?? '',
  }))
  const [hata, setHata] = useState<string>()
  const [bekle, setBekle] = useState(false)
  const set = (k: keyof typeof f, v: string) => setF((x) => ({ ...x, [k]: v }))
  const personeller = useVeri(
    async () => (f.isyeriId ? api.get<PersonelSecimi[]>(`/api/v1/tesvik/is-kazalari/personeller?isyeriId=${f.isyeriId}`) : []),
    [f.isyeriId],
  )

  async function kaydet() {
    setHata(undefined)
    if (!f.isyeriId || !f.kazaZamani) {
      setHata('İşyeri ve kaza zamanını girin.')
      return
    }
    const govde = {
      isyeriId: f.isyeriId,
      personelId: f.personelId || null,
      kazaZamani: new Date(f.kazaZamani).toISOString(),
      sonuc: f.sonuc,
      bildirimTarihi: f.bildirimTarihi || null,
      bildirimNo: f.bildirimNo || null,
      aciklama: f.aciklama || null,
    }
    setBekle(true)
    try {
      if (kaza) await api.put(`/api/v1/tesvik/is-kazalari/${kaza.id}`, govde)
      else await api.post('/api/v1/tesvik/is-kazalari', govde)
      tamam()
    } catch (e) {
      setHata(hataMetni(e))
    } finally {
      setBekle(false)
    }
  }

  async function sil() {
    if (!kaza || !window.confirm('Bu iş kazası kaydı silinsin mi?')) return
    try {
      await api.sil(`/api/v1/tesvik/is-kazalari/${kaza.id}`)
      tamam()
    } catch (e) {
      setHata(hataMetni(e))
    }
  }

  return (
    <Pencere baslik={kaza ? 'İş kazası' : 'Yeni iş kazası'} kapat={kapat}>
      <div className="izgara-form">
        <label>
          İşyeri
          {kaza ? (
            <input value={kaza.isyeriUnvan} disabled />
          ) : (
            <IsyeriSec
              isyerleri={isyerleri}
              deger={f.isyeriId}
              degistir={(v) => setF((x) => ({ ...x, isyeriId: v, personelId: '' }))}
            />
          )}
        </label>
        <label>
          Kazazede
          <select value={f.personelId} onChange={(e) => set('personelId', e.target.value)} disabled={!f.isyeriId}>
            <option value="">{personeller.veri?.length === 0 && f.isyeriId ? 'Bu işyerinde yüklenmiş personel yok' : 'Seçilmedi'}</option>
            {personeller.veri?.map((p) => (
              <option key={p.id} value={p.id}>
                {p.adSoyad ?? 'Ad yok'} (…{p.tcSonHaneler})
              </option>
            ))}
          </select>
        </label>
        <label>
          Kaza zamanı
          <input type="datetime-local" value={f.kazaZamani} onChange={(e) => set('kazaZamani', e.target.value)} />
        </label>
        <label>
          Sonuç
          <select value={f.sonuc} onChange={(e) => set('sonuc', e.target.value)}>
            {Object.entries(kazaSonuclari).map(([k, v]) => (
              <option key={k} value={k}>
                {v}
              </option>
            ))}
          </select>
        </label>
        <label>
          SGK'ya bildirim tarihi
          <input type="date" value={f.bildirimTarihi} onChange={(e) => set('bildirimTarihi', e.target.value)} />
        </label>
        <label>
          Bildirim numarası
          <input value={f.bildirimNo} onChange={(e) => set('bildirimNo', e.target.value)} maxLength={50} />
        </label>
        <label>
          Açıklama
          <input value={f.aciklama} onChange={(e) => set('aciklama', e.target.value)} maxLength={1000} placeholder="Kişisel sağlık bilgisi yazmayın" />
        </label>
      </div>
      <Hata mesaj={hata} />
      <div className="yatay sag-hizala">
        {kaza && (
          <button className="tehlike" onClick={sil}>
            Sil
          </button>
        )}
        <button className="ikincil" onClick={kapat}>
          Vazgeç
        </button>
        <button disabled={bekle} onClick={kaydet}>
          Kaydet
        </button>
      </div>
    </Pencere>
  )
}

// ---- Panel kartı ----

type UyumOzeti = { borcAcik: number; borcVadesiGecen: number; borcAltIsveren: number; borcKayit: number; kazaGeciken: number; kazaBekleyen: number; ek4Aktif: number }

export function UyumKarti() {
  const { veri: u, hata } = useVeri(() => api.get<UyumOzeti>('/api/v1/tesvik/uyum-ozeti'), [])
  return (
    <Kart baslik="Borç, iş kazası ve Ek Madde 4">
      <Hata mesaj={hata} />
      {u && (
        <div className="gostergeler">
          <button className="gosterge tiklanir" onClick={() => git('borclar')}>
            <span className="gosterge-etiket">Açık SGK borcu</span>
            <strong className="gosterge-deger">{tl(u.borcAcik)}</strong>
            <span className="gosterge-alt">Alt işverenlerde {tl(u.borcAltIsveren)}</span>
          </button>
          <button className="gosterge tiklanir" onClick={() => git('borclar')}>
            <span className="gosterge-etiket">Vadesi geçen borç</span>
            <strong className={`gosterge-deger ${u.borcVadesiGecen > 0 ? 'kotu' : 'iyi'}`}>{tl(u.borcVadesiGecen)}</strong>
            <span className="gosterge-alt">Teşvikleri durdurabilir</span>
          </button>
          <button className="gosterge tiklanir" onClick={() => git('is-kazalari?bekleyen=1')}>
            <span className="gosterge-etiket">Bildirilmemiş iş kazası</span>
            <strong className={`gosterge-deger ${u.kazaGeciken > 0 ? 'kotu' : u.kazaBekleyen > 0 ? 'uyari' : ''}`}>{sayi(u.kazaGeciken + u.kazaBekleyen)}</strong>
            <span className="gosterge-alt">
              {sayi(u.kazaGeciken)} süresi geçmiş · {sayi(u.kazaBekleyen)} süresi içinde
            </span>
          </button>
          <button className="gosterge tiklanir" onClick={() => git('ek4')}>
            <span className="gosterge-etiket">Ek Madde 4 dönemindeki işyeri</span>
            <strong className="gosterge-deger">{sayi(u.ek4Aktif)}</strong>
            <span className="gosterge-alt">Yıllık değerlendirme</span>
          </button>
        </div>
      )}
      <p className="kucuk soluk" style={{ marginTop: '0.75rem' }}>
        Borçlar elle / Excel ile girilir, SGK'dan doğrulanmadı.
      </p>
    </Kart>
  )
}
