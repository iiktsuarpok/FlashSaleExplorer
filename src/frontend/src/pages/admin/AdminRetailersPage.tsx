import { useCallback, useEffect, useState, type FormEvent } from 'react'
import { api, ApiError } from '../../api/client'
import { RETAIL_CATEGORIES, type Retailer, type RetailerUpsertRequest } from '../../api/types'
import { RetailerLogo } from '../../components/RetailerLogo'
import { useI18n } from '../../i18n/I18nContext'

const EMPTY_FORM: RetailerUpsertRequest = {
  name: '',
  slug: '',
  website: '',
  logoUrl: '',
  description: '',
  businessCategory: 'general_retail',
  country: 'CA',
  isActive: true,
}

export function AdminRetailersPage() {
  const { t, categoryLabel } = useI18n()
  const [retailers, setRetailers] = useState<Retailer[]>([])
  const [includeDeleted, setIncludeDeleted] = useState(false)
  const [loading, setLoading] = useState(true)
  const [error, setError] = useState<string | null>(null)

  const [editingId, setEditingId] = useState<string | null>(null)
  const [modalOpen, setModalOpen] = useState(false)
  const [form, setForm] = useState<RetailerUpsertRequest>(EMPTY_FORM)
  const [formError, setFormError] = useState<string | null>(null)
  const [saving, setSaving] = useState(false)

  const load = useCallback(async () => {
    setLoading(true)
    setError(null)
    try {
      setRetailers(await api.admin.retailers.list(includeDeleted))
    } catch (err) {
      setError(err instanceof ApiError ? err.message : t('common.error'))
    } finally {
      setLoading(false)
    }
  }, [includeDeleted, t])

  useEffect(() => {
    void load()
  }, [load])

  const openCreate = () => {
    setEditingId(null)
    setForm(EMPTY_FORM)
    setFormError(null)
    setModalOpen(true)
  }

  const openEdit = (r: Retailer) => {
    setEditingId(r.id)
    setForm({
      name: r.name,
      slug: r.slug,
      website: r.website,
      logoUrl: r.logoUrl ?? '',
      description: r.description ?? '',
      businessCategory: r.businessCategory,
      country: r.country,
      isActive: r.isActive,
    })
    setFormError(null)
    setModalOpen(true)
  }

  const handleSave = async (e: FormEvent) => {
    e.preventDefault()
    setFormError(null)
    setSaving(true)
    try {
      const payload: RetailerUpsertRequest = {
        ...form,
        slug: form.slug?.trim() || null,
        logoUrl: form.logoUrl?.trim() || null,
        description: form.description?.trim() || null,
        country: form.country?.trim() || 'CA',
      }
      if (editingId) {
        await api.admin.retailers.update(editingId, payload)
      } else {
        await api.admin.retailers.create(payload)
      }
      setModalOpen(false)
      await load()
    } catch (err) {
      setFormError(err instanceof ApiError ? err.message : t('common.error'))
    } finally {
      setSaving(false)
    }
  }

  const handleSoftDelete = async (id: string) => {
    try {
      await api.admin.retailers.softDelete(id)
      await load()
    } catch (err) {
      setError(err instanceof ApiError ? err.message : t('common.error'))
    }
  }

  const handleRestore = async (id: string) => {
    try {
      await api.admin.retailers.restore(id)
      await load()
    } catch (err) {
      setError(err instanceof ApiError ? err.message : t('common.error'))
    }
  }

  return (
    <div>
      <div className="toolbar">
        <h1 style={{ margin: 0 }}>{t('admin.retailersTitle')}</h1>
        <div style={{ display: 'flex', gap: '1rem', alignItems: 'center', flexWrap: 'wrap' }}>
          <label className="checkbox-row">
            <input
              type="checkbox"
              checked={includeDeleted}
              onChange={(e) => setIncludeDeleted(e.target.checked)}
            />
            {t('admin.showDeleted')}
          </label>
          <button type="button" className="btn btn-primary" onClick={openCreate}>
            {t('admin.addRetailer')}
          </button>
        </div>
      </div>

      {error && <div className="alert alert-error">{error}</div>}

      <div className="card">
        {loading ? (
          <div className="empty-state">{t('common.loading')}</div>
        ) : retailers.length === 0 ? (
          <div className="empty-state">{t('common.empty')}</div>
        ) : (
          <div className="table-wrap">
            <table className="table">
              <thead>
                <tr>
                  <th>Retailer</th>
                  <th>Slug</th>
                  <th>{t('public.filterCategory')}</th>
                  <th>Country</th>
                  <th>Status</th>
                  <th>Actions</th>
                </tr>
              </thead>
              <tbody>
                {retailers.map((r) => (
                  <tr key={r.id} className={r.isDeleted ? 'row-deleted' : ''}>
                    <td>
                      <div style={{ display: 'flex', alignItems: 'center', gap: '0.6rem' }}>
                        <RetailerLogo src={r.logoUrl} alt={r.name} size={32} />
                        <div>
                          <div style={{ fontWeight: 600 }}>{r.name}</div>
                          <a href={r.website} target="_blank" rel="noopener noreferrer" className="sale-meta">
                            {r.website}
                          </a>
                        </div>
                      </div>
                    </td>
                    <td>{r.slug}</td>
                    <td>{categoryLabel(r.businessCategory)}</td>
                    <td>{r.country}</td>
                    <td>
                      {r.isDeleted ? (
                        <span className="badge badge-lifecycle-expired">Deleted</span>
                      ) : r.isActive ? (
                        <span className="badge badge-lifecycle-active">Active</span>
                      ) : (
                        <span className="badge badge-lifecycle-unknown">Inactive</span>
                      )}
                    </td>
                    <td>
                      <div className="actions-cell">
                        {!r.isDeleted ? (
                          <>
                            <button type="button" className="btn btn-secondary btn-sm" onClick={() => openEdit(r)}>
                              {t('common.edit')}
                            </button>
                            <button
                              type="button"
                              className="btn btn-danger btn-sm"
                              onClick={() => void handleSoftDelete(r.id)}
                            >
                              {t('common.delete')}
                            </button>
                          </>
                        ) : (
                          <button
                            type="button"
                            className="btn btn-secondary btn-sm"
                            onClick={() => void handleRestore(r.id)}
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
        )}
      </div>

      {modalOpen && (
        <div className="modal-backdrop" role="dialog" aria-modal="true">
          <div className="card modal-dialog">
            <h2 style={{ marginTop: 0 }}>{editingId ? t('admin.editRetailer') : t('admin.addRetailer')}</h2>
            {formError && <div className="alert alert-error">{formError}</div>}
            <form onSubmit={(e) => void handleSave(e)} className="form-grid">
              <div className="field">
                <label htmlFor="ret-name">Name *</label>
                <input
                  id="ret-name"
                  className="input"
                  value={form.name}
                  onChange={(e) => setForm({ ...form, name: e.target.value })}
                  required
                />
              </div>

              <div className="field">
                <label htmlFor="ret-slug">Slug (optional)</label>
                <input
                  id="ret-slug"
                  className="input"
                  value={form.slug ?? ''}
                  onChange={(e) => setForm({ ...form, slug: e.target.value })}
                />
              </div>

              <div className="field" style={{ gridColumn: '1 / -1' }}>
                <label htmlFor="ret-site">Website (HTTP/HTTPS) *</label>
                <input
                  id="ret-site"
                  className="input"
                  type="url"
                  value={form.website}
                  onChange={(e) => setForm({ ...form, website: e.target.value })}
                  required
                />
              </div>

              <div className="field" style={{ gridColumn: '1 / -1' }}>
                <label htmlFor="ret-logo">Logo URL (HTTPS only, optional)</label>
                <input
                  id="ret-logo"
                  className="input"
                  type="url"
                  value={form.logoUrl ?? ''}
                  onChange={(e) => setForm({ ...form, logoUrl: e.target.value })}
                />
              </div>

              <div className="field">
                <label htmlFor="ret-cat">{t('public.filterCategory')} *</label>
                <select
                  id="ret-cat"
                  className="select"
                  value={form.businessCategory}
                  onChange={(e) => setForm({ ...form, businessCategory: e.target.value })}
                >
                  {RETAIL_CATEGORIES.map((key) => (
                    <option key={key} value={key}>
                      {categoryLabel(key)}
                    </option>
                  ))}
                </select>
              </div>

              <div className="field">
                <label htmlFor="ret-country">Country (ISO-2)</label>
                <input
                  id="ret-country"
                  className="input"
                  maxLength={2}
                  value={form.country ?? 'CA'}
                  onChange={(e) => setForm({ ...form, country: e.target.value })}
                />
              </div>

              <div className="field" style={{ gridColumn: '1 / -1' }}>
                <label htmlFor="ret-desc">Description</label>
                <textarea
                  id="ret-desc"
                  className="textarea"
                  value={form.description ?? ''}
                  onChange={(e) => setForm({ ...form, description: e.target.value })}
                />
              </div>

              <label className="checkbox-row" style={{ gridColumn: '1 / -1' }}>
                <input
                  type="checkbox"
                  checked={form.isActive}
                  onChange={(e) => setForm({ ...form, isActive: e.target.checked })}
                />
                Active
              </label>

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
    </div>
  )
}
