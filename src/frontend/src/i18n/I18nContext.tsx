import { createContext, useContext, useEffect, useMemo, useState, type ReactNode } from 'react'
import en from './en.json'
import fr from './fr.json'

export type Locale = 'en' | 'fr'

const STORAGE_KEY = 'fse_locale'
const dictionaries: Record<Locale, Record<string, unknown>> = { en, fr }

interface I18nContextValue {
  locale: Locale
  setLocale: (locale: Locale) => void
  t: (key: string, params?: Record<string, string | number>) => string
  categoryLabel: (key: string) => string
}

const I18nContext = createContext<I18nContextValue | null>(null)

function resolvePath(dict: Record<string, unknown>, path: string): string | undefined {
  let current: unknown = dict
  for (const segment of path.split('.')) {
    if (current && typeof current === 'object' && segment in current) {
      current = (current as Record<string, unknown>)[segment]
    } else {
      return undefined
    }
  }
  return typeof current === 'string' ? current : undefined
}

function getInitialLocale(): Locale {
  const saved = window.localStorage.getItem(STORAGE_KEY)
  if (saved === 'en' || saved === 'fr') {
    return saved
  }
  return navigator.language.toLowerCase().startsWith('fr') ? 'fr' : 'en'
}

export function I18nProvider({ children }: { children: ReactNode }) {
  const [locale, setLocaleState] = useState<Locale>(getInitialLocale)

  useEffect(() => {
    window.localStorage.setItem(STORAGE_KEY, locale)
    document.documentElement.lang = locale
  }, [locale])

  const value = useMemo<I18nContextValue>(() => {
    const dict = dictionaries[locale]
    const t = (key: string, params?: Record<string, string | number>) => {
      let text = resolvePath(dict, key) ?? resolvePath(dictionaries.en, key) ?? key
      if (params) {
        for (const [k, v] of Object.entries(params)) {
          text = text.replaceAll(`{{${k}}}`, String(v))
        }
      }
      return text
    }

    return {
      locale,
      setLocale: setLocaleState,
      t,
      categoryLabel: (key: string) => t(`categories.${key}`),
    }
  }, [locale])

  return <I18nContext.Provider value={value}>{children}</I18nContext.Provider>
}

export function useI18n(): I18nContextValue {
  const ctx = useContext(I18nContext)
  if (!ctx) {
    throw new Error('useI18n must be used within I18nProvider')
  }
  return ctx
}
