import { useEffect, useState, type FormEvent } from 'react'
import { useTranslation } from 'react-i18next'
import { Link, useSearchParams } from 'react-router'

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
import { Input } from '@/components/ui/input'
import { Label } from '@/components/ui/label'
import { useCan } from '@/app/permissions'
import {
  BankingError,
  BankingNav,
  BankingSelect,
  BankingSkeleton,
} from '@/features/banking/BankingUi'
import {
  BankingApiError,
  useConfirmAllReconciliation,
  useConfirmReconciliation,
  useIgnoreReconciliation,
  useMarkNotAFee,
  useReconciliation,
  useSearchReconcileMembers,
  useUndoReconciliation,
} from '@/features/banking/api'
import { useBankingErrorMessage } from '@/features/banking/errors'
import { useEnsureDueCharges } from '@/features/fees/useEnsureDueCharges'
import {
  formatConcept,
  formatDate,
  formatMoney,
  formatMonth,
  formatScore,
  joinMonths,
} from '@/features/banking/format'
import type {
  ReconcileBulkConfirm,
  ReconcileDebtOption,
  ReconcileDone,
  ReconcileMemberOption,
  ReconcileMonthChoice,
  ReconcileRow,
  ReconcileSuggestion,
} from '@/features/banking/types'

type ConfirmPayload = {
  memberId: number
  chargeIds: number[]
  chosenMonth: string | null
  extraChargeIds: number[]
  learnAlias: boolean
  allowOverpayment: boolean
}

function parseAccountId(value: string | null): number | undefined {
  const parsed = Number.parseInt(value ?? '', 10)
  return Number.isFinite(parsed) && parsed > 0 ? parsed : undefined
}

function parsePage(value: string | null): number {
  const parsed = Number.parseInt(value ?? '1', 10)
  return Number.isFinite(parsed) && parsed > 0 ? parsed : 1
}

function initialMonth(suggestion: ReconcileSuggestion | ReconcileMemberOption): string {
  return (
    suggestion.suggestedMonth ??
    suggestion.monthChoices.find((choice) => choice.suggested)?.periodStart ??
    suggestion.monthChoices.find((choice) => !choice.isPaid)?.periodStart ??
    ''
  )
}

function confidenceVariant(confidence: ReconcileSuggestion['confidence']) {
  if (confidence === 'High') {
    return 'default' as const
  }

  return confidence === 'Medium' ? ('secondary' as const) : ('outline' as const)
}

function DebtCheckboxes({
  label,
  debts,
  selected,
  onChange,
}: {
  label: string
  debts: ReconcileDebtOption[]
  selected: number[]
  onChange: (ids: number[]) => void
}) {
  const { t, i18n } = useTranslation('banking')
  const language = i18n.language

  function toggle(id: number) {
    onChange(selected.includes(id) ? selected.filter((value) => value !== id) : [...selected, id])
  }

  return (
    <fieldset className="flex flex-col gap-2">
      <legend className="text-sm font-medium">{label}</legend>
      {debts.map((debt) => (
        <label key={debt.chargeId} className="flex items-start gap-2 text-sm">
          <input
            type="checkbox"
            className="mt-1 accent-primary"
            checked={selected.includes(debt.chargeId)}
            onChange={() => toggle(debt.chargeId)}
          />
          <span>
            {t('Reconcile_DebtOption', {
              p0: formatConcept(debt.concept, language),
              p1: formatMoney(debt.pending, language),
            })}
          </span>
        </label>
      ))}
    </fieldset>
  )
}

