import type { Locale } from '../i18n/I18nContext'

export function formatUtcInZone(isoUtc: string | null | undefined, locale: Locale, timeZone?: string | null): string | null {
  if (!isoUtc) return null
  const date = new Date(isoUtc)
  if (Number.isNaN(date.getTime())) return null

  const tz = timeZone || 'America/Toronto'
  try {
    return new Intl.DateTimeFormat(locale === 'fr' ? 'fr-CA' : 'en-CA', {
      dateStyle: 'medium',
      timeStyle: 'short',
      timeZone: tz,
    }).format(date)
  } catch {
    return new Intl.DateTimeFormat(locale === 'fr' ? 'fr-CA' : 'en-CA', {
      dateStyle: 'medium',
      timeStyle: 'short',
      timeZone: 'UTC',
    }).format(date) + ' UTC'
  }
}
