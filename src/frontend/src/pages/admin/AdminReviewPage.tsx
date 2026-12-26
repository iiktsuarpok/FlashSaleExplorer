import { useCallback, useEffect, useRef, useState, type ChangeEvent, type FormEvent } from 'react'
import { api, ApiError } from '../../api/client'
import {
  RETAIL_CATEGORIES,
  type CandidateEditRequest,
  type IngestionCandidate,
  type PagedResult,
  type Retailer,
  type SaleChannel,
  type SourceLanguage,
} from '../../api/types'
import { Pagination } from '../../components/Pagination'
import { useI18n } from '../../i18n/I18nContext'

export function AdminReviewPage() {
  const { t } = useI18n()
  const ingestionText = 'admin.ingestion.'
  const [data, setData] = useState<PagedResult<IngestionCandidate> | null>(null)
  const [retailers, setRetailers] = useState<Retailer[]>([])
  const [selected, setSelected] = useState<IngestionCandidate | null>(null)
  const [page, setPage] = useState(1)
  const [status, setStatus] = useState('Pending')
  const [uploading, setUploading] = useState(false)
  const [saving, setSaving] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const [form, setForm] = useState<CandidateEditRequest | null>(null)
  const [rawContent, setRawContent] = useState<string | null>(null)
  const [url, setUrl] = useState('')
  const selectedId = useRef<string | null>(null)

  const load = useCallback(async () => {
    try {
      const [candidatePage, retailerList] = await Promise.all([
        api.admin.ingestion.candidates({ status, page, pageSize: 20 }),
        api.admin.retailers.list(false),
      ])
      setData(candidatePage)
      setRetailers(retailerList)
      if (selectedId.current && !candidatePage.items.some((item) => item.id === selectedId.current)) {
        selectedId.current = null
        setSelected(null)
        setForm(null)
      }
    } catch (err) {
      setError(err instanceof ApiError ? err.message : t('common.error'))
    }
  }, [page, status, t])

  useEffect(() => {
    void load()
  }, [load])

  const selectCandidate = async (candidate: IngestionCandidate) => {
    selectedId.current = candidate.id
    setSelected(candidate)
    setRawContent(null)
    try {
      setRawContent(await api.admin.ingestion.getRaw(candidate.id))
    } catch (err) {
      setRawContent('')
      setError(err instanceof ApiError ? err.message : t('common.error'))
    }
    setForm({
      retailerId: candidate.matchedRetailerId ?? null,
      title: candidate.title,
      description: candidate.description ?? '',
      sourceLanguage: candidate.sourceLanguage,
      startDateTimeUtc: candidate.startDateTimeUtc ?? null,
      endDateTimeUtc: candidate.endDateTimeUtc ?? null,
      timeZone: candidate.timeZone ?? 'America/Toronto',
      discountDescription: candidate.discountDescription ?? '',
      currency: candidate.currency ?? 'CAD',
      category: candidate.category || 'other',
      saleChannel: candidate.saleChannel,
      sourceUrl: candidate.sourceUrl ?? '',
      publish: false,
      acknowledgeUnknownChannel: false,
    })
  }

  const handleImport = async (event: ChangeEvent<HTMLInputElement>) => {
    const file = event.target.files?.[0]
    if (!file) return
    setUploading(true)
    setError(null)
    try {
      await api.admin.ingestion.importFile(file)
      await load()
    } catch (err) {
      setError(err instanceof ApiError ? err.message : t('common.error'))
    } finally {
      setUploading(false)
      event.target.value = ''
    }
  }

  const handleUrlSubmit = async () => {
    setUploading(true)
    setError(null)
    try {
      await api.admin.ingestion.submitUrl(url.trim())
      setUrl('')
      await load()
    } catch (err) {
      setError(err instanceof ApiError ? err.message : t('common.error'))
    } finally {
      setUploading(false)
    }
  }

  const saveAndApprove = async (publish: boolean) => {
    if (!selected || !form) return
    setSaving(true)
    setError(null)
    try {
      await api.admin.ingestion.approveCandidate(selected.id, {
        ...form,
        retailerId: form.retailerId || null,
        description: form.description?.trim() || null,
        title: form.title.trim(),
        publish,
      })
      await load()
      selectedId.current = null
      setSelected(null)
      setForm(null)
    } catch (err) {
      setError(err instanceof ApiError ? err.message : t('common.error'))
    } finally {
      setSaving(false)
    }
  }

  const handleReject = async () => {
    if (!selected) return
    try {
      await api.admin.ingestion.rejectCandidate(selected.id)
      await load()
      selectedId.current = null
      setSelected(null)
      setForm(null)
    } catch (err) {
      setError(err instanceof ApiError ? err.message : t('common.error'))
    }
  }

  const handleReprocess = async () => {
    if (!selected) return
    try {
      await api.admin.ingestion.reprocessCandidate(selected.id)
      await load()
    } catch (err) {
      setError(err instanceof ApiError ? err.message : t('common.error'))
    }
  }

  const handleDuplicateResolution = async (candidateId: string, flashSaleId: string) => {
    try {
      await api.admin.ingestion.resolveDuplicate(candidateId, 'link_existing', flashSaleId)
      await load()
      selectedId.current = null
      setSelected(null)
      setForm(null)
    } catch (err) {
      setError(err instanceof ApiError ? err.message : t('common.error'))
    }
  }

  return (
    <div>
      <h1 style={{ marginTop: 0 }}>{t(`${ingestionText}title`)}</h1>
      <div className="card" style={{ display: 'flex', gap: '12px', alignItems: 'center', marginBottom: '16px' }}>
        <label>
          {t(`${ingestionText}importFile`)}
          <input type="file" accept=".txt,.html,.csv,.json,text/plain,text/html,text/csv,application/json" onChange={handleImport} disabled={uploading} />
        </label>
        <label>
          {t(`${ingestionText}submitUrl`)}
          <input type="url" value={url} onChange={(event) => setUrl(event.target.value)} placeholder="https://retailer.example/sale" disabled={uploading} />
        </label>
        <button type="button" className="btn btn-primary" disabled={uploading || !url.trim()} onClick={() => void handleUrlSubmit()}>
          {t(`${ingestionText}fetchUrl`)}
        </button>
        <label>
          {t(`${ingestionText}reviewStatus`)}
          <select value={status} onChange={(e) => { setStatus(e.target.value); setPage(1) }}>
            {(['Pending', 'Reprocessing', 'DuplicateLinked', 'DistinctCreated', 'Rejected'] as const).map((item) => (
              <option key={item} value={item}>{t(`${ingestionText}statuses.${item}`)}</option>
            ))}
          </select>
        </label>
      </div>
      {error && <div className="alert alert-error">{error}</div>}

      <div className="card">
        {!data ? (
          <div className="empty-state">{t('common.loading')}</div>
        ) : data.items.length === 0 ? (
          <div className="empty-state">{t('common.empty')}</div>
        ) : (
          <div className="table-wrap">
            <table className="table">
              <thead><tr><th>{t(`${ingestionText}classification`)}</th><th>{t(`${ingestionText}candidate`)}</th><th>{t(`${ingestionText}confidence`)}</th><th>{t(`${ingestionText}warnings`)}</th><th></th></tr></thead>
              <tbody>
                {data.items.map((candidate) => (
                  <tr key={candidate.id}>
                    <td>{candidate.classificationCategory}</td>
                    <td><strong>{candidate.title}</strong><div className="sale-meta">{candidate.retailerRawText ?? t(`${ingestionText}unknownRetailer`)}</div></td>
                    <td>{Math.round(candidate.confidence * 100)}%</td>
                    <td>{candidate.validationWarnings.length}</td>
                    <td><button className="btn btn-secondary" type="button" onClick={() => void selectCandidate(candidate)}>{t(`${ingestionText}review`)}</button></td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
        {data && <Pagination page={data.page} totalPages={data.totalPages} onChange={setPage} />}
      </div>

      {selected && form && (
        <div className="card" style={{ marginTop: '16px' }}>
          <h2 style={{ marginTop: 0 }}>{t(`${ingestionText}sideBySide`)}</h2>
          <div style={{ display: 'grid', gridTemplateColumns: '1fr 1fr', gap: '16px' }}>
            <div>
              <h3>{t(`${ingestionText}extractedEvidence`)}</h3>
              <h4>{t(`${ingestionText}rawSource`)}</h4>
              <pre style={{ maxHeight: '220px', overflow: 'auto', whiteSpace: 'pre-wrap', background: '#f7f7f7', padding: '12px' }}>
                {rawContent === null ? t('common.loading') : rawContent || t(`${ingestionText}noRawSource`)}
              </pre>
              {selected.evidence.map((text, i) => <p key={i} className="sale-meta">{text}</p>)}
              {selected.evidence.length === 0 && <p className="sale-meta">{t(`${ingestionText}noEvidence`)}</p>}
              <h3>{t(`${ingestionText}warnings`)}</h3>
              <ul>{selected.validationWarnings.map((warning, i) => <li key={i}>{warning}</li>)}</ul>
              {selected.duplicateMatches.length > 0 && (
                <>
                  <h3>{t(`${ingestionText}potentialDuplicates`)}</h3>
                  {selected.duplicateMatches.map((match) => (
                    <div key={match.flashSaleId} className="sale-meta">
                      {match.title} ({match.publicationStatus})
                      <button
                        className="btn btn-secondary"
                        type="button"
                        style={{ marginLeft: '8px' }}
                        onClick={() => void handleDuplicateResolution(selected.id, match.flashSaleId)}
                      >
                        {t(`${ingestionText}link`)}
                      </button>
                    </div>
                  ))}
                </>
              )}
            </div>
            <form onSubmit={(event: FormEvent) => { event.preventDefault(); void saveAndApprove(false) }}>
              <label>{t('nav.retailers')}
                <select value={form.retailerId ?? ''} onChange={(e) => setForm({ ...form, retailerId: e.target.value || null })}>
                  <option value="">{t(`${ingestionText}notAssigned`)}</option>
                  {retailers.map((retailer) => <option key={retailer.id} value={retailer.id}>{retailer.name}</option>)}
                </select>
              </label>
              <label>{t(`${ingestionText}title`)}<input value={form.title} onChange={(e) => setForm({ ...form, title: e.target.value })} required /></label>
              <label>{t(`${ingestionText}description`)}<textarea value={form.description ?? ''} onChange={(e) => setForm({ ...form, description: e.target.value })} /></label>
              <label>{t(`${ingestionText}language`)}
                <select value={form.sourceLanguage} onChange={(e) => setForm({ ...form, sourceLanguage: e.target.value as SourceLanguage })}>
                  <option value="Unknown">{t('common.unknown')}</option><option value="En">{t(`${ingestionText}english`)}</option><option value="Fr">{t(`${ingestionText}french`)}</option>
                </select>
              </label>
              <label>{t(`${ingestionText}category`)}
                <select value={form.category} onChange={(e) => setForm({ ...form, category: e.target.value })}>
                  {RETAIL_CATEGORIES.map((category) => <option key={category} value={category}>{category}</option>)}
                </select>
              </label>
              <label>{t(`${ingestionText}channel`)}
                <select value={form.saleChannel} onChange={(e) => setForm({ ...form, saleChannel: e.target.value as SaleChannel })}>
                  <option value="Unknown">{t('common.unknown')}</option><option value="Online">{t('channel.Online')}</option><option value="Physical">{t('channel.Physical')}</option><option value="Both">{t('channel.Both')}</option>
                </select>
              </label>
              <label>{t(`${ingestionText}sourceUrl`)}<input value={form.sourceUrl ?? ''} onChange={(e) => setForm({ ...form, sourceUrl: e.target.value })} /></label>
              {form.saleChannel === 'Unknown' && (
                <label><input type="checkbox" checked={form.acknowledgeUnknownChannel ?? false} onChange={(e) => setForm({ ...form, acknowledgeUnknownChannel: e.target.checked })} /> {t(`${ingestionText}acknowledgeUnknownChannel`)}</label>
              )}
              <div style={{ display: 'flex', gap: '8px', marginTop: '12px', flexWrap: 'wrap' }}>
                <button className="btn btn-secondary" type="submit" disabled={saving}>{t(`${ingestionText}approveUnpublished`)}</button>
                <button type="button" className="btn btn-primary" disabled={saving} onClick={() => void saveAndApprove(true)}>{t(`${ingestionText}approvePublish`)}</button>
                <button type="button" className="btn btn-secondary" disabled={saving} onClick={() => void handleReprocess()}>{t(`${ingestionText}reprocess`)}</button>
                <button type="button" className="btn btn-secondary" disabled={saving} onClick={() => void handleReject()}>{t(`${ingestionText}reject`)}</button>
              </div>
            </form>
          </div>
        </div>
      )}
    </div>
  )
}