function SuggestionDetails({ suggestion }: { suggestion: ReconcileSuggestion }) {
  const { t, i18n } = useTranslation('banking')
  const language = i18n.language
  const first = suggestion.charges[0]

  return (
    <section aria-label={suggestion.memberName} className="flex flex-col gap-2">
      <p className="text-sm break-words">
        <strong>
          {suggestion.memberName} ({suggestion.memberNumber})
        </strong>
        {suggestion.memberAlias ? ` — ${suggestion.memberAlias}` : null}
      </p>

      {suggestion.hasMonthlyFee ? (
        <>
          {first ? (
            <p className="text-sm font-medium">
              {formatConcept(first.concept, language)} ·{' '}
              {formatMoney(first.pending, language)}
            </p>
          ) : null}
          {suggestion.coveredMonths.length > 1 ? (
            <p className="text-sm text-muted-foreground">
              {t('Reconcile_CoversMonths', {
                p0: joinMonths(suggestion.coveredMonths, language),
              })}
            </p>
          ) : null}
        </>
      ) : (
        <ul className="flex flex-col gap-1 text-sm">
          {suggestion.charges.map((charge) => (
            <li key={charge.chargeId}>
              {t('Reconcile_DebtOption', {
                p0: formatConcept(charge.concept, language),
                p1: formatMoney(charge.pending, language),
              })}
            </li>
          ))}
        </ul>
      )}

      <p>
        <Badge variant={confidenceVariant(suggestion.confidence)}>
          {t(`Reconcile_Confidence_${suggestion.confidence}`)}
        </Badge>
      </p>
      <p className="text-xs text-muted-foreground">
        {t('Reconcile_ScoreLabel', { p0: formatScore(suggestion.score, language) })}
        {suggestion.reasons.length > 0
          ? ` · ${suggestion.reasons.map((reason) => t(`Reason_${reason}`)).join(' · ')}`
          : null}
      </p>
    </section>
  )
}

function MonthField({
  id,
  value,
  choices,
  onChange,
}: {
  id: string
  value: string
  choices: ReconcileMonthChoice[]
  onChange: (value: string) => void
}) {
  const { t, i18n } = useTranslation('banking')
  const language = i18n.language

  return (
    <BankingSelect
      id={id}
      label={t('Reconcile_Month')}
      value={value}
      onChange={onChange}
      options={choices.map((choice) => ({
        value: choice.periodStart,
        disabled: choice.isPaid,
        label: `${formatMonth(choice.periodStart, language)} · ${formatMoney(choice.amount, language)}${
          choice.isPaid ? ` ${t('Reconcile_MonthPaid')}` : ''
        }`,
      }))}
    />
  )
}

function MemberOption({
  member,
  transactionId,
  disabled,
  onAssign,
}: {
  member: ReconcileMemberOption
  transactionId: number
  disabled: boolean
  onAssign: (payload: ConfirmPayload) => void
}) {
  const { t } = useTranslation('banking')
  const [month, setMonth] = useState(initialMonth(member))
  const [extras, setExtras] = useState<number[]>([])
  const [charges, setCharges] = useState<number[]>(
    member.hasMonthlyFee ? [] : member.extraCharges.slice(0, 1).map((debt) => debt.chargeId),
  )

  if (!member.hasMonthlyFee && member.extraCharges.length === 0) {
    return (
      <li className="rounded-md border border-border px-3 py-2">
        <p className="text-sm font-medium break-words">
          {member.memberName} ({member.memberNumber})
          {member.memberAlias ? ` — ${member.memberAlias}` : null}
        </p>
        <p role="note" className="text-sm text-muted-foreground">
          {t('Reconcile_Error_NoMonthlyFee')}
        </p>
      </li>
    )
  }

  return (
    <li className="flex flex-col gap-3 rounded-md border border-border px-3 py-3">
      <p className="text-sm font-medium break-words">
        {member.memberName} ({member.memberNumber})
        {member.memberAlias ? ` — ${member.memberAlias}` : null}
      </p>

      {member.hasMonthlyFee ? (
        <>
          <MonthField
            id={`month-member-${member.memberId}-${transactionId}`}
            value={month}
            choices={member.monthChoices}
            onChange={setMonth}
          />
          {member.extraCharges.length > 0 ? (
            <DebtCheckboxes
              label={t('Reconcile_ExtraCharges')}
              debts={member.extraCharges}
              selected={extras}
              onChange={setExtras}
            />
          ) : null}
        </>
      ) : (
        <DebtCheckboxes
          label={t('Reconcile_Charges')}
          debts={member.extraCharges}
          selected={charges}
          onChange={setCharges}
        />
      )}

      <div>
        <Button
          type="button"
          variant="secondary"
          disabled={disabled || (!member.hasMonthlyFee && charges.length === 0)}
          onClick={() =>
            onAssign({
              memberId: member.memberId,
              chargeIds: member.hasMonthlyFee ? [] : charges,
              chosenMonth: member.hasMonthlyFee ? month || null : null,
              extraChargeIds: member.hasMonthlyFee ? extras : [],
              learnAlias: true,
              allowOverpayment: false,
            })
          }
        >
          {t('Reconcile_Action_Assign')}
        </Button>
      </div>
    </li>
  )
}

