# Genera tests/Asocia.Tests/Fixtures/Banking/caixabank-sample-overlap.xls (datos inventados)
# a partir de un CSV y LibreOffice en modo headless.
#
# Es el segundo extracto de la tarea 031: las 7 filas mas recientes son
# identicas a las de caixabank-sample.xls (mismo orden y mismos saldos, para
# que den las mismas huellas) y las 8 siguientes son movimientos nuevos mas
# antiguos, con saldos coherentes encadenados desde la fila comun mas antigua
# (1115,90 del 2027-02-12).
#
# Uso:
#   powershell -File tests/Asocia.Tests/Fixtures/Banking/generate-caixabank-overlap.ps1
#
# Ver generate-caixabank-sample.ps1 para las notas sobre LibreOffice.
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
$iAcute = [char]0xED
$uAcute = [char]0xDA

$sampleName = "caixabank-sample-overlap"
$csvPath = Join-Path $OutputDir "$sampleName.csv"
$xlsPath = Join-Path $OutputDir "$sampleName.xls"

# Fila 1: titulo con el MISMO IBAN inventado que caixabank-sample.xls.
# Fila 2: moneda. Fila 3: cabeceras. Filas 4+: de mas reciente a mas antiguo.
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
    "2027-02-09,2027-02-09,TRASPAS,QUOTA 2027 SOCI 77,60.00,1055.90",
    "2027-02-06,2027-02-06,REBUT,FACTURA GAS,-32.40,995.90",
    "2027-02-02,2027-02-02,JOSEP VILA CASAS,QUOTA 2027 SOCI 55,60.00,1028.30",
    "2027-01-29,2027-01-29,TRASPAS,QUOTA 2027 SOCI 41,60.00,968.30",
    "2027-01-26,2027-01-26,REBUT,FACTURA TEL${eAcute}FON,-28.75,908.30",
    "2027-01-22,2027-01-22,N${uAcute}RIA ROIG FERRER,QUOTA 2027 SOCI 33,60.00,937.05",
    "2027-01-19,2027-01-19,TRASPAS,QUOTA 2027 SOCI 21,60.00,877.05",
    "2027-01-15,2027-01-15,REBUT,ASSEGURAN${cCedilla}A PARCELA,-95.00,817.05"
)

# Con BOM: LibreOffice detecta UTF-8 solo y la coma como separador,
# asi no hace falta --infilter.
[System.IO.File]::WriteAllLines($csvPath, $lines, [System.Text.UTF8Encoding]::new($true))

if (-not (Test-Path $SofficePath)) {
    throw "No se encontro LibreOffice en '$SofficePath'. Pasalo con -SofficePath."
}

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
