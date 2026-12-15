export type SaglikYaniti = {
  durum: 'Healthy' | 'Degraded' | 'Unhealthy'
  sureMs: number
  kontroller: Record<string, string>
}

export type SurumBilgisi = {
  surum: string
  ortam: string
}

async function getJson<T>(yol: string): Promise<T> {
  const yanit = await fetch(yol, { headers: { Accept: 'application/json' } })
  if (!yanit.ok && yanit.status !== 503) {
    throw new Error(`${yol} isteği başarısız: HTTP ${yanit.status}`)
  }
  return (await yanit.json()) as T
}

export const saglikGetir = () => getJson<SaglikYaniti>('/health')
export const surumGetir = () => getJson<SurumBilgisi>('/api/v1/sistem/surum')
