import { useState, type FormEvent } from 'react'
import { useTranslation } from 'react-i18next'

import { useCan } from '@/app/permissions'
import { Alert, AlertDescription } from '@/components/ui/alert'
import { Badge } from '@/components/ui/badge'
import { Button } from '@/components/ui/button'
import { Card, CardContent } from '@/components/ui/card'
import {
  Dialog,
  DialogContent,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from '@/components/ui/dialog'
import { Input } from '@/components/ui/input'
import {
  LedgerError,
  LedgerField,
  LedgerNav,
  LedgerNotice,
  LedgerSelect,
  LedgerSkeleton,
} from '@/features/ledger/LedgerUi'
import {
  useCategories,
  useCreateCategory,
  useToggleCategory,
  useUpdateCategory,
} from '@/features/ledger/api'
import {
  LedgerApiError,
  fieldErrors,
  useFieldError,
  useLedgerErrorMessage,
} from '@/features/ledger/errors'
import { LEDGER_KINDS, type LedgerCategory, type LedgerCategoryKind } from '@/features/ledger/types'

function CategoryForm({
  initial,
  onClose,
  onSaved,
}: {
  initial?: LedgerCategory
  onClose: () => void
  onSaved: (message: string) => void
}) {
  const { t } = useTranslation('ledger')
  const errorMessage = useLedgerErrorMessage()
  const fieldError = useFieldError()
  const create = useCreateCategory()
  const update = useUpdateCategory(initial?.id ?? 0)

  const [name, setName] = useState(initial?.name ?? '')
  const [kind, setKind] = useState<LedgerCategoryKind>(initial?.kind ?? 'Expense')
  const [sortOrder, setSortOrder] = useState(
    initial ? String(initial.sortOrder) : '',
  )
  const [isActive, setIsActive] = useState(initial?.isActive ?? true)
  const [error, setError] = useState<unknown>(null)

  const pending = create.isPending || update.isPending
  const errors = fieldErrors(error)

  function handleSubmit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    setError(null)

    const order = sortOrder.trim() ? Number.parseInt(sortOrder, 10) : undefined
    const options = {
      onSuccess: () =>
        onSaved(initial ? t('Categories_Updated') : t('Categories_Created')),
      onError: setError,
    }

    if (initial) {
      update.mutate({ name: name.trim(), sortOrder: order, isActive }, options)
    } else {
      create.mutate({ name: name.trim(), kind, sortOrder: order, isActive }, options)
    }
  }

  const localError = error
    ? error instanceof LedgerApiError
      ? errorMessage(error)
      : (error as Error).message
    : null

  return (
    <form className="flex flex-col gap-4" onSubmit={handleSubmit}>
      <LedgerField id="category-name" label={t('Categories_Form_Name')} error={fieldError(errors, 'name')}>
        <Input
          id="category-name"
          value={name}
          maxLength={100}
          onChange={(event) => setName(event.target.value)}
          required
        />
      </LedgerField>

      {initial ? (
        <div className="flex flex-col gap-1.5">
          <span className="text-sm font-medium">{t('Categories_Form_Kind')}</span>
          <p className="text-sm">{t(`Kind_${initial.kind}`)}</p>
          <p className="text-xs text-muted-foreground">{t('Categories_Form_KindLocked')}</p>
        </div>
      ) : (
        <LedgerField id="category-kind" label={t('Categories_Form_Kind')}>
          <LedgerSelect
            id="category-kind"
            value={kind}
            onChange={(event) => setKind(event.target.value as LedgerCategoryKind)}
          >
            {LEDGER_KINDS.map((value) => (
              <option key={value} value={value}>
                {t(`Kind_${value}`)}
              </option>
            ))}
          </LedgerSelect>
        </LedgerField>
      )}

      <LedgerField
        id="category-sort-order"
        label={t('Categories_Form_SortOrder')}
        hint={t('Categories_Form_SortOrderHelp')}
      >
        <Input
          id="category-sort-order"
          type="number"
          value={sortOrder}
          onChange={(event) => setSortOrder(event.target.value)}
        />
      </LedgerField>

      <label className="flex items-center gap-2 text-sm">
        <input
          type="checkbox"
          className="size-4 accent-primary"
          checked={isActive}
          onChange={(event) => setIsActive(event.target.checked)}
        />
        {t('Categories_Form_IsActive')}
      </label>

      {localError ? (
        <Alert variant="destructive">
          <AlertDescription>
            <p role="alert">{localError}</p>
          </AlertDescription>
        </Alert>
      ) : null}

      <DialogFooter>
        <Button type="button" variant="outline" onClick={onClose} disabled={pending}>
          {t('common:Ui_Cancel')}
        </Button>
        <Button type="submit" disabled={pending}>
          {t('Action_Save')}
        </Button>
      </DialogFooter>
    </form>
  )
}

