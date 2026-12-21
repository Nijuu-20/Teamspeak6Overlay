[CmdletBinding()]
param([switch]$Live, [switch]$Windows, [switch]$Install, [switch]$FetchSdk)

$ErrorActionPreference = 'Stop'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_NOLOGO = '1'
$localSdk = Join-Path $env:LOCALAPPDATA 'Teamspeak6Overlay.Build\dotnet\dotnet.exe'
if ($FetchSdk -and !(Test-Path -LiteralPath $localSdk)) {
    $folder = Split-Path -Parent $localSdk
    New-Item -ItemType Directory -Path $folder -Force | Out-Null
    $archivePath = Join-Path ([IO.Path]::GetTempPath()) ("teamspeak6overlay-" + [guid]::NewGuid() + ".zip")
    try {
        $sdkUrl = 'https://builds.dotnet.microsoft.com/dotnet/Sdk/10.0.405/dotnet-sdk-10.0.405-win-x64.zip'
        $digest = '0f6f74b00a3a610520f722ae54ef00fdd5039df797eae23f42ed705a0d7d156759ca4aedbf888f5039d60d75e9a547e330e03e3f73a567a06c519fb09237c282'
        & curl.exe -fsSL --retry 2 --connect-timeout 15 --max-time 900 -o $archivePath $sdkUrl
        if ($LASTEXITCODE -ne 0 -or (Get-FileHash -LiteralPath $archivePath -Algorithm SHA512).Hash -ne $digest) {
            throw 'The SDK download failed verification.'
        }
        & tar.exe -xf $archivePath -C $folder
        if ($LASTEXITCODE -ne 0) { throw 'Could not extract the SDK.' }
    } finally {
        if (Test-Path -LiteralPath $archivePath) { Remove-Item -LiteralPath $archivePath }
    }
}
$dotnet = if (Test-Path -LiteralPath $localSdk) { $localSdk } else { 'dotnet.exe' }
function Invoke-HudDotNet {
    & $dotnet @args
    if ($LASTEXITCODE -ne 0) { throw "dotnet exited $LASTEXITCODE" }
}
Push-Location -LiteralPath $PSScriptRoot
try {
    if (!(& $dotnet --list-sdks | Where-Object { $_ -match '^10\.' })) {
        throw 'A .NET 10 SDK is required. Run build.ps1 -FetchSdk to get a local copy.'
    }
    Invoke-HudDotNet build Teamspeak6Overlay.slnx -c Release --nologo
    $testOptions = @('--ui')
    if ($Live) { $testOptions += '--live' }
    if ($Windows) { $testOptions += '--windows' }
    Invoke-HudDotNet run --project tests --no-build -c Release -- @testOptions

    $dist = Join-Path $PSScriptRoot 'dist'
    $app = Join-Path $PSScriptRoot 'artifacts\publish-v2'
    New-Item -ItemType Directory -Path $app -Force | Out-Null
    foreach ($project in 'src\Hud\Teamspeak6Overlay.csproj', 'src\Watcher\Teamspeak6Overlay.Watcher.csproj') {
        Invoke-HudDotNet publish $project -c Release --no-build --no-restore '-p:CopyOutputSymbolsToPublishDirectory=false' -o $app
    }
    Invoke-HudDotNet publish src\Setup\Setup.csproj -c Release -o $dist
    $setupDll = Join-Path $PSScriptRoot 'src\Setup\bin\Release\net10.0-windows\win-x64\Teamspeak6Overlay-Setup.dll'
    Invoke-HudDotNet run --project tests --no-build -c Release -- --installer-ui $setupDll
    $setup = Join-Path $dist 'Teamspeak6Overlay-Setup.exe'
    $paths = [ordered]@{
        'Teamspeak6Overlay-Setup.exe' = $setup
        'README.md' = 'README.md'
        'README.en.md' = 'README.en.md'
        'docs/modes.png' = 'artifacts/modes.png'
        'docs/everyone.png' = 'artifacts/everyone.png'
        'docs/steam.png' = 'artifacts/steam.png'
        'docs/rtss.png' = 'artifacts/advanced.png'
        'docs/fullscreen-everyone.png' = 'docs/fullscreen-everyone.png'
        'docs/fullscreen-speakers.png' = 'docs/fullscreen-speakers.png'
        'docs/overlay-en.png' = 'artifacts/en-US-HudNav.png'
        'docs/advanced-en.png' = 'artifacts/en-US-AdvancedNav.png'
    }
    $zip = Join-Path $dist 'Teamspeak6Overlay-2.0.0-win-x64.zip'
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $stream = [IO.File]::Open($zip, [IO.FileMode]::Create)
    try {
        $archive = [IO.Compression.ZipArchive]::new($stream, [IO.Compression.ZipArchiveMode]::Create)
        try {
            foreach ($name in $paths.Keys) {
                $path = (Resolve-Path -LiteralPath $paths[$name]).Path
                [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, $path, $name) | Out-Null
            }
        } finally { $archive.Dispose() }
    } finally { $stream.Dispose() }
    Write-Output "Package: $zip"
    $hashes = foreach ($path in $setup, $zip) {
        $digest = (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant()
        "$digest  $([IO.Path]::GetFileName($path))"
    }
    [IO.File]::WriteAllLines((Join-Path $dist 'SHA256SUMS.txt'), [string[]]$hashes, [Text.Encoding]::ASCII)
    if ($Install) {
        foreach ($operation in '--install', '--verify') {
            $installer = Start-Process -FilePath $setup -ArgumentList $operation -WindowStyle Hidden -PassThru
            if (!$installer.WaitForExit(20000) -or $installer.ExitCode -ne 0) {
                throw "Teamspeak6Overlay Setup $operation failed with exit code $($installer.ExitCode)"
            }
        }
        Write-Output 'Installed and verified Teamspeak6Overlay.'
    }
} finally { Pop-Location }
