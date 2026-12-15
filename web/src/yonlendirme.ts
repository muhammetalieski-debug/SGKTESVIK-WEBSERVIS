import { useEffect, useState } from 'react'

// Basit adres çubuğu yönlendirmesi (#/sayfa?parametre=deger); ek bağımlılık gerektirmez.

export type Konum = { sayfa: string; parametreler: URLSearchParams }

function oku(): Konum {
  const h = window.location.hash.replace(/^#\/?/, '')
  const [sayfa, sorgu] = h.split('?')
  return { sayfa: sayfa || 'panel', parametreler: new URLSearchParams(sorgu ?? '') }
}

export function git(hedef: string) {
  window.location.hash = `/${hedef}`
}

export function useKonum() {
  const [konum, setKonum] = useState(oku)
  useEffect(() => {
    const dinle = () => setKonum(oku())
    window.addEventListener('hashchange', dinle)
    return () => window.removeEventListener('hashchange', dinle)
  }, [])
  return konum
}
