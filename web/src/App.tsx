import { useEffect, useState } from 'react'
import { saglikGetir, surumGetir, type SaglikYaniti, type SurumBilgisi } from './api'

const durumMetni: Record<SaglikYaniti['durum'], string> = {
  Healthy: 'Çalışıyor',
  Degraded: 'Kısmen çalışıyor',
  Unhealthy: 'Çalışmıyor',
}

export default function App() {
  const [saglik, setSaglik] = useState<SaglikYaniti>()
  const [surum, setSurum] = useState<SurumBilgisi>()
  const [hata, setHata] = useState<string>()

  useEffect(() => {
    Promise.all([saglikGetir(), surumGetir()])
      .then(([s, v]) => {
        setSaglik(s)
        setSurum(v)
      })
      .catch((e: unknown) => setHata(e instanceof Error ? e.message : String(e)))
  }, [])

  return (
    <main>
      <h1>DORUK SGK Enterprise</h1>
      <p className="alt">Teşvik ve vizite platformu – Faz 1 iskeleti</p>

      <section aria-live="polite">
        <h2>Sistem durumu</h2>
        {hata && <p className="hata">API'ye ulaşılamadı: {hata}</p>}
        {!hata && !saglik && <p>Yükleniyor…</p>}
        {saglik && (
          <dl>
            <dt>Genel durum</dt>
            <dd data-durum={saglik.durum}>{durumMetni[saglik.durum]}</dd>
            {Object.entries(saglik.kontroller).map(([ad, d]) => (
              <div key={ad}>
                <dt>{ad}</dt>
                <dd data-durum={d}>{durumMetni[d as SaglikYaniti['durum']] ?? d}</dd>
              </div>
            ))}
            {surum && (
              <>
                <dt>Sürüm</dt>
                <dd>
                  {surum.surum} ({surum.ortam})
                </dd>
              </>
            )}
          </dl>
        )}
      </section>

      <footer>Teşvik sonuçları ön değerlendirmedir, mali müşavir onayıyla kesinleştirilmelidir.</footer>
    </main>
  )
}
