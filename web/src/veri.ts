import { useEffect, useState } from 'react'

/** Basit veri yükleme kancası; bağımlılıklar değişince ve yenile() ile yeniden yükler. */
export function useVeri<T>(yukle: () => Promise<T>, bagimliliklar: unknown[]) {
  const [veri, setVeri] = useState<T>()
  const [hata, setHata] = useState<string>()
  const [yukleniyor, setYukleniyor] = useState(true)
  const [surum, setSurum] = useState(0)

  const anahtar = JSON.stringify(bagimliliklar)

  useEffect(() => {
    let iptal = false
    yukle()
      .then((v) => {
        if (!iptal) {
          setVeri(v)
          setHata(undefined)
        }
      })
      .catch((e: unknown) => !iptal && setHata(e instanceof Error ? e.message : String(e)))
      .finally(() => !iptal && setYukleniyor(false))
    return () => {
      iptal = true
    }
    // yukle her çizimde yeniden oluşur; yalnızca bağımlılık değerleri değişince yüklenir.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [anahtar, surum])

  const yenile = () => {
    setYukleniyor(true)
    setSurum((s) => s + 1)
  }
  return { veri, hata, yukleniyor, yenile }
}

export const hataMetni = (e: unknown) => (e instanceof Error ? e.message : String(e))
