import { useEffect, useState } from 'react'
import { useTranslation } from 'react-i18next'

import { Button } from '@/components/ui/button'
import { Card, CardContent } from '@/components/ui/card'
import { Input } from '@/components/ui/input'
import { Separator } from '@/components/ui/separator'
import { useCan } from '@/app/permissions'

import {
  useInboxStatus,
  useSaveSettings,
  useSettings,
  useUploadLogo,
  type AssociationCulture,
  type EntityKind,
  type TimeZone,
} from './api'
import {
  ActionError,
  ErrorState,
  FormField,
  NativeSelect,
  Notice,
  PageHeader,
  PageSkeleton,
  SettingsSubNav,
} from './components'
import { firstFieldError, settingsFieldErrors, useSettingsErrorMessage } from './errors'
import { formatDateTime } from './format'

type FormState = {
  name: string
  shortName: string
  taxId: string
  contactEmail: string
  entityKind: EntityKind
  defaultCulture: AssociationCulture
  timeZoneId: string
  anonymizeAfterYears: string
}

function formFrom(settings: {
  name: string
  shortName: string | null
  taxId: string | null
  contactEmail: string | null
  entityKind: EntityKind
  defaultCulture: AssociationCulture
  timeZoneId: string
  anonymizeAfterYears: number | null
}): FormState {
  return {
    name: settings.name,
    shortName: settings.shortName ?? '',
    taxId: settings.taxId ?? '',
    contactEmail: settings.contactEmail ?? '',
    entityKind: settings.entityKind,
    defaultCulture: settings.defaultCulture,
    timeZoneId: settings.timeZoneId,
    anonymizeAfterYears:
      settings.anonymizeAfterYears === null ? '' : String(settings.anonymizeAfterYears),
  }
}

function inboxStateKey(state: string): string {
  if (state === 'Disabled') {
    return 'Inbox_State_Disabled'
  }

  return state === 'Error' ? 'Inbox_State_Error' : 'Inbox_State_Working'
}

function inboxErrorKey(code: string): string {
  if (code === 'authentication_failed') {
    return 'Inbox_Error_Authentication'
  }

  return code === 'connection_failed'
    ? 'Inbox_Error_Connection'
    : code === 'read_failed'
      ? 'Inbox_Error_Read'
      : 'Inbox_Error_Unknown'
}

// Linea de estado del buzon de justificantes (tarea 257). Solo Admin. Si no
// hay Inbox__Imap__Host en la instalacion, la API lo devuelve como apagado.
function InboxStatusCard() {
  const { t } = useTranslation('settings')
  const message = useSettingsErrorMessage()
  const inbox = useInboxStatus()

  return (
    <section className="flex flex-col gap-3" aria-labelledby="settings-inbox-title">
      <h2 id="settings-inbox-title" className="text-lg font-semibold">
        {t('Inbox_Title')}
      </h2>
      <p className="text-sm text-muted-foreground">{t('Inbox_Intro')}</p>

      {inbox.isPending ? (
        <p className="text-sm text-muted-foreground">{t('Inbox_Loading')}</p>
      ) : null}

      {inbox.isError ? <ActionError message={message(inbox.error)} /> : null}

      {inbox.data ? (
        <Card>
          <CardContent className="flex flex-col gap-2 pt-6 text-sm">
            <p>
              <span className="font-medium">{t('Inbox_State')}: </span>
              {t(inboxStateKey(inbox.data.state))}
            </p>
            {inbox.data.lastReadAtUtc ? (
              <p className="text-muted-foreground">
                {t('Inbox_LastRead', {
                  p0: formatDateTime(inbox.data.lastReadAtUtc),
                })}
              </p>
            ) : null}
            {inbox.data.lastErrorCode ? (
              <p className="text-destructive">
                {t('Inbox_LastError', {
                  p0: t(inboxErrorKey(inbox.data.lastErrorCode)),
                  p1: inbox.data.lastErrorAtUtc
                    ? formatDateTime(inbox.data.lastErrorAtUtc)
                    : '',
                })}
              </p>
            ) : null}
          </CardContent>
        </Card>
      ) : null}
    </section>
  )
}

