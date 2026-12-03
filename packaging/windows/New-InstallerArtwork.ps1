[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [string] $OutputDirectory
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

$repository = Join-Path $PSScriptRoot '../..'
$output = [System.IO.Directory]::CreateDirectory($OutputDirectory).FullName
$icon = [System.Drawing.Image]::FromFile((Join-Path $repository 'docs/images/app_icon.png'))
$panelColor = [System.Drawing.ColorTranslator]::FromHtml('#EDF2FA')
$haloColor = [System.Drawing.ColorTranslator]::FromHtml('#DAE4F5')
$panelBrush = [System.Drawing.SolidBrush]::new($panelColor)
$haloBrush = [System.Drawing.SolidBrush]::new($haloColor)

function Write-InstallerBitmap {
    param(
        [string] $FileName,
        [int] $Height,
        [scriptblock] $Paint
    )

    $bitmap = [System.Drawing.Bitmap]::new(493, $Height, [System.Drawing.Imaging.PixelFormat]::Format24bppRgb)
    try {
        $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
        try {
            $graphics.Clear([System.Drawing.Color]::White)
            $graphics.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
            $graphics.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
            & $Paint $graphics
        }
        finally {
            $graphics.Dispose()
        }

        $bitmap.Save((Join-Path $output $FileName), [System.Drawing.Imaging.ImageFormat]::Bmp)
    }
    finally {
        $bitmap.Dispose()
    }
}

try {
    # WiX uses a 493 x 312 bitmap for Welcome and Finish. Content starts at x=180.
    Write-InstallerBitmap -FileName 'Dialog.bmp' -Height 312 -Paint {
        param($graphics)

        $graphics.FillRectangle($panelBrush, 0, 0, 164, 312)
        $graphics.FillEllipse($haloBrush, 24, 98, 116, 116)
        $graphics.DrawImage($icon, 44, 118, 76, 76)
    }

    # Keep the stock heading and description area clear on every banner dialog.
    Write-InstallerBitmap -FileName 'Banner.bmp' -Height 58 -Paint {
        param($graphics)

        $graphics.FillRectangle($panelBrush, 0, 0, 493, 58)
        $graphics.DrawImage($icon, 451, 12, 34, 34)
    }
}
finally {
    $icon.Dispose()
    $panelBrush.Dispose()
    $haloBrush.Dispose()
}

$license = Get-Content -LiteralPath (Join-Path $repository 'LICENSE') -Raw -Encoding UTF8
$license = $license.Replace('\', '\\').Replace('{', '\{').Replace('}', '\}')
$license = [regex]::Replace($license, '[^\x00-\x7F]', {
    param($character)

    $code = [int][char]$character.Value
    if ($code -gt 32767) {
        $code -= 65536
    }
    '\u{0}?' -f $code
})
$license = $license -replace '\r\n|\r|\n', ('\par' + [Environment]::NewLine)
$rtf = '{\rtf1\ansi\uc1\deff0{\fonttbl{\f0 Segoe UI;}}\f0\fs18 ' + $license + '}'
[System.IO.File]::WriteAllText((Join-Path $output 'License.rtf'), $rtf, [System.Text.Encoding]::ASCII)
