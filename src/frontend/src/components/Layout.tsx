import { Link, NavLink, Outlet } from 'react-router-dom'
import { useAuth } from '../api/AuthContext'
import { useI18n } from '../i18n/I18nContext'

export function Layout() {
  const { locale, setLocale, t } = useI18n()
  const { user, logout } = useAuth()

  return (
    <div className="app-shell">
      <header className="site-header">
        <div className="container header-inner">
          <Link to="/" className="brand">
            <span className="brand-mark" aria-hidden="true">⚡</span>
            <span>{t('brand')}</span>
          </Link>

          <nav className="main-nav" aria-label="Main navigation">
            <NavLink to="/" end className="nav-link">
              {t('nav.sales')}
            </NavLink>
            <NavLink to={user ? '/admin' : '/admin/login'} className="nav-link">
              {t('nav.admin')}
            </NavLink>
            {user && (
              <button type="button" className="btn btn-ghost btn-sm" onClick={() => void logout()}>
                {t('nav.logout')}
              </button>
            )}
            <div className="lang-switch" role="group" aria-label="Language">
              <button
                type="button"
                className={`lang-btn ${locale === 'en' ? 'active' : ''}`}
                aria-pressed={locale === 'en'}
                onClick={() => setLocale('en')}
              >
                EN
              </button>
              <button
                type="button"
                className={`lang-btn ${locale === 'fr' ? 'active' : ''}`}
                aria-pressed={locale === 'fr'}
                onClick={() => setLocale('fr')}
              >
                FR
              </button>
            </div>
          </nav>
        </div>
      </header>

      <main className="container main-content">
        <Outlet />
      </main>

      <footer className="site-footer">
        <div className="container">
          <p>{t('footer.note')}</p>
        </div>
      </footer>
    </div>
  )
}
