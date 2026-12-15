import type { ReactNode } from 'react'
import type { BaglantiSonucu } from './api'
import { sayi, sonucEtiketi, sonucTonu, type Ton } from './bicim'

export function Rozet({ ton, children, title }: { ton: Ton; children: ReactNode; title?: string }) {
  return (
    <span className={`rozet rozet-${ton}`} title={title}>
      {children}
    </span>
  )
}

export function SonucRozeti({ sonuc, kod }: { sonuc: BaglantiSonucu | null; kod?: string | null }) {
  if (!sonuc) return <Rozet ton="notr">Denenmedi</Rozet>
  return (
    <Rozet ton={sonucTonu(sonuc)} title={kod ? `SGK kodu ${kod}` : undefined}>
      {sonucEtiketi[sonuc]}
      {kod ? ` (${kod})` : ''}
    </Rozet>
  )
}

export function Kart({ baslik, sag, children, className }: { baslik?: ReactNode; sag?: ReactNode; children: ReactNode; className?: string }) {
  return (
    <section className={`kart ${className ?? ''}`}>
      {(baslik || sag) && (
        <header className="kart-baslik">
          <h2>{baslik}</h2>
          {sag}
        </header>
      )}
      {children}
    </section>
  )
}

export function Hata({ mesaj }: { mesaj?: string }) {
  if (!mesaj) return null
  return (
    <p className="uyari-kutu kotu" role="alert">
      {mesaj}
    </p>
  )
}

export function Yukleniyor() {
  return <p className="soluk">Yükleniyor…</p>
}

export function Bos({ children }: { children: ReactNode }) {
  return <p className="bos">{children}</p>
}

export function Sayfalama({ sayfa, boyut, toplam, degistir }: { sayfa: number; boyut: number; toplam: number; degistir: (s: number) => void }) {
  const son = Math.max(1, Math.ceil(toplam / boyut))
  if (toplam <= boyut) return <p className="soluk kucuk">{sayi(toplam)} kayıt</p>
  return (
    <div className="sayfalama">
      <span className="soluk kucuk">
        {sayi(toplam)} kayıt · sayfa {sayfa}/{son}
      </span>
      <button className="ikincil" disabled={sayfa <= 1} onClick={() => degistir(sayfa - 1)}>
        ‹ Önceki
      </button>
      <button className="ikincil" disabled={sayfa >= son} onClick={() => degistir(sayfa + 1)}>
        Sonraki ›
      </button>
    </div>
  )
}

