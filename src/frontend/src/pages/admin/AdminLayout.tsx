import { NavLink, Navigate, Outlet } from 'react-router-dom'
import { useAuth } from '../../api/AuthContext'
import { useI18n } from '../../i18n/I18nContext'

export function AdminLayout() {
  const { user, loading } = useAuth()
  const { t } = useI18n()

  if (loading) {
    return <div className="empty-state">{t('common.loading')}</div>
  }

  if (!user) {
    return <Navigate to="/admin/login" replace />
  }

  return (
    <div>
      <nav className="admin-subnav" aria-label="Administration navigation">
        <NavLink to="/admin" end className="nav-link">
          {t('nav.dashboard')}
        </NavLink>
        <NavLink to="/admin/retailers" className="nav-link">
          {t('nav.retailers')}
        </NavLink>
        <NavLink to="/admin/sales" className="nav-link">
          {t('nav.manageSales')}
        </NavLink>
        <NavLink to="/admin/review" className="nav-link">
          {t('nav.reviewQueue')}
        </NavLink>
        <NavLink to="/admin/audit" className="nav-link">
          {t('nav.auditLog')}
        </NavLink>
      </nav>
      <Outlet />
    </div>
  )
}