function MemberSearch({
  transactionId,
  accountId,
  page,
  disabled,
  onAssign,
}: {
  transactionId: number
  accountId: number | undefined
  page: number
  disabled: boolean
  onAssign: (payload: ConfirmPayload) => void
}) {
  const { t } = useTranslation('banking')
  const [query, setQuery] = useState('')
  const [submitted, setSubmitted] = useState<string | null>(null)
  const search = useSearchReconcileMembers(
    transactionId,
    submitted ?? '',
    accountId,
    page,
    submitted !== null,
  )
  const errorMessage = useBankingErrorMessage()

  function handleSubmit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    setSubmitted(query)
  }

  return (
    <div className="flex flex-col gap-3">
      <form onSubmit={handleSubmit} className="flex flex-col gap-2 sm:flex-row sm:items-end">
        <div className="flex flex-1 flex-col gap-2">
          <Label htmlFor={`search-${transactionId}`}>{t('Reconcile_Search')}</Label>
          <Input
            id={`search-${transactionId}`}
            type="search"
            value={query}
            placeholder={t('Reconcile_SearchPlaceholder')}
            onChange={(event) => setQuery(event.target.value)}
          />
        </div>
        <Button type="submit" variant="secondary">
          {t('Reconcile_Search')}
        </Button>
      </form>

      {search.isPending ? <BankingSkeleton rows={2} /> : null}

      {search.isError ? (
        <BankingError
          message={errorMessage(search.error)}
          onRetry={() => void search.refetch()}
        />
      ) : null}

      {search.data ? (
        search.data.members.length === 0 ? (
          <p className="text-sm text-muted-foreground">{t('Reconcile_NoMembersFound')}</p>
        ) : (
          <ul className="flex flex-col gap-2">
            {search.data.members.map((member) => (
              <MemberOption
                key={member.memberId}
                member={member}
                transactionId={transactionId}
                disabled={disabled}
                onAssign={onAssign}
              />
            ))}
          </ul>
        )
      ) : null}
    </div>
  )
}

