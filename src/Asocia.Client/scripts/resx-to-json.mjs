#!/usr/bin/env node
/**
 * Convierte los .resx del servidor (castellano y catalán) en los JSON de
 * i18next de src/locales.
 *
 * - Namespace por módulo: Shared y Validation van a `common`; el resto, al
 *   nombre del módulo en minúsculas (Auth → auth, Members → members…).
 * - Las claves se conservan tal cual.
 * - Los marcadores {0}, {1}… de .NET pasan a {{p0}}, {{p1}}… de i18next, así
 *   que en React se usan como t('Home_Greeting', { p0: nombre }).
 * - Las claves escritas a mano que no vienen del resx se conservan al volver a
 *   ejecutar el script.
 *
 * Uso: node scripts/resx-to-json.mjs [--resources <dir>] [--locales <dir>] [--quiet]
 */
import { existsSync } from 'node:fs'
import { mkdir, readFile, readdir, writeFile } from 'node:fs/promises'
import path from 'node:path'
import { fileURLToPath, pathToFileURL } from 'node:url'

const SCRIPT_DIR = path.dirname(fileURLToPath(import.meta.url))
const CLIENT_DIR = path.resolve(SCRIPT_DIR, '..')
const DEFAULT_RESOURCES_DIR = path.resolve(CLIENT_DIR, '..', 'Asocia.Web', 'Resources')
const DEFAULT_LOCALES_DIR = path.resolve(CLIENT_DIR, 'src', 'locales')

const NAMESPACE_OVERRIDES = {
  shared: 'common',
  validation: 'common',
}

const NAMED_ENTITIES = {
  lt: '<',
  gt: '>',
  quot: '"',
  apos: "'",
  nbsp: '\u00a0',
}

export function decodeXmlEntities(text) {
  return text
    .replace(/&#x([0-9a-fA-F]+);/g, (_, hex) => String.fromCodePoint(Number.parseInt(hex, 16)))
    .replace(/&#(\d+);/g, (_, decimal) => String.fromCodePoint(Number.parseInt(decimal, 10)))
    .replace(/&([a-zA-Z]+);/g, (entity, name) =>
      name === 'amp' ? entity : Object.hasOwn(NAMED_ENTITIES, name) ? NAMED_ENTITIES[name] : entity,
    )
    .replace(/&amp;/g, '&')
}

export function convertPlaceholders(text) {
  return text.replace(/\{(\d+)\}/g, (_, index) => `{{p${index}}}`)
}

export function parseResx(xml) {
  const entries = {}
  const dataPattern = /<data\s+([^>]*)>([\s\S]*?)<\/data>/g
  let match

  while ((match = dataPattern.exec(xml))) {
    const nameMatch = match[1].match(/\bname="([^"]*)"/)
    const valueMatch = match[2].match(/<value(?:\s[^>]*)?>([\s\S]*?)<\/value>/)
    if (!nameMatch || !valueMatch) {
      continue
    }

    entries[nameMatch[1]] = convertPlaceholders(decodeXmlEntities(valueMatch[1]))
  }

  return entries
}

export function namespaceForModule(moduleName) {
  const lower = moduleName.toLowerCase()
  return Object.hasOwn(NAMESPACE_OVERRIDES, lower) ? NAMESPACE_OVERRIDES[lower] : lower
}

function isPlainObject(value) {
  return typeof value === 'object' && value !== null && !Array.isArray(value)
}

export function mergeLocale(existing, incoming) {
  const result = { ...existing }

  for (const [key, value] of Object.entries(incoming)) {
    if (isPlainObject(value) && isPlainObject(result[key])) {
      result[key] = mergeLocale(result[key], value)
    } else {
      result[key] = value
    }
  }

  return result
}

export function sortLocale(value) {
  if (!isPlainObject(value)) {
    return value
  }

  return Object.fromEntries(
    Object.keys(value)
      .sort()
      .map((key) => [key, sortLocale(value[key])]),
  )
}

async function readJson(file) {
  if (!existsSync(file)) {
    return {}
  }

  try {
    return JSON.parse(await readFile(file, 'utf8'))
  } catch (error) {
    throw new Error(`No se puede leer ${file}: ${error.message}`)
  }
}

async function writeJsonIfChanged(file, value) {
  const contents = `${JSON.stringify(sortLocale(value), null, 2)}\n`
  const current = existsSync(file) ? await readFile(file, 'utf8') : null
  if (current === contents) {
    return false
  }

  await mkdir(path.dirname(file), { recursive: true })
  await writeFile(file, contents, 'utf8')
  return true
}

async function listModules(resourcesDir) {
  const modules = new Map()

  async function walk(dir) {
    const entries = await readdir(dir, { withFileTypes: true })
    for (const entry of entries) {
      const full = path.join(dir, entry.name)
      if (entry.isDirectory()) {
        await walk(full)
        continue
      }

      const match = entry.name.match(/^(.+)Text(\.ca)?\.resx$/)
      if (!match) {
        continue
      }

      const moduleName = match[1]
      const current = modules.get(moduleName) ?? {}
      current[match[2] ? 'ca' : 'es'] = full
      modules.set(moduleName, current)
    }
  }

  await walk(resourcesDir)
  return modules
}

export async function run({ resourcesDir, localesDir, quiet = false } = {}) {
  const resolvedResources = resourcesDir ? path.resolve(resourcesDir) : DEFAULT_RESOURCES_DIR
  const resolvedLocales = localesDir ? path.resolve(localesDir) : DEFAULT_LOCALES_DIR

  if (!existsSync(resolvedResources)) {
    throw new Error(`No existe el directorio de resx: ${resolvedResources}`)
  }

  const modules = await listModules(resolvedResources)
  const report = []

  for (const [moduleName, files] of [...modules.entries()].sort(([a], [b]) => a.localeCompare(b))) {
    const namespace = namespaceForModule(moduleName)

    for (const language of ['es', 'ca']) {
      const source = files[language]
      if (!source) {
        continue
      }

      const resx = await readFile(source, 'utf8')
      const generated = parseResx(resx)
      const target = path.join(resolvedLocales, language, `${namespace}.json`)
      const existing = await readJson(target)
      const merged = mergeLocale(existing, generated)
      const changed = await writeJsonIfChanged(target, merged)

      report.push({
        module: moduleName,
        namespace,
        language,
        keys: Object.keys(generated).length,
        changed,
        target,
      })
    }
  }

  if (!quiet) {
    for (const item of report) {
      const relative = path.relative(CLIENT_DIR, item.target)
      console.log(
        `${item.changed ? 'escrito' : 'sin cambios'}  ${relative} (${item.keys} claves de ${item.module})`,
      )
    }
  }

  return report
}

function parseArgs(argv) {
  const options = {}
  for (let index = 0; index < argv.length; index += 1) {
    const arg = argv[index]
    if (arg === '--resources') {
      options.resourcesDir = argv[++index]
    } else if (arg === '--locales') {
      options.localesDir = argv[++index]
    } else if (arg === '--quiet') {
      options.quiet = true
    }
  }
  return options
}

const isMain = process.argv[1] && import.meta.url === pathToFileURL(path.resolve(process.argv[1])).href

if (isMain) {
  run(parseArgs(process.argv.slice(2))).catch((error) => {
    console.error(error.message)
    process.exitCode = 1
  })
}
