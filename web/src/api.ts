// DORUK API istemcisi. Oturum, HttpOnly çerezle taşınır; durum değiştiren isteklerde CSRF başlığı zorunludur.
// Şifreler yalnızca istek gövdesinde gider; hiçbir yanıtta, logda veya tarayıcı deposunda tutulmaz.

export class ApiHatasi extends Error {
  durum: number
  constructor(durum: number, mesaj: string) {
    super(mesaj)
    this.durum = durum
  }
}

/** Oturum düştüğünde (401) uygulama giriş ekranına döner. */
export const oturumDustu = new EventTarget()

async function istek<T>(yontem: string, yol: string, govde?: unknown): Promise<T> {
  const basliklar: Record<string, string> = { Accept: 'application/json' }
  let body: BodyInit | undefined
  if (yontem !== 'GET') basliklar['X-Doruk-Istek'] = '1'
  if (govde instanceof FormData) body = govde
  else if (govde !== undefined) {
    basliklar['Content-Type'] = 'application/json'
    body = JSON.stringify(govde)
  }

  const yanit = await fetch(yol, { method: yontem, headers: basliklar, body, credentials: 'same-origin' })
  if (yanit.status === 401 && !yol.startsWith('/api/v1/auth/')) {
    oturumDustu.dispatchEvent(new Event('dustu'))
  }
  if (!yanit.ok) {
    let mesaj = `İstek başarısız (HTTP ${yanit.status}).`
    try {
      const p = (await yanit.json()) as { detail?: string; title?: string; errors?: Record<string, string[]> }
      const alanHatalari = p.errors ? Object.values(p.errors).flat().join(' ') : ''
      mesaj = [p.detail ?? p.title, alanHatalari].filter(Boolean).join(' ') || mesaj
    } catch {
      /* gövde JSON değil */
    }
    if (yanit.status === 403 && mesaj.startsWith('İstek başarısız')) mesaj = 'Bu işlem için yetkiniz yok.'
    throw new ApiHatasi(yanit.status, mesaj)
  }
  if (yanit.status === 204 || yanit.status === 202 && yanit.headers.get('Content-Length') === '0') return undefined as T
  const tur = yanit.headers.get('Content-Type') ?? ''
  return (tur.includes('json') ? await yanit.json() : undefined) as T
}

export const api = {
  get: <T>(yol: string) => istek<T>('GET', yol),
  post: <T>(yol: string, govde?: unknown) => istek<T>('POST', yol, govde ?? {}),
  put: <T>(yol: string, govde: unknown) => istek<T>('PUT', yol, govde),
  sil: <T>(yol: string) => istek<T>('DELETE', yol),
}

export function sorguDizesi(p: Record<string, string | number | boolean | undefined | null>) {
  const s = new URLSearchParams()
  for (const [k, v] of Object.entries(p)) if (v !== undefined && v !== null && v !== '') s.set(k, String(v))
  const d = s.toString()
  return d ? `?${d}` : ''
}

// ---- Tipler (API sözleşmesiyle aynı adlar) ----

export type Sayfa<T> = { kayitlar: T[]; toplam: number; sayfaNo: number; boyut: number }

export type OturumBilgisi = {
  kullaniciId: string
  eposta: string
  adSoyad: string
  kiraciId: string | null
  roller: string[]
  kisitlar: string[]
  totpEtkin: boolean
}

export type GirisSonucu = { durum: 'Tamam' | 'Kisitli' | 'TotpGerekli'; oturum: OturumBilgisi | null }

export type BaglantiSonucu = 'Basarili' | 'HataliKimlik' | 'EksikKimlik' | 'SgkHatasi' | 'ErisimHatasi' | 'EtkinDegil'

export type SayimSatiri = { anahtar: string; etiket: string; sayi: number }

