import { useCallback, useEffect, useState, type FormEvent } from 'react'
import { api, ApiError } from '../../api/client'
import { formatUtcInZone } from '../../api/formatDate'
import {
  RETAIL_CATEGORIES,
  type AdminFlashSale,
  type GeographicScopeType,
  type PagedResult,
  type Retailer,
  type SaleChannel,
  type SourceLanguage,
} from '../../api/types'
import { ChannelBadge, LifecycleBadge, PublicationBadge, VerificationBadge } from '../../components/Badges'
import { Pagination } from '../../components/Pagination'
import { useI18n } from '../../i18n/I18nContext'

interface SaleFormState {
  retailerId: string
  title: string
  description: string
  sourceLanguage: SourceLanguage
  startLocalDateTime: string
  endLocalDateTime: string
  timeZone: string
  discountDescription: string
  currency: string
  category: string
  saleChannel: SaleChannel
  geoScopeType: GeographicScopeType
  geoCountryCode: string
  geoProvinceCode: string
  geoCities: string
  geoRawText: string
  sourceUrl: string
}

const EMPTY_SALE_FORM: SaleFormState = {
  retailerId: '',
  title: '',
  description: '',
  sourceLanguage: 'En',
  startLocalDateTime: '',
  endLocalDateTime: '',
  timeZone: 'America/Toronto',
  discountDescription: '',
  currency: 'CAD',
  category: 'electronics',
  saleChannel: 'Online',
  geoScopeType: 'Unknown',
  geoCountryCode: 'CA',
  geoProvinceCode: 'QC',
  geoCities: '',
  geoRawText: '',
  sourceUrl: '',
}

const COMMON_TIME_ZONES = [
  'America/Toronto',
  'America/Vancouver',
  'America/Edmonton',
  'America/Winnipeg',
  'America/Halifax',
  'America/St_Johns',
  'UTC',
]

function isoUtcToLocalInput(isoUtc: string | null | undefined, tz: string): string {
  if (!isoUtc) return ''
  const date = new Date(isoUtc)
  if (Number.isNaN(date.getTime())) return ''
  try {
    const parts = new Intl.DateTimeFormat('en-CA', {
      timeZone: tz,
      year: 'numeric',
      month: '2-digit',
      day: '2-digit',
      hour: '2-digit',
      minute: '2-digit',
      hour12: false,
    }).formatToParts(date)
    const get = (type: string) => parts.find((p) => p.type === type)?.value ?? ''
    const hour = get('hour') === '24' ? '00' : get('hour')
    return `${get('year')}-${get('month')}-${get('day')}T${hour}:${get('minute')}`
  } catch {
    return ''
  }
}

