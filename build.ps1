$ErrorActionPreference = 'Stop'

$root = $PSScriptRoot
$src  = Join-Path $root 'src'
$dist = Join-Path $root 'dist'
New-Item -ItemType Directory -Force -Path $dist | Out-Null

$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path $csc)) { throw 'csc.exe not found' }

# Resolve WPF / C# references from the GAC.
$refNames = @('PresentationFramework','PresentationCore','WindowsBase','System.Xaml','UIAutomationClient','UIAutomationTypes','ReachFramework','System.Printing')
$cscArgs = @()
foreach ($r in $refNames) {
    $asm = [System.Reflection.Assembly]::LoadWithPartialName($r)
    if ($null -eq $asm) { throw "assembly not found: $r" }
    $cscArgs += "/r:`"$($asm.Location)`""
        # Open XML bits are referenced by explicit path to avoid duplicate assembly identity.
        foreach ($extra in @('System.Xml.Linq.dll','System.IO.Compression.dll','System.Runtime.dll','System.Runtime.WindowsRuntime.dll','Microsoft.CSharp.dll')) {
            $p = Join-Path $env:SystemRoot ("Microsoft.NET\\Framework64\\v4.0.30319\\" + $extra)
            if (Test-Path $p) { $cscArgs += "/r:`"$p`"" }
        }
    $wfip = Join-Path $env:SystemRoot "Microsoft.NET\\Framework64\\v4.0.30319\\WPF\\WindowsFormsIntegration.dll"
    if (Test-Path $wfip) { $cscArgs += "/r:`"$wfip`"" }
    Write-Host "ref $r -> $($asm.Location)"
}

# The app icon lives at dist\app.ico (bright gradient tile, 256px). Keep it if present.
$icoPath = Join-Path $dist 'app.ico'
if (-not (Test-Path $icoPath)) {
    Add-Type -AssemblyName System.Drawing
    $bmp = New-Object System.Drawing.Bitmap 48,48
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.Clear([System.Drawing.Color]::Transparent)
    $bg = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255,91,140,255))
    $g.FillEllipse($bg, 1, 1, 45, 45)
    $fg = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255,255,255,255))
    $pts = [System.Drawing.Point[]]@(
        (New-Object System.Drawing.Point 19,13),
        (New-Object System.Drawing.Point 19,35),
        (New-Object System.Drawing.Point 36,24)
    )
    $g.FillPolygon($fg, $pts)
    $g.Dispose(); $bg.Dispose(); $fg.Dispose()
    $hIcon = $bmp.GetHicon()
    $icon = [System.Drawing.Icon]::FromHandle($hIcon)
    $stream = [System.IO.File]::Create($icoPath)
    $icon.Save($stream)
    $stream.Close()
    $icon.Dispose()
    $bmp.Dispose()
}
Write-Host "icon -> $icoPath"

# Version comes from the About dialog: sync assembly metadata and the usage doc header.
$about = Get-Content (Join-Path $root 'src\AboutDialog.cs') -Raw -Encoding UTF8
$vm = [regex]::Match($about, 'version\.Text\s*=\s*"[^0-9"]*([0-9]+\.[0-9]+\.[0-9]+)')
if ($vm.Success) {
    $version = $vm.Groups[1].Value
    $ver4 = $version + '.0'
    $viText = @"
using System.Reflection;
[assembly: AssemblyTitle("\u5FEB\u89C8")]
[assembly: AssemblyProduct("\u5FEB\u89C8")]
[assembly: AssemblyCompany("\u6781\u5149")]
[assembly: AssemblyDescription("QuickLook")]
[assembly: AssemblyVersion("$ver4")]
[assembly: AssemblyFileVersion("$ver4")]
[assembly: AssemblyInformationalVersion("$version")]
"@
    [System.IO.File]::WriteAllText((Join-Path $src 'VersionInfo.g.cs'), $viText, (New-Object System.Text.UTF8Encoding($false)))
    $html = Join-Path $dist '使用说明.html'
    if (Test-Path $html) {
        $h = [System.IO.File]::ReadAllText($html, [System.Text.Encoding]::UTF8)
        $h2 = [regex]::Replace($h, '(<div class="sub">\u7248\u672C) [0-9.]+', ('$1 ' + $version))
        if ($h2 -ne $h) { [System.IO.File]::WriteAllText($html, $h2, (New-Object System.Text.UTF8Encoding($false))) }
    }
    $readme = Join-Path $root 'README.md'
    if (Test-Path $readme) {
        $rd = [System.IO.File]::ReadAllText($readme, [System.Text.Encoding]::UTF8)
        $rd2 = [regex]::Replace($rd, '版本 [0-9]+\.[0-9]+\.[0-9]+', ('版本 ' + $version))
        [System.IO.File]::WriteAllText($readme, $rd2, (New-Object System.Text.UTF8Encoding($false)))
        Copy-Item $readme (Join-Path $dist 'README.md') -Force
    }
    $changelog = Join-Path $root 'CHANGELOG.md'
    if (Test-Path $changelog) { Copy-Item $changelog (Join-Path $dist 'CHANGELOG.md') -Force }
    Write-Host "version -> $version"
}

$exe = Join-Path $dist 'QuickLook.exe'
$manifest = Join-Path $src 'app.manifest'
$files = (Get-ChildItem $src -Filter *.cs | ForEach-Object { "`"$($_.FullName)`"" })
$all = @('/nologo','/codepage:65001','/target:winexe','/optimize+','/platform:anycpu',"/win32icon:`"$icoPath`"","/win32manifest:`"$manifest`"","/out:`"$exe`"") + $cscArgs + $files

Write-Host "compiling..."
& $csc $all
if ($LASTEXITCODE -ne 0) { throw "csc failed with exit code $LASTEXITCODE" }

# Sign with the local "极光" code-signing certificate when it exists.
$cert = Get-ChildItem Cert:\CurrentUser\My -ErrorAction SilentlyContinue |
    Where-Object { $_.Subject -eq 'CN=极光' -and $_.HasPrivateKey } |
    Select-Object -First 1
if ($cert) {
    $sig = Set-AuthenticodeSignature -FilePath $exe -Certificate $cert -HashAlgorithm SHA256
    Write-Host "signed: $($sig.Status) ($($cert.Subject))"
} else {
    Write-Host "WARN: no signing certificate found, exe stays unsigned"
}

Write-Host "OK -> $exe"
Get-Item $exe | Select-Object FullName, Length