export type ViziteSorguIsyeri = {
  isyeriId: string
  isyeriUnvan: string
  sicilNo: string
  tamamlandi: boolean
  sonuc: BaglantiSonucu | null
  sgkHataKodu: string | null
  mesaj: string | null
  raporSayisi: number
  sinirdaKaldi: boolean
  zaman: string | null
}

export type ViziteSorgu = {
  id: string
  durum: 'Bekliyor' | 'Calisiyor' | 'Tamamlandi'
  toplam: number
  biten: number
  basarili: number
  hatali: number
  raporSayisi: number
  olusturmaZamani: string
  baslamaZamani: string | null
  bitisZamani: string | null
  isyerleri: ViziteSorguIsyeri[] | null
}

export type PanelOzeti = {
  sirketSayisi: number
  isyeriSayisi: number
  kimlikTamam: number
  kimlikEksik: number
  vizite: { basarili: number; hataliKimlik: number; digerHata: number; denenmedi: number; kilitli: number }
  raporSayisi: number
  kontrolBugun: number
  kontrolYediGun: number
  kontrolGecmis: number
  vakaDagilimi: SayimSatiri[]
  hataDagilimi: SayimSatiri[]
  sonSorgu: ViziteSorgu | null
}

export type IsyeriDurumu = {
  id: string
  sirketId: string
  sirketUnvan: string
  unvan: string
  sicilNo: string
  aktif: boolean
  kullaniciKoduVar: boolean
  ekKodVar: boolean
  isyeriSifresiVar: boolean
  sistemSifresiVar: boolean
  viziteSonuc: BaglantiSonucu | null
  viziteHataKodu: string | null
  viziteSonDeneme: string | null
  kilitli: boolean
  raporSayisi: number
  kimlikTamam: boolean
}

export type ViziteRaporu = {
  id: string
  isyeriId: string
  isyeriUnvan: string
  medulaRaporId: string
  tcKimlikNoMaskeli: string | null
  adSoyad: string | null
  vaka: number | null
  vakaAdi: string | null
  raporDurumu: string | null
  poliklinikTarihi: string | null
  ayaktaBaslama: string | null
  ayaktaBitis: string | null
  yatarakBaslama: string | null
  yatarakBitis: string | null
  isbasiKontrol: string | null
  sonGorulme: string
}

export type BaglantiTestiSonucu = {
  isyeriId: string
  servis: string
  sonuc: BaglantiSonucu
  mesaj: string
  sgkHataKodu: string | null
  sgkHataAciklamasi: string | null
  zaman: string
  testDurduruldu: boolean
}

export type Bildirim = {
  id: string
  tur: string
  baslik: string
  mesaj: string
  isyeriId: string | null
  olusturmaZamani: string
  okunmaZamani: string | null
}

export type IceAktarmaSatiri = {
  satirNo: number
  sirketUnvan: string | null
  vergiNo: string | null
  sicilNo: string | null
  isyeriUnvan: string | null
  islem: string
  girilenAlanlar: string[]
  hatalar: string[]
}

export type IceAktarmaSonucu = {
  kaydedildi: boolean
  satirSayisi: number
  hataliSatir: number
  yeniSirket: number
  yeniIsyeri: number
  guncellenenIsyeri: number
  kimlikYazilanIsyeri: number
  satirlar: IceAktarmaSatiri[]
}

export type Kiraci = { id: string; ad: string; tip: string; aktif: boolean; totpZorunlu: boolean; olusturmaZamani: string; surum: number }

export type SistemSurumu = { surum: string; ortam: string }

// ---- Teşvik ----

export type TesvikDurumu = 'Uygun' | 'KontrolBekliyor' | 'UygunDegil' | 'Degerlendirilmedi'

export type TesvikAnalizOzeti = {
  id: string
  donem: string
  zaman: string
  isyeriSayisi: number
  personelSayisi: number
  tesvikliPersonel: number
  uygunSayisi: number
  kontrolBekleyen: number
  mevcutToplam: number
  onerilenToplam: number
  kacirilanToplam: number
  bekleyenPotansiyel: number
  isyeriDestekToplami: number
  sureMs: number
}

