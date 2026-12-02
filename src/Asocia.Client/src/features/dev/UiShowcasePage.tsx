import { useState, type ReactNode } from 'react'
import { useTranslation } from 'react-i18next'

import { Alert, AlertDescription, AlertTitle } from '@/components/ui/alert'
import { Badge } from '@/components/ui/badge'
import { Button } from '@/components/ui/button'
import {
  Card,
  CardContent,
  CardDescription,
  CardFooter,
  CardHeader,
  CardTitle,
} from '@/components/ui/card'
import { Checkbox } from '@/components/ui/checkbox'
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
  DropdownMenu,
  DropdownMenuContent,
  DropdownMenuItem,
  DropdownMenuLabel,
  DropdownMenuSeparator,
  DropdownMenuTrigger,
} from '@/components/ui/dropdown-menu'
import { Input } from '@/components/ui/input'
import { Label } from '@/components/ui/label'
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from '@/components/ui/select'
import { Separator } from '@/components/ui/separator'
import {
  Sheet,
  SheetContent,
  SheetDescription,
  SheetHeader,
  SheetTitle,
  SheetTrigger,
} from '@/components/ui/sheet'
import { Skeleton } from '@/components/ui/skeleton'
import {
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableHeader,
  TableRow,
} from '@/components/ui/table'
import { Tabs, TabsContent, TabsList, TabsTrigger } from '@/components/ui/tabs'

function Section({ title, children }: { title: string; children: ReactNode }) {
  return (
    <section className="flex flex-col gap-4">
      <h2 className="text-lg font-semibold">{title}</h2>
      <div className="flex flex-col gap-4 rounded-lg border border-border p-4">{children}</div>
    </section>
  )
}

