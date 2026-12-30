param(
    [switch]$KeepCredentials
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$e2eDir = Join-Path $root "TestResults/e2e-local"
$sqlDir = Join-Path $e2eDir "sql"
$hashDir = Join-Path $e2eDir "hashgen"
$credsPath = Join-Path $e2eDir "credentials.json"
$appSettingsPath = Join-Path $root "AgroForm.Web/appsettings.E2E.json"
$server = "(localdb)\MSSQLLocalDB"
$database = "AgroForm_E2E"

New-Item -ItemType Directory -Force -Path $sqlDir, $hashDir | Out-Null

function New-Secret([string]$prefix) {
    return $prefix + [Guid]::NewGuid().ToString("N") + "Aa1!"
}

if ((Test-Path $credsPath) -and $KeepCredentials) {
    $creds = Get-Content $credsPath -Raw | ConvertFrom-Json
} else {
    $creds = [ordered]@{
        Server = $server
        Database = $database
        AppLogin = "agroform_e2e_app"
        AppPassword = (New-Secret "E2eApp!")
        SystemLogin = "agroform_e2e_system"
        SystemPassword = (New-Secret "E2eSys!")
        AdminEmail = "e2e-admin@agroform.local"
        AdminPassword = (New-Secret "E2eUser!")
        SuperAdminEmail = "e2e-superadmin@agroform.local"
        SuperAdminPassword = (New-Secret "E2eRoot!")
        AppRole = "agroform_e2e_app_role"
        SystemRole = "agroform_e2e_system_role"
    }
    $creds | ConvertTo-Json | Set-Content -LiteralPath $credsPath -Encoding utf8
}
if (-not ($creds -is [System.Management.Automation.PSCustomObject])) {
    $creds = [pscustomobject]$creds
}
if ($creds.AppRole -ne "agroform_e2e_app_role") { $creds.AppRole = "agroform_e2e_app_role" }
if ($creds.SystemRole -ne "agroform_e2e_system_role") { $creds.SystemRole = "agroform_e2e_system_role" }

$hashProj = Join-Path $hashDir "hashgen.csproj"
$hashProgram = Join-Path $hashDir "Program.cs"
if (-not (Test-Path $hashProj)) {
    @"
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>net10.0</TargetFramework>
    <ImplicitUsings>enable</ImplicitUsings>
    <Nullable>enable</Nullable>
  </PropertyGroup>
  <ItemGroup>
    <ProjectReference Include="$root\AgroForm.Business\AgroForm.Business.csproj" />
  </ItemGroup>
</Project>
"@ | Set-Content -LiteralPath $hashProj -Encoding utf8
}
if (-not (Test-Path $hashProgram)) {
    @"
using AgroForm.Business.Services;
Console.WriteLine(UsuarioService.HashPassword(args[0]));
"@ | Set-Content -LiteralPath $hashProgram -Encoding utf8
}

function Get-PasswordHash([string]$password) {
    $out = & dotnet run --project $hashProj -- $password 2>&1
    if ($LASTEXITCODE -ne 0) { throw "No se pudo generar el hash de contraseña." }
    $hash = ($out | Where-Object { $_ -match '^AQAAAA' } | Select-Object -Last 1)
    if (-not $hash) { throw "Salida inesperada del generador de hash." }
    return $hash.Trim()
}

$adminHash = Get-PasswordHash $creds.AdminPassword
$superHash = Get-PasswordHash $creds.SuperAdminPassword

function Run-SqlFile([string]$file, [string]$db = "master") {
    & sqlcmd -S $creds.Server -E -b -I -f 65001 -d $db -i $file | Out-Host
    if ($LASTEXITCODE -ne 0) { throw "Falló sqlcmd con $file" }
}

function Replace-Script([string]$name, [hashtable]$replacements) {
    $src = Join-Path $root "Script SQL/$name"
    $text = Get-Content -LiteralPath $src -Raw
    foreach ($key in $replacements.Keys) {
        $text = $text.Replace($key, $replacements[$key])
    }
    $dest = Join-Path $sqlDir $name
    Set-Content -LiteralPath $dest -Value $text -Encoding utf8
    return $dest
}

# base_datos.sql asume que la base ya existe para hacer DROP DATABASE.
$precreate = @"
IF DB_ID(N'$($creds.Database)') IS NULL CREATE DATABASE [$($creds.Database)];
"@
$precreateFile = Join-Path $sqlDir "precreate.sql"
$precreate | Set-Content -LiteralPath $precreateFile -Encoding utf8
Run-SqlFile $precreateFile

$base = Replace-Script "base_datos.sql" @{ "AgroForm" = $creds.Database }
Run-SqlFile $base

# Eliminar solo los logins dedicados de E2E (nunca los agroform_app/system generales).
$dropLogins = @"
IF EXISTS (SELECT 1 FROM sys.server_principals WHERE name = N'$($creds.AppLogin)') DROP LOGIN [$($creds.AppLogin)];
IF EXISTS (SELECT 1 FROM sys.server_principals WHERE name = N'$($creds.SystemLogin)') DROP LOGIN [$($creds.SystemLogin)];
"@
$dropFile = Join-Path $sqlDir "drop-logins.sql"
$dropLogins | Set-Content -LiteralPath $dropFile -Encoding utf8
Run-SqlFile $dropFile
$m1 = Replace-Script "migracion_2026_12.sql" @{ "AgroForm" = $creds.Database }
Run-SqlFile $m1
$m2 = Replace-Script "migracion_2027_04.sql" @{ "AgroForm" = $creds.Database }
Run-SqlFile $m2
$fk = Replace-Script "fks_compuestas.sql" @{ "AgroForm" = $creds.Database }
Run-SqlFile $fk
$ix = Replace-Script "IX_indices.sql" @{ "AgroForm" = $creds.Database }
Run-SqlFile $ix
$insert = Replace-Script "insert.sql" @{ "AgroForm" = $creds.Database }
Run-SqlFile $insert
$sp = Replace-Script "sp_labores.sql" @{ "AgroForm" = $creds.Database }
Run-SqlFile $sp $creds.Database

$seedSql = @"
SET NOCOUNT ON;
SET XACT_ABORT ON;

SET IDENTITY_INSERT Licencias ON;
INSERT INTO Licencias (Id, RazonSocial, NombreContacto, TipoLicencia, EsPrueba, EsPlanGratuito, IdPlan, Activo, RegistrationDate, RegistrationUser)
VALUES (1, N'Licencia E2E', N'Contacto E2E', 0, 0, 1, (SELECT Id FROM PlanesLicencia WHERE Codigo = N'Gratuito'), 1, GETDATE(), N'e2e');
SET IDENTITY_INSERT Licencias OFF;

SET IDENTITY_INSERT Campanias ON;
INSERT INTO Campanias (Id, IdLicencia, EstadosCampania, Nombre, FechaInicio, RegistrationDate, RegistrationUser)
VALUES (1, 1, 1, N'Campaña E2E', DATEADD(day, -10, GETDATE()), GETDATE(), N'e2e');
SET IDENTITY_INSERT Campanias OFF;

SET IDENTITY_INSERT Campos ON;
INSERT INTO Campos (Id, IdLicencia, Nombre, Latitud, Longitud, RegistrationDate, RegistrationUser)
VALUES (1, 1, N'Campo E2E', -34.6, -58.4, GETDATE(), N'e2e');
SET IDENTITY_INSERT Campos OFF;

INSERT INTO Usuarios (IdLicencia, Nombre, Email, Rol, Activo, PasswordHash, PasswordSalt, EmailConfirmed, SuperAdmin, IdMonedaReferencia, RegistrationDate, RegistrationUser)
VALUES
 (1, N'Admin E2E', N'$($creds.AdminEmail)', 0, 1, N'$adminHash', 0x, 1, 0, 2, GETDATE(), N'e2e'),
 (NULL, N'SuperAdmin E2E', N'$($creds.SuperAdminEmail)', 2, 1, N'$superHash', 0x, 1, 1, 2, GETDATE(), N'e2e');
"@
$seedFile = Join-Path $sqlDir "seed-e2e.sql"
Set-Content -LiteralPath $seedFile -Value $seedSql -Encoding utf8
Run-SqlFile $seedFile $creds.Database

$rls = Replace-Script "rls_multitenancy.sql" @{
    "AgroForm" = $creds.Database
    "agroform_app" = $creds.AppLogin
    "agroform_system" = $creds.SystemLogin
    "CAMBIAR_ESTA_CLAVE_ANTES_DE_EJECUTAR" = $creds.AppPassword
    "CAMBIAR_ESTA_CLAVE_SYSTEM_ANTES_DE_EJECUTAR" = $creds.SystemPassword
}
Run-SqlFile $rls

$keysPath = Join-Path $root "TestResults/e2e-keys"
New-Item -ItemType Directory -Force -Path $keysPath | Out-Null
$settings = [ordered]@{
    ConnectionStrings = [ordered]@{
        SQL = "Server=$($creds.Server);Database=$($creds.Database);User Id=$($creds.AppLogin);Password=$($creds.AppPassword);TrustServerCertificate=True;Encrypt=False"
        SQLSystem = "Server=$($creds.Server);Database=$($creds.Database);User Id=$($creds.SystemLogin);Password=$($creds.SystemPassword);TrustServerCertificate=True;Encrypt=False"
    }
    DataProtection = [ordered]@{ KeysPath = $keysPath }
    Tenancy = [ordered]@{
        AppRole = $creds.AppRole
        SystemRole = $creds.SystemRole
        SkipSqlGuard = $false
    }
    App = [ordered]@{ PublicBaseUrl = "https://localhost:7001" }
    Email = [ordered]@{ OmitirEnvios = $true; FromName = "RindeCampo" }
    AllowedHosts = "localhost;127.0.0.1"
    Logging = [ordered]@{
        LogLevel = [ordered]@{ Default = "Warning"; "Microsoft.AspNetCore" = "Warning" }
    }
}
$settings | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $appSettingsPath -Encoding utf8

Write-Host "E2E DB lista: $($creds.Database) en $($creds.Server)"
Write-Host "appsettings.E2E.json actualizado (ignorado por git)."
Write-Host "Credenciales locales en $credsPath (ignorado por git)."
