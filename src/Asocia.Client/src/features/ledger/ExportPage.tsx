import { useState } from 'react'
import { useTranslation } from 'react-i18next'

import { Button } from '@/components/ui/button'
import { Card, CardContent } from '@/components/ui/card'
import { Input } from '@/components/ui/input'
import {
  LedgerField,
  LedgerNav,
} from '@/features/ledger/LedgerUi'
import { todayISO } from '@/features/ledger/format'

export type ExportFile = 'movements' | 'summary'

const DATE_PATTERN = /^(\d{4})-(\d{2})-(\d{2})$/

function parseIsoDate(value: string): Date | null {
  const match = DATE_PATTERN.exec(value)
  if (!match) {
    return null
  }

  const date = new Date(
    Date.UTC(Number(match[1]), Number(match[2]) - 1, Number(match[3])),
  )
  return Number.isNaN(date.getTime()) ? null : date
}

function toIsoDate(date: Date): string {
  const month = String(date.getUTCMonth() + 1).padStart(2, '0')
  const day = String(date.getUTCDate()).padStart(2, '0')
  return `${date.getUTCFullYear()}-${month}-${day}`
}

function thisYear(today: string): { from: string; to: string } {
  return { from: `${today.slice(0, 4)}-01-01`, to: today }
}

function previousYear(today: string): { from: string; to: string } {
  const year = Number(today.slice(0, 4)) - 1
  return { from: `${year}-01-01`, to: `${year}-12-31` }
}

/** Último trimestre natural cerrado: el anterior al que corre hoy. */
function lastQuarter(today: string): { from: string; to: string } {
  const current = parseIsoDate(today) ?? new Date()
  const quarterStartMonth = Math.floor(current.getUTCMonth() / 3) * 3
  const start = new Date(Date.UTC(current.getUTCFullYear(), quarterStartMonth - 3, 1))
  const end = new Date(Date.UTC(start.getUTCFullYear(), start.getUTCMonth() + 3, 0))
  return { from: toIsoDate(start), to: toIsoDate(end) }
}

/** Un rango de más de dos años es un error de validación de la API. */
export function isRangeTooLong(from: string, to: string): boolean {
  const start = parseIsoDate(from)
  const end = parseIsoDate(to)
  if (!start || !end) {
    return false
  }

  const limit = new Date(
    Date.UTC(start.getUTCFullYear() + 2, start.getUTCMonth(), start.getUTCDate()),
  )
  limit.setUTCDate(limit.getUTCDate() - 1)
  return end > limit
}

export function exportUrl(
  file: ExportFile,
  from: string,
  to: string,
  language: string,
): string {
  const path =
    file === 'movements'
      ? '/api/v1/ledger/export'
      : '/api/v1/ledger/export/summary'
  const params = new URLSearchParams({
    from,
    to,
    culture: language.startsWith('ca') ? 'ca' : 'es',
  })
  return `${path}?${params.toString()}`
}

type Range = { from: string; to: string }

export function ExportPage() {
  const { t, i18n } = useTranslation('ledger')
  const today = todayISO()
  const initial = thisYear(today)
  const [from, setFrom] = useState(initial.from)
  const [to, setTo] = useState(initial.to)

  const hasDates = Boolean(from && to)
  const reversed = hasDates && from > to
  const tooLong = hasDates && !reversed && isRangeTooLong(from, to)
  const invalid = !hasDates || reversed || tooLong

  const shortcuts: { label: string; range: Range }[] = [
    { label: t('Export_Range_LastQuarter'), range: lastQuarter(today) },
    { label: t('Export_Range_PreviousYear'), range: previousYear(today) },
    { label: t('Export_Range_ThisYear'), range: thisYear(today) },
  ]

  function applyShortcut(range: Range) {
    setFrom(range.from)
    setTo(range.to)
  }

  function downloadLink(file: ExportFile) {
    return exportUrl(file, from, to, i18n.language)
  }

  return (
    <div className="flex flex-col gap-6">
      <LedgerNav />

      <header className="flex flex-col gap-1">
        <h1 className="text-2xl font-semibold tracking-tight">{t('Export_Title')}</h1>
        <p className="text-sm text-muted-foreground">{t('Export_Intro')}</p>
      </header>

      <Card>
        <CardContent className="flex flex-col gap-4 px-4 py-4">
          <div className="grid gap-4 sm:grid-cols-2">
            <LedgerField id="export-from" label={t('Export_Filter_From')}>
              <Input
                id="export-from"
                type="date"
                value={from}
                onChange={(event) => setFrom(event.target.value)}
              />
            </LedgerField>
            <LedgerField id="export-to" label={t('Export_Filter_To')}>
              <Input
                id="export-to"
                type="date"
                value={to}
                onChange={(event) => setTo(event.target.value)}
              />
            </LedgerField>
          </div>

          <div className="flex flex-wrap gap-2">
            {shortcuts.map((shortcut) => (
              <Button
                key={shortcut.label}
                type="button"
                variant="secondary"
                onClick={() => applyShortcut(shortcut.range)}
              >
                {shortcut.label}
              </Button>
            ))}
          </div>

          {invalid ? (
            <p role="alert" className="text-sm text-destructive">
              {tooLong ? t('Export_Error_TooLong') : t('Export_Error_Range')}
            </p>
          ) : null}
        </CardContent>
      </Card>

      <div className="grid gap-4 lg:grid-cols-2">
        <Card>
          <CardContent className="flex flex-col gap-3 px-4 py-4">
            <h2 className="font-medium">{t('Export_Movements_Title')}</h2>
            <p className="text-sm text-muted-foreground">{t('Export_Movements_Help')}</p>
            {invalid ? (
              <Button type="button" disabled>
                {t('Export_Movements_Download')}
              </Button>
            ) : (
              <Button asChild>
                <a href={downloadLink('movements')} download>
                  {t('Export_Movements_Download')}
                </a>
              </Button>
            )}
          </CardContent>
        </Card>

        <Card>
          <CardContent className="flex flex-col gap-3 px-4 py-4">
            <h2 className="font-medium">{t('Export_Summary_Title')}</h2>
            <p className="text-sm text-muted-foreground">{t('Export_Summary_Help')}</p>
            {invalid ? (
              <Button type="button" disabled>
                {t('Export_Summary_Download')}
              </Button>
            ) : (
              <Button asChild>
                <a href={downloadLink('summary')} download>
                  {t('Export_Summary_Download')}
                </a>
              </Button>
            )}
          </CardContent>
        </Card>
      </div>
    </div>
  )
}
