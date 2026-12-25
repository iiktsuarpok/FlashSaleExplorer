import type { LifecycleStatus, PublicationStatus, SaleChannel, VerificationOutcome } from '../api/types'
import { useI18n } from '../i18n/I18nContext'

export function LifecycleBadge({ status }: { status: LifecycleStatus }) {
  const { t } = useI18n()
  return <span className={`badge badge-lifecycle-${status.toLowerCase()}`}>{t(`lifecycle.${status}`)}</span>
}

export function ChannelBadge({ channel }: { channel: SaleChannel }) {
  const { t } = useI18n()
  return <span className="badge badge-channel">{t(`channel.${channel}`)}</span>
}

export function PublicationBadge({ status }: { status: PublicationStatus }) {
  const { t } = useI18n()
  return <span className={`badge badge-pub-${status.toLowerCase()}`}>{t(`publication.${status}`)}</span>
}

export function VerificationBadge({ outcome }: { outcome: VerificationOutcome }) {
  const { t } = useI18n()
  return <span className={`badge badge-verif-${outcome.toLowerCase()}`}>{t(`verification.${outcome}`)}</span>
}
