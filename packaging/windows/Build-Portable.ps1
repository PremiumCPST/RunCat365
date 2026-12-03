[CmdletBinding()]
param(
    [Parameter(Mandatory)] [string] $PublishDirectory,
    [Parameter(Mandatory)] [string] $OutputPath
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem

$publish = (Get-Item -LiteralPath $PublishDirectory).FullName.TrimEnd('\', '/')
$output = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputPath)
if ([IO.Path]::GetExtension($output) -ne '.zip' -or
    $output.StartsWith("$publish\", [StringComparison]::OrdinalIgnoreCase) -or
    (Test-Path -LiteralPath $output -PathType Container)) {
    throw 'OutputPath must name a .zip file outside the publish directory.'
}

foreach ($requiredFile in 'RunCat 365.exe', 'hostfxr.dll', 'Microsoft.WindowsAppRuntime.dll') {
    if (-not (Test-Path -LiteralPath (Join-Path $publish $requiredFile) -PathType Leaf)) {
        throw "Missing $requiredFile. Provide the self-contained WinUI publish directory."
    }
}

$license = Join-Path $PSScriptRoot '../../LICENSE'
$files = Get-ChildItem -LiteralPath $publish -Recurse -Force -File | Sort-Object FullName
[void] [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($output))
$temporaryZip = "$output.$([guid]::NewGuid().ToString('N')).tmp"

try {
    $archive = [IO.Compression.ZipFile]::Open($temporaryZip, [IO.Compression.ZipArchiveMode]::Create)
    try {
        foreach ($file in $files) {
            $entryName = $file.FullName.Substring($publish.Length + 1).Replace('\', '/')
            [void] [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, $file.FullName, $entryName)
        }
        if (-not (Test-Path -LiteralPath (Join-Path $publish 'LICENSE') -PathType Leaf)) {
            [void] [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, $license, 'LICENSE')
        }
    }
    finally {
        $archive.Dispose()
    }
    Move-Item -LiteralPath $temporaryZip -Destination $output -Force
}
finally {
    if (Test-Path -LiteralPath $temporaryZip) {
        Remove-Item -LiteralPath $temporaryZip
    }
}

Get-Item -LiteralPath $output
