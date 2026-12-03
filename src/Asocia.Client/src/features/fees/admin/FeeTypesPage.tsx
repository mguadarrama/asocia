import { useState } from 'react'
import { useTranslation } from 'react-i18next'
import { Link, useSearchParams } from 'react-router'

import { Button } from '@/components/ui/button'
import {
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableHeader,
  TableRow,
} from '@/components/ui/table'
import { useCan } from '@/app/permissions'
import {
  ActionError,
  Amount,
  ConfirmDialog,
  EmptyState,
  ErrorState,
  NativeSelect,
  Notice,
  PageHeader,
  PageSkeleton,
} from '@/features/fees/admin/components'
import {
  useAssignFeeType,
  useDeleteFeeType,
  useFeeTypes,
  useToggleFeeType,
  type FeeTypeSummaryResponse,
} from '@/features/fees/admin/api'
import { errorCode } from '@/features/fees/useMyFees'

type ConfirmAction = { kind: 'delete' | 'assign'; feeType: FeeTypeSummaryResponse }

export function FeeTypesPage() {
  const { t } = useTranslation(['fees', 'common'])
  const [searchParams, setSearchParams] = useSearchParams()
  const showAll = searchParams.get('show') === 'all'
  const can = useCan()
  const canOperate = can('treasury')

  const types = useFeeTypes(showAll)
  const toggleType = useToggleFeeType()
  const deleteType = useDeleteFeeType()
  const assignType = useAssignFeeType()

  const [confirm, setConfirm] = useState<ConfirmAction | null>(null)
  const [notice, setNotice] = useState<string | null>(null)
  const [actionError, setActionError] = useState<string | null>(null)

  const busy = toggleType.isPending || deleteType.isPending || assignType.isPending

  function toggle(feeType: FeeTypeSummaryResponse) {
    setActionError(null)
    setNotice(null)
    toggleType.mutate(feeType.id, {
      onError: (error) => setActionError(errorCode(error)),
    })
  }

  async function confirmDelete() {
    if (!confirm) {
      return
    }

    setActionError(null)
    try {
      await deleteType.mutateAsync(confirm.feeType.id)
      setConfirm(null)
    } catch (error) {
      setActionError(errorCode(error))
    }
  }

  async function confirmAssign() {
    if (!confirm) {
      return
    }

    setActionError(null)
    try {
      const result = await assignType.mutateAsync(confirm.feeType.id)
      setNotice(
        t('Types_Assign_Done', { p0: result.assigned, p1: result.feeTypeName }),
      )
      setConfirm(null)
    } catch (error) {
      setActionError(errorCode(error))
    }
  }

  const header = (
    <PageHeader
      title={t('Types_Title')}
      description={t('Fees_Types_Description')}
      actions={
        canOperate ? (
          <Button asChild>
            <Link to="/fees/types/new">{t('Action_Create')}</Link>
          </Button>
        ) : undefined
      }
    />
  )

  if (types.isPending) {
    return (
      <div className="flex flex-col gap-6">
        {header}
        <PageSkeleton />
      </div>
    )
  }

  if (types.isError || !types.data) {
    return (
      <div className="flex flex-col gap-6">
        {header}
        <ErrorState
          error={types.error}
          onRetry={() => void types.refetch()}
          retrying={types.isFetching}
        />
      </div>
    )
  }

  const { items, activeMembersWithoutFee } = types.data

  /** Acciones de una fila: editar, asignar (solo mensuales activas), activar y borrar. */
  function actionsFor(feeType: FeeTypeSummaryResponse) {
    if (!canOperate) {
      return null
    }

    return (
      <div className="flex flex-wrap gap-2">
        <Button asChild variant="outline" size="sm">
          <Link to={`/fees/types/${feeType.id}/edit`}>{t('Action_Edit')}</Link>
        </Button>
        {feeType.kind === 'Periodic' && feeType.period === 'Monthly' && feeType.isActive ? (
          <Button
            variant="outline"
            size="sm"
            onClick={() => {
              setActionError(null)
              setConfirm({ kind: 'assign', feeType })
            }}
            disabled={busy}
          >
            {t('Action_AssignMonthly')}
          </Button>
        ) : null}
        <Button variant="outline" size="sm" onClick={() => toggle(feeType)} disabled={busy}>
          {feeType.isActive ? t('Action_Deactivate') : t('Action_Activate')}
        </Button>
        <Button
          variant="destructive"
          size="sm"
          onClick={() => {
            setActionError(null)
            setConfirm({ kind: 'delete', feeType })
          }}
          disabled={busy}
        >
          {t('Action_Delete')}
        </Button>
      </div>
    )
  }

  return (
    <div className="flex flex-col gap-6">
      {header}

      <div className="flex flex-wrap items-end gap-2">
        <NativeSelect
          aria-label={t('Types_Filter_Show')}
          value={showAll ? 'all' : 'active'}
          onChange={(event) =>
            setSearchParams(event.target.value === 'all' ? { show: 'all' } : {})
          }
          className="w-auto"
        >
          <option value="active">{t('Types_Filter_Active')}</option>
          <option value="all">{t('Types_Filter_All')}</option>
        </NativeSelect>
      </div>

      {confirm === null ? <ActionError code={actionError} /> : null}
      {notice ? <Notice>{notice}</Notice> : null}

      {items.length === 0 ? (
        <EmptyState
          title={showAll ? t('Types_Empty_All') : t('Types_Empty_Active')}
          text={t('Fees_Types_Description')}
        >
          {canOperate ? (
            <Button asChild variant="outline">
              <Link to="/fees/types/new">{t('Action_Create')}</Link>
            </Button>
          ) : null}
        </EmptyState>
      ) : (
        <>
          <div className="hidden md:block">
            <Table>
              <TableHeader>
                <TableRow>
                  <TableHead>{t('Types_Column_Name')}</TableHead>
                  <TableHead>{t('Types_Column_Kind')}</TableHead>
                  <TableHead>{t('Types_Column_Period')}</TableHead>
                  <TableHead className="text-right">{t('Types_Column_Amount')}</TableHead>
                  <TableHead>{t('Types_Column_Status')}</TableHead>
                  <TableHead>{t('Types_Column_Actions')}</TableHead>
                </TableRow>
              </TableHeader>
              <TableBody>
                {items.map((feeType) => (
                  <TableRow key={feeType.id}>
                    <TableCell className="font-medium">{feeType.name}</TableCell>
                    <TableCell>{t(`Kind_${feeType.kind}`)}</TableCell>
                    <TableCell>{t(`Period_${feeType.period}`)}</TableCell>
                    <TableCell className="text-right">
                      <Amount value={feeType.defaultAmount} />
                    </TableCell>
                    <TableCell>
                      {feeType.isActive ? t('Status_Active') : t('Status_Inactive')}
                    </TableCell>
                    <TableCell>{actionsFor(feeType)}</TableCell>
                  </TableRow>
                ))}
              </TableBody>
            </Table>
          </div>

          <ul className="flex flex-col gap-3 md:hidden">
            {items.map((feeType) => (
              <li key={feeType.id}>
                <div className="flex flex-col gap-3 rounded-xl border border-border bg-card p-4 text-card-foreground">
                  <div className="flex flex-wrap items-start justify-between gap-2">
                    <div className="flex min-w-0 flex-col gap-0.5">
                      <span className="font-medium break-words">{feeType.name}</span>
                      <span className="text-sm text-muted-foreground">
                        {t(`Kind_${feeType.kind}`)} · {t(`Period_${feeType.period}`)}
                      </span>
                    </div>
                    <span className="text-sm text-muted-foreground">
                      {feeType.isActive ? t('Status_Active') : t('Status_Inactive')}
                    </span>
                  </div>
                  <div className="flex items-baseline justify-between gap-2">
                    <span className="text-sm text-muted-foreground">
                      {t('Types_Column_Amount')}
                    </span>
                    <Amount value={feeType.defaultAmount} className="font-medium" />
                  </div>
                  {actionsFor(feeType)}
                </div>
              </li>
            ))}
          </ul>
        </>
      )}

      <ConfirmDialog
        open={confirm?.kind === 'delete'}
        onOpenChange={(open) => {
          if (!open) {
            setConfirm(null)
          }
        }}
        title={t('Action_Delete')}
        description={t('Confirm_Delete')}
        confirmLabel={t('Action_Delete')}
        destructive
        pending={deleteType.isPending}
        error={actionError}
        onConfirm={() => void confirmDelete()}
      />

      <ConfirmDialog
        open={confirm?.kind === 'assign'}
        onOpenChange={(open) => {
          if (!open) {
            setConfirm(null)
          }
        }}
        title={t('Action_AssignMonthly')}
        description={t('Types_Assign_Confirm', { p0: activeMembersWithoutFee })}
        confirmLabel={t('Action_AssignMonthly')}
        pending={assignType.isPending}
        error={actionError}
        onConfirm={() => void confirmAssign()}
      />
    </div>
  )
}
