param(
    [string]$FilterPrefix = ""
)

$ErrorActionPreference = "Continue"
$root = Split-Path -Parent $PSScriptRoot
$businessProj = Join-Path $root "AgroForm.Business/AgroForm.Business.csproj"
$testsProj = Join-Path $root "AgroForm.Tests/AgroForm.Tests.csproj"

$mutants = @(
    @{ Id = 'MP-01'; Desc = 'Omitir validacion de v1 faltante'; File = 'AgroForm.Business/Utilities/MercadoPagoWebhookSignature.cs'; Old = "if (string.IsNullOrEmpty(ts) || string.IsNullOrEmpty(v1))"; New = "if (string.IsNullOrEmpty(ts) && string.IsNullOrEmpty(v1))"; Filter = 'FullyQualifiedName~MercadoPagoWebhookSignatureTests' }
    @{ Id = 'MP-02'; Desc = 'Cambiar umbral ms/segundos'; File = 'AgroForm.Business/Utilities/MercadoPagoWebhookSignature.cs'; Old = "tsValor > 10_000_000_000"; New = "tsValor > 1_000_000_000"; Filter = 'FullyQualifiedName~MercadoPagoWebhookSignatureTests' }
    @{ Id = 'MP-03'; Desc = 'Ampliar ventana replay a 60 min'; File = 'AgroForm.Business/Utilities/MercadoPagoWebhookSignature.cs'; Old = "TimeSpan.FromMinutes(10)"; New = "TimeSpan.FromMinutes(60)"; Filter = 'FullyQualifiedName~MercadoPagoWebhookSignatureTests' }
    @{ Id = 'MP-04'; Desc = 'Invertir comparacion de timestamp'; File = 'AgroForm.Business/Utilities/MercadoPagoWebhookSignature.cs'; Old = "if ((DateTimeOffset.UtcNow - emitido).Duration() > TimeSpan.FromMinutes(10))"; New = "if ((DateTimeOffset.UtcNow - emitido).Duration() < TimeSpan.FromMinutes(10))"; Filter = 'FullyQualifiedName~MercadoPagoWebhookSignatureTests' }
    @{ Id = 'MP-05'; Desc = 'No normalizar v1 a minusculas'; File = 'AgroForm.Business/Utilities/MercadoPagoWebhookSignature.cs'; Old = "Encoding.UTF8.GetBytes(v1.ToLowerInvariant())"; New = "Encoding.UTF8.GetBytes(v1)"; Filter = 'FullyQualifiedName~MercadoPagoWebhookSignatureTests' }
    @{ Id = 'MP-06'; Desc = 'Re-lanzar excepcion de ts fuera de rango'; File = 'AgroForm.Business/Utilities/MercadoPagoWebhookSignature.cs'; Old = "catch (ArgumentOutOfRangeException)`n            {`n                return false;`n            }"; New = "catch (ArgumentOutOfRangeException)`n            {`n                throw;`n            }"; Filter = 'FullyQualifiedName~MercadoPagoWebhookSignatureTests' }
    @{ Id = 'WA-01'; Desc = 'Aceptar longitud de firma distinta de 64'; File = 'AgroForm.Business/Externos/WhatsApp/WhatsAppWebhookSignature.cs'; Old = "if (hex.Length != 64)"; New = "if (hex.Length != 65)"; Filter = 'FullyQualifiedName~WhatsAppWebhookSignature_ValidaFirmaYChallenge' }
    @{ Id = 'WA-02'; Desc = 'Devolver true si el hex es invalido'; File = 'AgroForm.Business/Externos/WhatsApp/WhatsAppWebhookSignature.cs'; Old = "catch (FormatException)`n            {`n                return false;`n            }"; New = "catch (FormatException)`n            {`n                return true;`n            }"; Filter = 'FullyQualifiedName~WhatsAppWebhookSignature_ValidaFirmaYChallenge' }
    @{ Id = 'WA-03'; Desc = 'Aceptar body nulo'; File = 'AgroForm.Business/Externos/WhatsApp/WhatsAppWebhookSignature.cs'; Old = "if (body == null`n                || string.IsNullOrWhiteSpace(firmaHeader)"; New = "if (body != null`n                || string.IsNullOrWhiteSpace(firmaHeader)"; Filter = 'FullyQualifiedName~WhatsAppWebhookSignature_ValidaFirmaYChallenge' }
    @{ Id = 'WA-04'; Desc = 'Comparar challenge con OR en vez de AND'; File = 'AgroForm.Business/Externos/WhatsApp/WhatsAppWebhookSignature.cs'; Old = "return a.Length == b.Length && CryptographicOperations.FixedTimeEquals(a, b);"; New = "return a.Length == b.Length || CryptographicOperations.FixedTimeEquals(a, b);"; Filter = 'FullyQualifiedName~WhatsAppWebhookSignature_ValidaFirmaYChallenge' }
    @{ Id = 'WA-05'; Desc = 'Aceptar modo distinto de subscribe'; File = 'AgroForm.Business/Externos/WhatsApp/WhatsAppWebhookSignature.cs'; Old = "!string.Equals(modo, `"subscribe`", StringComparison.Ordinal)"; New = "!string.Equals(modo, `"subscribe`", StringComparison.OrdinalIgnoreCase)"; Filter = 'FullyQualifiedName~WhatsAppWebhookSignature_ValidaFirmaYChallenge' }
    @{ Id = 'CC-01'; Desc = 'Usar Value en CostoARS nullable'; File = 'AgroForm.Business/Services/CierreCampaniaService.cs'; Old = "reporte.GastosTotalesArs = gastos.Sum(r => r.CostoARS.GetValueOrDefault());"; New = "reporte.GastosTotalesArs = gastos.Sum(r => r.CostoARS.Value);"; Filter = 'FullyQualifiedName~GenerarReporteCierreAsync_GastosConCostoNull_NoRompeYSumaCero' }
)

