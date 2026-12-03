#Requires -Version 7.0

[CmdletBinding()]
param([Parameter(Mandatory)] [string] $PublishDirectory)

$ErrorActionPreference = 'Stop'
$publish = (Get-Item -LiteralPath $PublishDirectory).FullName
$assets = Get-Content -Raw -LiteralPath (Join-Path $PSScriptRoot '../../RunCat365/obj/project.assets.json') | ConvertFrom-Json -AsHashtable
$deps = Get-Content -Raw -LiteralPath (Join-Path $publish 'RunCat 365.deps.json') | ConvertFrom-Json -AsHashtable

$packages = @(
    foreach ($library in $deps.libraries.GetEnumerator()) {
        if ($library.Value.type -in 'package', 'runtimepack') {
            $library.Key -replace '^runtimepack\.'
        }
    }
    # Base provides native redistribution files and notices outside the managed dependency manifest.
    $assets.libraries.Keys -like 'Microsoft.WindowsAppSDK.Base/*'
)

Copy-Item -LiteralPath (Join-Path $PSScriptRoot '../../LICENSE') -Destination $publish
foreach ($package in $packages | Sort-Object -Unique) {
    $packageName = $package.Split('/')[0]
    $packagePath = $assets.packageFolders.Keys |
        ForEach-Object { Join-Path $_ $package.ToLowerInvariant() } |
        Where-Object { Test-Path -LiteralPath $_ -PathType Container } |
        Select-Object -First 1
    if (-not $packagePath) {
        throw "Cannot find restored package $package. Run dotnet publish before staging licenses."
    }

    $destination = Join-Path $publish "licenses/$packageName"
    [void] [IO.Directory]::CreateDirectory($destination)
    $terms = Get-ChildItem -LiteralPath $packagePath -File | Where-Object Name -Match '^(license|notice|third-party-notices)(\.|$)'
    foreach ($file in $terms) {
        Copy-Item -LiteralPath $file.FullName -Destination $destination
    }

    if (-not ($terms.Name -match '^license(\.|$)')) {
        $nuspec = Join-Path $packagePath "$($packageName.ToLowerInvariant()).nuspec"
        [xml] $metadata = Get-Content -Raw -LiteralPath $nuspec
        $licenseUrl = $metadata.package.metadata.licenseUrl
        if (-not $licenseUrl) {
            throw "Cannot find redistribution license information for $package."
        }
        Set-Content -LiteralPath (Join-Path $destination 'LICENSE-URL.txt') -Value "$package`n$licenseUrl"
    }
}
