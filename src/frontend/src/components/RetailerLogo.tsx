import { useState } from 'react'

interface RetailerLogoProps {
  src?: string | null
  alt: string
  size?: number
}

function isHttpsUrl(url?: string | null): url is string {
  if (!url) return false
  try {
    const parsed = new URL(url)
    return parsed.protocol === 'https:'
  } catch {
    return false
  }
}

export function RetailerLogo({ src, alt, size = 44 }: RetailerLogoProps) {
  const [failed, setFailed] = useState(false)
  const useExternal = isHttpsUrl(src) && !failed

  return (
    <img
      src={useExternal ? src : '/retailer-fallback.svg'}
      alt={alt}
      width={size}
      height={size}
      loading="lazy"
      referrerPolicy="no-referrer"
      className="retailer-logo"
      onError={() => {
        if (useExternal) {
          setFailed(true)
        }
      }}
    />
  )
}
