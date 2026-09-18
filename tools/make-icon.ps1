# Генерация Assets\DocsTagger.ico (multi-size ICO с PNG-кадрами) из логотипа шаблона.
# Запуск: powershell -ExecutionPolicy Bypass -File tools\make-icon.ps1
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

$root    = Split-Path -Parent $PSScriptRoot
$source   = Join-Path $root 'Assets\Square150x150Logo.scale-200.png'
$target   = Join-Path $root 'Assets\DocsTagger.ico'
$sizes    = @(16, 24, 32, 48, 64, 128, 256)

if (-not (Test-Path $source)) { throw "Не найден исходный логотип: $source" }

$src = [System.Drawing.Image]::FromFile($source)
$frames = @()
foreach ($size in $sizes) {
    $bmp = New-Object System.Drawing.Bitmap($size, $size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $g.SmoothingMode     = [System.Drawing.Drawing2D.SmoothingMode]::HighQuality
    $g.PixelOffsetMode   = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $g.Clear([System.Drawing.Color]::Transparent)
    $g.DrawImage($src, 0, 0, $size, $size)
    $g.Dispose()
    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $frames += ,@{ Size = $size; Data = $ms.ToArray() }
    $bmp.Dispose()
    $ms.Dispose()
}
$src.Dispose()

$fs = [System.IO.File]::Create($target)
$bw = New-Object System.IO.BinaryWriter($fs)
$bw.Write([UInt16]0)                # reserved
$bw.Write([UInt16]1)                # type = icon
$bw.Write([UInt16]$frames.Count)    # count
$offset = 6 + 16 * $frames.Count
foreach ($f in $frames) {
    $dim = if ($f.Size -ge 256) { 0 } else { $f.Size }
    $bw.Write([Byte]$dim)           # width (0 == 256)
    $bw.Write([Byte]$dim)           # height
    $bw.Write([Byte]0)              # colors in palette
    $bw.Write([Byte]0)              # reserved
    $bw.Write([UInt16]1)            # planes
    $bw.Write([UInt16]32)           # bits per pixel
    $bw.Write([UInt32]$f.Data.Length)
    $bw.Write([UInt32]$offset)
    $offset += $f.Data.Length
}
foreach ($f in $frames) { $bw.Write($f.Data) }
$bw.Flush(); $bw.Dispose(); $fs.Dispose()

$check = New-Object System.Drawing.Icon($target)
"OK: $target ($((Get-Item $target).Length) байт, кадров: $($check.GetType().Name))"
$check.Dispose()
