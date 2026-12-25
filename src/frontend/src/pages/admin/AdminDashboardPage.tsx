import { useEffect, useState } from 'react'
import { api, ApiError } from '../../api/client'
import { formatUtcInZone } from '../../api/formatDate'
import type { DashboardSummary } from '../../api/types'
import { useI18n } from '../../i18n/I18nContext'

export function AdminDashboardPage() {
  const { locale, t } = useI18n()
  const [summary, setSummary] = useState<DashboardSummary | null>(null)
  const [error, setError] = useState<string | null>(null)

  useEffect(() => {
    let active = true
    api.admin
      .dashboard()
      .then((data) => {
        if (active) setSummary(data)
      })
      .catch((err) => {
        if (active) setError(err instanceof ApiError ? err.message : t('common.error'))
      })
    return () => {
      active = false
    }
  }, [t])

  if (error) return <div className="alert alert-error">{error}</div>
  if (!summary) return <div className="empty-state">{t('common.loading')}</div>

  const stats = [
    { label: t('admin.metrics.publishedSales'), value: summary.publishedSales },
    { label: t('admin.metrics.activeSales'), value: summary.activeSales },
    { label: t('admin.metrics.upcomingSales'), value: summary.upcomingSales },
    { label: t('admin.metrics.expiredSales'), value: summary.expiredSales },
    { label: t('admin.metrics.unknownSales'), value: summary.unknownSales },
    { label: t('admin.metrics.pendingReview'), value: summary.pendingReview },
    { label: t('admin.metrics.ingestionRecords'), value: summary.totalIngestionRecords },
    { label: t('admin.metrics.retailers'), value: summary.totalRetailers },
  ]

  return (
    <div>
      <h1 style={{ marginTop: 0 }}>{t('admin.dashboardTitle')}</h1>

      <div className="stat-grid">
        {stats.map((item) => (
          <div key={item.label} className="stat-card">
            <div className="stat-value">{item.value}</div>
            <div className="stat-label">{item.label}</div>
          </div>
        ))}
      </div>

      <section className="card">
        <h2 style={{ marginTop: 0, fontSize: '1.1rem' }}>{t('admin.recentActivity')}</h2>
        {summary.recentAuditLogs.length === 0 ? (
          <p className="sale-meta">{t('common.empty')}</p>
        ) : (
          <div className="table-wrap">
            <table className="table">
              <thead>
                <tr>
                  <th>Time (America/Toronto)</th>
                  <th>Action</th>
                  <th>Entity</th>
                  <th>Actor</th>
                </tr>
              </thead>
              <tbody>
                {summary.recentAuditLogs.map((log) => (
                  <tr key={log.id}>
                    <td>{formatUtcInZone(log.occurredAtUtc, locale, 'America/Toronto')}</td>
                    <td>{log.action}</td>
                    <td>{log.entityType}</td>
                    <td>{log.actorEmail ?? '—'}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </section>
    </div>
  )
}
