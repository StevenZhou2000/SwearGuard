# Builds SwearGuard ("别骂了") into bin\别骂了.exe using the built-in .NET Framework C# compiler.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$src = Join-Path $root 'src'
$bin = Join-Path $root 'bin'
if (-not (Test-Path $bin)) { New-Item -ItemType Directory -Path $bin | Out-Null }

$cscCandidates = @(
    'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe',
    'C:\Windows\Microsoft.NET\Framework\v4.0.30319\csc.exe'
)
$csc = $cscCandidates | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $csc) { throw '未找到 .NET Framework 4.x 的 csc.exe' }

$fx = Split-Path -Parent $csc
$speech = Get-ChildItem 'C:\Windows\Microsoft.NET\assembly\GAC_MSIL\System.Speech' -Directory -ErrorAction SilentlyContinue |
    ForEach-Object { Join-Path $_.FullName 'System.Speech.dll' } |
    Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $speech) { throw '未找到 System.Speech.dll' }

$icon = Join-Path $root 'app.ico'
if (-not (Test-Path $icon)) { & (Join-Path $root 'tools\make-icon.ps1') }

$outExe = Join-Path $bin '别骂了.exe'
$argsList = @(
    '/nologo', '/target:winexe', '/platform:anycpu', '/optimize+', '/codepage:65001',
    ("/out:$outExe"),
    ("/win32icon:$icon"),
    ('/r:' + (Join-Path $fx 'System.Windows.Forms.dll')),
    ('/r:' + (Join-Path $fx 'System.Drawing.dll')),
    ('/r:' + (Join-Path $fx 'System.Core.dll')),
    ('/r:' + $speech)
)
$argsList += (Get-ChildItem $src -Filter *.cs | ForEach-Object { $_.FullName })

& $csc @argsList
if ($LASTEXITCODE -ne 0) { throw "编译失败，退出码 $LASTEXITCODE" }
Write-Output "构建成功: $outExe"
