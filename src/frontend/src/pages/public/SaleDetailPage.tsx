import { useEffect, useState } from 'react'
import { Link, useParams } from 'react-router-dom'
import { api, ApiError } from '../../api/client'
import { formatUtcInZone } from '../../api/formatDate'
import type { PublicFlashSaleDetail } from '../../api/types'
import { ChannelBadge, LifecycleBadge, VerificationBadge } from '../../components/Badges'
import { RetailerLogo } from '../../components/RetailerLogo'
import { useI18n } from '../../i18n/I18nContext'

export function SaleDetailPage() {
  const { id } = useParams<{ id: string }>()
  const { locale, t, categoryLabel } = useI18n()
  const [sale, setSale] = useState<PublicFlashSaleDetail | null>(null)
  const [loading, setLoading] = useState(true)
  const [error, setError] = useState<string | null>(null)

  useEffect(() => {
    if (!id) return
    let active = true
    setLoading(true)
    setError(null)
    api.public
      .saleDetail(id)
      .then((detail) => {
        if (active) setSale(detail)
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
  }, [id, t])

  if (loading) {
    return <div className="empty-state">{t('common.loading')}</div>
  }

  if (error || !sale) {
    return (
      <div className="card">
        <div className="alert alert-error">{error ?? t('common.empty')}</div>
        <Link to="/" className="btn btn-secondary">
          {t('common.back')}
        </Link>
      </div>
    )
  }

  const start = formatUtcInZone(sale.startDateTimeUtc, locale, sale.timeZone)
  const end = formatUtcInZone(sale.endDateTimeUtc, locale, sale.timeZone)
  const verifiedAt = formatUtcInZone(sale.lastVerifiedAtUtc, locale, sale.timeZone)

  const geoParts = [
    sale.geographicScope.scopeType !== 'Unknown' ? sale.geographicScope.scopeType : null,
    sale.geographicScope.cityNames?.length ? sale.geographicScope.cityNames.join(', ') : null,
    sale.geographicScope.provinceCode,
    sale.geographicScope.countryCode,
    sale.geographicScope.rawText,
  ].filter(Boolean)

  return (
    <div>
      <p style={{ marginTop: 0 }}>
        <Link to="/">← {t('common.back')}</Link>
      </p>

      <article className="card">
        <div className="sale-card-header" style={{ marginBottom: '1rem' }}>
          <RetailerLogo src={sale.retailerLogoUrl} alt={sale.retailerName} size={64} />
          <div>
            <div className="sale-card-retailer">{sale.retailerName}</div>
            <h1 style={{ margin: '0.15rem 0 0', fontSize: 'clamp(1.35rem, 2.5vw, 1.9rem)' }}>{sale.title}</h1>
            <div className="sale-meta">{categoryLabel(sale.category)}</div>
          </div>
        </div>

        <div className="badge-row" style={{ marginBottom: '1rem' }}>
          <LifecycleBadge status={sale.lifecycleStatus} />
          <ChannelBadge channel={sale.saleChannel} />
          <VerificationBadge outcome={sale.verificationOutcome} />
        </div>

        {sale.discountDescription && (
          <p className="sale-discount" style={{ fontSize: '1.15rem', marginBottom: '1rem' }}>
            {sale.discountDescription}
          </p>
        )}

        {sale.description && (
          <div style={{ marginBottom: '1.25rem' }}>
            <p style={{ margin: '0 0 0.25rem', whiteSpace: 'pre-wrap' }} lang={sale.sourceLanguage === 'Fr' ? 'fr' : sale.sourceLanguage === 'En' ? 'en' : undefined}>
              {sale.description}
            </p>
            <div className="sale-meta">
              {t('public.sourceLanguage')}: {sale.sourceLanguage}
            </div>
          </div>
        )}

        <div className="detail-grid">
          <div className="card" style={{ boxShadow: 'none', background: 'var(--surface-muted)' }}>
            <div className="stat-label">{t('public.period')}</div>
            {!start && !end ? (
              <div>{t('public.datesUnknown')}</div>
            ) : (
              <>
                {start && (
                  <div>
                    <strong>{t('public.starts')}:</strong> {start}
                  </div>
                )}
                {end && (
                  <div>
                    <strong>{t('public.ends')}:</strong> {end}
                  </div>
                )}
              </>
            )}
            {sale.timeZone && (
              <div className="sale-meta">
                {t('public.timeZone')}: {sale.timeZone}
              </div>
            )}
          </div>

          <div className="card" style={{ boxShadow: 'none', background: 'var(--surface-muted)' }}>
            <div className="stat-label">{t('public.geography')}</div>
            <div>{geoParts.length > 0 ? geoParts.join(' · ') : t('common.notSpecified')}</div>
          </div>

          <div className="card" style={{ boxShadow: 'none', background: 'var(--surface-muted)' }}>
            <div className="stat-label">{t('public.verificationStatus')}</div>
            <div>
              <VerificationBadge outcome={sale.verificationOutcome} />
            </div>
            {verifiedAt && (
              <div className="sale-meta" style={{ marginTop: '0.25rem' }}>
                {t('public.lastVerified')}: {verifiedAt}
              </div>
            )}
          </div>
        </div>

        <div className="badge-row" style={{ marginTop: '1.25rem' }}>
          {sale.sourceUrl && (
            <a
              href={sale.sourceUrl}
              target="_blank"
              rel="noopener noreferrer"
              className="btn btn-primary"
            >
              {t('public.sourceLink')}
            </a>
          )}
          <a
            href={sale.retailerWebsite}
            target="_blank"
            rel="noopener noreferrer"
            className="btn btn-secondary"
          >
            {t('public.retailerSite')}
          </a>
        </div>
      </article>
    </div>
  )
}