if ($FilterPrefix) {
    $mutants = $mutants | Where-Object { $_.Id -like "$FilterPrefix*" }
}

$buildTests = & dotnet build $testsProj --nologo -v:q 2>&1 | Out-String
if ($LASTEXITCODE -ne 0) {
    Write-Host $buildTests
    throw "No se pudo compilar AgroForm.Tests antes de mutation testing."
}

function Get-TargetPath {
    param([string]$Project)
    $output = & dotnet msbuild $Project -nologo -getProperty:TargetPath -p:Configuration=Debug 2>&1 | Out-String
    if ($LASTEXITCODE -ne 0) {
        throw "No se pudo resolver TargetPath para $Project`: $output"
    }
    $target = $output.Trim()
    if (-not $target -or -not (Test-Path -LiteralPath $target)) {
        throw "TargetPath inexistente para $Project`: $target"
    }
    return $target
}

$businessDll = Get-TargetPath -Project $businessProj
$testsTarget = Get-TargetPath -Project $testsProj
$testsBinDll = Join-Path (Split-Path -Parent $testsTarget) "AgroForm.Business.dll"
if (-not (Test-Path -LiteralPath (Split-Path -Parent $testsBinDll))) {
    throw "No existe el directorio de salida de tests: $(Split-Path -Parent $testsBinDll)"
}

$results = @()
try {
    foreach ($m in $mutants) {
        $path = Join-Path $root $m.File
        $originalBytes = [System.IO.File]::ReadAllBytes($path)
        $original = [System.Text.Encoding]::UTF8.GetString($originalBytes)
        $normalized = $original.Replace("`r`n", "`n")
        if (-not $normalized.Contains($m.Old)) {
            $results += [pscustomobject]@{ Id = $m.Id; Desc = $m.Desc; Status = 'PATTERN_NOT_FOUND' }
            continue
        }

        $mutated = $normalized.Replace($m.Old, $m.New)
        [System.IO.File]::WriteAllText($path, $mutated, [System.Text.UTF8Encoding]::new($false))
        try {
            $buildOutput = & dotnet build $businessProj --nologo --no-restore --no-dependencies -v:q 2>&1 | Out-String
            if ($LASTEXITCODE -ne 0) {
                $results += [pscustomobject]@{ Id = $m.Id; Desc = $m.Desc; Status = 'COMPILE_ERROR' }
                continue
            }

            try {
                Copy-Item -LiteralPath $businessDll -Destination $testsBinDll -Force -ErrorAction Stop
            }
            catch {
                $results += [pscustomobject]@{ Id = $m.Id; Desc = $m.Desc; Status = 'COPY_ERROR' }
                continue
            }

            $testOutput = & dotnet test $testsProj --nologo --no-build --filter $m.Filter 2>&1 | Out-String
            $status = if ($LASTEXITCODE -eq 0) { 'SURVIVED' } else { 'KILLED' }
            $results += [pscustomobject]@{ Id = $m.Id; Desc = $m.Desc; Status = $status }
        }
        finally {
            [System.IO.File]::WriteAllBytes($path, $originalBytes)
        }
    }
}
finally {
    & dotnet build $businessProj --nologo --no-restore --no-dependencies -v:q | Out-Null
    if ((Test-Path -LiteralPath $businessDll) -and (Test-Path -LiteralPath (Split-Path -Parent $testsBinDll))) {
        Copy-Item -LiteralPath $businessDll -Destination $testsBinDll -Force -ErrorAction SilentlyContinue
    }
}

$results | Format-Table -AutoSize
$killed = @($results | Where-Object { $_.Status -eq 'KILLED' }).Count
$survived = @($results | Where-Object { $_.Status -eq 'SURVIVED' }).Count
$other = @($results | Where-Object { $_.Status -notin @('KILLED', 'SURVIVED') }).Count
Write-Host "TOTAL=$($results.Count) KILLED=$killed SURVIVED=$survived OTHER=$other"

if ($results.Count -eq 0 -or $survived -gt 0 -or $other -gt 0) {
    exit 1
}
exit 0
