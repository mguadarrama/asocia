import { useEffect, useState, type FormEvent } from 'react'
import { useTranslation } from 'react-i18next'
import { Link, useLocation, useSearchParams } from 'react-router'

import { Alert, AlertDescription } from '@/components/ui/alert'
import { Badge } from '@/components/ui/badge'
import { Button } from '@/components/ui/button'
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
import {
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableHeader,
  TableRow,
} from '@/components/ui/table'
import { useCan } from '@/app/permissions'
import { MembersError, MembersSkeleton } from '@/features/members/MembersUi'
import {
  downloadImportSample,
  downloadMembersCsv,
  useCapitalOverview,
  useInviteNeverLoggedIn,
  useMembersList,
} from '@/features/members/api'
import { useMemberErrorMessage } from '@/features/members/errors'
import { formatAmount, formatDate } from '@/features/members/format'
import {
  MEMBER_LIST_STATUSES,
  type MemberListStatus,
} from '@/features/members/types'

const STATUS_LABEL_KEYS: Record<MemberListStatus, string> = {
  active: 'Filter_Active',
  left: 'Filter_Left',
  all: 'Filter_All',
  never: 'Filter_Never',
  noemail: 'Filter_NoEmail',
}

function parseStatus(value: string | null): MemberListStatus {
  return MEMBER_LIST_STATUSES.includes(value as MemberListStatus)
    ? (value as MemberListStatus)
    : 'active'
}

function parsePage(value: string | null): number {
  const parsed = Number.parseInt(value ?? '1', 10)
  return Number.isFinite(parsed) && parsed > 0 ? parsed : 1
}

