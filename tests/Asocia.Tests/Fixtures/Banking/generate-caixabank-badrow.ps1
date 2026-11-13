# Genera tests/Asocia.Tests/Fixtures/Banking/caixabank-sample-badrow.xls (datos inventados)
# a partir de un CSV y LibreOffice en modo headless.
#
# Es un extracto con una fila rota (fecha en texto no valido en la fila 5),
# para probar que la importacion muestra el error traducido con su fila.
#
# Uso:
#   powershell -File tests/Asocia.Tests/Fixtures/Banking/generate-caixabank-badrow.ps1
#
# Ver generate-caixabank-sample.ps1 para las notas sobre LibreOffice.

param(
    [string]$SofficePath = "C:\Program Files\LibreOffice\program\soffice.exe",
    [string]$OutputDir = (Split-Path -Parent $MyInvocation.MyCommand.Path)
)

$ErrorActionPreference = "Stop"

$sampleName = "caixabank-sample-badrow"
$csvPath = Join-Path $OutputDir "$sampleName.csv"
$xlsPath = Join-Path $OutputDir "$sampleName.xls"

$eAcute = [char]0xE9

$lines = @(
    "Moviments del compte ES00 0000 0000 0000 0000 0000 (CCC: 0000-0000-00-0000000000)",
    "Imports expressats en euros",
    "Data,Data valor,Moviment,M${eAcute}s dades,Import,Saldo",
    "2027-02-20,2027-02-20,TRASPAS,QUOTA 2027 SOCI 101,60.00,1130.70",
    "NO-ES-FECHA,2027-02-19,TRASPAS,QUOTA 2027 SOCI 102,60.00,1070.70"
)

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
