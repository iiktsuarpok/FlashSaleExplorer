import { render, screen, waitFor } from '@testing-library/react'
import { userEvent } from '@testing-library/user-event'
import { MemoryRouter } from 'react-router-dom'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import { api } from '../../api/client'
import { I18nProvider } from '../../i18n/I18nContext'
import { PublicHomePage } from './PublicHomePage'

describe('PublicHomePage', () => {
  beforeEach(() => {
    window.localStorage.setItem('fse_locale', 'en')
    vi.restoreAllMocks()
  })

  it('loads sales, renders fallback logo, and filters by Expired status', async () => {
    vi.spyOn(api.public, 'retailers').mockResolvedValue([
      {
        id: 'r1',
        name: 'Tech Nord',
        slug: 'tech-nord',
        website: 'https://technord.example.ca',
        businessCategory: 'electronics',
        country: 'CA',
      },
    ])

    const salesSpy = vi.spyOn(api.public, 'sales').mockResolvedValue({
      items: [
        {
          id: 's1',
          retailerId: 'r1',
          retailerName: 'Tech Nord',
          retailerSlug: 'tech-nord',
          retailerLogoUrl: null,
          title: 'Weekend Flash Deal',
          discountDescription: '30% off',
          sourceLanguage: 'En',
          startDateTimeUtc: '2026-12-24T12:00:00Z',
          endDateTimeUtc: '2026-12-26T12:00:00Z',
          timeZone: 'America/Toronto',
          category: 'electronics',
          saleChannel: 'Online',
          lifecycleStatus: 'Active',
          verificationOutcome: 'NotVerified',
        },
      ],
      page: 1,
      pageSize: 12,
      totalCount: 1,
      totalPages: 1,
      sort: 'active_then_upcoming',
    })

    const user = userEvent.setup()
    render(
      <I18nProvider>
        <MemoryRouter>
          <PublicHomePage />
        </MemoryRouter>
      </I18nProvider>,
    )

    await waitFor(() => expect(screen.getByText('Weekend Flash Deal')).toBeInTheDocument())
    expect(screen.getByRole('img', { name: 'Tech Nord' })).toHaveAttribute('src', '/retailer-fallback.svg')
    expect(salesSpy).toHaveBeenCalledWith(expect.objectContaining({ status: '' }))

    await user.selectOptions(screen.getByLabelText('Status'), 'Expired')

    await waitFor(() =>
      expect(salesSpy).toHaveBeenCalledWith(expect.objectContaining({ status: 'Expired' })),
    )
  })
})