export function MembersListPage() {
  const { t, i18n } = useTranslation('members')
  const [searchParams, setSearchParams] = useSearchParams()
  const location = useLocation()
  const can = useCan()
  const canManage = can('secretary')
  const canImport = can('admin')
  const errorMessage = useMemberErrorMessage()

  const search = searchParams.get('search') ?? ''
  const status = parseStatus(searchParams.get('status'))
  const page = parsePage(searchParams.get('page'))

  const [searchText, setSearchText] = useState(search)
  const [inviteSent, setInviteSent] = useState<number | null>(null)
  const [downloadError, setDownloadError] = useState<unknown>(null)
  const [downloading, setDownloading] = useState<'export' | 'sample' | null>(null)
  const [exportOpen, setExportOpen] = useState(false)

  const notice = (location.state as { notice?: string } | null)?.notice
  const list = useMembersList({ search, status, page })
  // El capital social solo se pide cuando la entidad es una cooperativa.
  const capital = useCapitalOverview(list.data?.capitalEnabled === true)
  const capitalBalances = new Map(
    (capital.data?.items ?? []).map((item) => [item.memberId, item.balance]),
  )

  useEffect(() => {
    setSearchText(search)
  }, [search])

  function updateParams(next: {
    search?: string
    status?: MemberListStatus
    page?: number
  }) {
    const params = new URLSearchParams()
    const nextSearch = (next.search ?? search).trim()
    if (nextSearch) {
      params.set('search', nextSearch)
    }

    const nextStatus = next.status ?? status
    if (nextStatus !== 'active') {
      params.set('status', nextStatus)
    }

    const nextPage = next.page ?? 1
    if (nextPage > 1) {
      params.set('page', String(nextPage))
    }

    setInviteSent(null)
    setSearchParams(params)
  }

  function handleSearch(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    updateParams({ search: searchText, page: 1 })
  }

  async function runDownload(kind: 'export' | 'sample', action: () => Promise<void>) {
    setDownloading(kind)
    setDownloadError(null)
    try {
      await action()
    } catch (error) {
      setDownloadError(error)
    } finally {
      setDownloading(null)
    }
  }

  const showLeaveColumn = status === 'left' || status === 'all'
  const items = list.data?.items ?? []

  return (
    <div className="flex flex-col gap-6">
      <div className="flex flex-col gap-2">
        <h1 className="text-2xl font-semibold tracking-tight">{t('Title_List')}</h1>
      </div>

      {notice ? (
        <Alert>
          <AlertDescription>{notice}</AlertDescription>
        </Alert>
      ) : null}

      <form onSubmit={handleSearch} className="flex flex-col gap-3 sm:flex-row sm:items-end">
        <div className="flex flex-1 flex-col gap-2">
          <Label htmlFor="members-search">{t('Search_Label')}</Label>
          <Input
            id="members-search"
            type="search"
            value={searchText}
            placeholder={t('Search_Placeholder')}
            onChange={(event) => setSearchText(event.target.value)}
          />
        </div>
        <Button type="submit">{t('Search_Button')}</Button>
      </form>

      <div className="flex flex-col gap-2">
        <span className="text-sm font-medium">{t('Filter_Label')}</span>
        <div className="flex flex-wrap gap-2" role="group" aria-label={t('Filter_Label')}>
          {MEMBER_LIST_STATUSES.map((value) => (
            <Button
              key={value}
              type="button"
              size="sm"
              variant={status === value ? 'default' : 'outline'}
              aria-pressed={status === value}
              onClick={() => updateParams({ status: value, page: 1 })}
            >
              {t(STATUS_LABEL_KEYS[value])}
            </Button>
          ))}
        </div>
      </div>

      {canManage || canImport ? (
        <div className="flex flex-wrap gap-2">
          {canManage ? (
            <Button asChild>
              <Link to="/members/new">{t('Action_New')}</Link>
            </Button>
          ) : null}
          {canImport ? (
            <Button asChild variant="secondary">
              <Link to="/members/import">{t('Action_Import')}</Link>
            </Button>
          ) : null}
          {canManage ? (
            <>
              <Button
                type="button"
                variant="secondary"
                disabled={downloading !== null}
                onClick={() => setExportOpen(true)}
              >
                {t('Action_Export')}
              </Button>
              <Button
                type="button"
                variant="secondary"
                disabled={downloading !== null}
                onClick={() => runDownload('sample', () => downloadImportSample())}
              >
                {t('Action_DownloadSample')}
              </Button>
              {status === 'never' ? (
                <InviteNeverLoggedInDialog
                  count={list.data?.totalCount ?? 0}
                  disabled={!list.data || list.data.totalCount === 0}
                  onDone={setInviteSent}
                />
              ) : null}
            </>
          ) : null}
        </div>
      ) : null}

      <Dialog open={exportOpen} onOpenChange={setExportOpen}>
        <DialogContent>
          <DialogHeader>
            <DialogTitle>{t('Export_Warning_Title')}</DialogTitle>
            <DialogDescription>{t('Export_Warning')}</DialogDescription>
          </DialogHeader>
          <DialogFooter>
            <DialogClose asChild>
              <Button type="button" variant="outline">
                {t('Action_Cancel')}
              </Button>
            </DialogClose>
            <Button
              type="button"
              disabled={downloading !== null}
              onClick={() => {
                setExportOpen(false)
                void runDownload('export', () => downloadMembersCsv({ search, status }))
              }}
            >
              {t('Export_Confirm')}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>

      {downloadError ? <MembersError message={errorMessage(downloadError)} /> : null}

      {inviteSent !== null ? (
        <Alert>
          <AlertDescription>{t('InviteAll_Result', { p0: inviteSent })}</AlertDescription>
        </Alert>
      ) : null}

      {list.isPending ? <MembersSkeleton rows={6} /> : null}

      {list.isError ? (
        <MembersError message={errorMessage(list.error)} onRetry={() => void list.refetch()} />
      ) : null}

      {list.data ? (
        <>
          <p className="text-sm text-muted-foreground">
            {t('List_Showing', { p0: items.length, p1: list.data.totalCount })}
          </p>

          {items.length === 0 ? (
            <p>{t('List_Empty')}</p>
          ) : (
            <>
              <Table>
                <TableHeader>
                  <TableRow>
                    <TableHead>{t('Column_Alias')}</TableHead>
                    <TableHead>{t('Column_Name')}</TableHead>
                    <TableHead>{t('Column_Email')}</TableHead>
                    <TableHead>{t('Column_Phone')}</TableHead>
                    {list.data.capitalEnabled ? (
                      <TableHead>{t('Column_Capital')}</TableHead>
                    ) : null}
                    {showLeaveColumn ? <TableHead>{t('Column_LeftOn')}</TableHead> : null}
                    <TableHead>{t('Column_Actions')}</TableHead>
                  </TableRow>
                </TableHeader>
                <TableBody>
                  {items.map((member) => (
                    <TableRow key={member.id}>
                      <TableCell>{member.alias ?? ''}</TableCell>
                      <TableCell>
                        <Link
                          to={`/members/${member.id}`}
                          className="font-medium underline-offset-4 hover:underline"
                        >
                          {member.fullName}
                        </Link>
                        {member.anonymizedAtUtc ? (
                          <Badge variant="secondary" className="ml-2">
                            {t('Field_Anonymized')}
                          </Badge>
                        ) : null}
                      </TableCell>
                      <TableCell>{member.email ?? ''}</TableCell>
                      <TableCell>{member.phone ?? ''}</TableCell>
                      {list.data.capitalEnabled ? (
                        <TableCell>
                          {capital.data
                            ? formatAmount(capitalBalances.get(member.id) ?? 0, i18n.language)
                            : ''}
                        </TableCell>
                      ) : null}
                      {showLeaveColumn ? (
                        <TableCell>
                          {member.leftOn ? formatDate(member.leftOn) : ''}
                        </TableCell>
                      ) : null}
                      <TableCell>
                        <div className="flex flex-wrap gap-2">
                          <Button asChild size="sm" variant="secondary">
                            <Link to={`/members/${member.id}`}>{t('Action_Details')}</Link>
                          </Button>
                          {canManage ? (
                            <Button asChild size="sm" variant="secondary">
                              <Link to={`/members/${member.id}/edit`}>{t('Action_Edit')}</Link>
                            </Button>
                          ) : null}
                        </div>
                      </TableCell>
                    </TableRow>
                  ))}
                </TableBody>
              </Table>

              {list.data.totalPages > 1 ? (
                <nav className="flex items-center justify-between gap-2" aria-label={t('Pager_Label')}>
                  <Button
                    type="button"
                    variant="outline"
                    disabled={list.data.page <= 1}
                    onClick={() => updateParams({ page: list.data.page - 1 })}
                  >
                    {t('Pager_Previous')}
                  </Button>
                  <span className="text-sm text-muted-foreground">
                    {list.data.page} / {list.data.totalPages}
                  </span>
                  <Button
                    type="button"
                    variant="outline"
                    disabled={list.data.page >= list.data.totalPages}
                    onClick={() => updateParams({ page: list.data.page + 1 })}
                  >
                    {t('Pager_Next')}
                  </Button>
                </nav>
              ) : null}
            </>
          )}
        </>
      ) : null}
    </div>
  )
}

