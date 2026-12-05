import { useEffect, useState } from 'react'
import { useTranslation } from 'react-i18next'

import { useCan } from '@/app/permissions'
import { Button } from '@/components/ui/button'
import { Checkbox } from '@/components/ui/checkbox'
import { Input } from '@/components/ui/input'
import { Label } from '@/components/ui/label'

import { useSaveSettings, useSettings, type Settings } from './api'
import {
  ActionError,
  ErrorState,
  FormField,
  Notice,
  PageHeader,
  PageSkeleton,
  SettingsSubNav,
  TextArea,
} from './components'
import { firstFieldError, settingsFieldErrors, useSettingsErrorMessage } from './errors'

type FormState = {
  publicHomeEnabled: boolean
  publicPresentationEs: string
  publicPresentationCa: string
  contactEmail: string
  publicPhone: string
  publicAddress: string
}

function formFrom(settings: Settings): FormState {
  return {
    publicHomeEnabled: settings.publicHomeEnabled,
    publicPresentationEs: settings.publicPresentationEs ?? '',
    publicPresentationCa: settings.publicPresentationCa ?? '',
    contactEmail: settings.contactEmail ?? '',
    publicPhone: settings.publicPhone ?? '',
    publicAddress: settings.publicAddress ?? '',
  }
}

export function PublicHomeSettingsPage() {
  const { t } = useTranslation('settings')
  const message = useSettingsErrorMessage()
  const settings = useSettings()
  const save = useSaveSettings()
  const can = useCan()
  const canWrite = can('admin')

  const [form, setForm] = useState<FormState | null>(null)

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

  function set<K extends keyof FormState>(key: K, value: FormState[K]) {
    setForm((current) => (current ? { ...current, [key]: value } : current))
  }

  function submit() {
    // El PUT guarda los ajustes completos: se reenvían los demás campos tal
    // como llegaron para no pisarlos desde esta pantalla.
    save.mutate({
      name: data.name,
      shortName: data.shortName,
      taxId: data.taxId,
      contactEmail: currentForm.contactEmail.trim() || null,
      entityKind: data.entityKind,
      defaultCulture: data.defaultCulture,
      timeZoneId: data.timeZoneId,
      anonymizeAfterYears: data.anonymizeAfterYears,
      publicHomeEnabled: currentForm.publicHomeEnabled,
      publicPresentationEs: currentForm.publicPresentationEs,
      publicPresentationCa: currentForm.publicPresentationCa,
      publicPhone: currentForm.publicPhone.trim() || null,
      publicAddress: currentForm.publicAddress,
    })
  }

  return (
    <div className="flex flex-col gap-6">
      <SettingsSubNav />
      <PageHeader title={t('PublicHome_Title')} description={t('PublicHome_Intro')} />

      {save.isSuccess ? <Notice>{t('PublicHome_Saved')}</Notice> : null}
      <ActionError message={formError} />

      {/* El Checkbox de Radix monta un input oculto que mide con
          ResizeObserver; fuera del <form> no lo necesita y jsdom no lo tiene. */}
      <div className="flex flex-col gap-1.5">
        <div className="flex items-center gap-2">
          <Checkbox
            id="public-home-enabled"
            aria-label={t('PublicHome_Enabled')}
            checked={form.publicHomeEnabled}
            disabled={!canWrite}
            onCheckedChange={(checked) => set('publicHomeEnabled', checked === true)}
          />
          <Label htmlFor="public-home-enabled">{t('PublicHome_Enabled')}</Label>
        </div>
        <p className="text-xs text-muted-foreground">{t('PublicHome_Enabled_Help')}</p>
      </div>

      <form
        className="flex flex-col gap-5"
        onSubmit={(event) => {
          event.preventDefault()
          submit()
        }}
      >
        <fieldset disabled={!canWrite} className="m-0 flex flex-col gap-5 border-0 p-0">
          <FormField
            id="public-presentation-es"
            label={t('PublicHome_PresentationEs')}
            hint={t('PublicHome_Presentation_Help')}
            error={firstFieldError(errors, 'publicPresentationEs')}
          >
            <TextArea
              id="public-presentation-es"
              rows={6}
              value={form.publicPresentationEs}
              onChange={(event) => set('publicPresentationEs', event.target.value)}
            />
          </FormField>

          <FormField
            id="public-presentation-ca"
            label={t('PublicHome_PresentationCa')}
            hint={t('PublicHome_Presentation_Help')}
            error={firstFieldError(errors, 'publicPresentationCa')}
          >
            <TextArea
              id="public-presentation-ca"
              rows={6}
              value={form.publicPresentationCa}
              onChange={(event) => set('publicPresentationCa', event.target.value)}
            />
          </FormField>

          <div className="grid gap-5 sm:grid-cols-2">
            <FormField
              id="public-contact-email"
              label={t('PublicHome_ContactEmail')}
              hint={t('PublicHome_ContactEmail_Help')}
              error={firstFieldError(errors, 'contactEmail')}
            >
              <Input
                id="public-contact-email"
                type="email"
                value={form.contactEmail}
                onChange={(event) => set('contactEmail', event.target.value)}
              />
            </FormField>

            <FormField
              id="public-phone"
              label={t('PublicHome_Phone')}
              error={firstFieldError(errors, 'publicPhone')}
            >
              <Input
                id="public-phone"
                type="tel"
                value={form.publicPhone}
                onChange={(event) => set('publicPhone', event.target.value)}
              />
            </FormField>
          </div>

          <FormField
            id="public-address"
            label={t('PublicHome_Address')}
            error={firstFieldError(errors, 'publicAddress')}
          >
            <TextArea
              id="public-address"
              rows={2}
              value={form.publicAddress}
              onChange={(event) => set('publicAddress', event.target.value)}
            />
          </FormField>

          {canWrite ? (
            <div>
              <Button type="submit" disabled={save.isPending}>
                {t('PublicHome_Save')}
              </Button>
            </div>
          ) : null}
        </fieldset>
      </form>
    </div>
  )
}