function PendingCard({
  row,
  accountId,
  page,
  onDone,
}: {
  row: ReconcileRow
  accountId: number | undefined
  page: number
  onDone: (done: ReconcileDone) => void
}) {
  const { t, i18n } = useTranslation('banking')
  const language = i18n.language
  const best = row.suggestions[0]
  const confirm = useConfirmReconciliation()
  const notAFee = useMarkNotAFee()
  const ignore = useIgnoreReconciliation()
  const errorMessage = useBankingErrorMessage()
  const mayOperate = useCan()('treasury')

  const [error, setError] = useState<unknown>(null)
  const [lastPayload, setLastPayload] = useState<ConfirmPayload | null>(null)
  const [selectedMonth, setSelectedMonth] = useState(best ? initialMonth(best) : '')
  const [selectedExtras, setSelectedExtras] = useState<number[]>([])
  const [selectedCharges, setSelectedCharges] = useState<number[]>(
    best?.hasMonthlyFee ? [] : (best?.feeChargeIds ?? []),
  )
  const [learnAlias, setLearnAlias] = useState(true)
  const [allowOverpayment, setAllowOverpayment] = useState(false)

  const busy = confirm.isPending || notAFee.isPending || ignore.isPending
  const overpayment = error instanceof BankingApiError && error.problem?.code === 'banking.overpayment'

  function runConfirm(payload: ConfirmPayload) {
    setError(null)
    setLastPayload(payload)
    confirm.mutate(
      { transactionId: row.transaction.id, ...payload },
      { onSuccess: onDone, onError: setError },
    )
  }

  function confirmBest() {
    if (!best) {
      return
    }

    runConfirm({
      memberId: best.memberId,
      chargeIds: best.hasMonthlyFee ? [] : selectedCharges,
      chosenMonth: best.hasMonthlyFee ? selectedMonth || null : null,
      extraChargeIds: best.hasMonthlyFee ? selectedExtras : [],
      learnAlias,
      allowOverpayment,
    })
  }

  return (
    <Card>
      <CardContent className="flex flex-col gap-4 px-4 py-4">
        <div className="flex items-start justify-between gap-3">
          <div className="flex min-w-0 flex-col gap-1">
            <span className="text-sm text-muted-foreground">
              {formatDate(row.transaction.bookingDate, language)}
            </span>
            <span className="font-medium break-words">{row.transaction.movement}</span>
            {row.transaction.details ? (
              <span className="text-sm text-muted-foreground break-words">
                {row.transaction.details}
              </span>
            ) : null}
          </div>
          <span className="font-semibold tabular-nums">
            {formatMoney(row.transaction.amount, language)}
          </span>
        </div>

        {error ? (
          <Alert variant="destructive">
            <AlertDescription className="flex flex-col items-start gap-2">
              <span>{errorMessage(error)}</span>
              {mayOperate && overpayment && lastPayload ? (
                <Button
                  type="button"
                  size="sm"
                  variant="outline"
                  disabled={busy}
                  onClick={() => runConfirm({ ...lastPayload, allowOverpayment: true })}
                >
                  {t('Reconcile_Action_RetryOverpayment')}
                </Button>
              ) : null}
            </AlertDescription>
          </Alert>
        ) : null}

        {best ? (
          <>
            {row.ambiguous ? (
              <p role="note" className="text-sm font-medium">
                {t('Reconcile_Ambiguous')}
              </p>
            ) : null}

            <SuggestionDetails suggestion={best} />

            {mayOperate && best.hasMonthlyFee ? (
              <>
                <MonthField
                  id={`month-${row.transaction.id}`}
                  value={selectedMonth}
                  choices={best.monthChoices}
                  onChange={setSelectedMonth}
                />
                {best.extraCharges.length > 0 ? (
                  <DebtCheckboxes
                    label={t('Reconcile_ExtraCharges')}
                    debts={best.extraCharges}
                    selected={selectedExtras}
                    onChange={setSelectedExtras}
                  />
                ) : null}
              </>
            ) : null}

            {mayOperate && !best.hasMonthlyFee && best.charges.length > 0 ? (
              <DebtCheckboxes
                label={t('Reconcile_Charges')}
                debts={best.charges}
                selected={selectedCharges}
                onChange={setSelectedCharges}
              />
            ) : null}

            {mayOperate ? (
              <details className="rounded-md border border-border px-3 py-2">
                <summary className="cursor-pointer text-sm font-medium">
                  {t('Reconcile_MoreOptions')}
                </summary>
                <div className="mt-2 flex flex-col gap-2 text-sm">
                  <label className="flex items-start gap-2">
                    <input
                      type="checkbox"
                      className="mt-1 accent-primary"
                      checked={learnAlias}
                      onChange={(event) => setLearnAlias(event.target.checked)}
                    />
                    <span>{t('Reconcile_LearnAlias')}</span>
                  </label>
                  <label className="flex items-start gap-2">
                    <input
                      type="checkbox"
                      className="mt-1 accent-primary"
                      checked={allowOverpayment}
                      onChange={(event) => setAllowOverpayment(event.target.checked)}
                    />
                    <span>{t('Reconcile_AllowOverpayment')}</span>
                  </label>
                </div>
              </details>
            ) : null}

            {mayOperate ? (
              <div>
                <Button
                  type="button"
                  size="lg"
                  className="w-full sm:w-auto"
                  disabled={busy || (!best.hasMonthlyFee && selectedCharges.length === 0)}
                  onClick={confirmBest}
                >
                  {t('Reconcile_Action_Confirm')}
                </Button>
              </div>
            ) : null}
          </>
        ) : (
          <p role="note" className="text-sm text-muted-foreground">
            {t('Reconcile_NoSuggestion')}
          </p>
        )}

        {mayOperate ? (
          <div className="flex flex-col gap-2 sm:flex-row">
            <Button
              type="button"
              variant="secondary"
              size="lg"
              className="w-full sm:w-auto"
              disabled={busy}
              onClick={() =>
                notAFee.mutate(row.transaction.id, { onSuccess: onDone, onError: setError })
              }
            >
              {t('Reconcile_Action_NotAFee')}
            </Button>
            <Button
              type="button"
              variant="outline"
              size="lg"
              className="w-full sm:w-auto"
              disabled={busy}
              onClick={() =>
                ignore.mutate(row.transaction.id, { onSuccess: onDone, onError: setError })
              }
            >
              {t('Reconcile_Action_Ignore')}
            </Button>
          </div>
        ) : null}

        {mayOperate ? (
          <details className="rounded-md border border-border px-3 py-2" open={!best}>
            <summary className="cursor-pointer text-sm font-medium">
              {t('Reconcile_Action_AssignOther')}
            </summary>
            <div className="mt-3">
              <MemberSearch
                transactionId={row.transaction.id}
                accountId={accountId}
                page={page}
                disabled={busy}
                onAssign={runConfirm}
              />
            </div>
          </details>
        ) : null}

        {best && row.suggestions.length > 1 ? (
          <details className="rounded-md border border-border px-3 py-2">
            <summary className="cursor-pointer text-sm font-medium">
              {t('Reconcile_OtherSuggestions')}
            </summary>
            <ul className="mt-3 flex flex-col gap-3">
              {row.suggestions.slice(1).map((suggestion) => (
                <li
                  key={suggestion.memberId}
                  className="flex flex-col gap-2 border-t border-border pt-3 first:border-t-0 first:pt-0"
                >
                  <SuggestionDetails suggestion={suggestion} />
                  {mayOperate ? (
                    <div>
                      <Button
                        type="button"
                        variant="secondary"
                        size="sm"
                        disabled={busy}
                        onClick={() =>
                          runConfirm({
                            memberId: suggestion.memberId,
                            chargeIds: suggestion.hasMonthlyFee ? [] : suggestion.feeChargeIds,
                            chosenMonth: suggestion.hasMonthlyFee
                              ? (suggestion.suggestedMonth ?? null)
                              : null,
                            extraChargeIds: [],
                            learnAlias: true,
                            allowOverpayment: false,
                          })
                        }
                      >
                        {t('Reconcile_Action_Confirm')}
                      </Button>
                    </div>
                  ) : null}
                </li>
              ))}
            </ul>
          </details>
        ) : null}
      </CardContent>
    </Card>
  )
}