function parseYears(value: string): number | null {
  const trimmed = value.trim()
  if (trimmed.length === 0) {
    return null
  }

  const years = Number(trimmed)
  return Number.isFinite(years) ? years : null
}

export function AssociationSettingsPage() {
  const { t } = useTranslation('settings')
  const message = useSettingsErrorMessage()
  const settings = useSettings()
  const save = useSaveSettings()
  const upload = useUploadLogo()
  const can = useCan()
  const canWrite = can('admin')

  const [form, setForm] = useState<FormState | null>(null)
  const [logo, setLogo] = useState<File | null>(null)
  const [logoVersion, setLogoVersion] = useState(0)

  useEffect(() => {
    if (settings.data) {
      setForm(formFrom(settings.data))
    }
  }, [settings.data])

  if (settings.isPending || (settings.data && !form)) {
    return (
      <div className="flex flex-col gap-6">
        <SettingsSubNav />
        <PageSkeleton rows={4} />
      </div>
    )
  }

  if (settings.isError || !settings.data || !form) {
    return (
      <div className="flex flex-col gap-6">
        <SettingsSubNav />
        <ErrorState error={settings.error} onRetry={() => settings.refetch()} />
      </div>
    )
  }

  const data = settings.data
  const currentForm = form
  const errors = settingsFieldErrors(save.error)
  const formError =
    save.isError && save.error && Object.keys(errors).length === 0
      ? message(save.error)
      : null
  const logoErrors = settingsFieldErrors(upload.error)
  const logoFieldError = firstFieldError(logoErrors, 'logo')
  const logoError =
    upload.isError && !logoFieldError ? message(upload.error) : null

  function set<K extends keyof FormState>(key: K, value: FormState[K]) {
    setForm((current) => (current ? { ...current, [key]: value } : current))
  }

  function submit() {
    save.mutate({
      name: currentForm.name,
      shortName: currentForm.shortName.trim() || null,
      taxId: currentForm.taxId.trim() || null,
      contactEmail: currentForm.contactEmail.trim() || null,
      entityKind: currentForm.entityKind,
      defaultCulture: currentForm.defaultCulture,
      timeZoneId: currentForm.timeZoneId,
      anonymizeAfterYears: parseYears(currentForm.anonymizeAfterYears),
    })
  }

  function sendLogo() {
    if (!logo) {
      return
    }

    upload.mutate(logo, {
      onSuccess: () => {
        setLogo(null)
        setLogoVersion((value) => value + 1)
      },
    })
  }

  return (
    <div className="flex flex-col gap-6">
      <SettingsSubNav />
      <PageHeader title={t('Association_Title')} />

      {save.isSuccess ? <Notice>{t('Association_Saved')}</Notice> : null}
      {upload.isSuccess ? <Notice>{t('Association_Logo_Uploaded')}</Notice> : null}
      <ActionError message={formError} />

      <form
        className="flex flex-col gap-5"
        onSubmit={(event) => {
          event.preventDefault()
          submit()
        }}
      >
        <fieldset disabled={!canWrite} className="m-0 flex flex-col gap-5 border-0 p-0">
        <FormField id="name" label={t('Association_Name')} error={firstFieldError(errors, 'name')}>
          <Input
            id="name"
            value={form.name}
            onChange={(event) => set('name', event.target.value)}
            required
          />
        </FormField>

        <FormField
          id="shortName"
          label={t('Association_ShortName')}
          hint={t('Association_ShortName_Help')}
          error={firstFieldError(errors, 'shortName')}
        >
          <Input
            id="shortName"
            value={form.shortName}
            onChange={(event) => set('shortName', event.target.value)}
          />
        </FormField>

        <FormField
          id="entityKind"
          label={t('Association_EntityKind')}
          hint={t('Association_EntityKind_Help')}
          error={firstFieldError(errors, 'entityKind')}
        >
          <NativeSelect
            id="entityKind"
            value={form.entityKind}
            onChange={(event) => set('entityKind', event.target.value as EntityKind)}
          >
            <option value="Association">{t('Association_EntityKind_Association')}</option>
            <option value="Cooperative">{t('Association_EntityKind_Cooperative')}</option>
          </NativeSelect>
        </FormField>

        <FormField id="taxId" label={t('Association_TaxId')} error={firstFieldError(errors, 'taxId')}>
          <Input
            id="taxId"
            value={form.taxId}
            onChange={(event) => set('taxId', event.target.value)}
          />
        </FormField>

        <FormField
          id="contactEmail"
          label={t('Association_ContactEmail')}
          error={firstFieldError(errors, 'contactEmail')}
        >
          <Input
            id="contactEmail"
            type="email"
            value={form.contactEmail}
            onChange={(event) => set('contactEmail', event.target.value)}
          />
        </FormField>

        <div className="grid gap-5 sm:grid-cols-2">
          <FormField
            id="defaultCulture"
            label={t('Association_DefaultCulture')}
            error={firstFieldError(errors, 'defaultCulture')}
          >
            <NativeSelect
              id="defaultCulture"
              value={form.defaultCulture}
              onChange={(event) => set('defaultCulture', event.target.value as AssociationCulture)}
            >
              <option value="es">{t('Association_Culture_Spanish')}</option>
              <option value="ca">{t('Association_Culture_Catalan')}</option>
            </NativeSelect>
          </FormField>

          <FormField
            id="timeZoneId"
            label={t('Association_TimeZone')}
            error={firstFieldError(errors, 'timeZoneId')}
          >
            <NativeSelect
              id="timeZoneId"
              value={form.timeZoneId}
              onChange={(event) => set('timeZoneId', event.target.value)}
            >
              {data.timeZones.map((timeZone: TimeZone) => (
                <option key={timeZone.id} value={timeZone.id}>
                  {timeZone.displayName}
                </option>
              ))}
            </NativeSelect>
          </FormField>
        </div>

        <FormField
          id="anonymizeAfterYears"
          label={t('Association_AnonymizeAfterYears')}
          hint={t('Association_AnonymizeAfterYears_Help')}
          error={firstFieldError(errors, 'anonymizeAfterYears')}
        >
          <Input
            id="anonymizeAfterYears"
            type="number"
            min={1}
            max={100}
            value={form.anonymizeAfterYears}
            onChange={(event) => set('anonymizeAfterYears', event.target.value)}
          />
        </FormField>

        <div>
          {canWrite ? (
            <Button type="submit" disabled={save.isPending}>
              {t('Association_Save')}
            </Button>
          ) : null}
        </div>
        </fieldset>
      </form>

      <Separator />

      <section className="flex flex-col gap-4">
        <h2 className="text-lg font-semibold">{t('Association_Logo')}</h2>

        {data.hasLogo ? (
          <div className="flex flex-col gap-2">
            <p className="text-sm text-muted-foreground">{t('Association_CurrentLogo')}</p>
            <img
              src={`/api/v1/settings/logo?v=${logoVersion}`}
              alt={t('Association_CurrentLogo')}
              className="h-16 w-auto max-w-full rounded-md border border-border bg-card p-2"
            />
          </div>
        ) : (
          <p className="text-sm text-muted-foreground">{t('Association_Logo_None')}</p>
        )}

        {canWrite ? (
          <>
            <FormField
              id="logo"
              label={t('Association_Logo')}
              hint={t('Association_Logo_Help')}
              error={logoFieldError}
            >
              <Input
                key={logoVersion}
                id="logo"
                type="file"
                accept=".png,.jpg,.jpeg,.svg"
                onChange={(event) => setLogo(event.target.files?.[0] ?? null)}
              />
            </FormField>

            <div>
              <Button
                type="button"
                variant="outline"
                onClick={sendLogo}
                disabled={!logo || upload.isPending}
              >
                {t('Association_Logo_Upload')}
              </Button>
            </div>
          </>
        ) : null}

        <ActionError message={logoError} />
      </section>

      {canWrite ? (
        <>
          <Separator />
          <InboxStatusCard />
        </>
      ) : null}
    </div>
  )
}