export function AdminSalesPage() {
  const { locale, t, categoryLabel } = useI18n()
  const [data, setData] = useState<PagedResult<AdminFlashSale> | null>(null)
  const [retailers, setRetailers] = useState<Retailer[]>([])
  const [includeDeleted, setIncludeDeleted] = useState(false)
  const [page, setPage] = useState(1)
  const [loading, setLoading] = useState(true)
  const [error, setError] = useState<string | null>(null)

  const [modalOpen, setModalOpen] = useState(false)
  const [editingSale, setEditingSale] = useState<AdminFlashSale | null>(null)
  const [form, setForm] = useState<SaleFormState>(EMPTY_SALE_FORM)
  const [formError, setFormError] = useState<string | null>(null)
  const [saving, setSaving] = useState(false)

  const [unknownChannelTarget, setUnknownChannelTarget] = useState<AdminFlashSale | null>(null)
  const [publishing, setPublishing] = useState(false)

  const load = useCallback(async () => {
    setLoading(true)
    setError(null)
    try {
      const [salesResp, retailerList] = await Promise.all([
        api.admin.sales.list({ includeDeleted, page, pageSize: 20 }),
        api.admin.retailers.list(false),
      ])
      setData(salesResp)
      setRetailers(retailerList)
    } catch (err) {
      setError(err instanceof ApiError ? err.message : t('common.error'))
    } finally {
      setLoading(false)
    }
  }, [includeDeleted, page, t])

  useEffect(() => {
    void load()
  }, [load])

  const openCreate = () => {
    setEditingSale(null)
    setForm(EMPTY_SALE_FORM)
    setFormError(null)
    setModalOpen(true)
  }

  const openEdit = (sale: AdminFlashSale) => {
    const tz = sale.timeZone || 'America/Toronto'
    setEditingSale(sale)
    setForm({
      retailerId: sale.retailerId ?? '',
      title: sale.title,
      description: sale.description ?? '',
      sourceLanguage: sale.sourceLanguage,
      startLocalDateTime: isoUtcToLocalInput(sale.startDateTimeUtc, tz),
      endLocalDateTime: isoUtcToLocalInput(sale.endDateTimeUtc, tz),
      timeZone: tz,
      discountDescription: sale.discountDescription ?? '',
      currency: sale.currency ?? 'CAD',
      category: sale.category,
      saleChannel: sale.saleChannel,
      geoScopeType: sale.geographicScope.scopeType,
      geoCountryCode: sale.geographicScope.countryCode ?? 'CA',
      geoProvinceCode: sale.geographicScope.provinceCode ?? '',
      geoCities: sale.geographicScope.cityNames?.join(', ') ?? '',
      geoRawText: sale.geographicScope.rawText ?? '',
      sourceUrl: sale.sourceUrl ?? '',
    })
    setFormError(null)
    setModalOpen(true)
  }

  const handleSave = async (e: FormEvent) => {
    e.preventDefault()
    setFormError(null)
    setSaving(true)
    try {
      const payload = {
        retailerId: form.retailerId || null,
        title: form.title.trim(),
        description: form.description.trim() || null,
        sourceLanguage: form.sourceLanguage,
        startLocalDateTime: form.startLocalDateTime ? `${form.startLocalDateTime}:00` : null,
        endLocalDateTime: form.endLocalDateTime ? `${form.endLocalDateTime}:00` : null,
        timeZone: form.timeZone || 'America/Toronto',
        discountDescription: form.discountDescription.trim() || null,
        currency: form.currency.trim() || null,
        category: form.category,
        saleChannel: form.saleChannel,
        geographicScope: {
          scopeType: form.geoScopeType,
          countryCode: form.geoCountryCode.trim() || null,
          provinceCode: form.geoProvinceCode.trim() || null,
          cityNames: form.geoCities
            .split(',')
            .map((c) => c.trim())
            .filter(Boolean),
          rawText: form.geoRawText.trim() || null,
        },
        sourceUrl: form.sourceUrl.trim() || null,
        acknowledgeUnknownChannel:
          editingSale?.publicationStatus === 'Published' && form.saleChannel === 'Unknown',
      }

      if (editingSale) {
        await api.admin.sales.update(editingSale.id, payload)
      } else {
        await api.admin.sales.create(payload)
      }

      setModalOpen(false)
      await load()
    } catch (err) {
      setFormError(err instanceof ApiError ? err.message : t('common.error'))
    } finally {
      setSaving(false)
    }
  }

  const handlePublishClick = async (sale: AdminFlashSale) => {
    if (sale.saleChannel === 'Unknown') {
      setUnknownChannelTarget(sale)
      return
    }
    setError(null)
    try {
      await api.admin.sales.publish(sale.id, false)
      await load()
    } catch (err) {
      if (err instanceof ApiError && err.problem.warningCodes?.includes('unknown_sale_channel')) {
        setUnknownChannelTarget(sale)
        return
      }
      setError(err instanceof ApiError ? err.message : t('common.error'))
    }
  }

  const confirmUnknownChannelPublish = async () => {
    if (!unknownChannelTarget) return
    setPublishing(true)
    setError(null)
    try {
      await api.admin.sales.publish(unknownChannelTarget.id, true)
      setUnknownChannelTarget(null)
      await load()
    } catch (err) {
      setError(err instanceof ApiError ? err.message : t('common.error'))
      setUnknownChannelTarget(null)
    } finally {
      setPublishing(false)
    }
  }

  const runAction = async (fn: () => Promise<unknown>) => {
    setError(null)
    try {
      await fn()
      await load()
    } catch (err) {
      setError(err instanceof ApiError ? err.message : t('common.error'))
    }
  }

  return (
    <div>
      <div className="toolbar">
        <h1 style={{ margin: 0 }}>{t('admin.salesTitle')}</h1>
        <div style={{ display: 'flex', gap: '1rem', alignItems: 'center', flexWrap: 'wrap' }}>
          <label className="checkbox-row">
            <input
              type="checkbox"
              checked={includeDeleted}
              onChange={(e) => {
                setIncludeDeleted(e.target.checked)
                setPage(1)
              }}
            />
            {t('admin.showDeleted')}
          </label>
          <button type="button" className="btn btn-primary" onClick={openCreate}>
            {t('admin.addSale')}
          </button>
        </div>
      </div>

      {error && (
        <div className="alert alert-error" role="alert">
          {error}
        </div>
      )}

      <div className="card">
        {loading || !data ? (
          <div className="empty-state">{t('common.loading')}</div>
        ) : data.items.length === 0 ? (
          <div className="empty-state">{t('common.empty')}</div>
        ) : (
          <>
            <div className="table-wrap">
              <table className="table">
                <thead>
                  <tr>
                    <th>Sale</th>
                    <th>Status</th>
                    <th>Dates</th>
                    <th>{t('admin.provenance')}</th>
                    <th>Actions</th>
                  </tr>
                </thead>
                <tbody>
                  {data.items.map((sale) => (
                    <tr key={sale.id} className={sale.isDeleted ? 'row-deleted' : ''}>
                      <td>
                        <div style={{ fontWeight: 600 }}>{sale.title}</div>
                        <div className="sale-meta">
                          {sale.retailerName ?? <em>No retailer</em>} · {categoryLabel(sale.category)}
                        </div>
                        {sale.warnings.length > 0 && (
                          <div className="sale-meta" style={{ color: 'var(--warning-text)' }}>
                            {sale.warnings.join(' ')}
                          </div>
                        )}
                      </td>
                      <td>
                        <div className="badge-row">
                          <PublicationBadge status={sale.publicationStatus} />
                          <LifecycleBadge status={sale.lifecycleStatus} />
                          <ChannelBadge channel={sale.saleChannel} />
                          <VerificationBadge outcome={sale.verificationOutcome} />
                        </div>
                      </td>
                      <td className="sale-meta">
                        <div>{formatUtcInZone(sale.startDateTimeUtc, locale, sale.timeZone) ?? '—'}</div>
                        <div>{formatUtcInZone(sale.endDateTimeUtc, locale, sale.timeZone) ?? '—'}</div>
                      </td>
                      <td className="sale-meta">
                        {sale.sources.length > 0
                          ? sale.sources.map((src) => src.sourceType).join(', ')
                          : '—'}
                      </td>
                      <td>
                        <div className="actions-cell">
                          {!sale.isDeleted ? (
                            <>
                              <button type="button" className="btn btn-secondary btn-sm" onClick={() => openEdit(sale)}>
                                {t('common.edit')}
                              </button>
                              <button
                                type="button"
                                className="btn btn-secondary btn-sm"
                                onClick={() => {
                                  const outcomes = [
                                    'VerifiedActive',
                                    'VerifiedUpcoming',
                                    'ConfirmedExpired',
                                    'DateBasedExpired',
                                    'VerificationFailed',
                                    'NeedsReview',
                                    'StatusUnknown',
                                  ] as const
                                  const answer = window.prompt(
                                    t('admin.verificationOutcomePrompt', { outcomes: outcomes.join(', ') }),
                                    'NeedsReview',
                                  )
                                  if (!answer) return
                                  const outcome = outcomes.find((value) => value === answer)
                                  if (!outcome) {
                                    setError(t('admin.invalidVerificationOutcome', { outcome: answer }))
                                    return
                                  }
                                  const notes = window.prompt(t('admin.verificationNotesPrompt')) ?? ''
                                  void runAction(() => api.admin.sales.verify(sale.id, {
                                    outcome,
                                    notes,
                                  }))
                                }}
                              >
                                Verify
                              </button>
                              {sale.publicationStatus !== 'Published' && (
                                <button
                                  type="button"
                                  className="btn btn-primary btn-sm"
                                  onClick={() => void handlePublishClick(sale)}
                                >
                                  {t('admin.publish')}
                                </button>
                              )}
                              {sale.publicationStatus === 'Published' && (
                                <button
                                  type="button"
                                  className="btn btn-secondary btn-sm"
                                  onClick={() => void runAction(() => api.admin.sales.unpublish(sale.id))}
                                >
                                  {t('admin.unpublish')}
                                </button>
                              )}
                              {sale.publicationStatus !== 'Rejected' && (
                                <button
                                  type="button"
                                  className="btn btn-secondary btn-sm"
                                  onClick={() => void runAction(() => api.admin.sales.reject(sale.id))}
                                >
                                  {t('admin.reject')}
                                </button>
                              )}
                              <button
                                type="button"
                                className="btn btn-danger btn-sm"
                                onClick={() => void runAction(() => api.admin.sales.softDelete(sale.id))}
                              >
                                {t('common.delete')}
                              </button>
                            </>
                          ) : (
                            <button
                              type="button"
                              className="btn btn-secondary btn-sm"
                              onClick={() => void runAction(() => api.admin.sales.restore(sale.id))}
                            >
                              {t('common.restore')}
                            </button>
                          )}
                        </div>
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
            <Pagination page={data.page} totalPages={data.totalPages} onChange={setPage} />
          </>
        )}
      </div>

      {modalOpen && (
        <div className="modal-backdrop" role="dialog" aria-modal="true">
          <div className="card modal-dialog wide">
            <h2 style={{ marginTop: 0 }}>{editingSale ? t('admin.editSale') : t('admin.addSale')}</h2>
            <p className="sale-meta" style={{ marginTop: 0 }}>{t('admin.manualProvenanceNote')}</p>
            {formError && <div className="alert alert-error">{formError}</div>}

            <form onSubmit={(e) => void handleSave(e)} className="form-grid">
              <div className="field" style={{ gridColumn: '1 / -1' }}>
                <label htmlFor="sale-title">Title *</label>
                <input
                  id="sale-title"
                  className="input"
                  value={form.title}
                  onChange={(e) => setForm({ ...form, title: e.target.value })}
                  required
                />
              </div>

              <div className="field">
                <label htmlFor="sale-retailer">{t('public.filterRetailer')} (required to publish)</label>
                <select
                  id="sale-retailer"
                  className="select"
                  value={form.retailerId}
                  onChange={(e) => setForm({ ...form, retailerId: e.target.value })}
                >
                  <option value="">— Optional for Draft —</option>
                  {retailers.map((r) => (
                    <option key={r.id} value={r.id}>
                      {r.name}
                    </option>
                  ))}
                </select>
              </div>

              <div className="field">
                <label htmlFor="sale-cat">{t('public.filterCategory')} *</label>
                <select
                  id="sale-cat"
                  className="select"
                  value={form.category}
                  onChange={(e) => setForm({ ...form, category: e.target.value })}
                >
                  {RETAIL_CATEGORIES.map((key) => (
                    <option key={key} value={key}>
                      {categoryLabel(key)}
                    </option>
                  ))}
                </select>
              </div>

              <div className="field">
                <label htmlFor="sale-channel">{t('public.filterChannel')}</label>
                <select
                  id="sale-channel"
                  className="select"
                  value={form.saleChannel}
                  onChange={(e) => setForm({ ...form, saleChannel: e.target.value as SaleChannel })}
                >
                  <option value="Online">{t('channel.Online')}</option>
                  <option value="Physical">{t('channel.Physical')}</option>
                  <option value="Both">{t('channel.Both')}</option>
                  <option value="Unknown">{t('channel.Unknown')}</option>
                </select>
              </div>

              <div className="field">
                <label htmlFor="sale-lang">Source Language</label>
                <select
                  id="sale-lang"
                  className="select"
                  value={form.sourceLanguage}
                  onChange={(e) => setForm({ ...form, sourceLanguage: e.target.value as SourceLanguage })}
                >
                  <option value="En">English (En)</option>
                  <option value="Fr">Français (Fr)</option>
                  <option value="Unknown">Unknown</option>
                </select>
              </div>

              <div className="field">
                <label htmlFor="sale-discount">Discount Description</label>
                <input
                  id="sale-discount"
                  className="input"
                  value={form.discountDescription}
                  onChange={(e) => setForm({ ...form, discountDescription: e.target.value })}
                />
              </div>

              <div className="field">
                <label htmlFor="sale-tz">{t('public.timeZone')}</label>
                <select
                  id="sale-tz"
                  className="select"
                  value={form.timeZone}
                  onChange={(e) => setForm({ ...form, timeZone: e.target.value })}
                >
                  {COMMON_TIME_ZONES.map((tz) => (
                    <option key={tz} value={tz}>
                      {tz}
                    </option>
                  ))}
                </select>
              </div>

              <div className="field">
                <label htmlFor="sale-start">{t('public.starts')} (local)</label>
                <input
                  id="sale-start"
                  className="input"
                  type="datetime-local"
                  value={form.startLocalDateTime}
                  onChange={(e) => setForm({ ...form, startLocalDateTime: e.target.value })}
                />
              </div>

              <div className="field">
                <label htmlFor="sale-end">{t('public.ends')} (local)</label>
                <input
                  id="sale-end"
                  className="input"
                  type="datetime-local"
                  value={form.endLocalDateTime}
                  onChange={(e) => setForm({ ...form, endLocalDateTime: e.target.value })}
                />
              </div>

              <div className="field" style={{ gridColumn: '1 / -1' }}>
                <label htmlFor="sale-url">Source URL (HTTP/HTTPS)</label>
                <input
                  id="sale-url"
                  className="input"
                  type="url"
                  value={form.sourceUrl}
                  onChange={(e) => setForm({ ...form, sourceUrl: e.target.value })}
                />
              </div>

              <div className="field">
                <label htmlFor="sale-geotype">Geographic Scope</label>
                <select
                  id="sale-geotype"
                  className="select"
                  value={form.geoScopeType}
                  onChange={(e) => setForm({ ...form, geoScopeType: e.target.value as GeographicScopeType })}
                >
                  <option value="Unknown">Unknown</option>
                  <option value="OnlineOnly">Online Only</option>
                  <option value="Country">Country</option>
                  <option value="Province">Province</option>
                  <option value="City">City</option>
                  <option value="MultiRegion">Multi-Region</option>
                  <option value="StoreSpecific">Store Specific</option>
                </select>
              </div>

              <div className="field">
                <label htmlFor="sale-cities">Cities (comma-separated)</label>
                <input
                  id="sale-cities"
                  className="input"
                  placeholder="Montreal, Laval"
                  value={form.geoCities}
                  onChange={(e) => setForm({ ...form, geoCities: e.target.value })}
                />
              </div>

              <div className="field" style={{ gridColumn: '1 / -1' }}>
                <label htmlFor="sale-desc">Description</label>
                <textarea
                  id="sale-desc"
                  className="textarea"
                  value={form.description}
                  onChange={(e) => setForm({ ...form, description: e.target.value })}
                />
              </div>

              <div className="actions-cell" style={{ gridColumn: '1 / -1', justifyContent: 'flex-end' }}>
                <button type="button" className="btn btn-secondary" onClick={() => setModalOpen(false)}>
                  {t('common.cancel')}
                </button>
                <button type="submit" className="btn btn-primary" disabled={saving}>
                  {saving ? t('common.loading') : t('common.save')}
                </button>
              </div>
            </form>
          </div>
        </div>
      )}

      {unknownChannelTarget && (
        <div className="modal-backdrop" role="alertdialog" aria-modal="true" aria-labelledby="unknown-warn-title">
          <div className="card modal-dialog">
            <h2 id="unknown-warn-title" style={{ marginTop: 0 }}>
              {t('admin.unknownChannelWarningTitle')}
            </h2>
            <div className="alert alert-warning">{t('admin.unknownChannelWarningBody')}</div>
            <p className="sale-meta">
              <strong>{unknownChannelTarget.title}</strong>
            </p>
            <div className="actions-cell" style={{ justifyContent: 'flex-end' }}>
              <button
                type="button"
                className="btn btn-secondary"
                onClick={() => setUnknownChannelTarget(null)}
                disabled={publishing}
              >
                {t('common.cancel')}
              </button>
              <button
                type="button"
                className="btn btn-primary"
                onClick={() => void confirmUnknownChannelPublish()}
                disabled={publishing}
              >
                {publishing ? t('common.loading') : t('admin.acknowledgeAndPublish')}
              </button>
            </div>
          </div>
        </div>
      )}
    </div>
  )
}
