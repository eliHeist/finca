# Builds a release APK signed with the Arupiya key on this machine (the
# same output as .github/workflows/release.yml, for when Actions is not
# available). Asks for the keystore passwords itself; they only live in
# this process's environment while dotnet publish runs.
#
#   .\scripts\publish-local.ps1 -Version 1.14.0 -VersionCode 100 -Beta
#   .\scripts\publish-local.ps1 -Version 1.14.0 -VersionCode 101
#   .\scripts\publish-local.ps1 -Version 1.14.0 -VersionCode 101 -Arm64Only
#
# VersionCode must go up with every release of the same app id (Android
# refuses to install an "update" with a lower one). CI uses 100 + the
# workflow run number, so keep local codes clear of the CI ones.
param(
    [Parameter(Mandatory)] [string] $Version,
    [Parameter(Mandatory)] [int] $VersionCode,
    [switch] $Beta,
    # Production builds every ABI by default; this keeps it to 64-bit ARM
    # (smaller, and needs much less disk space to build).
    [switch] $Arm64Only,
    [string] $Keystore = "$HOME\keys\arupiya.keystore",
    [string] $KeyAlias = "arupiya"
)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent

if ($Version -notmatch '^\d+\.\d+(\.\d+)?$') { throw "Version must look like 1.14.0" }
if (-not (Test-Path $Keystore)) { throw "Keystore not found: $Keystore" }

if ($Beta) {
    $appId = 'com.dakdot.arupiya.beta'; $title = 'Arupiya Beta'
    $apkName = "Arupiya-Beta-$Version.apk"; $rids = '-p:RuntimeIdentifiers=android-arm64'
} else {
    $appId = 'com.dakdot.arupiya'; $title = 'Arupiya'
    $apkName = "Arupiya-$Version.apk"; $rids = $null
}
if ($Arm64Only) { $rids = '-p:RuntimeIdentifiers=android-arm64' }

function ConvertTo-PlainText([Security.SecureString] $secure) {
    $bstr = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($secure)
    try { [Runtime.InteropServices.Marshal]::PtrToStringBSTR($bstr) }
    finally { [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($bstr) }
}

$storePass = Read-Host 'Keystore password' -AsSecureString
$keyPass = Read-Host 'Key password (press Enter if the same)' -AsSecureString

$env:ARUPIYA_STORE_PASS = ConvertTo-PlainText $storePass
$env:ARUPIYA_KEY_PASS = ConvertTo-PlainText $keyPass
if ([string]::IsNullOrEmpty($env:ARUPIYA_KEY_PASS)) { $env:ARUPIYA_KEY_PASS = $env:ARUPIYA_STORE_PASS }

$out = Join-Path $root 'artifacts'
$staging = Join-Path $out 'staging'
if (Test-Path $staging) { Remove-Item $staging -Recurse -Force }

# Beta and production share obj\Release, and the MAUI resizetizer keeps the
# app icon it generated last (so a production build after a beta one would
# ship the BETA icon). Start every publish from clean Release intermediates.
foreach ($dir in 'obj\Release', 'bin\Release') {
    $path = Join-Path $root $dir
    if (Test-Path $path) { Remove-Item $path -Recurse -Force }
}

$publishArgs = @(
    'publish', (Join-Path $root 'FinanceTracker.csproj'),
    '-f', 'net10.0-android', '-c', 'Release',
    '-p:AndroidPackageFormat=apk',
    '-p:AndroidFastDeploymentEnabled=false',
    "-p:ApplicationId=$appId",
    "-p:ApplicationTitle=$title",
    "-p:ApplicationDisplayVersion=$Version",
    "-p:ApplicationVersion=$VersionCode",
    '-p:AndroidKeyStore=true',
    "-p:AndroidSigningKeyStore=$Keystore",
    "-p:AndroidSigningKeyAlias=$KeyAlias",
    '-p:AndroidSigningStorePass=env:ARUPIYA_STORE_PASS',
    '-p:AndroidSigningKeyPass=env:ARUPIYA_KEY_PASS',
    '-o', $staging
)
if ($rids) { $publishArgs += $rids }

$jdk = "$env:LOCALAPPDATA\Android\openjdk"
$sdk = "$env:LOCALAPPDATA\Android\Sdk"
if (Test-Path $jdk) { $publishArgs += "-p:JavaSdkDirectory=$jdk" }
if (Test-Path $sdk) { $publishArgs += "-p:AndroidSdkDirectory=$sdk" }

try {
    & dotnet @publishArgs
    if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed ($LASTEXITCODE)" }
}
finally {
    Remove-Item Env:ARUPIYA_STORE_PASS, Env:ARUPIYA_KEY_PASS -ErrorAction SilentlyContinue
}

$signed = Get-ChildItem $staging -Filter '*-Signed.apk' | Select-Object -First 1
if (-not $signed) { throw "No signed APK in $staging" }

$apk = Join-Path $out $apkName
Move-Item $signed.FullName $apk -Force
Remove-Item $staging -Recurse -Force

Write-Host ""
Write-Host "Signed APK: $apk" -ForegroundColor Green