export function CategoriesPage() {
  const { t } = useTranslation('ledger')
  const errorMessage = useLedgerErrorMessage()
  const categories = useCategories()
  const toggle = useToggleCategory()
  const can = useCan()
  const canOperate = can('treasury')

  const [notice, setNotice] = useState<string | null>(null)
  const [formOpen, setFormOpen] = useState(false)
  const [editing, setEditing] = useState<LedgerCategory | null>(null)

  function openCreate() {
    setEditing(null)
    setFormOpen(true)
  }

  function openEdit(category: LedgerCategory) {
    setEditing(category)
    setFormOpen(true)
  }

  function closeForm() {
    setFormOpen(false)
    setEditing(null)
  }

  const rows = categories.data?.items ?? []

  return (
    <div className="flex flex-col gap-6">
      <div className="flex flex-col gap-3 sm:flex-row sm:items-start sm:justify-between">
        <h1 className="text-2xl font-semibold tracking-tight">{t('Categories_Title')}</h1>
        {canOperate ? (
          <Button type="button" onClick={openCreate}>
            {t('Action_Create')}
          </Button>
        ) : null}
      </div>

      <LedgerNav />

      {notice ? <LedgerNotice>{notice}</LedgerNotice> : null}

      {toggle.isError ? <LedgerError message={errorMessage(toggle.error)} /> : null}

      {categories.isPending ? <LedgerSkeleton rows={4} /> : null}

      {categories.isError ? (
        <LedgerError
          message={errorMessage(categories.error)}
          onRetry={() => void categories.refetch()}
        />
      ) : null}

      {categories.data ? (
        rows.length === 0 ? (
          <p className="text-sm text-muted-foreground">{t('Categories_Empty')}</p>
        ) : (
          <>
            <div className="hidden md:block">
              <div className="w-full overflow-x-auto rounded-lg border border-border">
                <table className="w-full text-sm">
                  <thead>
                    <tr className="border-b border-border text-left">
                      <th className="px-2 py-2 font-medium">{t('Categories_Column_Name')}</th>
                      <th className="px-2 py-2 font-medium">{t('Categories_Column_Kind')}</th>
                      <th className="px-2 py-2 text-right font-medium">
                        {t('Categories_Column_SortOrder')}
                      </th>
                      <th className="px-2 py-2 font-medium">{t('Categories_Column_Status')}</th>
                      {canOperate ? (
                        <th className="px-2 py-2 font-medium">{t('Categories_Column_Actions')}</th>
                      ) : null}
                    </tr>
                  </thead>
                  <tbody>
                    {rows.map((category) => (
                      <tr key={category.id} className="border-b border-border last:border-0">
                        <td className="px-2 py-2">{category.name}</td>
                        <td className="px-2 py-2">{t(`Kind_${category.kind}`)}</td>
                        <td className="px-2 py-2 text-right tabular-nums">{category.sortOrder}</td>
                        <td className="px-2 py-2">
                          <Badge variant={category.isActive ? 'secondary' : 'outline'}>
                            {category.isActive ? t('Status_Active') : t('Status_Inactive')}
                          </Badge>
                        </td>
                        <td className="px-2 py-2">
                          <div className="flex flex-wrap gap-2">
                            {canOperate ? (
                              <>
                                <Button
                                  type="button"
                                  variant="outline"
                                  size="sm"
                                  onClick={() => openEdit(category)}
                                >
                                  {t('Action_Edit')}
                                </Button>
                                <Button
                                  type="button"
                                  variant="secondary"
                                  size="sm"
                                  disabled={toggle.isPending}
                                  onClick={() =>
                                    toggle.mutate(category.id, {
                                      onSuccess: () => setNotice(t('Categories_Toggled')),
                                    })
                                  }
                                >
                                  {category.isActive ? t('Action_Deactivate') : t('Action_Activate')}
                                </Button>
                              </>
                            ) : null}
                          </div>
                        </td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            </div>

            <ul className="flex flex-col gap-3 md:hidden">
              {rows.map((category) => (
                <li key={category.id}>
                  <Card>
                    <CardContent className="flex flex-col gap-2 px-4 py-4">
                      <div className="flex items-start justify-between gap-3">
                        <span className="font-medium break-words">{category.name}</span>
                        <Badge variant={category.isActive ? 'secondary' : 'outline'}>
                          {category.isActive ? t('Status_Active') : t('Status_Inactive')}
                        </Badge>
                      </div>
                      <p className="text-sm text-muted-foreground">
                        {t(`Kind_${category.kind}`)} · {t('Categories_Column_SortOrder')}{' '}
                        {category.sortOrder}
                      </p>
                      <div className="flex flex-wrap gap-2">
                        {canOperate ? (
                          <>
                            <Button
                              type="button"
                              variant="outline"
                              size="sm"
                              onClick={() => openEdit(category)}
                            >
                              {t('Action_Edit')}
                            </Button>
                            <Button
                              type="button"
                              variant="secondary"
                              size="sm"
                              disabled={toggle.isPending}
                              onClick={() =>
                                toggle.mutate(category.id, {
                                  onSuccess: () => setNotice(t('Categories_Toggled')),
                                })
                              }
                            >
                              {category.isActive ? t('Action_Deactivate') : t('Action_Activate')}
                            </Button>
                          </>
                        ) : null}
                      </div>
                    </CardContent>
                  </Card>
                </li>
              ))}
            </ul>
          </>
        )
      ) : null}

      <Dialog open={formOpen} onOpenChange={(open) => !open && closeForm()}>
        <DialogContent className="max-h-[90vh] overflow-y-auto">
          <DialogHeader>
            <DialogTitle>
              {editing ? t('Categories_Edit_Title') : t('Categories_Create_Title')}
            </DialogTitle>
          </DialogHeader>
          <CategoryForm
            initial={editing ?? undefined}
            onClose={closeForm}
            onSaved={(message) => {
              closeForm()
              setNotice(message)
            }}
          />
        </DialogContent>
      </Dialog>
    </div>
  )
}
