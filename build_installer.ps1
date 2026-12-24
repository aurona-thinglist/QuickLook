$ErrorActionPreference = 'Stop'

$root = $PSScriptRoot
$src  = Join-Path $root 'installer'
$dist = Join-Path $root 'dist'
$obj  = Join-Path $src 'obj'
New-Item -ItemType Directory -Force -Path $obj | Out-Null

if (-not (Test-Path (Join-Path $dist 'QuickLook.exe'))) {
    throw 'dist\QuickLook.exe not found, run build.ps1 first.'
}

# Read the app version from the About dialog so installer and app always agree.
$about = Get-Content (Join-Path $root 'src\AboutDialog.cs') -Raw -Encoding UTF8
$m = [regex]::Match($about, 'version\.Text\s*=\s*"[^0-9"]*([0-9]+\.[0-9]+\.[0-9]+)')
if (-not $m.Success) { throw 'version not found in AboutDialog.cs' }
$version = $m.Groups[1].Value

$gen = Join-Path $src 'SetupInfo.g.cs'
$ver4 = $version + '.0'
$genText = @"
using System.Reflection;
[assembly: AssemblyTitle("\u5FEB\u89C8 \u5B89\u88C5\u7A0B\u5E8F")]
[assembly: AssemblyProduct("\u5FEB\u89C8")]
[assembly: AssemblyDescription("\u5FEB\u89C8 \u5B89\u88C5\u7A0B\u5E8F")]
[assembly: AssemblyCompany("\u6781\u5149")]
[assembly: AssemblyVersion("$ver4")]
[assembly: AssemblyFileVersion("$ver4")]
[assembly: AssemblyInformationalVersion("$version")]
namespace QuickLookSetup
{
    internal static class SetupInfo
    {
        public const string Version = "$version";
        public const string DisplayName = "\u5FEB\u89C8";
        public const string Publisher = "\u6781\u5149";
    }
}
"@
[System.IO.File]::WriteAllText($gen, $genText, (New-Object System.Text.UTF8Encoding($false)))

# Pack the whole dist folder (except logs / temp files) as the payload resource.
$zipPath = Join-Path $obj 'payload.zip'
Remove-Item $zipPath -Force -ErrorAction SilentlyContinue
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem
$zip = [System.IO.Compression.ZipFile]::Open($zipPath, 'Create')
try {
    foreach ($f in Get-ChildItem $dist -Recurse -File) {
        if ($f.Name -ieq 'quicklook.log') { continue }
        if ($f.Name -imatch '\.tmp.*\.exe$') { continue }
        if ($f.Name -imatch '^_[^\\]*\.png$') { continue }
        $rel = $f.FullName.Substring($dist.Length + 1).Replace('\', '/')
        [void][System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, $f.FullName, $rel, [System.IO.Compression.CompressionLevel]::Optimal)
    }
} finally {
    $zip.Dispose()
}
$sizeMb = [math]::Round((Get-Item $zipPath).Length / 1MB, 1)
Write-Host "payload.zip ($sizeMb MB, version $version)"

# Compile the installer with csc, embedding the payload and the app icon.
$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path $csc)) { throw 'csc.exe not found' }
$cscArgs = @()
foreach ($r in @('PresentationFramework', 'PresentationCore', 'WindowsBase', 'System.Xaml')) {
    $asm = [System.Reflection.Assembly]::LoadWithPartialName($r)
    if ($null -eq $asm) { throw "assembly not found: $r" }
    $cscArgs += "/r:`"$($asm.Location)`""
}
$compress = Join-Path $env:SystemRoot 'Microsoft.NET\Framework64\v4.0.30319\System.IO.Compression.dll'
if (Test-Path $compress) { $cscArgs += "/r:`"$compress`"" } else { throw 'System.IO.Compression.dll not found' }

$ico = Join-Path $dist 'app.ico'
if (-not (Test-Path $ico)) { throw 'dist\app.ico not found' }
$manifest = Join-Path $root 'src\app.manifest'

$files = Get-ChildItem $src -Filter *.cs | ForEach-Object { "`"$($_.FullName)`"" }

# 1) Small standalone uninstaller (no payload). It becomes the installed Uninstall.exe.
$uninstOut = Join-Path $obj 'Uninstall.exe'
Remove-Item $uninstOut -Force -ErrorAction SilentlyContinue
$uninstArgs = @(
    '/nologo', '/codepage:65001', '/target:winexe', '/optimize+', '/platform:anycpu',
    "/win32icon:`"$ico`"", "/win32manifest:`"$manifest`"", "/out:`"$uninstOut`"",
    "/resource:`"$ico`",app.ico"
) + $cscArgs + $files
& $csc $uninstArgs
if ($LASTEXITCODE -ne 0) { throw "csc (uninstaller) failed with exit code $LASTEXITCODE" }

# 2) Main installer: embeds the payload, the app icon and the small uninstaller.
$out = Join-Path $root '快览.exe'
$all = @(
    '/nologo', '/codepage:65001', '/target:winexe', '/optimize+', '/platform:anycpu',
    "/win32icon:`"$ico`"", "/win32manifest:`"$manifest`"", "/out:`"$out`"",
    "/resource:`"$zipPath`",payload.zip", "/resource:`"$ico`",app.ico",
    "/resource:`"$uninstOut`",uninstall.exe"
) + $cscArgs + $files
& $csc $all
if ($LASTEXITCODE -ne 0) { throw "csc failed with exit code $LASTEXITCODE" }
$item = Get-Item $out
Write-Host ("OK -> {0} ({1} bytes, {2})" -f $item.FullName, $item.Length, $item.LastWriteTime)