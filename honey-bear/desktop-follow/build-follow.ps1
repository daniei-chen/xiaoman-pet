$ErrorActionPreference = 'Stop'

$framework = Join-Path $env:windir 'Microsoft.NET/Framework64/v4.0.30319'
$compiler = Join-Path $framework 'csc.exe'
$wpf = Join-Path $framework 'WPF'
$exe = Join-Path $PSScriptRoot 'HoneyBearFollower.exe'
$manifest = Join-Path $PSScriptRoot 'follower.manifest'
$sourceFiles = @('Program.cs', 'Native.cs', 'PetProfile.cs', 'PetArt.cs') | ForEach-Object {
    Join-Path $PSScriptRoot $_
}
$libraries = @(
    'System.dll',
    'System.Core.dll',
    'System.Drawing.dll',
    'System.Windows.Forms.dll',
    'System.Web.Extensions.dll',
    'System.Xaml.dll',
    (Join-Path $wpf 'WindowsBase.dll'),
    (Join-Path $wpf 'PresentationCore.dll'),
    (Join-Path $wpf 'PresentationFramework.dll')
) | ForEach-Object { "/reference:$_" }

& $compiler /nologo /target:winexe /platform:x64 /codepage:65001 "/out:$exe" "/win32manifest:$manifest" @libraries @sourceFiles
if ($LASTEXITCODE -ne 0) { throw "C# 编译失败（$LASTEXITCODE）。" }

foreach ($variant in 'winter', 'classic') {
    $atlas = Join-Path $PSScriptRoot "../Pets/$variant/qa/updated-account.png"
    Copy-Item -LiteralPath $atlas -Destination (Join-Path $PSScriptRoot "$variant-atlas.png") -Force
}
if ($env:CODEX_HOME) {
    Set-Content -LiteralPath (Join-Path $PSScriptRoot 'profile-path.txt') -Value $env:CODEX_HOME -Encoding utf8
}
