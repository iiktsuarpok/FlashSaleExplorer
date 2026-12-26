import { useEffect, useState, type ChangeEvent, type FormEvent } from 'react'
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

  const load = async () => {
    setError(null)
    try {
      const [candidatePage, retailerList] = await Promise.all([
        api.admin.ingestion.candidates({ status, page, pageSize: 20 }),
        api.admin.retailers.list(false),
      ])
      setData(candidatePage)
      setRetailers(retailerList)
      if (selected && !candidatePage.items.some((item) => item.id === selected.id)) {
        setSelected(null)
        setForm(null)
      }
    } catch (err) {
      setError(err instanceof ApiError ? err.message : t('common.error'))
    }
  }

  useEffect(() => {
    void load()
  }, [page, status])

  const selectCandidate = async (candidate: IngestionCandidate) => {
    setSelected(candidate)
    setRawContent(null)
    try {
      setRawContent(await api.admin.ingestion.getRaw(candidate.id))
    } catch {
      setRawContent('Raw source content is unavailable.')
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

  return (
    <div>
      <h1 style={{ marginTop: 0 }}>Ingestion Review Queue</h1>
      <div className="card" style={{ display: 'flex', gap: '12px', alignItems: 'center', marginBottom: '16px' }}>
        <label>
          Import file
          <input type="file" accept=".txt,.html,.csv,.json,text/plain,text/html,text/csv,application/json" onChange={handleImport} disabled={uploading} />
        </label>
        <label>
          Review status
          <select value={status} onChange={(e) => { setStatus(e.target.value); setPage(1) }}>
            <option value="Pending">Pending</option>
            <option value="Reprocessing">Reprocessing</option>
            <option value="DuplicateLinked">Duplicate Linked</option>
            <option value="DistinctCreated">Distinct Created</option>
            <option value="Rejected">Rejected</option>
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
              <thead><tr><th>Classification</th><th>Candidate</th><th>Confidence</th><th>Warnings</th><th></th></tr></thead>
              <tbody>
                {data.items.map((candidate) => (
                  <tr key={candidate.id}>
                    <td>{candidate.classificationCategory}</td>
                    <td><strong>{candidate.title}</strong><div className="sale-meta">{candidate.retailerRawText ?? 'Retailer unknown'}</div></td>
                    <td>{Math.round(candidate.confidence * 100)}%</td>
                    <td>{candidate.validationWarnings.length}</td>
                    <td><button className="button-secondary" type="button" onClick={() => selectCandidate(candidate)}>Review</button></td>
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
          <h2 style={{ marginTop: 0 }}>Side-by-side Review</h2>
          <div style={{ display: 'grid', gridTemplateColumns: '1fr 1fr', gap: '16px' }}>
            <div>
              <h3>Extracted evidence</h3>
              <h4>Raw/normalized source</h4>
              <pre style={{ maxHeight: '220px', overflow: 'auto', whiteSpace: 'pre-wrap', background: '#f7f7f7', padding: '12px' }}>
                {rawContent ?? t('common.loading')}
              </pre>
              {selected.evidence.map((text, i) => <p key={i} className="sale-meta">{text}</p>)}
              {selected.evidence.length === 0 && <p className="sale-meta">No evidence snippet available.</p>}
              <h3>Warnings</h3>
              <ul>{selected.validationWarnings.map((warning, i) => <li key={i}>{warning}</li>)}</ul>
              {selected.duplicateMatches.length > 0 && (
                <>
                  <h3>Potential duplicates</h3>
                  {selected.duplicateMatches.map((match) => (
                    <div key={match.flashSaleId} className="sale-meta">
                      {match.title} ({match.publicationStatus})
                      <button
                        className="button-secondary"
                        type="button"
                        style={{ marginLeft: '8px' }}
                        onClick={async () => {
                          await api.admin.ingestion.resolveDuplicate(selected.id, 'link_existing', match.flashSaleId)
                          await load()
                          setSelected(null)
                          setForm(null)
                        }}
                      >
                        Link
                      </button>
                    </div>
                  ))}
                </>
              )}
            </div>
            <form onSubmit={(event: FormEvent) => { event.preventDefault(); void saveAndApprove(false) }}>
              <label>Retailer
                <select value={form.retailerId ?? ''} onChange={(e) => setForm({ ...form, retailerId: e.target.value || null })}>
                  <option value="">Not assigned</option>
                  {retailers.map((retailer) => <option key={retailer.id} value={retailer.id}>{retailer.name}</option>)}
                </select>
              </label>
              <label>Title<input value={form.title} onChange={(e) => setForm({ ...form, title: e.target.value })} required /></label>
              <label>Description<textarea value={form.description ?? ''} onChange={(e) => setForm({ ...form, description: e.target.value })} /></label>
              <label>Language
                <select value={form.sourceLanguage} onChange={(e) => setForm({ ...form, sourceLanguage: e.target.value as SourceLanguage })}>
                  <option value="Unknown">Unknown</option><option value="En">English</option><option value="Fr">French</option>
                </select>
              </label>
              <label>Category
                <select value={form.category} onChange={(e) => setForm({ ...form, category: e.target.value })}>
                  {RETAIL_CATEGORIES.map((category) => <option key={category} value={category}>{category}</option>)}
                </select>
              </label>
              <label>Channel
                <select value={form.saleChannel} onChange={(e) => setForm({ ...form, saleChannel: e.target.value as SaleChannel })}>
                  <option value="Unknown">Unknown</option><option value="Online">Online</option><option value="Physical">Physical</option><option value="Both">Both</option>
                </select>
              </label>
              <label>Source URL<input value={form.sourceUrl ?? ''} onChange={(e) => setForm({ ...form, sourceUrl: e.target.value })} /></label>
              {form.saleChannel === 'Unknown' && (
                <label><input type="checkbox" checked={form.acknowledgeUnknownChannel ?? false} onChange={(e) => setForm({ ...form, acknowledgeUnknownChannel: e.target.checked })} /> Acknowledge unknown channel before publication</label>
              )}
              <div style={{ display: 'flex', gap: '8px', marginTop: '12px', flexWrap: 'wrap' }}>
                <button className="button-secondary" type="submit" disabled={saving}>Approve without publishing</button>
                <button type="button" className="button-primary" disabled={saving} onClick={() => void saveAndApprove(true)}>Approve & Publish</button>
                <button type="button" className="button-secondary" disabled={saving} onClick={() => void handleReprocess()}>Reprocess</button>
                <button type="button" className="button-secondary" disabled={saving} onClick={() => void handleReject()}>Reject</button>
              </div>
            </form>
          </div>
        </div>
      )}
    </div>
  )
}
