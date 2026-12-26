import { BrowserRouter, Route, Routes } from 'react-router-dom'
import { AuthProvider } from './api/AuthContext'
import { Layout } from './components/Layout'
import { I18nProvider } from './i18n/I18nContext'
import { AdminAuditPage } from './pages/admin/AdminAuditPage'
import { AdminDashboardPage } from './pages/admin/AdminDashboardPage'
import { AdminLayout } from './pages/admin/AdminLayout'
import { AdminLoginPage } from './pages/admin/AdminLoginPage'
import { AdminRetailersPage } from './pages/admin/AdminRetailersPage'
import { AdminReviewPage } from './pages/admin/AdminReviewPage'
import { AdminSalesPage } from './pages/admin/AdminSalesPage'
import { PublicHomePage } from './pages/public/PublicHomePage'
import { SaleDetailPage } from './pages/public/SaleDetailPage'

export function App() {
  return (
    <I18nProvider>
      <AuthProvider>
        <BrowserRouter>
          <Routes>
            <Route element={<Layout />}>
              <Route path="/" element={<PublicHomePage />} />
              <Route path="/sales/:id" element={<SaleDetailPage />} />
              <Route path="/admin/login" element={<AdminLoginPage />} />
              <Route path="/admin" element={<AdminLayout />}>
                <Route index element={<AdminDashboardPage />} />
                <Route path="retailers" element={<AdminRetailersPage />} />
                <Route path="sales" element={<AdminSalesPage />} />
                <Route path="review" element={<AdminReviewPage />} />
                <Route path="audit" element={<AdminAuditPage />} />
              </Route>
              <Route path="*" element={<PublicHomePage />} />
            </Route>
          </Routes>
        </BrowserRouter>
      </AuthProvider>
    </I18nProvider>
  )
}

export default App
