import { useState, type FormEvent } from 'react'
import { useTranslation } from 'react-i18next'

import { useCan } from '@/app/permissions'
import { Alert, AlertDescription } from '@/components/ui/alert'
import { Button } from '@/components/ui/button'
import { Card, CardContent } from '@/components/ui/card'
import {
  ConfirmDialog,
  LedgerError,
  LedgerField,
  LedgerNav,
  LedgerNotice,
  LedgerSelect,
  LedgerSkeleton,
} from '@/features/ledger/LedgerUi'
import { useChangeRuleCategory, useDeleteRule, useRules } from '@/features/ledger/api'
import { useLedgerErrorMessage } from '@/features/ledger/errors'
import type { CategoryRule } from '@/features/ledger/types'

function RuleCategoryForm({
  rule,
  canOperate,
  onChanged,
}: {
  rule: CategoryRule
  canOperate: boolean
  onChanged: (message: string) => void
}) {
  const { t } = useTranslation('ledger')
  const errorMessage = useLedgerErrorMessage()
  const change = useChangeRuleCategory()
  const [categoryId, setCategoryId] = useState(String(rule.categoryId))
  const [error, setError] = useState<unknown>(null)

  function handleSubmit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    setError(null)

    change.mutate(
      { id: rule.id, categoryId: Number(categoryId) },
      {
        onSuccess: () => onChanged(t('Rules_Changed')),
        onError: setError,
      },
    )
  }

  return (
    <div className="flex flex-col gap-2">
      {error ? (
        <Alert variant="destructive">
          <AlertDescription>
            <p role="alert">{errorMessage(error)}</p>
          </AlertDescription>
        </Alert>
      ) : null}

      {canOperate && rule.categories.length > 0 ? (
        <form className="flex flex-col gap-2 sm:flex-row sm:items-end" onSubmit={handleSubmit}>
          <LedgerField id={`rule-category-${rule.id}`} label={t('Action_ChangeCategory')}>
            <LedgerSelect
              id={`rule-category-${rule.id}`}
              value={categoryId}
              onChange={(event) => setCategoryId(event.target.value)}
            >
              {rule.categories.map((category) => (
                <option key={category.id} value={category.id}>
                  {category.name}
                </option>
              ))}
            </LedgerSelect>
          </LedgerField>
          <Button type="submit" variant="secondary" size="sm" disabled={change.isPending}>
            {t('Action_Save')}
          </Button>
        </form>
      ) : null}
    </div>
  )
}

export function RulesPage() {
  const { t } = useTranslation('ledger')
  const errorMessage = useLedgerErrorMessage()
  const rules = useRules()
  const remove = useDeleteRule()
  const can = useCan()
  const canOperate = can('treasury')

  const [notice, setNotice] = useState<string | null>(null)
  const [deleting, setDeleting] = useState<CategoryRule | null>(null)
  const [deleteError, setDeleteError] = useState<string | null>(null)

  function confirmDelete() {
    if (!deleting) {
      return
    }

    setDeleteError(null)
    remove.mutate(deleting.id, {
      onSuccess: () => {
        setDeleting(null)
        setNotice(t('Rules_Deleted'))
      },
      onError: (error) => setDeleteError(errorMessage(error)),
    })
  }

  const rows = rules.data?.items ?? []

  return (
    <div className="flex flex-col gap-6">
      <h1 className="text-2xl font-semibold tracking-tight">{t('Rules_Title')}</h1>

      <LedgerNav />

      {notice ? <LedgerNotice>{notice}</LedgerNotice> : null}

      {rules.isPending ? <LedgerSkeleton rows={4} /> : null}

      {rules.isError ? (
        <LedgerError message={errorMessage(rules.error)} onRetry={() => void rules.refetch()} />
      ) : null}

      {rules.data ? (
        rows.length === 0 ? (
          <p className="text-sm text-muted-foreground">{t('Rules_Empty')}</p>
        ) : (
          <>
            <div className="hidden md:block">
              <div className="w-full overflow-x-auto rounded-lg border border-border">
                <table className="w-full text-sm">
                  <thead>
                    <tr className="border-b border-border text-left">
                      <th className="px-2 py-2 font-medium">{t('Rules_Column_Movement')}</th>
                      <th className="px-2 py-2 font-medium">{t('Rules_Column_Details')}</th>
                      <th className="px-2 py-2 font-medium">{t('Rules_Column_Category')}</th>
                      {canOperate ? (
                        <th className="px-2 py-2 font-medium">{t('Rules_Column_Actions')}</th>
                      ) : null}
                    </tr>
                  </thead>
                  <tbody>
                    {rows.map((rule) => (
                      <tr key={rule.id} className="border-b border-border last:border-0">
                        <td className="px-2 py-2 break-words">{rule.movementKey}</td>
                        <td className="px-2 py-2 break-words">
                          {rule.detailsKey ?? t('Rules_AnyDetails')}
                        </td>
                        <td className="px-2 py-2">
                          <div className="flex flex-col gap-2">
                            <span>{rule.category?.name ?? '—'}</span>
                            <RuleCategoryForm
                              rule={rule}
                              canOperate={canOperate}
                              onChanged={setNotice}
                            />
                          </div>
                        </td>
                        {canOperate ? (
                          <td className="px-2 py-2">
                            <Button
                              type="button"
                              variant="destructive"
                              size="sm"
                              onClick={() => {
                                setDeleteError(null)
                                setDeleting(rule)
                              }}
                            >
                              {t('Action_Delete')}
                            </Button>
                          </td>
                        ) : null}
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            </div>

            <ul className="flex flex-col gap-3 md:hidden">
              {rows.map((rule) => (
                <li key={rule.id}>
                  <Card>
                    <CardContent className="flex flex-col gap-2 px-4 py-4">
                      <p className="font-medium break-words">{rule.movementKey}</p>
                      <p className="text-sm text-muted-foreground break-words">
                        {rule.detailsKey ?? t('Rules_AnyDetails')}
                      </p>
                      <p className="text-sm">{rule.category?.name ?? '—'}</p>
                      <RuleCategoryForm
                        rule={rule}
                        canOperate={canOperate}
                        onChanged={setNotice}
                      />
                      {canOperate ? (
                        <div>
                          <Button
                            type="button"
                            variant="destructive"
                            size="sm"
                            onClick={() => {
                              setDeleteError(null)
                              setDeleting(rule)
                            }}
                          >
                            {t('Action_Delete')}
                          </Button>
                        </div>
                      ) : null}
                    </CardContent>
                  </Card>
                </li>
              ))}
            </ul>
          </>
        )
      ) : null}

      <ConfirmDialog
        open={deleting !== null}
        onOpenChange={(open) => !open && setDeleting(null)}
        title={t('Action_Delete')}
        description={t('Confirm_Delete')}
        confirmLabel={t('Action_Delete')}
        pending={remove.isPending}
        error={deleteError}
        onConfirm={confirmDelete}
      />
    </div>
  )
}
