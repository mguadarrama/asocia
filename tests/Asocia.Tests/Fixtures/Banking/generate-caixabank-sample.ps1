# Genera tests/Asocia.Tests/Fixtures/Banking/caixabank-sample.xls (datos inventados)
# a partir de un CSV y LibreOffice en modo headless.
#
# Uso:
#   powershell -File tests/Asocia.Tests/Fixtures/Banking/generate-caixabank-sample.ps1
#
# LibreOffice NO es una dependencia de la app: solo se usa aqui para crear el
# fichero de prueba con el formato binario .xls (MS Excel 97).
#
# Notas sobre lo que deja LibreOffice en las celdas (verificado leyendo el
# .xls con ExcelDataReader: fechas = DateTime, importes y saldos = Double,
# titulo, linea de euros, cabeceras y Moviment/Mes dades = String).
# El parser (CaixaBankRowParser) acepta fechas e importes tanto como valores
# de Excel como en texto (dd/MM/yyyy y formato espanol -1.234,56), y los tests
# unitarios cubren las dos formas.
#
# Peculiaridades de LibreOffice en Windows vistas al crear este script:
# - Las rutas que se le pasan van con barras normales: con barras invertidas
#   las interpreta como escapes ("\t" de "\tests") y termina sin generar nada.
# - A veces termina sin convertir el CSV recien escrito; por eso hay una
#   pausa y reintentos hasta que aparece el .xls.
# - Con un perfil de usuario nuevo (-env:UserInstallation) no convierte;
#   se usa el perfil por defecto con --nolockcheck --nologo --norestore.
#
# Este script es ASCII puro a proposito: los acentos catalanes se construyen
# con [char] para no depender de la pagina de codigos del editor.

param(
    [string]$SofficePath = "C:\Program Files\LibreOffice\program\soffice.exe",
    [string]$OutputDir = (Split-Path -Parent $MyInvocation.MyCommand.Path)
)

$ErrorActionPreference = "Stop"

$eAcute = [char]0xE9
$cCedilla = [char]0xC7
$oAcute = [char]0xD3

$sampleName = "caixabank-sample"
$csvPath = Join-Path $OutputDir "$sampleName.csv"
$xlsPath = Join-Path $OutputDir "$sampleName.xls"

# Fila 1: titulo con el IBAN inventado. Fila 2: moneda. Fila 3: cabeceras.
# Filas 4+: movimientos de mas reciente a mas antiguo.
$lines = @(
    "Moviments del compte ES00 0000 0000 0000 0000 0000 (CCC: 0000-0000-00-0000000000)",
    "Imports expressats en euros",
    "Data,Data valor,Moviment,M${eAcute}s dades,Import,Saldo",
    "2027-02-28,2027-02-28,REBUT,ASSEGURAN${cCedilla}A LOCAL,-132.50,1178.20",
    "2027-02-25,2027-02-25,TRANSFER IMMEDIATA,PERE BOSCH MIR${oAcute},60.00,1310.70",
    "2027-02-20,2027-02-20,TRANSF AL SEU FAVOR,QUOTA 2027 SOCI 112,60.00,1250.70",
    "2027-02-20,2027-02-20,TRANSF AL SEU FAVOR,QUOTA 2027 SOCI 112,60.00,1190.70",
    "2027-02-18,2027-02-18,TRASPAS,QUOTA 2027 SOCI 101,60.00,1130.70",
    "2027-02-15,2027-02-15,REBUT,FACTURA AIGUA,-45.20,1070.70",
    "2027-02-12,2027-02-12,ANNA FERRER RIBAS,QUOTA 2027 SOCI 90,60.00,1115.90",
    "2027-02-08,2027-02-09,TRANSFER IMMEDIATA,MANTENIMENT LOCAL,-120.00,1055.90",
    "2027-02-05,2027-02-05,TRANSF AL SEU FAVOR,QUOTA 2027 SOCI 78,60.00,1175.90",
    "2027-02-02,2027-02-03,REBUT,FACTURA LLUM,-78.90,1115.90",
    "2027-01-28,2027-01-28,JOAN SERRA VILA,QUOTA 2027 SOCI 56,60.00,1194.80",
    "2027-01-25,2027-01-25,TRASPAS,QUOTA 2027 SOCI 34,60.00,1134.80",
    "2027-01-20,2027-01-20,TRANSFER IMMEDIATA,MARTA PUIG SOLER,60.00,1074.80",
    "2027-01-15,2027-01-15,REBUT,FACTURA AIGUA,-45.20,1014.80",
    "2027-01-10,2027-01-10,TRANSF AL SEU FAVOR,QUOTA 2027 SOCI 12,60.00,1060.00"
)

# Con BOM: LibreOffice detecta UTF-8 solo y la coma como separador,
# asi no hace falta --infilter.
[System.IO.File]::WriteAllLines($csvPath, $lines, [System.Text.UTF8Encoding]::new($true))

if (-not (Test-Path $SofficePath)) {
    throw "No se encontro LibreOffice en '$SofficePath'. Pasalo con -SofficePath."
}

# Sin perfil propio: la conversion reutiliza la instancia en marcha si la hay
# y funciona igual cuando LibreOffice esta cerrado.
# A veces LibreOffice termina sin convertir el CSV recien escrito (carrera con
# el antivirus o con una instancia anterior todavia cerrandose). Se reintenta
# con pausas hasta que aparece el .xls.
$sofficeCsv = ($csvPath -replace "\\", "/")
$sofficeOut = ($OutputDir -replace "\\", "/")
$converted = Join-Path $OutputDir "$sampleName.xls"
Start-Sleep -Seconds 5
for ($attempt = 1; $attempt -le 4 -and -not (Test-Path $converted); $attempt++) {
    if ($attempt -gt 1) {
        Start-Sleep -Seconds 10
    }
    & $SofficePath --headless --invisible --nolockcheck --nologo --norestore `
        --convert-to "xls:MS Excel 97" `
        --outdir $sofficeOut $sofficeCsv
    Start-Sleep -Seconds 3
}

Remove-Item $csvPath -Force -ErrorAction SilentlyContinue
if (-not (Test-Path $converted)) {
    throw "LibreOffice no genero '$converted'."
}

Write-Output "Generado: $xlsPath"
