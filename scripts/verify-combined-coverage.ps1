param(
    [string]$UnitCoverageDir = "TestResults/unit-coverage",
    [string]$IntegrationCoverageDir = "TestResults/integration-coverage",
    [double]$MinTotalLines = 95.0,
    [double]$MinTotalBranches = 85.0,
    [double]$MinProductionLines = 99.5,
    [double]$MinProductionBranches = 93.5
)

$ErrorActionPreference = "Stop"

function Get-LatestCoverageXml {
    param([string]$Directory, [string]$Label)
    if (-not (Test-Path -LiteralPath $Directory)) {
        throw "No existe el directorio de cobertura de $Label`: $Directory"
    }
    $xmlPath = Get-ChildItem -LiteralPath $Directory -Recurse -Filter "coverage.cobertura.xml" |
        Sort-Object LastWriteTime -Descending |
        Select-Object -First 1
    if (-not $xmlPath) {
        throw "No se encontro coverage.cobertura.xml en $Directory ($Label)"
    }
    return $xmlPath.FullName
}

function Read-CoverageMap {
    param([string]$XmlPath)
    $document = [xml](Get-Content -LiteralPath $XmlPath -Raw)
    $map = @{}
    foreach ($package in $document.coverage.packages.package) {
        foreach ($class in $package.classes.class) {
            $file = ([string]$class.filename) -replace '\\', '/'
            foreach ($line in $class.lines.line) {
                $key = "$file|$($line.number)"
                if ($map.ContainsKey($key)) { continue }
                $branchCovered = 0
                $branchValid = 0
                if ($line.branch -eq 'True' -and $line.'condition-coverage' -match '\((\d+)/(\d+)\)') {
                    $branchCovered = [int]$Matches[1]
                    $branchValid = [int]$Matches[2]
                }
                $map[$key] = [pscustomobject]@{
                    File = $file
                    Hits = [int]$line.hits
                    BranchCovered = $branchCovered
                    BranchValid = $branchValid
                }
            }
        }
    }
    return $map
}

function Test-ProductionFile {
    param([string]$File)
    if ($File -match '^AgroForm\.Web/(Views|Models)/') { return $false }
    if ($File -eq 'AgroForm.Web/Program.cs') { return $false }
    if ($File -like 'AgroForm.Business/Contracts/*') { return $false }
    return $true
}

function Measure-Coverage {
    param([hashtable]$UnitMap, [hashtable]$IntegrationMap, [bool]$ProductionOnly)
    $lineCovered = 0
    $lineTotal = 0
    $branchCovered = 0
    $branchTotal = 0
    $allKeys = [System.Collections.Generic.HashSet[string]]::new()
    foreach ($key in $UnitMap.Keys) { [void]$allKeys.Add($key) }
    foreach ($key in $IntegrationMap.Keys) { [void]$allKeys.Add($key) }

    foreach ($key in $allKeys) {
        $unit = if ($UnitMap.ContainsKey($key)) { $UnitMap[$key] } else { $null }
        $integration = if ($IntegrationMap.ContainsKey($key)) { $IntegrationMap[$key] } else { $null }
        $file = if ($unit) { $unit.File } else { $integration.File }
        if ($ProductionOnly -and -not (Test-ProductionFile $file)) { continue }

        $lineTotal++
        if (($unit -and $unit.Hits -gt 0) -or ($integration -and $integration.Hits -gt 0)) {
            $lineCovered++
        }

        $branchValid = 0
        if ($unit -and $unit.BranchValid -gt $branchValid) { $branchValid = $unit.BranchValid }
        if ($integration -and $integration.BranchValid -gt $branchValid) { $branchValid = $integration.BranchValid }
        $branchTotal += $branchValid

        $covered = 0
        if ($unit -and $unit.BranchCovered -gt $covered) { $covered = $unit.BranchCovered }
        if ($integration -and $integration.BranchCovered -gt $covered) { $covered = $integration.BranchCovered }
        $branchCovered += $covered
    }
    $lineRate = if ($lineTotal -gt 0) { [math]::Round(($lineCovered / $lineTotal) * 100, 2) } else { 0 }
    $branchRate = if ($branchTotal -gt 0) { [math]::Round(($branchCovered / $branchTotal) * 100, 2) } else { 0 }
    return [pscustomobject]@{
        LinesCovered = $lineCovered
        LinesTotal = $lineTotal
        LineRate = $lineRate
        BranchesCovered = $branchCovered
        BranchesTotal = $branchTotal
        BranchRate = $branchRate
    }
}

$unitXml = Get-LatestCoverageXml -Directory $UnitCoverageDir -Label "unitarios"
$integrationXml = Get-LatestCoverageXml -Directory $IntegrationCoverageDir -Label "integracion"
$unitMap = Read-CoverageMap -XmlPath $unitXml
$integrationMap = Read-CoverageMap -XmlPath $integrationXml

$total = Measure-Coverage -UnitMap $unitMap -IntegrationMap $integrationMap -ProductionOnly $false
$production = Measure-Coverage -UnitMap $unitMap -IntegrationMap $integrationMap -ProductionOnly $true

Write-Host "Cobertura combinada unitaria + integracion"
Write-Host "  Unitarios:    $unitXml"
Write-Host "  Integracion:  $integrationXml"
Write-Host ("  Todos:        {0:N2}% lineas ({1}/{2}), {3:N2}% ramas ({4}/{5})" -f `
    $total.LineRate, $total.LinesCovered, $total.LinesTotal, $total.BranchRate, $total.BranchesCovered, $total.BranchesTotal)
Write-Host ("  Produccion:   {0:N2}% lineas ({1}/{2}), {3:N2}% ramas ({4}/{5})" -f `
    $production.LineRate, $production.LinesCovered, $production.LinesTotal, $production.BranchRate, $production.BranchesCovered, $production.BranchesTotal)

$failures = @()
if ($total.LineRate -lt $MinTotalLines) { $failures += "lineas totales $($total.LineRate)% < $MinTotalLines%" }
if ($total.BranchRate -lt $MinTotalBranches) { $failures += "ramas totales $($total.BranchRate)% < $MinTotalBranches%" }
if ($production.LineRate -lt $MinProductionLines) { $failures += "lineas produccion $($production.LineRate)% < $MinProductionLines%" }
if ($production.BranchRate -lt $MinProductionBranches) { $failures += "ramas produccion $($production.BranchRate)% < $MinProductionBranches%" }

if ($failures.Count -gt 0) {
    $failures | ForEach-Object { Write-Host "ERROR: $_" -ForegroundColor Red }
    exit 1
}

Write-Host "OK: cobertura combinada dentro de umbrales." -ForegroundColor Green
exit 0
