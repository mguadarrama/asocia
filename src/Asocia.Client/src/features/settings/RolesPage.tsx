import { useEffect, useState } from 'react'
import { useTranslation } from 'react-i18next'
import { useSearchParams } from 'react-router'

import { Badge } from '@/components/ui/badge'
import { Button } from '@/components/ui/button'
import { Checkbox } from '@/components/ui/checkbox'
import { Input } from '@/components/ui/input'
import { Separator } from '@/components/ui/separator'
import { useCan } from '@/app/permissions'

import {
  useCreateSystemAccount,
  useDeleteSystemAccount,
  useRoles,
  useSetSystemAccountActive,
  useUpdateRoles,
  type AppRole,
  type RoleHolder,
  type SystemAccount,
} from './api'
import {
  ActionError,
  ConfirmDialog,
  ErrorState,
  FormField,
  Notice,
  PageHeader,
  PageSkeleton,
  SettingsSubNav,
} from './components'
import { firstFieldError, settingsFieldErrors, useSettingsErrorMessage } from './errors'
import { formatDateTime } from './format'

const ROLE_OPTIONS: { value: AppRole; labelKey: string }[] = [
  { value: 'Treasurer', labelKey: 'Roles_Role_Treasurer' },
  { value: 'Secretary', labelKey: 'Roles_Role_Secretary' },
  { value: 'President', labelKey: 'Roles_Role_President' },
  { value: 'Admin', labelKey: 'Roles_Role_Admin' },
]

const ALL_ROLES = ROLE_OPTIONS.map((option) => option.value)

function rolesOf(member: RoleHolder): AppRole[] {
  const roles: AppRole[] = []
  if (member.treasurer) roles.push('Treasurer')
  if (member.secretary) roles.push('Secretary')
  if (member.president) roles.push('President')
  if (member.admin) roles.push('Admin')
  return roles
}

function RoleRow({ member, canEdit }: { member: RoleHolder; canEdit: boolean }) {
  const { t } = useTranslation('settings')
  const message = useSettingsErrorMessage()
  const update = useUpdateRoles()
  const [selected, setSelected] = useState<AppRole[]>(() => rolesOf(member))

  function toggle(role: AppRole) {
    setSelected((current) =>
      ALL_ROLES.filter((value) =>
        value === role ? !current.includes(value) : current.includes(value),
      ),
    )
  }

  return (
    <div
      role="group"
      aria-label={member.fullName}
      className="flex flex-col gap-4 rounded-xl border border-border bg-card p-4 text-card-foreground"
    >
      <div className="flex flex-col gap-1">
        <div className="flex flex-wrap items-baseline gap-x-3 gap-y-1">
          <span className="font-medium break-words">{member.fullName}</span>
          <span className="text-sm text-muted-foreground">
            {t('Roles_Number')}: {member.memberNumber ?? '—'}
          </span>
        </div>
        {member.email ? (
          <span className="text-sm break-all text-muted-foreground">{member.email}</span>
        ) : null}
      </div>

      <div className="grid gap-2 sm:grid-cols-2 lg:grid-cols-4">
        {ROLE_OPTIONS.map((option) => {
          const id = `role-${option.value}-${member.memberId}`
          return (
            <div key={option.value} className="flex items-center gap-2">
              <Checkbox
                id={id}
                checked={selected.includes(option.value)}
                onCheckedChange={() => toggle(option.value)}
                disabled={!canEdit}
              />
              <label htmlFor={id} className="text-sm">
                {t(option.labelKey)}
              </label>
            </div>
          )
        })}
      </div>

      <div className="flex flex-wrap items-center gap-3">
        {canEdit ? (
          <>
            <Button
              type="button"
              size="sm"
              onClick={() => update.mutate({ memberId: member.memberId, roles: selected })}
              disabled={update.isPending}
            >
              {t('Roles_Save')}
            </Button>
            {update.isSuccess ? (
              <span role="status" className="text-sm text-muted-foreground">
                {t('Roles_Saved')}
              </span>
            ) : null}
            <ActionError message={update.isError ? message(update.error) : null} />
          </>
        ) : null}
      </div>
    </div>
  )
}

