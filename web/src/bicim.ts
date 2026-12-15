import type { BaglantiSonucu } from './api'

export const UYARI_METNI = 'Teşvik sonuçları ön değerlendirmedir, mali müşavir onayıyla kesinleştirilmelidir.'

const tarihBicimi = new Intl.DateTimeFormat('tr-TR', { day: '2-digit', month: '2-digit', year: 'numeric' })
const zamanBicimi = new Intl.DateTimeFormat('tr-TR', {
  day: '2-digit',
  month: '2-digit',
  year: 'numeric',
  hour: '2-digit',
  minute: '2-digit',
})
const sayiBicimi = new Intl.NumberFormat('tr-TR')

/** "2026-12-15" (DateOnly) değerini saat dilimi kaydırmadan gösterir. */
export function tarih(d: string | null | undefined) {
  if (!d) return '–'
  const [y, a, g] = d.slice(0, 10).split('-').map(Number)
  return tarihBicimi.format(new Date(y, a - 1, g))
}

export const zaman = (d: string | null | undefined) => (d ? zamanBicimi.format(new Date(d)) : '–')
export const sayi = (n: number) => sayiBicimi.format(n)

export function bugunIso(gunEkle = 0) {
  const d = new Date()
  d.setDate(d.getDate() + gunEkle)
  return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}`
}

export const sonucEtiketi: Record<BaglantiSonucu, string> = {
  Basarili: 'Başarılı',
  HataliKimlik: 'Şifre hatalı',
  EksikKimlik: 'Bilgi eksik',
  SgkHatasi: 'SGK hatası',
  ErisimHatasi: 'Erişim hatası',
  EtkinDegil: 'Kapalı',
}

export type Ton = 'iyi' | 'uyari' | 'kotu' | 'notr' | 'bilgi'

export function sonucTonu(s: BaglantiSonucu | null | undefined): Ton {
  if (!s) return 'notr'
  if (s === 'Basarili') return 'iyi'
  if (s === 'HataliKimlik') return 'kotu'
  return 'uyari'
}

