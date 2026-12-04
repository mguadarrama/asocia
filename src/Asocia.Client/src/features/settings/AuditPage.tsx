import { useState } from 'react'
import type { TFunction } from 'i18next'
import { useTranslation } from 'react-i18next'

import { Button } from '@/components/ui/button'
import {
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableHeader,
  TableRow,
} from '@/components/ui/table'

import { useAudit, type AuditEntry } from './api'
import { ErrorState, PageHeader, PageSkeleton, SettingsSubNav } from './components'
import { formatDateTime } from './format'

function actionLabel(entry: AuditEntry, t: TFunction): string {
  // Los codigos son estables (members.export, admin.action...). Si el cliente
  // no conoce uno nuevo, enseña el codigo tal cual en lugar de romper.
  return t(`Audit_Action_${entry.action.replaceAll('.', '_')}`, {
    defaultValue: entry.action,
  })
}

function actorLabel(entry: AuditEntry, t: TFunction): string {
  if (!entry.actorName) {
    return '—'
  }

  const roles = entry.actorRoles
    .split(',')
    .filter(Boolean)
    .map((role) => t(`Roles_Role_${role}`, { defaultValue: role }))

  return roles.length > 0 ? `${entry.actorName} (${roles.join(', ')})` : entry.actorName
}

function targetLabel(entry: AuditEntry, t: TFunction): string {
  if (entry.targetType === 'member') {
    return entry.targetId
      ? t('Audit_Target_Member', { p0: entry.targetId })
      : t('Audit_Target_Member_Unknown')
  }

  const parts = [entry.targetType, entry.targetId ? `#${entry.targetId}` : null]
  return parts.filter(Boolean).join(' ') || '—'
}

export function AuditPage() {
  const { t } = useTranslation('settings')
  const [page, setPage] = useState(1)
  const audit = useAudit(page)

  if (audit.isPending) {
    return (
      <div className="flex flex-col gap-6">
        <SettingsSubNav />
        <PageSkeleton rows={4} />
      </div>
    )
  }

  if (audit.isError || !audit.data) {
    return (
      <div className="flex flex-col gap-6">
        <SettingsSubNav />
        <ErrorState error={audit.error} onRetry={() => audit.refetch()} />
      </div>
    )
  }

  const items = audit.data.items

  return (
    <div className="flex flex-col gap-6">
      <SettingsSubNav />
      <PageHeader title={t('Audit_Title')} description={t('Audit_Intro')} />

      {items.length === 0 ? (
        <p className="text-sm text-muted-foreground">{t('Audit_Empty')}</p>
      ) : (
        <div className="rounded-xl border border-border bg-card text-card-foreground">
          <Table>
            <TableHeader>
              <TableRow>
                <TableHead>{t('Audit_Column_Date')}</TableHead>
                <TableHead>{t('Audit_Column_Actor')}</TableHead>
                <TableHead>{t('Audit_Column_Action')}</TableHead>
                <TableHead>{t('Audit_Column_Target')}</TableHead>
                <TableHead>{t('Audit_Column_Details')}</TableHead>
              </TableRow>
            </TableHeader>
            <TableBody>
              {items.map((entry) => (
                <TableRow key={entry.id}>
                  <TableCell className="whitespace-nowrap">
                    {formatDateTime(entry.occurredAtUtc)}
                  </TableCell>
                  <TableCell className="break-words">{actorLabel(entry, t)}</TableCell>
                  <TableCell className="break-words">{actionLabel(entry, t)}</TableCell>
                  <TableCell className="break-all">{targetLabel(entry, t)}</TableCell>
                  <TableCell className="break-words">{entry.details ?? '—'}</TableCell>
                </TableRow>
              ))}
            </TableBody>
          </Table>
        </div>
      )}

      {audit.data.totalPages > 1 ? (
        <nav className="flex items-center justify-between gap-2" aria-label={t('Audit_Pager')}>
          <Button
            type="button"
            variant="outline"
            disabled={page <= 1}
            onClick={() => setPage((current) => Math.max(1, current - 1))}
          >
            {t('Audit_Previous')}
          </Button>
          <span className="text-sm text-muted-foreground">
            {t('Audit_Page', { p0: audit.data.page, p1: audit.data.totalPages })}
          </span>
          <Button
            type="button"
            variant="outline"
            disabled={page >= audit.data.totalPages}
            onClick={() => setPage((current) => current + 1)}
          >
            {t('Audit_Next')}
          </Button>
        </nav>
      ) : null}
    </div>
  )
}