export function UiShowcasePage() {
  const { t } = useTranslation()
  const [dialogOpen, setDialogOpen] = useState(false)
  const [sheetOpen, setSheetOpen] = useState(false)

  return (
    <div className="mx-auto flex w-full max-w-3xl flex-col gap-8 p-4 md:p-8">
      <header className="flex flex-col gap-2">
        <h1 className="text-2xl font-semibold">{t('Ui_Title')}</h1>
        <p className="text-sm text-muted-foreground">{t('Ui_Intro')}</p>
      </header>

      <Section title={t('Ui_Buttons')}>
        <div className="flex flex-wrap items-center gap-2">
          <Button>{t('Ui_Save')}</Button>
          <Button variant="secondary">{t('Ui_Save')}</Button>
          <Button variant="outline">{t('Ui_Save')}</Button>
          <Button variant="ghost">{t('Ui_Cancel')}</Button>
          <Button variant="destructive">{t('Ui_Delete')}</Button>
          <Button variant="link">{t('Ui_Save')}</Button>
        </div>
        <div className="flex flex-wrap items-center gap-2">
          <Badge>{t('Ui_Sample')}</Badge>
          <Badge variant="secondary">{t('Ui_Sample')}</Badge>
          <Badge variant="destructive">{t('Ui_Sample')}</Badge>
          <Badge variant="outline">{t('Ui_Sample')}</Badge>
        </div>
      </Section>

      <Section title={t('Ui_Form')}>
        <div className="grid gap-4 sm:grid-cols-2">
          <div className="flex flex-col gap-2">
            <Label htmlFor="showcase-name">{t('Ui_Name')}</Label>
            <Input id="showcase-name" />
          </div>
          <div className="flex flex-col gap-2">
            <Label htmlFor="showcase-email">{t('Ui_Email')}</Label>
            <Input id="showcase-email" type="email" />
          </div>
        </div>
        <div className="flex items-center gap-2">
          <Checkbox id="showcase-check" />
          <Label htmlFor="showcase-check">{t('Ui_Accept')}</Label>
        </div>
        <Separator />
        <Tabs defaultValue="one">
          <TabsList>
            <TabsTrigger value="one">{t('Ui_Tab_One')}</TabsTrigger>
            <TabsTrigger value="two">{t('Ui_Tab_Two')}</TabsTrigger>
          </TabsList>
          <TabsContent value="one">{t('Ui_Tab_One')}</TabsContent>
          <TabsContent value="two">{t('Ui_Tab_Two')}</TabsContent>
        </Tabs>
      </Section>

      <Section title={t('Ui_Data')}>
        <Card>
          <CardHeader>
            <CardTitle>{t('Ui_Sample')}</CardTitle>
            <CardDescription>{t('Ui_Intro')}</CardDescription>
          </CardHeader>
          <CardContent>
            <Table>
              <TableHeader>
                <TableRow>
                  <TableHead>{t('Ui_Name')}</TableHead>
                  <TableHead>{t('Ui_Email')}</TableHead>
                </TableRow>
              </TableHeader>
              <TableBody>
                <TableRow>
                  <TableCell>Marta Puig</TableCell>
                  <TableCell>socia1@example.org</TableCell>
                </TableRow>
                <TableRow>
                  <TableCell>Jordi Vila</TableCell>
                  <TableCell>socio2@example.org</TableCell>
                </TableRow>
              </TableBody>
            </Table>
          </CardContent>
          <CardFooter>
            <Button size="sm">{t('Ui_Save')}</Button>
          </CardFooter>
        </Card>
      </Section>

      <Section title={t('Ui_Feedback')}>
        <Alert>
          <AlertTitle>{t('Ui_Alert_Title')}</AlertTitle>
          <AlertDescription>{t('Ui_Alert_Body')}</AlertDescription>
        </Alert>
        <div className="flex flex-col gap-2">
          <Skeleton className="h-4 w-2/3" />
          <Skeleton className="h-4 w-1/2" />
        </div>
      </Section>

      <Section title={t('Ui_Overlays')}>
        <div className="flex flex-wrap gap-2">
          <Dialog open={dialogOpen} onOpenChange={setDialogOpen}>
            <DialogTrigger asChild>
              <Button variant="outline">{t('Ui_OpenDialog')}</Button>
            </DialogTrigger>
            <DialogContent>
              <DialogHeader>
                <DialogTitle>{t('Dialog_Title')}</DialogTitle>
                <DialogDescription>{t('Dialog_Body')}</DialogDescription>
              </DialogHeader>
              <DialogFooter>
                <DialogClose asChild>
                  <Button variant="outline">{t('Ui_Cancel')}</Button>
                </DialogClose>
                <Button onClick={() => setDialogOpen(false)}>{t('Ui_Save')}</Button>
              </DialogFooter>
            </DialogContent>
          </Dialog>

          <Sheet open={sheetOpen} onOpenChange={setSheetOpen}>
            <SheetTrigger asChild>
              <Button variant="outline">{t('Ui_OpenSheet')}</Button>
            </SheetTrigger>
            <SheetContent>
              <SheetHeader>
                <SheetTitle>{t('Sheet_Title')}</SheetTitle>
                <SheetDescription>{t('Sheet_Body')}</SheetDescription>
              </SheetHeader>
            </SheetContent>
          </Sheet>

          <DropdownMenu>
            <DropdownMenuTrigger asChild>
              <Button variant="outline">{t('Ui_Menu')}</Button>
            </DropdownMenuTrigger>
            <DropdownMenuContent>
              <DropdownMenuLabel>{t('Ui_Sample')}</DropdownMenuLabel>
              <DropdownMenuSeparator />
              <DropdownMenuItem>{t('Ui_Save')}</DropdownMenuItem>
              <DropdownMenuItem>{t('Ui_Delete')}</DropdownMenuItem>
            </DropdownMenuContent>
          </DropdownMenu>

          <Select defaultValue="one">
            <SelectTrigger className="w-40">
              <SelectValue placeholder={t('Ui_Sample')} />
            </SelectTrigger>
            <SelectContent>
              <SelectItem value="one">{t('Ui_Tab_One')}</SelectItem>
              <SelectItem value="two">{t('Ui_Tab_Two')}</SelectItem>
            </SelectContent>
          </Select>
        </div>
      </Section>
    </div>
  )
}
