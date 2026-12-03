import { useTranslation } from 'react-i18next'
import { Link } from 'react-router'

import { Button } from '@/components/ui/button'
import { useCan } from '@/app/permissions'
import { Card, CardContent } from '@/components/ui/card'
import {
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableHeader,
  TableRow,
} from '@/components/ui/table'
import { BankingError, BankingNav, BankingSkeleton } from '@/features/banking/BankingUi'
import { useBankImports } from '@/features/banking/api'
import { useBankingErrorMessage } from '@/features/banking/errors'
import { formatDateTime } from '@/features/banking/format'

export function ImportsPage() {
  const { t, i18n } = useTranslation('banking')
  const language = i18n.language
  const imports = useBankImports()
  const errorMessage = useBankingErrorMessage()
  const can = useCan()
  const canOperate = can('treasury')

  const items = imports.data?.items ?? []

  return (
    <div className="flex flex-col gap-6">
      <div className="flex flex-col gap-1">
        <h1 className="text-2xl font-semibold tracking-tight">{t('Imports_Title')}</h1>
      </div>

      <BankingNav />

      {imports.isPending ? <BankingSkeleton rows={5} /> : null}

      {imports.isError ? (
        <BankingError
          message={errorMessage(imports.error)}
          onRetry={() => void imports.refetch()}
        />
      ) : null}

      {imports.data && items.length === 0 ? (
        <p className="text-sm text-muted-foreground">{t('Imports_Empty')}</p>
      ) : null}

      {imports.data && items.length > 0 ? (
        <>
          <div className="hidden md:block">
            <Table>
              <TableHeader>
                <TableRow>
                  <TableHead>{t('Column_ImportedAt')}</TableHead>
                  <TableHead>{t('Column_ImportedBy')}</TableHead>
                  <TableHead>{t('Column_File')}</TableHead>
                  <TableHead>{t('Filter_Account')}</TableHead>
                  <TableHead className="text-right">{t('Column_TotalRows')}</TableHead>
                  <TableHead className="text-right">{t('Column_NewRows')}</TableHead>
                  <TableHead className="text-right">{t('Column_DuplicateRows')}</TableHead>
                  <TableHead className="text-right">{t('Column_SkippedBeforeDate')}</TableHead>
                  <TableHead className="text-right">{t('Column_SkippedAfterDate')}</TableHead>
                </TableRow>
              </TableHeader>
              <TableBody>
                {items.map((item, index) => (
                  <TableRow key={`${item.importedAtUtc}-${item.fileName}-${index}`}>
                    <TableCell>{formatDateTime(item.importedAtUtc, language)}</TableCell>
                    <TableCell>{item.importedBy ?? t('ImportedBy_Unknown')}</TableCell>
                    <TableCell>{item.fileName}</TableCell>
                    <TableCell>{item.account}</TableCell>
                    <TableCell className="text-right tabular-nums">{item.totalRows}</TableCell>
                    <TableCell className="text-right tabular-nums">{item.newRows}</TableCell>
                    <TableCell className="text-right tabular-nums">
                      {item.duplicateRows}
                    </TableCell>
                    <TableCell className="text-right tabular-nums">
                      {item.skippedBeforeDate}
                    </TableCell>
                    <TableCell className="text-right tabular-nums">
                      {item.skippedAfterDate}
                    </TableCell>
                  </TableRow>
                ))}
              </TableBody>
            </Table>
          </div>

          <ul className="flex flex-col gap-3 md:hidden">
            {items.map((item, index) => (
              <li key={`${item.importedAtUtc}-${item.fileName}-${index}`}>
                <Card className="py-4">
                  <CardContent className="flex flex-col gap-2 px-4 text-sm">
                    <div className="flex flex-wrap items-start justify-between gap-2">
                      <span className="font-medium break-words">{item.fileName}</span>
                      <span className="text-muted-foreground">
                        {formatDateTime(item.importedAtUtc, language)}
                      </span>
                    </div>
                    <span className="text-muted-foreground break-words">{item.account}</span>
                    <span className="text-muted-foreground">
                      {t('Column_ImportedBy')}: {item.importedBy ?? t('ImportedBy_Unknown')}
                    </span>
                    <dl className="grid grid-cols-2 gap-x-4 gap-y-1">
                      <div className="flex justify-between gap-2">
                        <dt className="text-muted-foreground">{t('Column_TotalRows')}</dt>
                        <dd className="tabular-nums">{item.totalRows}</dd>
                      </div>
                      <div className="flex justify-between gap-2">
                        <dt className="text-muted-foreground">{t('Column_NewRows')}</dt>
                        <dd className="tabular-nums">{item.newRows}</dd>
                      </div>
                      <div className="flex justify-between gap-2">
                        <dt className="text-muted-foreground">{t('Column_DuplicateRows')}</dt>
                        <dd className="tabular-nums">{item.duplicateRows}</dd>
                      </div>
                      <div className="flex justify-between gap-2">
                        <dt className="text-muted-foreground">{t('Column_SkippedBeforeDate')}</dt>
                        <dd className="tabular-nums">{item.skippedBeforeDate}</dd>
                      </div>
                      <div className="flex justify-between gap-2">
                        <dt className="text-muted-foreground">{t('Column_SkippedAfterDate')}</dt>
                        <dd className="tabular-nums">{item.skippedAfterDate}</dd>
                      </div>
                    </dl>
                  </CardContent>
                </Card>
              </li>
            ))}
          </ul>
        </>
      ) : null}

      <div className="flex flex-wrap gap-2">
        {canOperate ? (
          <Button asChild variant="secondary">
            <Link to="/banking/import">{t('Link_Import')}</Link>
          </Button>
        ) : null}
        <Button asChild variant="outline">
          <Link to="/banking">{t('Link_Movements')}</Link>
        </Button>
      </div>
    </div>
  )
}
