import { useEffect, useState } from 'react'
import { api, sorguDizesi, type Sayfa, type ViziteRaporu, type ViziteSorgu } from '../api'
import { bugunIso, sayi, tarih, zaman } from '../bicim'
import { Bos, Hata, Kart, Rozet, Sayfalama, SonucRozeti, Yukleniyor } from '../ortak'
import { hataMetni, useVeri } from '../veri'
import { git } from '../yonlendirme'

export default function Vizite({ parametreler }: { parametreler: URLSearchParams }) {
  const [sorgu, setSorgu] = useState<ViziteSorgu | null>()
  const [hata, setHata] = useState<string>()
  const [bekle, setBekle] = useState(false)
  const [sonuclariGoster, setSonuclariGoster] = useState(false)

  // Son sorguyu yükle; devam ediyorsa 3 saniyede bir ilerlemeyi yenile.
  useEffect(() => {
    let iptal = false
    let zamanlayici: number | undefined
    const yukle = async () => {
      try {
        const s = (await api.get<ViziteSorgu | undefined>('/api/v1/vizite/sorgular/son')) ?? null
        if (iptal) return
        setSorgu(s)
        if (s && s.durum !== 'Tamamlandi') zamanlayici = window.setTimeout(yukle, 3000)
      } catch (e) {
        if (!iptal) setHata(hataMetni(e))
      }
    }
    void yukle()
    return () => {
      iptal = true
      window.clearTimeout(zamanlayici)
    }
  }, [bekle])

  async function baslat() {
    setHata(undefined)
    setBekle(true)
    try {
      await api.post<ViziteSorgu>('/api/v1/vizite/sorgular', { isyeriIdleri: null })
    } catch (e) {
      setHata(hataMetni(e))
    } finally {
      setBekle(false)
    }
  }

  const devamEdiyor = !!sorgu && sorgu.durum !== 'Tamamlandi'
  const yuzde = sorgu && sorgu.toplam > 0 ? Math.round((sorgu.biten / sorgu.toplam) * 100) : 0
  const hatalilar = sorgu?.isyerleri?.filter((i) => i.tamamlandi && i.sonuc !== 'Basarili') ?? []
  const sinirda = sorgu?.isyerleri?.filter((i) => i.sinirdaKaldi) ?? []

  return (
    <div className="dikey">
      <Kart
        baslik="Toplu Vizite sorgusu"
        sag={
          <button disabled={devamEdiyor || bekle} onClick={baslat}>
            {devamEdiyor ? 'Sorgu sürüyor…' : 'Tüm işyerlerini sorgula'}
          </button>
        }
      >
        <p className="soluk">
          Giriş bilgileri tam olan tüm işyerleri için Vizite web servisinden açık raporlar okunur. Yalnızca okuma yapılır; SGK'da hiçbir rapor onaylanmaz
          veya kapatılmaz.
        </p>
        <Hata mesaj={hata} />
        {sorgu === undefined && <Yukleniyor />}
        {sorgu === null && <Bos>Henüz sorgu yapılmadı.</Bos>}
        {sorgu && (
          <>
            <div className="ilerleme" role="progressbar" aria-valuenow={yuzde} aria-valuemin={0} aria-valuemax={100}>
              <span style={{ width: `${yuzde}%` }} />
            </div>
            <p className="kucuk">
              {devamEdiyor ? <Rozet ton="bilgi">Devam ediyor</Rozet> : <Rozet ton="iyi">Tamamlandı</Rozet>} {sayi(sorgu.biten)}/{sayi(sorgu.toplam)} işyeri ·{' '}
              {sayi(sorgu.basarili)} başarılı · {sayi(sorgu.hatali)} hatalı · {sayi(sorgu.raporSayisi)} rapor · başlangıç {zaman(sorgu.olusturmaZamani)}
              {sorgu.bitisZamani && ` · bitiş ${zaman(sorgu.bitisZamani)}`}
            </p>
            {sinirda.length > 0 && (
              <p className="uyari-kutu uyari">
                {sayi(sinirda.length)} işyerinde SGK 100 rapor sınırına ulaşıldı; bu işyerlerinde daha fazla açık rapor olabilir (Vizite ekranından kontrol
                edin).
              </p>
            )}
            {hatalilar.length > 0 && (
              <button className="baglanti" onClick={() => setSonuclariGoster(!sonuclariGoster)}>
                {sonuclariGoster ? 'Hatalı işyerlerini gizle' : `Hatalı ${sayi(hatalilar.length)} işyerini göster`}
              </button>
            )}
            {sonuclariGoster && (
              <div className="tablo-kap">
                <table>
                  <thead>
                    <tr>
                      <th>İşyeri</th>
                      <th>Sonuç</th>
                      <th>Açıklama</th>
                    </tr>
                  </thead>
                  <tbody>
                    {hatalilar.map((i) => (
                      <tr key={i.isyeriId}>
                        <td>
                          {i.isyeriUnvan}
                          <div className="mono kucuk soluk">{i.sicilNo}</div>
                        </td>
                        <td>
                          <SonucRozeti sonuc={i.sonuc} kod={i.sgkHataKodu} />
                        </td>
                        <td className="kucuk">{i.mesaj}</td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            )}
          </>
        )}
      </Kart>

      <Raporlar parametreler={parametreler} yenileAnahtari={sorgu?.biten ?? 0} />
    </div>
  )
}

function Raporlar({ parametreler, yenileAnahtari }: { parametreler: URLSearchParams; yenileAnahtari: number }) {
  const isyeriId = parametreler.get('isyeri') ?? undefined
  const kontrolGun = parametreler.get('kontrol')
  const [ara, setAra] = useState('')
  const [aranan, setAranan] = useState('')
  const [sayfa, setSayfa] = useState(1)
  const kontrolBitis = kontrolGun ? bugunIso(Number(kontrolGun)) : undefined

  const { veri, hata, yukleniyor } = useVeri(
    () => api.get<Sayfa<ViziteRaporu>>(`/api/v1/vizite/raporlar${sorguDizesi({ isyeriId, kontrolBitis, ara: aranan, sayfa, boyut: 50 })}`),
    [isyeriId, kontrolBitis, aranan, sayfa, yenileAnahtari],
  )
  const bugun = bugunIso()

  return (
    <Kart baslik="Açık raporlar">
      <div className="arac-cubugu">
        <div className="sekmeler">
          <button className={!kontrolGun ? 'sekme secili' : 'sekme'} onClick={() => git('vizite')}>
            Tümü
          </button>
          <button className={kontrolGun === '7' ? 'sekme secili' : 'sekme'} onClick={() => git('vizite?kontrol=7')}>
            İşbaşı kontrolü 7 gün içinde
          </button>
          {isyeriId && (
            <button className="sekme secili" onClick={() => git('vizite')}>
              Tek işyeri ✕
            </button>
          )}
        </div>
        <form
          className="arama"
          onSubmit={(e) => {
            e.preventDefault()
            setSayfa(1)
            setAranan(ara)
          }}
        >
          <input type="search" placeholder="İşyeri unvanı veya rapor no ara" value={ara} onChange={(e) => setAra(e.target.value)} />
          <button type="submit" className="ikincil">
            Ara
          </button>
        </form>
      </div>
      <Hata mesaj={hata} />
      {yukleniyor && !veri && <Yukleniyor />}
      {veri && veri.kayitlar.length === 0 && <Bos>Rapor yok.</Bos>}
      {veri && veri.kayitlar.length > 0 && (
        <div className="tablo-kap">
          <table>
            <thead>
              <tr>
                <th>İşbaşı kontrol</th>
                <th>Sigortalı</th>
                <th>İşyeri</th>
                <th>Vaka</th>
                <th>Ayakta</th>
                <th>Yatarak</th>
                <th>Poliklinik</th>
                <th>Rapor no</th>
              </tr>
            </thead>
            <tbody>
              {veri.kayitlar.map((r) => {
                const k = r.isbasiKontrol
                const ton = !k ? 'notr' : k < bugun ? 'notr' : k === bugun ? 'kotu' : k <= bugunIso(7) ? 'uyari' : 'bilgi'
                return (
                  <tr key={r.id}>
                    <td>{k ? <Rozet ton={ton}>{tarih(k)}</Rozet> : '–'}</td>
                    <td>
                      {r.adSoyad ?? '–'}
                      <div className="mono kucuk soluk">{r.tcKimlikNoMaskeli}</div>
                    </td>
                    <td className="kucuk">{r.isyeriUnvan}</td>
                    <td className="kucuk">{r.vakaAdi ?? r.vaka ?? '–'}</td>
                    <td className="kucuk">{r.ayaktaBaslama ? `${tarih(r.ayaktaBaslama)} – ${tarih(r.ayaktaBitis)}` : '–'}</td>
                    <td className="kucuk">{r.yatarakBaslama ? `${tarih(r.yatarakBaslama)} – ${tarih(r.yatarakBitis)}` : '–'}</td>
                    <td className="kucuk">{tarih(r.poliklinikTarihi)}</td>
                    <td className="mono kucuk">{r.medulaRaporId}</td>
                  </tr>
                )
              })}
            </tbody>
          </table>
        </div>
      )}
      {veri && <Sayfalama sayfa={sayfa} boyut={veri.boyut} toplam={veri.toplam} degistir={setSayfa} />}
    </Kart>
  )
}
