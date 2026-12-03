import { useState } from 'react'
import { useTranslation } from 'react-i18next'

import { Button } from '@/components/ui/button'
import { Card, CardContent } from '@/components/ui/card'
import {
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableHeader,
  TableRow,
} from '@/components/ui/table'

import { useOutbox, useRetryFailedEmails } from './api'
import {
  ErrorState,
  Notice,
  PageHeader,
  PageSkeleton,
  SettingsSubNav,
} from './components'
import { useSettingsErrorMessage } from './errors'
import { formatDateTime } from './format'

function Stat({ label, value }: { label: string; value: string | number }) {
  return (
    <Card className="gap-2 py-4">
      <CardContent className="flex flex-col gap-1">
        <span className="text-sm text-muted-foreground">{label}</span>
        <span className="text-2xl font-semibold tabular-nums">{value}</span>
      </CardContent>
    </Card>
  )
}

export function EmailOutboxPage() {
  const { t } = useTranslation(['email', 'common'])
  const message = useSettingsErrorMessage()
  const outbox = useOutbox()
  const retry = useRetryFailedEmails()
  const [status, setStatus] = useState<string | null>(null)

  if (outbox.isPending) {
    return (
      <div className="flex flex-col gap-6">
        <SettingsSubNav />
        <PageSkeleton rows={4} />
      </div>
    )
  }

  if (outbox.isError || !outbox.data) {
    return (
      <div className="flex flex-col gap-6">
        <SettingsSubNav />
        <ErrorState error={outbox.error} onRetry={() => outbox.refetch()} />
      </div>
    )
  }

  const { stats, failedMessages } = outbox.data
  const dailyLimit = stats.dailyLimit === 0 ? t('Outbox_Unlimited') : stats.dailyLimit
  const error = retry.isError ? message(retry.error) : null

  return (
    <div className="flex flex-col gap-6">
      <SettingsSubNav />
      <PageHeader title={t('Outbox_Title')} description={t('Outbox_Intro')} />

      {status ? <Notice>{status}</Notice> : null}

      <div className="grid grid-cols-2 gap-3 md:grid-cols-4">
        <Stat label={t('Outbox_Pending')} value={stats.pending} />
        <Stat label={t('Outbox_SentToday')} value={stats.sentToday} />
        <Stat label={t('Outbox_DailyLimit')} value={dailyLimit} />
        <Stat label={t('Outbox_Failed')} value={stats.failed} />
      </div>

      <section className="flex flex-col gap-3" aria-labelledby="outbox-failed-title">
        <h2 id="outbox-failed-title" className="text-lg font-semibold">
          {t('Outbox_Failed')}
        </h2>

        {failedMessages.length === 0 ? (
          <p className="text-sm text-muted-foreground">{t('Outbox_NoFailed')}</p>
        ) : (
          <>
            <div>
              <Button
                type="button"
                disabled={retry.isPending}
                onClick={() => {
                  setStatus(null)
                  retry.mutate(undefined, {
                    onSuccess: () => setStatus(t('Outbox_Retried')),
                  })
                }}
              >
                {t('Outbox_Retry')}
              </Button>
            </div>

            {error ? (
              <p role="alert" className="text-sm text-destructive">
                {error}
              </p>
            ) : null}

            <div className="rounded-xl border border-border bg-card text-card-foreground">
              <Table>
                <TableHeader>
                  <TableRow>
                    <TableHead>{t('Outbox_TableTo')}</TableHead>
                    <TableHead>{t('Outbox_TableSubject')}</TableHead>
                    <TableHead>{t('Outbox_TableAttempts')}</TableHead>
                    <TableHead>{t('Outbox_TableError')}</TableHead>
                    <TableHead>{t('Outbox_TableDate')}</TableHead>
                  </TableRow>
                </TableHeader>
                <TableBody>
                  {failedMessages.map((row) => (
                    <TableRow key={row.id}>
                      <TableCell className="break-all">{row.toAddress}</TableCell>
                      <TableCell className="break-words">{row.subject}</TableCell>
                      <TableCell className="tabular-nums">{row.attempts}</TableCell>
                      <TableCell className="break-words">
                        {row.lastError
                          ? t(`errors.${row.lastError}`, {
                              ns: 'common',
                              defaultValue: row.lastError,
                            })
                          : '—'}
                      </TableCell>
                      <TableCell>{formatDateTime(row.createdAtUtc)}</TableCell>
                    </TableRow>
                  ))}
                </TableBody>
              </Table>
            </div>
          </>
        )}
      </section>
    </div>
  )
}
