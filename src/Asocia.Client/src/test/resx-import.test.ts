import { execFileSync } from 'node:child_process'
import { existsSync, mkdtempSync, readFileSync, rmSync, writeFileSync, mkdirSync } from 'node:fs'
import { tmpdir } from 'node:os'
import path from 'node:path'
import { afterEach, describe, expect, it } from 'vitest'

const scriptPath = path.resolve(process.cwd(), 'scripts', 'resx-to-json.mjs')

const inventedSpanishResx = `<?xml version="1.0" encoding="utf-8"?>
<root>
  <data name="Login_Title" xml:space="preserve">
    <value>Entrar &amp; salir</value>
  </data>
  <data name="Home_Greeting" xml:space="preserve">
    <value>Hola, {0}. Tienes {1} cuotas.</value>
  </data>
  <data name="Accents" xml:space="preserve">
    <value>Catal&#224; &#x2014; b&#233;</value>
  </data>
</root>
`

const inventedCatalanResx = `<?xml version="1.0" encoding="utf-8"?>
<root>
  <data name="Login_Title" xml:space="preserve">
    <value>Entra &amp; surt</value>
  </data>
</root>
`

let workDir: string | null = null

afterEach(() => {
  if (workDir) {
    rmSync(workDir, { recursive: true, force: true })
    workDir = null
  }
})

describe('resx-to-json', () => {
  it('writes the locales, decodes entities, converts placeholders and keeps manual keys', () => {
    workDir = mkdtempSync(path.join(tmpdir(), 'asocia-resx-'))
    const resources = path.join(workDir, 'Resources', 'Auth')
    const shared = path.join(workDir, 'Resources', 'Shared')
    const locales = path.join(workDir, 'locales')
    mkdirSync(resources, { recursive: true })
    mkdirSync(shared, { recursive: true })
    mkdirSync(path.join(locales, 'es'), { recursive: true })

    writeFileSync(path.join(resources, 'AuthText.resx'), inventedSpanishResx)
    writeFileSync(path.join(resources, 'AuthText.ca.resx'), inventedCatalanResx)
    writeFileSync(
      path.join(shared, 'SharedText.resx'),
      `<root><data name="Nav_Home"><value>Inicio</value></data></root>`,
    )
    writeFileSync(
      path.join(shared, 'SharedText.ca.resx'),
      `<root><data name="Nav_Home"><value>Inici</value></data></root>`,
    )
    writeFileSync(
      path.join(locales, 'es', 'common.json'),
      JSON.stringify({ errors: { generic: 'Mensaje manual' } }),
    )

    execFileSync(
      process.execPath,
      [scriptPath, '--resources', path.join(workDir, 'Resources'), '--locales', locales, '--quiet'],
      { stdio: 'pipe' },
    )

    const spanish = JSON.parse(readFileSync(path.join(locales, 'es', 'auth.json'), 'utf8'))
    const catalan = JSON.parse(readFileSync(path.join(locales, 'ca', 'auth.json'), 'utf8'))
    const common = JSON.parse(readFileSync(path.join(locales, 'es', 'common.json'), 'utf8'))

    expect(spanish.Login_Title).toBe('Entrar & salir')
    expect(spanish.Home_Greeting).toBe('Hola, {{p0}}. Tienes {{p1}} cuotas.')
    expect(spanish.Accents).toBe('Català — bé')
    expect(catalan.Login_Title).toBe('Entra & surt')
    expect(common.Nav_Home).toBe('Inicio')
    expect(common.errors.generic).toBe('Mensaje manual')
    expect(existsSync(path.join(locales, 'ca', 'common.json'))).toBe(true)
  })

  it('is idempotent and does not duplicate keys', () => {
    workDir = mkdtempSync(path.join(tmpdir(), 'asocia-resx-'))
    const resources = path.join(workDir, 'Resources', 'Auth')
    const locales = path.join(workDir, 'locales')
    mkdirSync(resources, { recursive: true })
    writeFileSync(path.join(resources, 'AuthText.resx'), inventedSpanishResx)

    const args = [
      scriptPath,
      '--resources',
      path.join(workDir, 'Resources'),
      '--locales',
      locales,
      '--quiet',
    ]

    execFileSync(process.execPath, args, { stdio: 'pipe' })
    const first = readFileSync(path.join(locales, 'es', 'auth.json'), 'utf8')
    execFileSync(process.execPath, args, { stdio: 'pipe' })
    const second = readFileSync(path.join(locales, 'es', 'auth.json'), 'utf8')

    expect(second).toBe(first)
  })
})
