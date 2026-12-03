import { useState, type FormEvent } from 'react'
import { useTranslation } from 'react-i18next'
import { Link, useSearchParams } from 'react-router'

import { useCan } from '@/app/permissions'
import { Alert, AlertDescription } from '@/components/ui/alert'
import { Badge } from '@/components/ui/badge'
import { Button } from '@/components/ui/button'
import { Card, CardContent } from '@/components/ui/card'
import {
  Dialog,
  DialogClose,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
  DialogTrigger,
} from '@/components/ui/dialog'
import {
  LedgerError,
  LedgerField,
  LedgerNav,
  LedgerNotice,
  LedgerSelect,
  LedgerSkeleton,
} from '@/features/ledger/LedgerUi'
import {
  useApplySuggestions,
  useClassification,
  useClassifyMovement,
  useUnclassifyMovement,
  type ClassifyFilters,
} from '@/features/ledger/api'
import { useLedgerErrorMessage } from '@/features/ledger/errors'
import { formatDate, formatMoney } from '@/features/ledger/format'
import {
  MOVEMENT_KINDS,
  RULE_SCOPES,
  type ClassificationCard,
  type LedgerMovementKind,
  type RuleScope,
} from '@/features/ledger/types'

const SCOPE_LABEL_KEYS: Record<RuleScope, string> = {
  MovementAndDetails: 'Classify_Scope_Both',
  MovementOnly: 'Classify_Scope_Movement',
  None: 'Classify_Scope_None',
}

const KIND_LABEL_KEYS: Record<LedgerMovementKind, string> = {
  All: 'Kind_All',
  Expense: 'Kind_Expense',
  Income: 'Kind_Income',
}

function parsePositiveInt(value: string | null): number | undefined {
  const parsed = Number.parseInt(value ?? '', 10)
  return Number.isFinite(parsed) && parsed > 0 ? parsed : undefined
}

function parseKind(value: string | null): LedgerMovementKind {
  return MOVEMENT_KINDS.includes(value as LedgerMovementKind)
    ? (value as LedgerMovementKind)
    : 'All'
}

function initialScope(card: ClassificationCard): RuleScope {
  return card.transaction.details.trim() ? 'MovementAndDetails' : 'MovementOnly'
}

function PendingCard({
  card,
  canOperate,
  onClassified,
}: {
  card: ClassificationCard
  canOperate: boolean
  onClassified: (id: number, categoryName: string) => void
}) {
  const { t, i18n } = useTranslation('ledger')
  const errorMessage = useLedgerErrorMessage()
  const classify = useClassifyMovement()

  const [categoryId, setCategoryId] = useState(
    String(card.suggested?.id ?? card.categories[0]?.id ?? ''),
  )
  const [learn, setLearn] = useState<RuleScope>(initialScope(card))
  const [error, setError] = useState<unknown>(null)

  function handleSubmit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    setError(null)

    if (!categoryId) {
      return
    }

    classify.mutate(
      { id: card.transaction.id, categoryId: Number(categoryId), learn },
      {
        onSuccess: () => {
          const category = card.categories.find((item) => item.id === Number(categoryId))
          onClassified(card.transaction.id, category?.name ?? '')
        },
        onError: setError,
      },
    )
  }

  return (
    <Card>
      <CardContent className="flex flex-col gap-3 px-4 py-4">
        <div className="flex items-start justify-between gap-3">
          <div className="flex min-w-0 flex-col gap-1">
            <span className="text-xs text-muted-foreground">
              {formatDate(card.transaction.bookingDate, i18n.language)}
            </span>
            <span className="font-medium break-words">{card.transaction.movement}</span>
            {card.transaction.details ? (
              <span className="text-sm text-muted-foreground break-words">
                {card.transaction.details}
              </span>
            ) : null}
          </div>
          <span className="font-semibold tabular-nums">
            {formatMoney(card.transaction.amount, i18n.language)}
          </span>
        </div>

        {card.suggested ? (
          <p className="flex flex-wrap items-center gap-2 text-sm">
            <Badge variant="secondary">{t('Classify_Badge_Suggested')}</Badge>
            <strong>{card.suggested.name}</strong>
          </p>
        ) : null}

        {error ? (
          <Alert variant="destructive">
            <AlertDescription>
              <p role="alert">{errorMessage(error)}</p>
            </AlertDescription>
          </Alert>
        ) : null}

        {canOperate ? (
          card.categories.length === 0 ? (
            <p className="text-sm text-muted-foreground">
              {t('Classify_NoCategories')}{' '}
              <Link
                to="/ledger/categories"
                className="font-medium underline-offset-4 hover:underline"
              >
                {t('Action_Create')}
              </Link>
            </p>
          ) : (
            <form className="flex flex-col gap-3" onSubmit={handleSubmit}>
              <LedgerField
                id={`classify-category-${card.transaction.id}`}
                label={t('Classify_SelectCategory')}
              >
                <LedgerSelect
                  id={`classify-category-${card.transaction.id}`}
                  value={categoryId}
                  onChange={(event) => setCategoryId(event.target.value)}
                >
                  {card.categories.map((category) => (
                    <option key={category.id} value={category.id}>
                      {category.name}
                    </option>
                  ))}
                </LedgerSelect>
              </LedgerField>

              <Button
                type="submit"
                size="lg"
                className="w-full sm:w-auto"
                disabled={classify.isPending}
              >
                {t('Action_Classify')}
              </Button>

              <details className="rounded-md border border-border px-3 py-2">
                <summary className="cursor-pointer text-sm font-medium">
                  {t('Classify_MoreOptions')}
                </summary>
                <fieldset className="mt-2 flex flex-col gap-2">
                  <legend className="text-sm">{t('Classify_Remember')}</legend>
                  {RULE_SCOPES.map((scope) => (
                    <label key={scope} className="flex items-start gap-2 text-sm">
                      <input
                        type="radio"
                        name={`learn-${card.transaction.id}`}
                        className="mt-1 accent-primary"
                        value={scope}
                        checked={learn === scope}
                        onChange={() => setLearn(scope)}
                      />
                      <span>{t(SCOPE_LABEL_KEYS[scope])}</span>
                    </label>
                  ))}
                </fieldset>
              </details>
            </form>
          )
        ) : null}
      </CardContent>
    </Card>
  )
}

