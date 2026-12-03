# Windows x64 distributions

Extract the portable ZIP and run `RunCat 365.exe` from the extracted folder. Keep the files together. The MSI installs RunCat 365 for the current Windows user and adds a Start menu shortcut. Both formats include the .NET and Windows App SDK runtimes and their terms under `licenses/`. The app stores preferences in the Windows user profile.

## Build the packages

From the repository root on Windows, use PowerShell 7 and the .NET SDK. Use a fresh publish directory for each release. The MSI build restores WiX from NuGet.

```powershell
$releaseDirectory = Join-Path (Get-Location).Path '../RunCat365-release'
$publish = Join-Path $releaseDirectory 'publish'
$project = './RunCat365/RunCat365.csproj'
$repo = (Get-Location).Path
dotnet clean $project -c Release -p:Platform=x64 -r win-x64
if ($LASTEXITCODE -ne 0) { throw 'RunCat clean failed.' }
dotnet publish $project -c Release -p:Platform=x64 --self-contained true -p:DebugType=None -p:DebugSymbols=false "-p:PathMap=$repo=/_/" -o $publish
if ($LASTEXITCODE -ne 0) { throw 'RunCat publish failed.' }

./packaging/windows/Add-DistributionLicenses.ps1 -PublishDirectory $publish
./packaging/windows/Build-Portable.ps1 -PublishDirectory $publish -OutputPath (Join-Path $releaseDirectory 'RunCat365-Portable-win-x64.zip')
./packaging/windows/Build-Msi.ps1 -PublishDirectory $publish -OutputPath (Join-Path $releaseDirectory 'RunCat365-Setup-win-x64.msi')
```
