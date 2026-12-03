import { useEffect, useState } from 'react'
import { useTranslation } from 'react-i18next'

import { Button } from '@/components/ui/button'
import { Input } from '@/components/ui/input'
import { Separator } from '@/components/ui/separator'
import { useCan } from '@/app/permissions'

import {
  useAnonymizeAll,
  useAnonymizeCandidate,
  usePrivacy,
  useSavePrivacyNotice,
  type PrivacyCandidate,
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
  TextArea,
} from './components'
import { firstFieldError, settingsFieldErrors, useSettingsErrorMessage } from './errors'
import { formatDate } from './format'

export function PrivacySettingsPage() {
  const { t } = useTranslation('settings')
  const message = useSettingsErrorMessage()
  const privacy = usePrivacy()
  const saveNotice = useSavePrivacyNotice()
  const anonymizeOne = useAnonymizeCandidate()
  const anonymizeAll = useAnonymizeAll()
  const can = useCan()
  const canWrite = can('admin')

  const [notice, setNotice] = useState('')
  const [status, setStatus] = useState<string | null>(null)
  const [single, setSingle] = useState<PrivacyCandidate | null>(null)
  const [singleConfirmation, setSingleConfirmation] = useState('')
  const [confirmAllOpen, setConfirmAllOpen] = useState(false)
  const [allConfirmation, setAllConfirmation] = useState('')

  useEffect(() => {
    if (privacy.data) {
      setNotice(privacy.data.privacyNotice ?? '')
    }
  }, [privacy.data])

  if (privacy.isPending) {
    return (
      <div className="flex flex-col gap-6">
        <SettingsSubNav />
        <PageSkeleton rows={4} />
      </div>
    )
  }

  if (privacy.isError || !privacy.data) {
    return (
      <div className="flex flex-col gap-6">
        <SettingsSubNav />
        <ErrorState error={privacy.error} onRetry={() => privacy.refetch()} />
      </div>
    )
  }

  const data = privacy.data
  const candidates = data.candidates
  const years = data.anonymizeAfterYears ?? ''
  const noticeErrors = settingsFieldErrors(saveNotice.error)
  const noticeFieldError = firstFieldError(noticeErrors, 'privacyNotice')
  const noticeError =
    saveNotice.isError && !noticeFieldError ? message(saveNotice.error) : null

  function saveText() {
    setStatus(null)
    saveNotice.mutate(notice, {
      onSuccess: () => setStatus(t('Privacy_Notice_Saved')),
    })
  }

  function anonymizeCandidate() {
    if (!single) {
      return
    }

    anonymizeOne.mutate(
      { memberId: single.memberId, confirmation: singleConfirmation },
      {
        onSuccess: (result) => {
          setSingle(null)
          setSingleConfirmation('')
          setStatus(t('Privacy_Anonymized', { p0: result.anonymized }))
        },
      },
    )
  }

  function anonymizeEveryone() {
    anonymizeAll.mutate(allConfirmation, {
      onSuccess: (result) => {
        setConfirmAllOpen(false)
        setAllConfirmation('')
        setStatus(t('Privacy_Anonymized', { p0: result.anonymized }))
      },
    })
  }

  return (
    <div className="flex flex-col gap-6">
      <SettingsSubNav />
      <PageHeader title={t('Privacy_Title')} />

      {status ? <Notice>{status}</Notice> : null}

      <section className="flex flex-col gap-3" aria-labelledby="privacy-notice-title">
        <h2 id="privacy-notice-title" className="text-lg font-semibold">
          {t('Privacy_Notice_Title')}
        </h2>
        <p className="text-sm text-muted-foreground">{t('Privacy_Notice_Intro')}</p>

        <form
          className="flex flex-col gap-4"
          onSubmit={(event) => {
            event.preventDefault()
            saveText()
          }}
        >
          <FormField
            id="privacy-notice"
            label={t('Privacy_Notice_Label')}
            hint={t('Privacy_Notice_Help')}
            error={noticeFieldError}
          >
            <TextArea
              id="privacy-notice"
              rows={16}
              value={notice}
              readOnly={!canWrite}
              onChange={(event) => setNotice(event.target.value)}
            />
          </FormField>

          <ActionError message={noticeError} />

          {canWrite ? (
            <div>
              <Button type="submit" disabled={saveNotice.isPending}>
                {t('Privacy_Notice_Save')}
              </Button>
            </div>
          ) : null}
        </form>
      </section>

      {canWrite ? (
        <>
          <Separator />

          <section className="flex flex-col gap-3" aria-labelledby="privacy-candidates-title">
        <h2 id="privacy-candidates-title" className="text-lg font-semibold">
          {t('Privacy_Candidates_Title')}
        </h2>

        {!data.retentionConfigured ? (
          <p className="text-sm text-muted-foreground">{t('Privacy_RetentionDisabled')}</p>
        ) : candidates.length === 0 ? (
          <p className="text-sm text-muted-foreground">{t('Privacy_Candidates_Empty')}</p>
        ) : (
          <>
            <p className="text-sm text-muted-foreground">
              {t('Privacy_Candidates_Count', { p0: candidates.length, p1: years })}
            </p>
            <p className="text-sm text-destructive">{t('Privacy_Anonymize_Warning')}</p>

            <div className="flex flex-col gap-3">
              {candidates.map((candidate) => (
                <div
                  key={candidate.memberId}
                  role="group"
                  aria-label={candidate.fullName}
                  className="flex flex-col gap-3 rounded-xl border border-border bg-card p-4 text-card-foreground sm:flex-row sm:items-start sm:justify-between"
                >
                  <div className="flex min-w-0 flex-col gap-1">
                    <div className="flex flex-wrap items-baseline gap-x-3 gap-y-1">
                      <span className="font-medium break-words">{candidate.fullName}</span>
                      <span className="text-sm text-muted-foreground">
                        {t('Privacy_Column_Number')}: {candidate.memberNumber ?? '—'}
                      </span>
                    </div>
                    {candidate.leftOn ? (
                      <span className="text-sm text-muted-foreground">
                        {t('Privacy_Column_LeftOn')}: {formatDate(candidate.leftOn)}
                      </span>
                    ) : null}
                    {candidate.hasPendingCharges ? (
                      <span className="text-sm text-destructive">
                        {t('Privacy_PendingCharges')}
                      </span>
                    ) : null}
                  </div>

                  <Button
                    type="button"
                    variant="destructive"
                    size="sm"
                    onClick={() => {
                      setSingleConfirmation('')
                      anonymizeOne.reset()
                      setSingle(candidate)
                    }}
                  >
                    {t('Privacy_Anonymize')}
                  </Button>
                </div>
              ))}
            </div>

            <div>
              <Button
                type="button"
                variant="destructive"
                onClick={() => {
                  setAllConfirmation('')
                  anonymizeAll.reset()
                  setConfirmAllOpen(true)
                }}
              >
                {t('Privacy_AnonymizeAll')}
              </Button>
            </div>
          </>
        )}
      </section>

      <ConfirmDialog
        open={single !== null}
        onOpenChange={(open) => {
          if (!open) {
            setSingle(null)
            anonymizeOne.reset()
          }
        }}
        title={t('Privacy_Anonymize')}
        description={t('Privacy_Anonymize_Warning')}
        confirmLabel={t('Privacy_Anonymize')}
        confirmDisabled={singleConfirmation.trim().length === 0}
        pending={anonymizeOne.isPending}
        error={anonymizeOne.isError ? message(anonymizeOne.error) : null}
        onConfirm={anonymizeCandidate}
      >
        <FormField
          id="confirm-candidate"
          label={t('Privacy_ConfirmLabel', { p0: single?.memberNumber ?? '' })}
        >
          <Input
            id="confirm-candidate"
            inputMode="numeric"
            autoComplete="off"
            value={singleConfirmation}
            onChange={(event) => setSingleConfirmation(event.target.value)}
          />
        </FormField>
      </ConfirmDialog>

      <ConfirmDialog
        open={confirmAllOpen}
        onOpenChange={(open) => {
          setConfirmAllOpen(open)
          if (!open) {
            anonymizeAll.reset()
          }
        }}
        title={t('Privacy_AnonymizeAll')}
        description={t('Privacy_Anonymize_Warning')}
        confirmLabel={t('Privacy_AnonymizeAll')}
        confirmDisabled={allConfirmation.trim().length === 0}
        pending={anonymizeAll.isPending}
        error={anonymizeAll.isError ? message(anonymizeAll.error) : null}
        onConfirm={anonymizeEveryone}
      >
        <FormField
          id="confirm-all"
          label={t('Privacy_ConfirmAllLabel', { p0: candidates.length })}
        >
          <Input
            id="confirm-all"
            inputMode="numeric"
            autoComplete="off"
            value={allConfirmation}
            onChange={(event) => setAllConfirmation(event.target.value)}
          />
        </FormField>
      </ConfirmDialog>
        </>
      ) : null}
    </div>
  )
}