function SystemAccountRow({ account }: { account: SystemAccount }) {
  const { t } = useTranslation('settings')
  const message = useSettingsErrorMessage()
  const setActive = useSetSystemAccountActive()
  const remove = useDeleteSystemAccount()
  const [confirmOpen, setConfirmOpen] = useState(false)
  const [notice, setNotice] = useState<string | null>(null)

  const lastAccess = account.lastLoginAtUtc
    ? formatDateTime(account.lastLoginAtUtc)
    : t('SystemAccounts_Never')

  return (
    <div
      role="group"
      aria-label={account.fullName}
      className="flex flex-col gap-3 rounded-xl border border-border bg-card p-4 text-card-foreground"
    >
      <div className="flex flex-col gap-2 sm:flex-row sm:items-start sm:justify-between">
        <div className="flex min-w-0 flex-col gap-1">
          <div className="flex flex-wrap items-center gap-2">
            <span className="font-medium break-words">{account.fullName}</span>
            {!account.isActive ? (
              <Badge variant="outline">{t('SystemAccounts_Inactive')}</Badge>
            ) : null}
            {account.isSelf ? (
              <Badge variant="secondary">{t('SystemAccounts_Self')}</Badge>
            ) : null}
          </div>
          <span className="text-sm break-all text-muted-foreground">{account.email}</span>
          <span className="text-sm text-muted-foreground">
            {t('SystemAccounts_LastAccess')}: {lastAccess}
          </span>
        </div>

        <div className="flex flex-wrap gap-2">
          <Button
            type="button"
            size="sm"
            variant="outline"
            disabled={setActive.isPending}
            onClick={() => {
              setNotice(null)
              const active = !account.isActive
              setActive.mutate(
                { memberId: account.memberId, active },
                {
                  onSuccess: () =>
                    setNotice(
                      t(active ? 'SystemAccounts_Activated' : 'SystemAccounts_Deactivated'),
                    ),
                },
              )
            }}
          >
            {account.isActive ? t('SystemAccounts_Deactivate') : t('SystemAccounts_Activate')}
          </Button>
          <Button
            type="button"
            size="sm"
            variant="destructive"
            onClick={() => setConfirmOpen(true)}
          >
            {t('SystemAccounts_Delete')}
          </Button>
        </div>
      </div>

      {notice ? (
        <span role="status" className="text-sm text-muted-foreground">
          {notice}
        </span>
      ) : null}
      <ActionError message={setActive.isError ? message(setActive.error) : null} />

      <ConfirmDialog
        open={confirmOpen}
        onOpenChange={(open) => {
          setConfirmOpen(open)
          if (!open) {
            remove.reset()
          }
        }}
        title={t('SystemAccounts_Delete')}
        description={t('SystemAccounts_Delete_Confirm', {
          p0: account.email ?? account.fullName,
        })}
        confirmLabel={t('SystemAccounts_Delete')}
        pending={remove.isPending}
        error={remove.isError ? message(remove.error) : null}
        onConfirm={() =>
          remove.mutate(account.memberId, { onSuccess: () => setConfirmOpen(false) })
        }
      />
    </div>
  )
}