export type TesvikRaporSatiri = {
  id: string
  personelId: string
  tcKimlikNo: string | null
  adSoyad: string | null
  isyeriId: string
  isyeriUnvan: string
  sicilNo: string
  iseGiris: string | null
  primGunu: number
  pek: number
  mevcutKanun: string | null
  mevcutTutar: number | null
  onerilenKanun: string | null
  onerilenTutar: number
  ilaveKazanc: number
  durum: TesvikDurumu
  gerekce: string
  kalanSureAy: number | null
}

export type TesvikRaporSayfasi = { analiz: TesvikAnalizOzeti | null; toplam: number; sayfa: number; boyut: number; satirlar: TesvikRaporSatiri[] }

export type IsyeriDestegi = { kod: string; ad: string; durum: TesvikDurumu; tutar: number; kapsananPersonel: number; gerekceler: string[] }

export type TesvikIsyeriOzeti = {
  isyeriId: string
  unvan: string
  sicilNo: string
  personelSayisi: number
  altiAylikOrtalama: number | null
  ilaveKontenjan: number
  mevcutToplam: number
  onerilenToplam: number
  kacirilanToplam: number
  destekToplami: number
  destekler: IsyeriDestegi[]
}

export type TesvikSecenegi = {
  kod: string
  ad: string
  durum: TesvikDurumu
  tutar: number
  kalanSureAy: number | null
  gerekceler: string[]
  formul: string
  ilaveIstihdamGerekli: boolean
}

export type IsyeriProfili = {
  isyeriId: string
  altIsveren: boolean
  imalatSektoru: boolean | null
  kamu: boolean | null
  ihaleIsi: boolean | null
  borcDurumu: string
  kayitDisiTespit: boolean | null
  kisaVadeOrani: number | null
  ilkTescilTarihi: string | null
  topluIsSozlesmesi: boolean | null
  linyitTaskomuru: boolean | null
  tehlikeSinifi: string | null
  agirIsKazasiSon3Yil: boolean | null
  isgKatipSozlesmesi: boolean | null
  ek4Baslangic: string | null
  guncellemeZamani: string | null
}

export type PersonelBilgisi = {
  id: string
  isyeriId: string
  tcSonHaneler: string
  dogumTarihi: string | null
  cinsiyet: string | null
  iseGiris: string | null
  istenCikis: string | null
  engelli: boolean | null
  oncekiAltiAyIssiz: boolean | null
  iskurKayitli: boolean | null
  meslekiBelge: string | null
  sosyalYardimHanesi: boolean | null
  kapsam2828: boolean | null
  argePersoneli: boolean | null
}

export type AphbIceAktarmaSonucu = {
  kaydedildi: boolean
  satirSayisi: number
  hataliSatir: number
  isyeriSayisi: number
  personelSayisi: number
  yeniPersonel: number
  yeniHizmet: number
  guncellenenHizmet: number
  donemler: string[]
  hatalar: { satirNo: number; mesaj: string }[]
}

export type TesvikTanimi = {
  kod: string
  ad: string
  yasalDayanak: string
  kaynakUrl: string | null
  yontem: string
  uygulamaBaslangic: string
  uygulamaBitis: string | null
  iseGirisBaslangic: string | null
  iseGirisBitis: string | null
  ilaveIstihdamGerekli: boolean
  isyeriBazinda: boolean
  dogrulama: string
  yururlukte: boolean
  hesaplaniyor: boolean
  birlikteUygulanabilir: string[]
  notlar: string | null
}

export type MevzuatParametresi = {
  id: string
  anahtar: string
  baslangic: string
  bitis: string | null
  deger: number
  dogrulama: string
  kaynakUrl: string | null
  aciklama: string | null
  zaman: string
}