function DoneCard({ done, onUndone }: { done: ReconcileDone; onUndone: () => void }) {
  const { t, i18n } = useTranslation('banking')
  const language = i18n.language
  const undo = useUndoReconciliation()
  const errorMessage = useBankingErrorMessage()
  const [error, setError] = useState<unknown>(null)
  const mayOperate = useCan()('treasury')

  const concepts = done.concepts
    .map((concept) => formatConcept(concept, language))
    .join(', ')

  return (
    <Card>
      <CardContent className="flex flex-col gap-3 px-4 py-4">
        <p role="status" className="text-sm break-words">
          {done.status === 'Matched' ? (
            t('Reconcile_MatchedSummary', {
              p0: done.memberName ?? '—',
              p1: concepts || '—',
            })
          ) : done.status === 'NotAFee' ? (
            <>
              {t('Reconcile_NotAFeeSummary')}
              {' · '}
              <Link
                to="/ledger/classify"
                className="font-medium underline-offset-4 hover:underline"
              >
                {t('Reconcile_LinkClassify')}
              </Link>
            </>
          ) : done.status === 'Ignored' ? (
            t('Reconcile_IgnoredSummary')
          ) : (
            t('Reconcile_ReviewedSummary')
          )}
        </p>

        {error ? (
          <Alert variant="destructive">
            <AlertDescription>{errorMessage(error)}</AlertDescription>
          </Alert>
        ) : null}

        {mayOperate ? (
          <div>
            <Button
              type="button"
              variant="secondary"
              disabled={undo.isPending}
              onClick={() =>
                undo.mutate(done.transactionId, {
                  onSuccess: onUndone,
                  onError: setError,
                })
              }
            >
              {t('Reconcile_Action_Undo')}
            </Button>
          </div>
        ) : null}
      </CardContent>
    </Card>
  )
}