function SystemAccountForm() {
  const { t } = useTranslation('settings')
  const message = useSettingsErrorMessage()
  const create = useCreateSystemAccount()
  const [firstName, setFirstName] = useState('')
  const [email, setEmail] = useState('')

  const errors = settingsFieldErrors(create.error)
  const generalError =
    create.isError && Object.keys(errors).length === 0 ? message(create.error) : null

  return (
    <form
      className="flex flex-col gap-4 rounded-xl border border-border bg-card p-4 text-card-foreground"
      onSubmit={(event) => {
        event.preventDefault()
        create.mutate(
          { firstName, email },
          {
            onSuccess: () => {
              setFirstName('')
              setEmail('')
            },
          },
        )
      }}
    >
      <h3 className="text-base font-semibold">{t('SystemAccounts_New')}</h3>

      <FormField
        id="account-first-name"
        label={t('SystemAccounts_Name')}
        error={firstFieldError(errors, 'firstName')}
      >
        <Input
          id="account-first-name"
          autoComplete="off"
          value={firstName}
          onChange={(event) => setFirstName(event.target.value)}
          required
        />
      </FormField>

      <FormField
        id="account-email"
        label={t('SystemAccounts_Email')}
        error={firstFieldError(errors, 'email')}
      >
        <Input
          id="account-email"
          type="email"
          autoComplete="off"
          value={email}
          onChange={(event) => setEmail(event.target.value)}
          required
        />
      </FormField>

      <ActionError message={generalError} />

      <div>
        <Button type="submit" disabled={create.isPending}>
          {t('SystemAccounts_Create')}
        </Button>
      </div>

      {create.isSuccess ? <Notice>{t('SystemAccounts_Created')}</Notice> : null}
    </form>
  )
}

export function RolesPage() {
  const { t } = useTranslation('settings')
  const [searchParams, setSearchParams] = useSearchParams()
  const query = searchParams.get('q') ?? ''
  const [search, setSearch] = useState(query)
  const roles = useRoles(query)
  const can = useCan()
  const canEdit = can('admin')

  useEffect(() => {
    setSearch(query)
  }, [query])

  const members = roles.data?.members ?? []
  const systemAccounts = roles.data?.systemAccounts ?? []
  const emptyText = query.trim()
    ? t('Roles_NoResults')
    : t('Roles_NoRoleHolders')

  return (
    <div className="flex flex-col gap-6">
      <SettingsSubNav />
      <PageHeader title={t('Roles_Title')} />

      <form
        role="search"
        className="flex flex-col gap-2 sm:flex-row sm:items-end"
        onSubmit={(event) => {
          event.preventDefault()
          const trimmed = search.trim()
          setSearchParams(trimmed ? { q: trimmed } : {})
        }}
      >
        <div className="flex-1">
          <FormField id="roles-search" label={t('Roles_Search_Label')}>
            <Input
              id="roles-search"
              type="search"
              value={search}
              placeholder={t('Roles_Search_Placeholder')}
              onChange={(event) => setSearch(event.target.value)}
            />
          </FormField>
        </div>
        <Button type="submit" variant="outline">
          {t('Roles_Search_Button')}
        </Button>
      </form>

      {roles.isPending ? <PageSkeleton /> : null}

      {roles.isError ? (
        <ErrorState error={roles.error} onRetry={() => roles.refetch()} />
      ) : null}

      {roles.data ? (
        <>
          <section className="flex flex-col gap-3" aria-labelledby="role-holders-title">
            <h2 id="role-holders-title" className="text-lg font-semibold">
              {t('Roles_Members_Title')}
            </h2>
            {members.length === 0 ? (
              <p className="text-sm text-muted-foreground">{emptyText}</p>
            ) : (
              <div className="flex flex-col gap-3">
                {members.map((member) => (
                  <RoleRow key={member.memberId} member={member} canEdit={canEdit} />
                ))}
              </div>
            )}
          </section>

          {canEdit ? (
            <>
              <Separator />

              <section className="flex flex-col gap-4" aria-labelledby="system-accounts-title">
                <div className="flex flex-col gap-1">
                  <h2 id="system-accounts-title" className="text-lg font-semibold">
                    {t('SystemAccounts_Title')}
                  </h2>
                  <p className="text-sm text-muted-foreground">{t('SystemAccounts_Help')}</p>
                </div>

                {systemAccounts.length === 0 ? (
                  <p className="text-sm text-muted-foreground">{t('SystemAccounts_Empty')}</p>
                ) : (
                  <div className="flex flex-col gap-3">
                    {systemAccounts.map((account) => (
                      <SystemAccountRow key={account.memberId} account={account} />
                    ))}
                  </div>
                )}

                <SystemAccountForm />
              </section>
            </>
          ) : null}
        </>
      ) : null}
    </div>
  )
}
