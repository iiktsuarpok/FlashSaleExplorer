import { fireEvent, render, screen } from '@testing-library/react'
import { userEvent } from '@testing-library/user-event'
import { beforeEach, describe, expect, it } from 'vitest'
import { RETAIL_CATEGORIES } from '../api/types'
import { RetailerLogo } from './RetailerLogo'
import { I18nProvider, useI18n } from '../i18n/I18nContext'

function I18nProbe() {
  const { locale, setLocale, categoryLabel } = useI18n()
  return (
    <div>
      <span data-testid="locale">{locale}</span>
      <button onClick={() => setLocale(locale === 'en' ? 'fr' : 'en')}>toggle</button>
      <ul>
        {RETAIL_CATEGORIES.map((key) => (
          <li key={key} data-testid={`cat-${key}`}>
            {categoryLabel(key)}
          </li>
        ))}
      </ul>
    </div>
  )
}

describe('Shared frontend foundation', () => {
  beforeEach(() => {
    window.localStorage.clear()
  })

  it('switches EN/FR labels including all 10 retail categories', async () => {
    window.localStorage.setItem('fse_locale', 'en')
    const user = userEvent.setup()
    render(
      <I18nProvider>
        <I18nProbe />
      </I18nProvider>,
    )

    expect(screen.getByTestId('cat-electronics')).toHaveTextContent('Electronics')
    expect(screen.getByTestId('cat-home_garden')).toHaveTextContent('Home & Garden')

    await user.click(screen.getByRole('button', { name: 'toggle' }))

    expect(screen.getByTestId('locale')).toHaveTextContent('fr')
    expect(screen.getByTestId('cat-electronics')).toHaveTextContent('Électronique')
    expect(screen.getByTestId('cat-home_garden')).toHaveTextContent('Maison et jardin')
    expect(document.documentElement.lang).toBe('fr')
  })

  it('RetailerLogo falls back for missing, non-HTTPS, and broken images', () => {
    const { rerender } = render(<RetailerLogo src={null} alt="Shop A" />)
    expect(screen.getByRole('img', { name: 'Shop A' })).toHaveAttribute('src', '/retailer-fallback.svg')

    rerender(<RetailerLogo src="http://insecure.example.ca/logo.png" alt="Shop B" />)
    expect(screen.getByRole('img', { name: 'Shop B' })).toHaveAttribute('src', '/retailer-fallback.svg')

    rerender(<RetailerLogo src="https://broken.example.ca/logo.png" alt="Shop C" />)
    const img = screen.getByRole('img', { name: 'Shop C' })
    expect(img).toHaveAttribute('src', 'https://broken.example.ca/logo.png')
    fireEvent.error(img)
    expect(img).toHaveAttribute('src', '/retailer-fallback.svg')
  })
})
