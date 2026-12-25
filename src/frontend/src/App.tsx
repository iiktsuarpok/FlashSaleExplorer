import { BrowserRouter, Route, Routes } from 'react-router-dom'
import { AuthProvider } from './api/AuthContext'
import { Layout } from './components/Layout'
import { I18nProvider } from './i18n/I18nContext'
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
              <Route path="*" element={<PublicHomePage />} />
            </Route>
          </Routes>
        </BrowserRouter>
      </AuthProvider>
    </I18nProvider>
  )
}

export default App
