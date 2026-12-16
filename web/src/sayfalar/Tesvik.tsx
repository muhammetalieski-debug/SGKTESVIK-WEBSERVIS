import { useState, type FormEvent } from 'react'
import {
  api,
  sorguDizesi,
  type IsyeriProfili,
  type PersonelBilgisi,
  type TesvikAnalizOzeti,
  type TesvikIsyeriOzeti,
  type TesvikRaporSatiri,
  type TesvikRaporSayfasi,
  type TesvikSecenegi,
} from '../api'
import { donemMetni, gecenDonem, sayi, tarih, tesvikDurumEtiketi, tesvikDurumTonu, tl, zaman } from '../bicim'
import { Bos, Hata, Kart, Pencere, Rozet, Sayfalama, UcDurum, Yukleniyor } from '../ortak'
import { hataMetni, useVeri } from '../veri'
import { git } from '../yonlendirme'

const BOYUT = 100

type Filtre = { durum: string; sadeceKazanc: boolean; isyeriId: string }

const filtreler: { ad: string; f: Partial<Filtre> }[] = [
  { ad: 'Tümü', f: { durum: '', sadeceKazanc: false } },
  { ad: 'İlave kazançlı', f: { durum: 'Uygun', sadeceKazanc: true } },
  { ad: 'Kontrol bekliyor', f: { durum: 'KontrolBekliyor', sadeceKazanc: false } },
  { ad: 'Uygun değil', f: { durum: 'UygunDegil', sadeceKazanc: false } },
]