function DoneCard({
  id,
  categoryName,
  onUndone,
}: {
  id: number
  categoryName: string
  onUndone: (id: number) => void
}) {
  const { t } = useTranslation('ledger')
  const errorMessage = useLedgerErrorMessage()
  const undo = useUnclassifyMovement()
  const [error, setError] = useState<unknown>(null)

  return (
    <Card>
      <CardContent className="flex flex-col gap-3 px-4 py-4">
        <p role="status" className="text-sm">
          {t('Classify_Done', { p0: categoryName })}
        </p>

        {error ? (
          <Alert variant="destructive">
            <AlertDescription>
              <p role="alert">{errorMessage(error)}</p>
            </AlertDescription>
          </Alert>
        ) : null}

        <div>
          <Button
            type="button"
            variant="secondary"
            disabled={undo.isPending}
            onClick={() =>
              undo.mutate(id, {
                onSuccess: () => onUndone(id),
                onError: setError,
              })
            }
          >
            {t('Action_Undo')}
          </Button>
        </div>
      </CardContent>
    </Card>
  )
}

export function ClassifyPage() {
  const { t } = useTranslation('ledger')
  const [searchParams, setSearchParams] = useSearchParams()
  const errorMessage = useLedgerErrorMessage()
  const applyAll = useApplySuggestions()
  const can = useCan()
  const canOperate = can('treasury')

  const filters: ClassifyFilters = {
    accountId: parsePositiveInt(searchParams.get('accountId')),
    kind: parseKind(searchParams.get('kind')),
    page: parsePositiveInt(searchParams.get('page')) ?? 1,
  }

  const queue = useClassification(filters)
  const [notice, setNotice] = useState<string | null>(null)
  const [doneRows, setDoneRows] = useState<Record<number, string>>({})
  const [confirmOpen, setConfirmOpen] = useState(false)

  function changeFilters(next: { accountId?: number; kind: LedgerMovementKind }) {
    const params = new URLSearchParams()
    if (next.accountId) params.set('accountId', String(next.accountId))
    if (next.kind !== 'All') params.set('kind', next.kind)
    setDoneRows({})
    setSearchParams(params)
  }

  function goToPage(page: number) {
    const params = new URLSearchParams()
    if (filters.accountId) params.set('accountId', String(filters.accountId))
    if (filters.kind !== 'All') params.set('kind', filters.kind)
    if (page > 1) params.set('page', String(page))
    setDoneRows({})
    setSearchParams(params)
  }

  const data = queue.data
  const selectedAccount = data?.accountId ?? filters.accountId

  return (
    <div className="flex flex-col gap-6">
      <h1 className="text-2xl font-semibold tracking-tight">{t('Classify_Title')}</h1>

      <LedgerNav />

      {notice ? <LedgerNotice>{notice}</LedgerNotice> : null}

      {queue.isPending ? <LedgerSkeleton rows={5} /> : null}

      {queue.isError ? (
        <LedgerError message={errorMessage(queue.error)} onRetry={() => void queue.refetch()} />
      ) : null}

      {data ? (
        data.accounts.length === 0 ? (
          <p className="text-sm text-muted-foreground">{t('Classify_NoAccounts')}</p>
        ) : (
          <>
            <div className="grid gap-4 sm:grid-cols-2">
              <LedgerField id="classify-account" label={t('Classify_Filter_Account')}>
                <LedgerSelect
                  id="classify-account"
                  value={selectedAccount ? String(selectedAccount) : ''}
                  onChange={(event) =>
                    changeFilters({
                      accountId: parsePositiveInt(event.target.value),
                      kind: filters.kind,
                    })
                  }
                >
                  {data.accounts.map((account) => (
                    <option key={account.id} value={account.id}>
                      {account.displayName}
                    </option>
                  ))}
                </LedgerSelect>
              </LedgerField>

              <LedgerField id="classify-kind" label={t('Classify_Filter_Kind')}>
                <LedgerSelect
                  id="classify-kind"
                  value={filters.kind}
                  onChange={(event) =>
                    changeFilters({
                      accountId: selectedAccount,
                      kind: parseKind(event.target.value),
                    })
                  }
                >
                  {MOVEMENT_KINDS.map((kind) => (
                    <option key={kind} value={kind}>
                      {t(KIND_LABEL_KEYS[kind])}
                    </option>
                  ))}
                </LedgerSelect>
              </LedgerField>
            </div>

            <p role="status" className="text-sm">
              <strong>{t('Classify_PendingCount', { p0: data.totalPending })}</strong>
            </p>

            {canOperate && data.suggestedCount > 0 ? (
              <Dialog open={confirmOpen} onOpenChange={setConfirmOpen}>
                <DialogTrigger asChild>
                  <Button type="button" variant="secondary" disabled={applyAll.isPending}>
                    {t('Classify_ApplyAll', { p0: data.suggestedCount })}
                  </Button>
                </DialogTrigger>
                <DialogContent>
                  <DialogHeader>
                    <DialogTitle>
                      {t('Classify_ApplyAll', { p0: data.suggestedCount })}
                    </DialogTitle>
                    <DialogDescription>
                      {t('Classify_ApplyAll_Confirm', { p0: data.suggestedCount })}
                    </DialogDescription>
                  </DialogHeader>
                  <DialogFooter>
                    <DialogClose asChild>
                      <Button type="button" variant="outline">
                        {t('common:Ui_Cancel')}
                      </Button>
                    </DialogClose>
                    <Button
                      type="button"
                      disabled={applyAll.isPending}
                      onClick={() =>
                        applyAll.mutate(undefined, {
                          onSuccess: (result) => {
                            setConfirmOpen(false)
                            setDoneRows({})
                            setNotice(t('Classify_ApplyAll_Done', { p0: result.classified }))
                          },
                        })
                      }
                    >
                      {t('Classify_ApplyAll', { p0: data.suggestedCount })}
                    </Button>
                  </DialogFooter>
                </DialogContent>
              </Dialog>
            ) : null}

            {applyAll.isError ? (
              <LedgerError message={errorMessage(applyAll.error)} />
            ) : null}

            {data.cards.length === 0 && Object.keys(doneRows).length === 0 ? (
              <p className="text-sm text-muted-foreground">{t('Classify_Empty')}</p>
            ) : (
              <div className="flex flex-col gap-4">
                {Object.entries(doneRows).map(([id, categoryName]) => (
                  <DoneCard
                    key={`done-${id}`}
                    id={Number(id)}
                    categoryName={categoryName}
                    onUndone={(entryId) =>
                      setDoneRows((current) => {
                        const next = { ...current }
                        delete next[entryId]
                        return next
                      })
                    }
                  />
                ))}

                {data.cards.map((card) => (
                  <PendingCard
                    key={card.transaction.id}
                    card={card}
                    canOperate={canOperate}
                    onClassified={(id, categoryName) =>
                      setDoneRows((current) => ({ ...current, [id]: categoryName }))
                    }
                  />
                ))}
              </div>
            )}

            {data.pageCount > 1 ? (
              <nav className="flex items-center justify-between gap-2">
                <Button
                  type="button"
                  variant="outline"
                  disabled={data.pageNumber <= 1}
                  onClick={() => goToPage(data.pageNumber - 1)}
                >
                  {t('Action_Previous')}
                </Button>
                <span className="text-sm text-muted-foreground">
                  {t('Paging_Page', { p0: data.pageNumber, p1: data.pageCount })}
                </span>
                <Button
                  type="button"
                  variant="outline"
                  disabled={data.pageNumber >= data.pageCount}
                  onClick={() => goToPage(data.pageNumber + 1)}
                >
                  {t('Action_Next')}
                </Button>
              </nav>
            ) : null}
          </>
        )
      ) : null}
    </div>
  )
}