function InviteNeverLoggedInDialog({
  count,
  disabled,
  onDone,
}: {
  count: number
  disabled: boolean
  onDone: (sent: number) => void
}) {
  const { t } = useTranslation('members')
  const [open, setOpen] = useState(false)
  const invite = useInviteNeverLoggedIn()
  const errorMessage = useMemberErrorMessage()

  function handleConfirm() {
    invite.mutate(undefined, {
      onSuccess: (data) => {
        setOpen(false)
        onDone(data.sent)
      },
    })
  }

  return (
    <Dialog open={open} onOpenChange={setOpen}>
      <DialogTrigger asChild>
        <Button type="button" variant="secondary" disabled={disabled}>
          {t('InviteAll')}
        </Button>
      </DialogTrigger>
      <DialogContent>
        <DialogHeader>
          <DialogTitle>{t('InviteAll')}</DialogTitle>
          <DialogDescription>{t('InviteAll_Confirm', { p0: count })}</DialogDescription>
        </DialogHeader>
        {invite.isError ? (
          <Alert variant="destructive">
            <AlertDescription>{errorMessage(invite.error)}</AlertDescription>
          </Alert>
        ) : null}
        <DialogFooter>
          <DialogClose asChild>
            <Button type="button" variant="outline">
              {t('Action_Cancel')}
            </Button>
          </DialogClose>
          <Button type="button" onClick={handleConfirm} disabled={invite.isPending}>
            {t('InviteAll')}
          </Button>
        </DialogFooter>
      </DialogContent>
    </Dialog>
  )
}
