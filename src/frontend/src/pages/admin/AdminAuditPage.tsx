import { useEffect, useState } from 'react'
import { api, ApiError } from '../../api/client'
import { formatUtcInZone } from '../../api/formatDate'
import type { AuditLogEntry, PagedResult } from '../../api/types'
import { Pagination } from '../../components/Pagination'
import { useI18n } from '../../i18n/I18nContext'

export function AdminAuditPage() {
  const { locale, t } = useI18n()
  const [data, setData] = useState<PagedResult<AuditLogEntry> | null>(null)
  const [page, setPage] = useState(1)
  const [error, setError] = useState<string | null>(null)

  useEffect(() => {
    let active = true
    setError(null)
    api.admin
      .auditLogs(page, 25)
      .then((resp) => {
        if (active) setData(resp)
      })
      .catch((err) => {
        if (active) setError(err instanceof ApiError ? err.message : t('common.error'))
      })
    return () => {
      active = false
    }
  }, [page, t])

  return (
    <div>
      <h1 style={{ marginTop: 0 }}>{t('admin.auditTitle')}</h1>
      {error && <div className="alert alert-error">{error}</div>}
      <div className="card">
        {!data ? (
          <div className="empty-state">{t('common.loading')}</div>
        ) : data.items.length === 0 ? (
          <div className="empty-state">{t('common.empty')}</div>
        ) : (
          <>
            <div className="table-wrap">
              <table className="table">
                <thead>
                  <tr>
                    <th>Time (America/Toronto)</th>
                    <th>Action</th>
                    <th>Entity</th>
                    <th>Actor</th>
                    <th>Details</th>
                  </tr>
                </thead>
                <tbody>
                  {data.items.map((log) => (
                    <tr key={log.id}>
                      <td>{formatUtcInZone(log.occurredAtUtc, locale, 'America/Toronto')}</td>
                      <td><strong>{log.action}</strong></td>
                      <td className="sale-meta">
                        {log.entityType} {log.entityId ? `(${log.entityId.slice(0, 8)}…)` : ''}
                      </td>
                      <td className="sale-meta">{log.actorEmail ?? '—'}</td>
                      <td className="sale-meta" style={{ maxWidth: '300px', wordBreak: 'break-word' }}>
                        {log.detailsJson ?? '—'}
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
    </div>
  )
}