export default function Tesvik({ parametreler }: { parametreler: URLSearchParams }) {
  const [sekme, setSekme] = useState<'personel' | 'isyeri'>(parametreler.get('sekme') === 'isyeri' ? 'isyeri' : 'personel')
  const [filtre, setFiltre] = useState<Filtre>({
    durum: parametreler.get('durum') ?? '',
    sadeceKazanc: parametreler.get('kazanc') === '1',
    isyeriId: parametreler.get('isyeriId') ?? '',
  })
  const [sayfa, setSayfa] = useState(1)
  const [analizSurum, setAnalizSurum] = useState(0)

  const son = useVeri(async () => (await api.get<TesvikAnalizOzeti | undefined>('/api/v1/tesvik/analizler/son')) ?? null, [analizSurum])
  const isyerleri = useVeri(() => api.get<TesvikIsyeriOzeti[]>('/api/v1/tesvik/analizler/isyerleri'), [analizSurum])
  const rapor = useVeri(
    () =>
      api.get<TesvikRaporSayfasi>(
        `/api/v1/tesvik/rapor${sorguDizesi({ durum: filtre.durum, sadeceKazanc: filtre.sadeceKazanc || undefined, isyeriId: filtre.isyeriId, sayfa, boyut: BOYUT })}`,
      ),
    [filtre, sayfa, analizSurum],
  )
  const [secili, setSecili] = useState<TesvikRaporSatiri>()
  const [profilIsyeri, setProfilIsyeri] = useState<TesvikIsyeriOzeti>()

  const analiz = son.veri
  const csvAdresi = `/api/v1/tesvik/rapor.csv${sorguDizesi({ durum: filtre.durum, sadeceKazanc: filtre.sadeceKazanc || undefined, isyeriId: filtre.isyeriId })}`

  function filtrele(f: Partial<Filtre>) {
    setFiltre((o) => ({ ...o, ...f }))
    setSayfa(1)
  }

  return (
    <div className="dikey">
      <AnalizKarti analiz={analiz} yukleniyor={son.yukleniyor} hata={son.hata} tamam={() => setAnalizSurum((s) => s + 1)} />

      {analiz && (
        <>
          <div className="arac-cubugu">
            <div className="sekmeler">
              <button className={sekme === 'personel' ? 'sekme secili' : 'sekme'} onClick={() => setSekme('personel')}>
                Personel bazında rapor
              </button>
              <button className={sekme === 'isyeri' ? 'sekme secili' : 'sekme'} onClick={() => setSekme('isyeri')}>
                İşyeri bazında ({sayi(isyerleri.veri?.length ?? 0)})
              </button>
            </div>
          </div>

          {sekme === 'personel' && (
            <Kart
              baslik="En avantajlı teşvik raporu"
              sag={
                <a className="dugme ikincil" href={csvAdresi} download>
                  Excel (CSV) indir
                </a>
              }
            >
              <div className="arac-cubugu">
                <div className="sekmeler">
                  {filtreler.map((x) => (
                    <button
                      key={x.ad}
                      className={filtre.durum === x.f.durum && filtre.sadeceKazanc === x.f.sadeceKazanc ? 'sekme secili' : 'sekme'}
                      onClick={() => filtrele(x.f)}
                    >
                      {x.ad}
                    </button>
                  ))}
                </div>
                <label className="yatay kucuk">
                  İşyeri
                  <select value={filtre.isyeriId} onChange={(e) => filtrele({ isyeriId: e.target.value })}>
                    <option value="">Tüm işyerleri</option>
                    {isyerleri.veri?.map((i) => (
                      <option key={i.isyeriId} value={i.isyeriId}>
                        {i.unvan}
                      </option>
                    ))}
                  </select>
                </label>
              </div>
              <Hata mesaj={rapor.hata} />
              {rapor.yukleniyor && !rapor.veri ? (
                <Yukleniyor />
              ) : rapor.veri && rapor.veri.satirlar.length === 0 ? (
                <Bos>Bu filtreye uyan personel yok.</Bos>
              ) : (
                rapor.veri && (
                  <>
                    <RaporTablosu satirlar={rapor.veri.satirlar} sec={setSecili} />
                    <Sayfalama sayfa={sayfa} boyut={BOYUT} toplam={rapor.veri.toplam} degistir={setSayfa} />
                  </>
                )
              )}
            </Kart>
          )}

          {sekme === 'isyeri' && (
            <Kart baslik="İşyeri bazında teşvik özeti">
              <Hata mesaj={isyerleri.hata} />
              {isyerleri.veri && <IsyeriTablosu satirlar={isyerleri.veri} duzenle={setProfilIsyeri} raporaGit={(id) => { filtrele({ isyeriId: id }); setSekme('personel') }} />}
            </Kart>
          )}
        </>
      )}

      <p className="kucuk soluk">
        Sonuçlar sisteme yüklediğiniz APHB / hizmet listesi verisinden hesaplanır; SGK'ya bağlanılmaz, bildirim yapılmaz. Belgelerin süresinde
        verildiği ve primlerin süresinde ödendiği varsayılır (SGK'dan sorgulanamıyor).
      </p>

      {secili && <PersonelPenceresi satir={secili} kapat={() => setSecili(undefined)} />}
      {profilIsyeri && <ProfilPenceresi isyeri={profilIsyeri} kapat={() => setProfilIsyeri(undefined)} />}
    </div>
  )
}

function AnalizKarti({ analiz, yukleniyor, hata, tamam }: { analiz: TesvikAnalizOzeti | null | undefined; yukleniyor: boolean; hata?: string; tamam: () => void }) {
  const [donem, setDonem] = useState(analiz ? donemMetni(analiz.donem) : gecenDonem())
  const [bekle, setBekle] = useState(false)
  const [calismaHatasi, setCalismaHatasi] = useState<string>()

  async function calistir(e: FormEvent) {
    e.preventDefault()
    setBekle(true)
    setCalismaHatasi(undefined)
    try {
      await api.post('/api/v1/tesvik/analizler', { donem })
      tamam()
    } catch (x) {
      setCalismaHatasi(hataMetni(x))
    } finally {
      setBekle(false)
    }
  }

  return (
    <Kart
      baslik="Teşvik analizi"
      sag={
        <button className="ikincil" onClick={() => git('aphb')}>
          APHB / hizmet listesi yükle
        </button>
      }
    >
      <form className="yatay" onSubmit={calistir}>
        <label className="yatay">
          Dönem
          <input value={donem} onChange={(e) => setDonem(e.target.value)} placeholder="2026/11" pattern="\d{4}/\d{2}" required style={{ width: '7rem' }} />
        </label>
        <button type="submit" disabled={bekle}>
          {bekle ? 'Hesaplanıyor…' : 'Analizi çalıştır'}
        </button>
        <span className="kucuk soluk">Seçilen dönemin APHB verisi yüklenmiş olmalı; ortalama için önceki 6 ay da gerekir.</span>
      </form>
      <Hata mesaj={hata ?? calismaHatasi} />
      {yukleniyor && analiz === undefined ? (
        <Yukleniyor />
      ) : !analiz ? (
        <Bos>Henüz analiz yapılmadı. Önce APHB / hizmet listesi dosyasını yükleyin, sonra dönemi seçip analizi çalıştırın.</Bos>
      ) : (
        <>
          <p className="kucuk soluk">
            Son analiz: {donemMetni(analiz.donem)} dönemi · {zaman(analiz.zaman)} · {sayi(analiz.isyeriSayisi)} işyeri · {sayi(analiz.personelSayisi)} personel
          </p>
          <div className="gostergeler">
            <div className="gosterge">
              <span className="gosterge-etiket">Mevcut teşvik (aylık)</span>
              <strong className="gosterge-deger">{tl(analiz.mevcutToplam)}</strong>
              <span className="gosterge-alt">{sayi(analiz.tesvikliPersonel)} personel</span>
            </div>
            <div className="gosterge">
              <span className="gosterge-etiket">Kaçırılan teşvik</span>
              <strong className={`gosterge-deger ${analiz.kacirilanToplam > 0 ? 'iyi' : ''}`}>{tl(analiz.kacirilanToplam)}</strong>
              <span className="gosterge-alt">{sayi(analiz.uygunSayisi)} personelde daha avantajlı kanun</span>
            </div>
            <div className="gosterge">
              <span className="gosterge-etiket">Kontrol bekleyen</span>
              <strong className={`gosterge-deger ${analiz.kontrolBekleyen > 0 ? 'uyari' : ''}`}>{sayi(analiz.kontrolBekleyen)}</strong>
              <span className="gosterge-alt">Bilgi tamamlanırsa olası {tl(analiz.bekleyenPotansiyel)}</span>
            </div>
            <div className="gosterge">
              <span className="gosterge-etiket">İşyeri destekleri</span>
              <strong className="gosterge-deger">{tl(analiz.isyeriDestekToplami)}</strong>
              <span className="gosterge-alt">Asgari ücret desteği, 4447 Ek 4</span>
            </div>
          </div>
        </>
      )}
    </Kart>
  )
}

function RaporTablosu({ satirlar, sec }: { satirlar: TesvikRaporSatiri[]; sec: (s: TesvikRaporSatiri) => void }) {
  return (
    <div className="tablo-kap">
      <table>
        <thead>
          <tr>
            <th>TCKN</th>
            <th>Ad soyad</th>
            <th>İşyeri</th>
            <th>İşe giriş</th>
            <th className="sag">Gün</th>
            <th className="sag">PEK</th>
            <th>Mevcut</th>
            <th>Önerilen</th>
            <th className="sag">İlave kazanç</th>
            <th>Durum</th>
            <th className="sag">Kalan ay</th>
          </tr>
        </thead>
        <tbody>
          {satirlar.map((s) => (
            <tr key={s.id} className="tiklanir" onClick={() => sec(s)} title="Hesap ayrıntısı ve personel bilgileri">
              <td className="mono kucuk">{s.tcKimlikNo ?? '–'}</td>
              <td>{s.adSoyad ?? '–'}</td>
              <td>
                {s.isyeriUnvan}
                <div className="soluk kucuk mono">{s.sicilNo}</div>
              </td>
              <td>{tarih(s.iseGiris)}</td>
              <td className="sag">{s.primGunu}</td>
              <td className="sag para">{tl(s.pek)}</td>
              <td>
                {s.mevcutKanun ?? '–'}
                <div className="soluk kucuk">{tl(s.mevcutTutar)}</div>
              </td>
              <td>
                {s.onerilenKanun ?? '–'}
                <div className="soluk kucuk">{tl(s.onerilenTutar)}</div>
              </td>
              <td className={`sag para ${s.ilaveKazanc > 0 ? 'kalin' : ''}`}>{tl(s.ilaveKazanc)}</td>
              <td>
                <Rozet ton={tesvikDurumTonu(s.durum)} title={s.gerekce}>
                  {tesvikDurumEtiketi[s.durum] ?? s.durum}
                </Rozet>
                <div className="soluk kucuk">{s.gerekce}</div>
              </td>
              <td className="sag">{s.kalanSureAy ?? '–'}</td>
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  )
}

function IsyeriTablosu({ satirlar, duzenle, raporaGit }: { satirlar: TesvikIsyeriOzeti[]; duzenle: (i: TesvikIsyeriOzeti) => void; raporaGit: (id: string) => void }) {
  if (satirlar.length === 0) return <Bos>Analizde işyeri yok.</Bos>
  return (
    <div className="tablo-kap">
      <table>
        <thead>
          <tr>
            <th>İşyeri</th>
            <th className="sag">Personel</th>
            <th className="sag">6 aylık ort.</th>
            <th className="sag">İlave kontenjan</th>
            <th className="sag">Mevcut</th>
            <th className="sag">Kaçırılan</th>
            <th>İşyeri destekleri</th>
            <th />
          </tr>
        </thead>
        <tbody>
          {satirlar.map((i) => (
            <tr key={i.isyeriId}>
              <td>
                {i.unvan}
                <div className="soluk kucuk mono">{i.sicilNo}</div>
              </td>
              <td className="sag">{sayi(i.personelSayisi)}</td>
              <td className="sag">{i.altiAylikOrtalama === null ? <Rozet ton="uyari">Veri eksik</Rozet> : sayi(i.altiAylikOrtalama)}</td>
              <td className="sag">{sayi(i.ilaveKontenjan)}</td>
              <td className="sag para">{tl(i.mevcutToplam)}</td>
              <td className={`sag para ${i.kacirilanToplam > 0 ? 'kalin' : ''}`}>{tl(i.kacirilanToplam)}</td>
              <td>
                {i.destekler.length === 0
                  ? '–'
                  : i.destekler.map((d) => (
                      <div key={d.kod} title={d.gerekceler.join('\n')}>
                        <Rozet ton={tesvikDurumTonu(d.durum)}>{d.ad}</Rozet> <span className="kucuk">{d.durum === 'Uygun' ? tl(d.tutar) : tesvikDurumEtiketi[d.durum]}</span>
                      </div>
                    ))}
              </td>
              <td className="sag">
                <div className="yatay sag-hizala">
                  <button className="ikincil kucuk-dugme" onClick={() => raporaGit(i.isyeriId)}>
                    Personeller
                  </button>
                  <button className="ikincil kucuk-dugme" onClick={() => duzenle(i)}>
                    Teşvik bilgileri
                  </button>
                </div>
              </td>
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  )
}

function PersonelPenceresi({ satir, kapat }: { satir: TesvikRaporSatiri; kapat: () => void }) {
  const secenekler = useVeri(() => api.get<TesvikSecenegi[]>(`/api/v1/tesvik/satirlar/${satir.id}/secenekler`), [satir.id])
  const bilgi = useVeri(() => api.get<PersonelBilgisi>(`/api/v1/tesvik/personeller/${satir.personelId}`), [satir.personelId])

  return (
    <Pencere baslik={`${satir.adSoyad ?? 'Personel'} · ${satir.isyeriUnvan}`} kapat={kapat} genis>
      <p className="kucuk">
        Önerilen: <b>{satir.onerilenKanun ?? '–'}</b> ({tl(satir.onerilenTutar)}) · Mevcut: {satir.mevcutKanun ?? '–'} ({tl(satir.mevcutTutar)}) · İlave kazanç{' '}
        <b>{tl(satir.ilaveKazanc)}</b>
      </p>
      <h3>Bütün teşvik seçenekleri</h3>
      <Hata mesaj={secenekler.hata} />
      {secenekler.veri && (
        <ul className="secenek-listesi">
          {[...secenekler.veri]
            .sort((a, b) => sira(a.durum) - sira(b.durum) || b.tutar - a.tutar)
            .map((s) => (
              <li key={s.kod}>
                <div className="yatay">
                  <b>{s.kod}</b> {s.ad}
                  <Rozet ton={tesvikDurumTonu(s.durum)}>{tesvikDurumEtiketi[s.durum] ?? s.durum}</Rozet>
                  <span className="kalin">{tl(s.tutar)}</span>
                  {s.kalanSureAy !== null && <span className="kucuk soluk">kalan {s.kalanSureAy} ay</span>}
                </div>
                {s.formul && <div className="formul">{s.formul}</div>}
                {s.gerekceler.length > 0 && (
                  <ul className="kucuk">
                    {s.gerekceler.map((g) => (
                      <li key={g}>{g}</li>
                    ))}
                  </ul>
                )}
              </li>
            ))}
        </ul>
      )}
      <h3>Personelin teşvik bilgileri</h3>
      <Hata mesaj={bilgi.hata} />
      {bilgi.veri && <PersonelFormu bilgi={bilgi.veri} />}
    </Pencere>
  )
}

const sira = (d: string) => ['Uygun', 'KontrolBekliyor', 'Degerlendirilmedi', 'UygunDegil'].indexOf(d)

function PersonelFormu({ bilgi }: { bilgi: PersonelBilgisi }) {
  const [d, setD] = useState(bilgi)
  const [bekle, setBekle] = useState(false)
  const [mesaj, setMesaj] = useState<string>()
  const [hata, setHata] = useState<string>()

  async function kaydet(e: FormEvent) {
    e.preventDefault()
    setBekle(true)
    setHata(undefined)
    setMesaj(undefined)
    try {
      const { id, isyeriId: _i, tcSonHaneler: _t, ...govde } = d
      await api.put(`/api/v1/tesvik/personeller/${id}`, govde)
      setMesaj('Kaydedildi. Sonucun güncellenmesi için analizi yeniden çalıştırın.')
    } catch (x) {
      setHata(hataMetni(x))
    } finally {
      setBekle(false)
    }
  }

  const bos = (v: string) => (v === '' ? null : v)
  return (
    <form className="dikey" onSubmit={kaydet}>
      <div className="izgara-form">
        <label>
          Doğum tarihi
          <input type="date" value={d.dogumTarihi ?? ''} onChange={(e) => setD({ ...d, dogumTarihi: bos(e.target.value) })} />
        </label>
        <label>
          Cinsiyet
          <select value={d.cinsiyet ?? ''} onChange={(e) => setD({ ...d, cinsiyet: bos(e.target.value) })}>
            <option value="">Bilinmiyor</option>
            <option value="K">Kadın</option>
            <option value="E">Erkek</option>
          </select>
        </label>
        <label>
          İşe giriş
          <input type="date" value={d.iseGiris ?? ''} onChange={(e) => setD({ ...d, iseGiris: bos(e.target.value) })} />
        </label>
        <label>
          İşten çıkış
          <input type="date" value={d.istenCikis ?? ''} onChange={(e) => setD({ ...d, istenCikis: bos(e.target.value) })} />
        </label>
        <label>
          Mesleki belge
          <select value={d.meslekiBelge ?? ''} onChange={(e) => setD({ ...d, meslekiBelge: bos(e.target.value) })}>
            <option value="">Bilinmiyor</option>
            <option value="Yok">Yok</option>
            <option value="Myb">Mesleki yeterlilik belgesi</option>
            <option value="MeslekiEgitim">Mesleki / teknik eğitim</option>
          </select>
        </label>
        <UcDurum etiket="İŞKUR kayıtlı" deger={d.iskurKayitli} degistir={(v) => setD({ ...d, iskurKayitli: v })} />
        <UcDurum etiket="Önceki 6 ay işsiz" deger={d.oncekiAltiAyIssiz} degistir={(v) => setD({ ...d, oncekiAltiAyIssiz: v })} aciklama="06111: işe girişten önceki 6 ay prim bildirimi yok" />
        <UcDurum etiket="Engelli" deger={d.engelli} degistir={(v) => setD({ ...d, engelli: v })} />
        <UcDurum etiket="Sosyal yardım hanesi" deger={d.sosyalYardimHanesi} degistir={(v) => setD({ ...d, sosyalYardimHanesi: v })} />
        <UcDurum etiket="2828 kapsamı" deger={d.kapsam2828} degistir={(v) => setD({ ...d, kapsam2828: v })} aciklama="Sosyal Hizmetler Kanunu kapsamında korunan kişi" />
        <UcDurum etiket="Ar-Ge personeli" deger={d.argePersoneli} degistir={(v) => setD({ ...d, argePersoneli: v })} />
      </div>
      <Hata mesaj={hata} />
      {mesaj && <p className="uyari-kutu iyi">{mesaj}</p>}
      <div className="yatay sag-hizala">
        <span className="kucuk soluk">TC son haneler …{bilgi.tcSonHaneler}</span>
        <button type="submit" disabled={bekle}>
          Kaydet
        </button>
      </div>
    </form>
  )
}

function ProfilPenceresi({ isyeri, kapat }: { isyeri: TesvikIsyeriOzeti; kapat: () => void }) {
  const profil = useVeri(() => api.get<IsyeriProfili>(`/api/v1/tesvik/isyerleri/${isyeri.isyeriId}/profil`), [isyeri.isyeriId])
  return (
    <Pencere baslik={`Teşvik bilgileri · ${isyeri.unvan}`} kapat={kapat} genis>
      <p className="kucuk soluk">
        Bu bilgiler SGK'dan otomatik alınamıyor; boş bırakılan bilgi "bilinmiyor" sayılır ve ilgili teşvik "kontrol bekliyor" olarak gösterilir.
      </p>
      <Hata mesaj={profil.hata} />
      {profil.yukleniyor && !profil.veri ? <Yukleniyor /> : profil.veri && <ProfilFormu profil={profil.veri} />}
    </Pencere>
  )
}

function ProfilFormu({ profil }: { profil: IsyeriProfili }) {
  const [d, setD] = useState(profil)
  const [bekle, setBekle] = useState(false)
  const [mesaj, setMesaj] = useState<string>()
  const [hata, setHata] = useState<string>()

  async function kaydet(e: FormEvent) {
    e.preventDefault()
    setBekle(true)
    setHata(undefined)
    setMesaj(undefined)
    try {
      const { isyeriId, altIsveren: _a, guncellemeZamani: _g, ...govde } = d
      setD(await api.put<IsyeriProfili>(`/api/v1/tesvik/isyerleri/${isyeriId}/profil`, govde))
      setMesaj('Kaydedildi. Sonucun güncellenmesi için analizi yeniden çalıştırın.')
    } catch (x) {
      setHata(hataMetni(x))
    } finally {
      setBekle(false)
    }
  }

  const bos = (v: string) => (v === '' ? null : v)
  return (
    <form className="dikey" onSubmit={kaydet}>
      <div className="izgara-form">
        <UcDurum etiket="İmalat sektörü" deger={d.imalatSektoru} degistir={(v) => setD({ ...d, imalatSektoru: v })} aciklama="05510: imalat sektöründe 5 puan" />
        <UcDurum etiket="Kamu işyeri" deger={d.kamu} degistir={(v) => setD({ ...d, kamu: v })} />
        <UcDurum etiket="Kamu ihalesi işi" deger={d.ihaleIsi} degistir={(v) => setD({ ...d, ihaleIsi: v })} />
        <label>
          SGK borç durumu
          <select value={d.borcDurumu} onChange={(e) => setD({ ...d, borcDurumu: e.target.value })}>
            <option value="Bilinmiyor">Bilinmiyor</option>
            <option value="Yok">Borç yok</option>
            <option value="YapilandirilmisDuzenli">Yapılandırılmış, düzenli ödeniyor</option>
            <option value="AsgariUcretAltinda">Borç brüt asgari ücreti aşmıyor</option>
            <option value="Var">Vadesi geçmiş borç var</option>
          </select>
        </label>
        <UcDurum etiket="Kayıt dışı tespiti (son 1 yıl)" deger={d.kayitDisiTespit} degistir={(v) => setD({ ...d, kayitDisiTespit: v })} />
        <label>
          Tehlike sınıfı
          <select value={d.tehlikeSinifi ?? ''} onChange={(e) => setD({ ...d, tehlikeSinifi: bos(e.target.value) })}>
            <option value="">Bilinmiyor</option>
            <option value="AzTehlikeli">Az tehlikeli</option>
            <option value="Tehlikeli">Tehlikeli</option>
            <option value="CokTehlikeli">Çok tehlikeli</option>
          </select>
        </label>
        <label>
          Kısa vade oranı (%)
          <input
            type="number"
            step="0.25"
            min="0"
            max="10"
            value={d.kisaVadeOrani === null ? '' : +(d.kisaVadeOrani * 100).toFixed(2)}
            onChange={(e) => setD({ ...d, kisaVadeOrani: e.target.value === '' ? null : Number(e.target.value) / 100 })}
          />
        </label>
        <label>
          İlk tescil tarihi
          <input type="date" value={d.ilkTescilTarihi ?? ''} onChange={(e) => setD({ ...d, ilkTescilTarihi: bos(e.target.value) })} />
        </label>
        <UcDurum etiket="Toplu iş sözleşmesi" deger={d.topluIsSozlesmesi} degistir={(v) => setD({ ...d, topluIsSozlesmesi: v })} aciklama="Asgari ücret desteği eşiği" />
        <UcDurum etiket="Linyit / taşkömürü" deger={d.linyitTaskomuru} degistir={(v) => setD({ ...d, linyitTaskomuru: v })} />
        <UcDurum etiket="Ölümlü / sürekli iş göremezlik kazası (3 yıl)" deger={d.agirIsKazasiSon3Yil} degistir={(v) => setD({ ...d, agirIsKazasiSon3Yil: v })} aciklama="4447 Ek 4 şartı" />
        <UcDurum etiket="İSG-KATİP sözleşmesi" deger={d.isgKatipSozlesmesi} degistir={(v) => setD({ ...d, isgKatipSozlesmesi: v })} aciklama="4447 Ek 4 şartı" />
        <label>
          4447 Ek 4 başlangıcı
          <input type="date" value={d.ek4Baslangic ?? ''} onChange={(e) => setD({ ...d, ek4Baslangic: bos(e.target.value) })} />
        </label>
      </div>
      {profil.altIsveren && <p className="uyari-kutu bilgi kucuk">Bu işyeri alt işveren (taşeron) olarak kayıtlı: 5746 desteği alt işverene uygulanmaz.</p>}
      <Hata mesaj={hata} />
      {mesaj && <p className="uyari-kutu iyi">{mesaj}</p>}
      <div className="yatay sag-hizala">
        {d.guncellemeZamani && <span className="kucuk soluk">Son güncelleme {zaman(d.guncellemeZamani)}</span>}
        <button type="submit" disabled={bekle}>
          Kaydet
        </button>
      </div>
    </form>
  )
}
