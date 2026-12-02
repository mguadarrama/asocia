#!/usr/bin/env node
/**
 * Falla si encuentra colores escritos a mano en src/ fuera de src/index.css.
 *
 * Se consideran colores escritos a mano: hex (#fff), rgb(), hsl(), oklch(),
 * oklab(), lab() y lch(), y las clases de la paleta de Tailwind
 * (bg-red-500, text-blue-700, border-white…).
 *
 * Uso: node scripts/check-colors.mjs [--root <dir>]
 */
import { readFile, readdir } from 'node:fs/promises'
import path from 'node:path'
import { fileURLToPath, pathToFileURL } from 'node:url'

const SCRIPT_DIR = path.dirname(fileURLToPath(import.meta.url))
const CLIENT_DIR = path.resolve(SCRIPT_DIR, '..')

const SCANNED_EXTENSIONS = new Set(['.ts', '.tsx', '.js', '.jsx', '.mjs', '.css', '.html'])
const IGNORED_DIRECTORIES = new Set(['node_modules', 'dist', 'coverage', '.vite'])
const ALLOWED_FILES = new Set(['index.css'])

const PALETTE =
  'slate|gray|zinc|neutral|stone|red|orange|amber|yellow|lime|green|emerald|teal|cyan|sky|blue|indigo|violet|purple|fuchsia|pink|rose|white|black'

const PATTERNS = [
  {
    name: 'color hex',
    pattern: /#(?:[0-9a-fA-F]{3}|[0-9a-fA-F]{4}|[0-9a-fA-F]{6}|[0-9a-fA-F]{8})\b/g,
  },
  {
    name: 'color funcional',
    pattern: /\b(?:rgba?|hsla?|oklch|oklab|lab|lch)\(/g,
  },
  {
    name: 'clase de la paleta de Tailwind',
    pattern: new RegExp(
      `\\b(?:bg|text|border|ring|fill|stroke|from|via|to|divide|outline|decoration|accent|caret|shadow|placeholder)-(?:${PALETTE})(?:-\\d{1,3})?(?:\\/\\d+)?\\b`,
      'g',
    ),
  },
]

async function collectFiles(dir, files = []) {
  const entries = await readdir(dir, { withFileTypes: true })
  for (const entry of entries) {
    const full = path.join(dir, entry.name)
    if (entry.isDirectory()) {
      if (!IGNORED_DIRECTORIES.has(entry.name)) {
        await collectFiles(full, files)
      }
      continue
    }

    if (SCANNED_EXTENSIONS.has(path.extname(entry.name))) {
      files.push(full)
    }
  }
  return files
}

export async function checkColors(rootDir) {
  const root = path.resolve(rootDir)
  const files = await collectFiles(root)
  const findings = []

  for (const file of files) {
    const relative = path.relative(root, file).split(path.sep).join('/')
    if (ALLOWED_FILES.has(relative)) {
      continue
    }

    const contents = await readFile(file, 'utf8')
    const lines = contents.split(/\r?\n/)

    lines.forEach((line, index) => {
      for (const { name, pattern } of PATTERNS) {
        pattern.lastIndex = 0
        let match
        while ((match = pattern.exec(line))) {
          // Las entidades XML numéricas (&#224;) no son colores.
          if (line[match.index - 1] === '&') {
            continue
          }
          findings.push({
            file: relative,
            line: index + 1,
            kind: name,
            match: match[0],
          })
        }
      }
    })
  }

  return findings
}

function parseArgs(argv) {
  const options = { root: path.join(CLIENT_DIR, 'src') }
  for (let index = 0; index < argv.length; index += 1) {
    if (argv[index] === '--root') {
      options.root = argv[++index]
    }
  }
  return options
}

const isMain = process.argv[1] && import.meta.url === pathToFileURL(path.resolve(process.argv[1])).href

if (isMain) {
  const { root } = parseArgs(process.argv.slice(2))
  checkColors(root)
    .then((findings) => {
      if (findings.length === 0) {
        console.log('Sin colores escritos a mano: todo usa el tema (src/index.css).')
        return
      }

      console.error('Colores escritos a mano fuera de src/index.css:')
      for (const finding of findings) {
        console.error(`  ${finding.file}:${finding.line}  ${finding.kind}  «${finding.match}»`)
      }
      console.error('Usa las clases del tema: bg-primary, text-muted-foreground, border-border…')
      process.exitCode = 1
    })
    .catch((error) => {
      console.error(error.message)
      process.exitCode = 1
    })
}
