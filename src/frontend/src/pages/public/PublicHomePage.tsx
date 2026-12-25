import { useEffect, useState } from 'react'
import { Link, useSearchParams } from 'react-router-dom'
import { api, ApiError } from '../../api/client'
import { formatUtcInZone } from '../../api/formatDate'
import { RETAIL_CATEGORIES, type PagedResult, type PublicFlashSaleCard, type PublicRetailer } from '../../api/types'
import { ChannelBadge, LifecycleBadge } from '../../components/Badges'
import { Pagination } from '../../components/Pagination'
import { RetailerLogo } from '../../components/RetailerLogo'
import { useI18n } from '../../i18n/I18nContext'

export function PublicHomePage() {
  const { locale, t, categoryLabel } = useI18n()
  const [searchParams, setSearchParams] = useSearchParams()

  const search = searchParams.get('search') ?? ''
  const retailerId = searchParams.get('retailerId') ?? ''
  const category = searchParams.get('category') ?? ''
  const channel = searchParams.get('channel') ?? ''
  const status = searchParams.get('status') ?? ''
  const page = Math.max(1, Number(searchParams.get('page') ?? '1') || 1)

  const [searchDraft, setSearchDraft] = useState(search)
  const [retailers, setRetailers] = useState<PublicRetailer[]>([])
  const [data, setData] = useState<PagedResult<PublicFlashSaleCard> | null>(null)
  const [loading, setLoading] = useState(true)
  const [error, setError] = useState<string | null>(null)

  useEffect(() => {
    setSearchDraft(search)
  }, [search])

  useEffect(() => {
    let active = true
    api.public
      .retailers()
      .then((list) => {
        if (active) setRetailers(list)
      })
      .catch(() => {
        // Filter list failure shouldn't block browsing sales.
      })
    return () => {
      active = false
    }
  }, [])

  useEffect(() => {
    let active = true
    setLoading(true)
    setError(null)
    api.public
      .sales({ search, retailerId, category, channel, status, page, pageSize: 12 })
      .then((result) => {
        if (active) setData(result)
      })
      .catch((err) => {
        if (active) setError(err instanceof ApiError ? err.message : t('common.error'))
      })
      .finally(() => {
        if (active) setLoading(false)
      })
    return () => {
      active = false
    }
  }, [search, retailerId, category, channel, status, page, t])

  const updateParam = (key: string, value: string, resetPage = true) => {
    const next = new URLSearchParams(searchParams)
    if (value) {
      next.set(key, value)
    } else {
      next.delete(key)
    }
    if (resetPage) {
      next.delete('page')
    }
    setSearchParams(next)
  }

  const hasFilters = Boolean(search || retailerId || category || channel || status)

  return (
    <div>
      <section className="hero">
        <h1>{t('public.heroTitle')}</h1>
        <p>{t('public.heroSubtitle')}</p>
      </section>

      <section className="card" style={{ marginBottom: '1.25rem' }}>
        <form
          className="filters-panel"
          style={{ marginBottom: 0 }}
          onSubmit={(e) => {
            e.preventDefault()
            updateParam('search', searchDraft.trim())
          }}
        >
          <div className="field">
            <label htmlFor="pub-search">{t('public.searchPlaceholder')}</label>
            <div style={{ display: 'flex', gap: '0.4rem' }}>
              <input
                id="pub-search"
                className="input"
                type="search"
                placeholder={t('public.searchPlaceholder')}
                value={searchDraft}
                onChange={(e) => setSearchDraft(e.target.value)}
              />
              <button type="submit" className="btn btn-primary btn-sm">
                OK
              </button>
            </div>
          </div>

          <div className="field">
            <label htmlFor="pub-retailer">{t('public.filterRetailer')}</label>
            <select
              id="pub-retailer"
              className="select"
              value={retailerId}
              onChange={(e) => updateParam('retailerId', e.target.value)}
            >
              <option value="">{t('common.all')}</option>
              {retailers.map((r) => (
                <option key={r.id} value={r.id}>
                  {r.name}
                </option>
              ))}
            </select>
          </div>

          <div className="field">
            <label htmlFor="pub-category">{t('public.filterCategory')}</label>
            <select
              id="pub-category"
              className="select"
              value={category}
              onChange={(e) => updateParam('category', e.target.value)}
            >
              <option value="">{t('common.all')}</option>
              {RETAIL_CATEGORIES.map((key) => (
                <option key={key} value={key}>
                  {categoryLabel(key)}
                </option>
              ))}
            </select>
          </div>

          <div className="field">
            <label htmlFor="pub-channel">{t('public.filterChannel')}</label>
            <select
              id="pub-channel"
              className="select"
              value={channel}
              onChange={(e) => updateParam('channel', e.target.value)}
            >
              <option value="">{t('common.all')}</option>
              <option value="Online">{t('channel.Online')}</option>
              <option value="Physical">{t('channel.Physical')}</option>
              <option value="Both">{t('channel.Both')}</option>
            </select>
          </div>

          <div className="field">
            <label htmlFor="pub-status">{t('public.filterStatus')}</label>
            <select
              id="pub-status"
              className="select"
              value={status}
              onChange={(e) => updateParam('status', e.target.value)}
            >
              <option value="">{t('public.statusDefault')}</option>
              <option value="Active">{t('lifecycle.Active')}</option>
              <option value="Upcoming">{t('lifecycle.Upcoming')}</option>
              <option value="Expired">{t('lifecycle.Expired')}</option>
            </select>
          </div>
        </form>

        {hasFilters && (
          <div style={{ marginTop: '0.75rem' }}>
            <button type="button" className="btn btn-ghost btn-sm" onClick={() => setSearchParams({})}>
              {t('public.clearFilters')}
            </button>
          </div>
        )}
      </section>

      {error && <div className="alert alert-error">{error}</div>}

      {loading && <div className="empty-state">{t('common.loading')}</div>}

      {!loading && data && (
        <>
          <div className="results-bar">
            <span>{t('public.resultsCount', { count: data.totalCount })}</span>
            <span>
              {t('public.sortLabel')}: {t(`public.sorts.${data.sort}`)}
            </span>
          </div>

          {data.items.length === 0 ? (
            <div className="card empty-state">
              <p style={{ margin: '0 0 0.25rem', fontWeight: 600 }}>{t('common.empty')}</p>
              <p style={{ margin: 0 }}>{t('public.noSalesHint')}</p>
            </div>
          ) : (
            <div className="sale-grid">
              {data.items.map((sale) => {
                const start = formatUtcInZone(sale.startDateTimeUtc, locale, sale.timeZone)
                const end = formatUtcInZone(sale.endDateTimeUtc, locale, sale.timeZone)
                return (
                  <article key={sale.id} className="card sale-card">
                    <div className="sale-card-header">
                      <RetailerLogo src={sale.retailerLogoUrl} alt={sale.retailerName} />
                      <div>
                        <div className="sale-card-retailer">{sale.retailerName}</div>
                        <div className="sale-meta">{categoryLabel(sale.category)}</div>
                      </div>
                    </div>

                    <h2 className="sale-card-title">
                      <Link to={`/sales/${sale.id}`}>{sale.title}</Link>
                    </h2>

                    {sale.discountDescription && <p className="sale-discount">{sale.discountDescription}</p>}

                    <div className="badge-row">
                      <LifecycleBadge status={sale.lifecycleStatus} />
                      <ChannelBadge channel={sale.saleChannel} />
                    </div>

                    <p className="sale-meta">
                      {!start && !end
                        ? t('public.datesUnknown')
                        : `${start ? `${t('public.starts')}: ${start}` : ''}${start && end ? ' · ' : ''}${
                            end ? `${t('public.ends')}: ${end}` : ''
                          }`}
                    </p>

                    <div className="sale-card-footer">
                      <Link to={`/sales/${sale.id}`} className="btn btn-secondary btn-sm">
                        {t('public.viewDetails')}
                      </Link>
                    </div>
                  </article>
                )
              })}
            </div>
          )}

          <Pagination
            page={data.page}
            totalPages={data.totalPages}
            onChange={(nextPage) => updateParam('page', String(nextPage), false)}
          />
        </>
      )}
    </div>
  )
}
