import { useState } from 'react'
import { api, type MevzuatParametresi, type TesvikTanimi } from '../api'
import { dogrulamaEtiketi, dogrulamaTonu, sayi, tarih } from '../bicim'
import { Hata, Kart, Rozet, Yukleniyor } from '../ortak'
import { useVeri } from '../veri'

const yontemEtiketi: Record<string, string> = {
  PuanIndirimi: 'İşveren payında puan indirimi',
  IsverenPayiTamami: 'İşveren payının tamamı',
  IsverenPayiAltSinirPuanGercek: 'Alt sınırdan işveren payı + gerçek PEK üzerinden puan',
  IsverenPayiYarisi: 'Puan + kalan işveren payının yarısı',
  TumPrimlerAltSinir: 'Alt sınırdan tüm primler',
  IsverenPayiAltSinir: 'Alt sınırdan işveren payı',
  GunlukSabitTutar: 'Günlük sabit tutar',
  IssizlikIndirimi: 'İşsizlik işveren payında indirim',
  Hesaplanmaz: 'Hesaplanmaz (bilgi amaçlı)',
}

export default function Mevzuat() {
  const [sekme, setSekme] = useState<'katalog' | 'parametre'>('katalog')
  const [kaldirilan, setKaldirilan] = useState(false)
  const katalog = useVeri(() => api.get<TesvikTanimi[]>('/api/v1/mevzuat/tesvikler'), [])
  const parametreler = useVeri(() => api.get<MevzuatParametresi[]>('/api/v1/mevzuat/parametreler'), [])

  const liste = katalog.veri?.filter((t) => kaldirilan || t.yururlukte) ?? []
  const dogrulanmadi = katalog.veri?.filter((t) => t.yururlukte && t.dogrulama === 'Dogrulanmadi').length ?? 0

  return (
    <div className="dikey">
      <p className="uyari-kutu bilgi kucuk">
        Oranlar, tutarlar ve süreler koda yazılı değildir; bu tablodan tarihe göre okunur. Değerler destekal.sgk.gov.tr ve ilgili mevzuattan
        okunmuştur. <b>DOĞRULANMADI</b> işaretli bilgiye dayanan sonuçlar raporda "kontrol bekliyor" olarak gösterilir. Yürürlükten kalkan
        teşvikler hesaplanmaz.
      </p>
      <div className="sekmeler">
        <button className={sekme === 'katalog' ? 'sekme secili' : 'sekme'} onClick={() => setSekme('katalog')}>
          Teşvikler
        </button>
        <button className={sekme === 'parametre' ? 'sekme secili' : 'sekme'} onClick={() => setSekme('parametre')}>
          Parametre tablosu
        </button>
      </div>

      {sekme === 'katalog' && (
        <Kart
          baslik="Teşvik kataloğu"
          sag={
            <label className="satir kucuk">
              <input type="checkbox" checked={kaldirilan} onChange={(e) => setKaldirilan(e.target.checked)} /> Yürürlükten kalkanları da göster
            </label>
          }
        >
          <Hata mesaj={katalog.hata} />
          {dogrulanmadi > 0 && <p className="kucuk">Yürürlükteki {sayi(dogrulanmadi)} teşvikte doğrulanmamış bilgi var.</p>}
          {katalog.yukleniyor && !katalog.veri ? (
            <Yukleniyor />
          ) : (
            <div className="tablo-kap">
              <table>
                <thead>
                  <tr>
                    <th>Kod</th>
                    <th>Teşvik</th>
                    <th>Yasal dayanak</th>
                    <th>Hesap yöntemi</th>
                    <th>Uygulama</th>
                    <th>İşe giriş aralığı</th>
                    <th>Birlikte uygulanabilir</th>
                    <th>Durum</th>
                  </tr>
                </thead>
                <tbody>
                  {liste.map((t) => (
                    <tr key={t.kod}>
                      <td className="mono">{t.kod}</td>
                      <td>
                        {t.ad}
                        {t.ilaveIstihdamGerekli && <div className="kucuk soluk">İlave istihdam şartı</div>}
                        {t.isyeriBazinda && <div className="kucuk soluk">İşyeri bazında</div>}
                        {t.notlar && <div className="kucuk soluk">{t.notlar}</div>}
                      </td>
                      <td className="kucuk">
                        {t.yasalDayanak}
                        {t.kaynakUrl && (
                          <div>
                            <a href={t.kaynakUrl} target="_blank" rel="noreferrer noopener">
                              Resmî kaynak
                            </a>
                          </div>
                        )}
                      </td>
                      <td className="kucuk">{yontemEtiketi[t.yontem] ?? t.yontem}</td>
                      <td className="kucuk">
                        {tarih(t.uygulamaBaslangic)} – {t.uygulamaBitis ? tarih(t.uygulamaBitis) : 'süresiz'}
                      </td>
                      <td className="kucuk">{t.iseGirisBaslangic || t.iseGirisBitis ? `${tarih(t.iseGirisBaslangic)} – ${t.iseGirisBitis ? tarih(t.iseGirisBitis) : 'süresiz'}` : '–'}</td>
                      <td className="kucuk mono">{t.birlikteUygulanabilir.join(', ') || '–'}</td>
                      <td>
                        {t.yururlukte ? <Rozet ton={dogrulamaTonu(t.dogrulama)}>{dogrulamaEtiketi[t.dogrulama] ?? t.dogrulama}</Rozet> : <Rozet ton="notr">Yürürlükte değil</Rozet>}
                        {t.yururlukte && !t.hesaplaniyor && <div className="kucuk soluk">Bilgi amaçlı, hesaplanmıyor</div>}
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          )}
        </Kart>
      )}

      {sekme === 'parametre' && (
        <Kart baslik="Tarih bazlı mevzuat parametreleri">
          <Hata mesaj={parametreler.hata} />
          {parametreler.yukleniyor && !parametreler.veri ? (
            <Yukleniyor />
          ) : (
            <div className="tablo-kap">
              <table>
                <thead>
                  <tr>
                    <th>Anahtar</th>
                    <th>Geçerlilik</th>
                    <th className="sag">Değer</th>
                    <th>Açıklama</th>
                    <th>Doğrulama</th>
                  </tr>
                </thead>
                <tbody>
                  {parametreler.veri?.map((p) => (
                    <tr key={p.id}>
                      <td className="mono kucuk">{p.anahtar}</td>
                      <td className="kucuk">
                        {tarih(p.baslangic)} – {p.bitis ? tarih(p.bitis) : 'açık'}
                      </td>
                      <td className="sag mono">{p.deger.toLocaleString('tr-TR', { maximumFractionDigits: 6 })}</td>
                      <td className="kucuk">
                        {p.aciklama}
                        {p.kaynakUrl && (
                          <div>
                            <a href={p.kaynakUrl} target="_blank" rel="noreferrer noopener">
                              Kaynak
                            </a>
                          </div>
                        )}
                      </td>
                      <td>
                        <Rozet ton={dogrulamaTonu(p.dogrulama)}>{dogrulamaEtiketi[p.dogrulama] ?? p.dogrulama}</Rozet>
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          )}
          <p className="kucuk soluk">Yeni dönem değerleri (ör. yıllık asgari ücret) yalnızca süper yönetici tarafından eklenebilir; önceki değer otomatik kapatılır.</p>
        </Kart>
      )}
    </div>
  )
}