function ConfirmAllCard({
  accountId,
  confirmableCount,
  onDone,
}: {
  accountId: number
  confirmableCount: number
  onDone: (result: ReconcileBulkConfirm) => void
}) {
  const { t } = useTranslation('banking')
  const [open, setOpen] = useState(false)
  const confirmAll = useConfirmAllReconciliation()
  const errorMessage = useBankingErrorMessage()

  return (
    <Card>
      <CardContent className="flex flex-col gap-3 px-4 py-4">
        <p className="text-sm">{t('Reconcile_ConfirmAll_Count', { p0: confirmableCount })}</p>

        {confirmAll.isError ? (
          <Alert variant="destructive">
            <AlertDescription>{errorMessage(confirmAll.error)}</AlertDescription>
          </Alert>
        ) : null}

        <Dialog open={open} onOpenChange={setOpen}>
          <DialogTrigger asChild>
            <Button type="button" size="lg" className="w-full sm:w-auto">
              {t('Reconcile_Action_ConfirmAll', { p0: confirmableCount })}
            </Button>
          </DialogTrigger>
          <DialogContent>
            <DialogHeader>
              <DialogTitle>{t('Reconcile_Action_ConfirmAll', { p0: confirmableCount })}</DialogTitle>
              <DialogDescription>
                {t('Reconcile_ConfirmAll_Confirm', { p0: confirmableCount })}
              </DialogDescription>
            </DialogHeader>
            <DialogFooter>
              <DialogClose asChild>
                <Button type="button" variant="outline">
                  {t('Action_Cancel')}
                </Button>
              </DialogClose>
              <Button
                type="button"
                disabled={confirmAll.isPending}
                onClick={() =>
                  confirmAll.mutate(accountId, {
                    onSuccess: (result) => {
                      setOpen(false)
                      onDone(result)
                    },
                  })
                }
              >
                {t('Reconcile_Action_ConfirmAll', { p0: confirmableCount })}
              </Button>
            </DialogFooter>
          </DialogContent>
        </Dialog>
      </CardContent>
    </Card>
  )
}

