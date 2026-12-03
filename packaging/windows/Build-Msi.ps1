[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [string] $PublishDirectory,

    [Parameter(Mandatory)]
    [string] $OutputPath,

    [string] $Version
)

$ErrorActionPreference = 'Stop'
$repository = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
$publishDirectory = (Resolve-Path -LiteralPath $PublishDirectory).ProviderPath
$packagePath = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputPath)

$exe = Join-Path $publishDirectory 'RunCat 365.exe'
foreach ($file in @($exe, (Join-Path $publishDirectory 'coreclr.dll'), (Join-Path $publishDirectory 'Microsoft.WinUI.dll'))) {
    if (-not (Test-Path -LiteralPath $file -PathType Leaf)) {
        throw "Missing published WinUI file: $file"
    }
}
if ([IO.Path]::GetExtension($packagePath) -ne '.msi' -or
    $packagePath.StartsWith($publishDirectory.TrimEnd('\') + '\', [StringComparison]::OrdinalIgnoreCase)) {
    throw 'OutputPath must be an .msi path outside the publish directory.'
}
if (-not $Version) {
    $fileVersion = (Get-Item -LiteralPath $exe).VersionInfo
    $Version = '{0}.{1}.{2}' -f $fileVersion.FileMajorPart, $fileVersion.FileMinorPart, $fileVersion.FileBuildPart
}
if ($Version -notmatch '^\d{1,3}\.\d{1,3}\.\d{1,5}$') {
    throw 'Version must be an MSI product version, for example 3.6.0.'
}

$wixVersion = '5.0.2'
$buildDirectory = New-Item -ItemType Directory -Path (Join-Path ([IO.Path]::GetTempPath()) ('runcat-msi-' + [guid]::NewGuid().ToString('N')))
try {
    New-Item -ItemType Directory -Path (Split-Path $packagePath -Parent) -Force | Out-Null
    $artwork = Join-Path $buildDirectory.FullName 'artwork'
    & (Join-Path $PSScriptRoot 'New-InstallerArtwork.ps1') -OutputDirectory $artwork

    $toolDirectory = Join-Path $buildDirectory.FullName 'tools'
    & dotnet tool install wix --tool-path $toolDirectory --version $wixVersion
    if ($LASTEXITCODE -ne 0) { throw 'Could not install the WiX CLI.' }
    $wix = Join-Path $toolDirectory 'wix.exe'

    Push-Location -LiteralPath $buildDirectory.FullName
    try {
        $extension = "WixToolset.UI.wixext/$wixVersion"
        & $wix extension add $extension
        if ($LASTEXITCODE -ne 0) { throw 'Could not install the WiX UI extension.' }

        & $wix build (Join-Path $PSScriptRoot 'Product.wxs') `
            -arch x64 -culture fr-FR -loc (Join-Path $PSScriptRoot 'Installer.fr-FR.wxl') `
            -ext $extension -bindpath "Payload=$publishDirectory" `
            -define "Version=$Version" -define "ArtworkDirectory=$artwork" `
            -define "AppIcon=$(Join-Path $repository 'RunCat365\resources\app_icon.ico')" `
            -define "DistributionLicense=$(Join-Path $repository 'LICENSE')" `
            -pdbtype none -out $packagePath
        if ($LASTEXITCODE -ne 0) { throw 'Could not build the MSI.' }
    }
    finally {
        Pop-Location
    }
}
finally {
    $resolvedDirectory = (Resolve-Path -LiteralPath $buildDirectory.FullName).ProviderPath
    if ($resolvedDirectory -eq $buildDirectory.FullName) {
        Remove-Item -LiteralPath $resolvedDirectory -Recurse -Force
    }
}

Get-Item -LiteralPath $packagePath
