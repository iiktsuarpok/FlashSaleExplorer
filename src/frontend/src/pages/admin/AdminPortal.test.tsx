import { render, screen, waitFor } from '@testing-library/react'
import { userEvent } from '@testing-library/user-event'
import { MemoryRouter } from 'react-router-dom'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import { AuthProvider } from '../../api/AuthContext'
import { api } from '../../api/client'
import { I18nProvider } from '../../i18n/I18nContext'
import { AdminLoginPage } from './AdminLoginPage'
import { AdminSalesPage } from './AdminSalesPage'

describe('Admin portal flows', () => {
  beforeEach(() => {
    window.localStorage.setItem('fse_locale', 'en')
    vi.restoreAllMocks()
  })

  it('submits admin login credentials', async () => {
    vi.spyOn(api.auth, 'me').mockRejectedValue({ status: 401 })
    const loginSpy = vi.spyOn(api.auth, 'login').mockResolvedValue({
      userId: 'u1',
      email: 'admin@example.ca',
      roles: ['Administrator'],
    })

    const user = userEvent.setup()
    render(
      <I18nProvider>
        <AuthProvider>
          <MemoryRouter>
            <AdminLoginPage />
          </MemoryRouter>
        </AuthProvider>
      </I18nProvider>,
    )

    await user.type(screen.getByLabelText('Email'), 'admin@example.ca')
    await user.type(screen.getByLabelText('Password'), 'Strong!Password123')
    await user.click(screen.getByRole('button', { name: 'Sign In' }))

    await waitFor(() => expect(loginSpy).toHaveBeenCalledWith('admin@example.ca', 'Strong!Password123'))
  })

  it('shows explicit warning dialog before publishing a sale with Unknown channel', async () => {
    vi.spyOn(api.admin.retailers, 'list').mockResolvedValue([])
    vi.spyOn(api.admin.sales, 'list').mockResolvedValue({
      items: [
        {
          id: 'sale-1',
          retailerId: 'ret-1',
          retailerName: 'Tech Nord',
          title: 'Channel TBD Sale',
          sourceLanguage: 'En',
          category: 'electronics',
          saleChannel: 'Unknown',
          geographicScope: { scopeType: 'Unknown' },
          lifecycleStatus: 'Unknown',
          publicationStatus: 'Draft',
          verificationOutcome: 'NotVerified',
          createdAtUtc: '2026-12-24T12:00:00Z',
          updatedAtUtc: '2026-12-24T12:00:00Z',
          isDeleted: false,
          warnings: [],
          sources: [],
          verificationHistory: [],
        },
      ],
      page: 1,
      pageSize: 20,
      totalCount: 1,
      totalPages: 1,
      sort: 'updated_desc',
    })

    const publishSpy = vi.spyOn(api.admin.sales, 'publish').mockResolvedValue({} as never)

    const user = userEvent.setup()
    render(
      <I18nProvider>
        <AdminSalesPage />
      </I18nProvider>,
    )

    await waitFor(() => expect(screen.getByText('Channel TBD Sale')).toBeInTheDocument())
    await user.click(screen.getByRole('button', { name: 'Publish' }))

    expect(screen.getByRole('alertdialog')).toBeInTheDocument()
    expect(screen.getByText('Unknown Sale Channel Warning')).toBeInTheDocument()
    expect(publishSpy).not.toHaveBeenCalled()

    await user.click(screen.getByRole('button', { name: 'Acknowledge & Publish' }))
    await waitFor(() => expect(publishSpy).toHaveBeenCalledWith('sale-1', true))
  })
})
