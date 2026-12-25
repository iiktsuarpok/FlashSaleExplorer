import { useI18n } from '../i18n/I18nContext'

interface PaginationProps {
  page: number
  totalPages: number
  onChange: (nextPage: number) => void
}

export function Pagination({ page, totalPages, onChange }: PaginationProps) {
  const { t } = useI18n()
  if (totalPages <= 1) return null

  return (
    <nav className="pagination" aria-label="Pagination">
      <button
        type="button"
        className="btn btn-secondary"
        disabled={page <= 1}
        onClick={() => onChange(page - 1)}
      >
        {t('common.previous')}
      </button>
      <span className="pagination-info">{t('common.pageOf', { page, totalPages })}</span>
      <button
        type="button"
        className="btn btn-secondary"
        disabled={page >= totalPages}
        onClick={() => onChange(page + 1)}
      >
        {t('common.next')}
      </button>
    </nav>
  )
}