export function ReconcilePage() {
  const { t } = useTranslation('banking')
  const [searchParams, setSearchParams] = useSearchParams()
  const errorMessage = useBankingErrorMessage()
  const mayOperate = useCan()('treasury')
  const accountId = parseAccountId(searchParams.get('accountId'))
  const page = parsePage(searchParams.get('page'))

  useEnsureDueCharges()
  const list = useReconciliation({ accountId, page })

  const [doneRows, setDoneRows] = useState<Record<number, ReconcileDone>>({})
  const [bulkResult, setBulkResult] = useState<ReconcileBulkConfirm | null>(null)

  useEffect(() => {
    setDoneRows({})
    setBulkResult(null)
  }, [accountId, page])

  const data = list.data
  const selectedAccount = data?.accountId ?? accountId
  const accounts = data?.accounts ?? []

  function changeAccount(value: string) {
    const params = new URLSearchParams()
    if (value) {
      params.set('accountId', value)
    }
    setSearchParams(params)
  }

  function goToPage(next: number) {
    const params = new URLSearchParams()
    if (selectedAccount) {
      params.set('accountId', String(selectedAccount))
    }
    if (next > 1) {
      params.set('page', String(next))
    }
    setSearchParams(params)
  }

  return (
    <div className="flex flex-col gap-6">
      <div className="flex flex-col gap-1">
        <h1 className="text-2xl font-semibold tracking-tight">{t('Reconcile_Title')}</h1>
      </div>

      <BankingNav />

      {list.isPending ? <BankingSkeleton rows={5} /> : null}

      {list.isError ? (
        <BankingError
          message={errorMessage(list.error)}
          onRetry={() => void list.refetch()}
        />
      ) : null}

      {data ? (
        accounts.length === 0 ? (
          <p className="text-sm text-muted-foreground">{t('Reconcile_Empty')}</p>
        ) : (
          <div className="flex flex-col gap-4">
            <BankingSelect
              id="reconcile-account"
              label={t('Filter_Account')}
              value={selectedAccount ? String(selectedAccount) : ''}
              onChange={changeAccount}
              options={accounts.map((account) => ({
                value: String(account.id),
                label: account.displayName,
              }))}
            />

            <p className="text-sm" role="status">
              <strong>{t('Reconcile_PendingCount', { p0: data.totalPending })}</strong>
            </p>

            {data.totalPending === 0 ? (
              <p className="text-sm text-muted-foreground">{t('Reconcile_Empty')}</p>
            ) : (
              <>
                {bulkResult ? (
                  <Alert>
                    <AlertDescription>
                      {t('Reconcile_ConfirmAll_Done', {
                        p0: bulkResult.confirmed,
                        p1: bulkResult.skipped,
                      })}
                    </AlertDescription>
                  </Alert>
                ) : null}

                {mayOperate && data.confirmableCount > 0 && data.accountId ? (
                  <ConfirmAllCard
                    accountId={data.accountId}
                    confirmableCount={data.confirmableCount}
                    onDone={setBulkResult}
                  />
                ) : null}

                {data.rows.length === 0 ? (
                  <p className="text-sm text-muted-foreground">{t('Reconcile_Empty')}</p>
                ) : (
                  <div className="flex flex-col gap-4">
                    {data.rows.map((row) => {
                      const done = doneRows[row.transaction.id]
                      return done ? (
                        <DoneCard
                          key={row.transaction.id}
                          done={done}
                          onUndone={() =>
                            setDoneRows((current) => {
                              const next = { ...current }
                              delete next[row.transaction.id]
                              return next
                            })
                          }
                        />
                      ) : (
                        <PendingCard
                          key={row.transaction.id}
                          row={row}
                          accountId={data.accountId ?? undefined}
                          page={data.pageNumber}
                          onDone={(value) =>
                            setDoneRows((current) => ({
                              ...current,
                              [value.transactionId]: value,
                            }))
                          }
                        />
                      )
                    })}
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
            )}
          </div>
        )
      ) : null}

      <div className="flex flex-wrap gap-2">
        <Button asChild variant="outline">
          <Link to="/banking">{t('Link_Movements')}</Link>
        </Button>
      </div>
    </div>
  )
}
