# Build KotoSetup.exe: publish the editor self-contained, stage the project, and compile engine/installer/KotoSetup.iss.
#   pwsh engine/installer/make-installer.ps1 [-Version 0.1.42] [-Channel pr-6] [-Out artifacts/installer]
# -Channel is empty for main's build; a pull request's build passes pr-<number>, and installs its project in
# Documents\Koto\before-the-sky-pr-<number> beside main's (KotoSetup.iss).
# Needs Windows, the .NET 10 SDK, engine/tools/fetch-wgpu.ps1 already run, and Inno Setup 6.3 or later
# (CI installs it with Chocolatey). The result is <Out>/KotoSetup.exe.
param(
    [string]$Version = '0.0.0',
    [string]$Channel = '',
    [string]$Out = 'artifacts/installer'
)
$ErrorActionPreference = 'Stop'
if ($Channel -notmatch '^([a-z0-9]+(-[a-z0-9]+)*)?$') { throw "-Channel takes lower-case letters, digits and dashes, such as pr-6 (got '$Channel')" }
$root = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
$Out = [IO.Path]::GetFullPath((Join-Path $root $Out))
$stage = Join-Path $root 'artifacts/installer-stage'

$wgpu = Join-Path $root 'engine/native/win-x64/wgpu_native.dll'
if (-not (Test-Path $wgpu)) { throw "wgpu-native is missing: run pwsh engine/tools/fetch-wgpu.ps1 first" }

$iscc = @(
    (Join-Path ${env:ProgramFiles(x86)} 'Inno Setup 6/ISCC.exe'),
    (Join-Path $env:ProgramFiles 'Inno Setup 6/ISCC.exe'),
    (Join-Path $env:LOCALAPPDATA 'Programs/Inno Setup 6/ISCC.exe')
) | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $iscc) { throw 'Inno Setup 6 is not installed (choco install innosetup, or https://jrsoftware.org/isdl.php)' }

if (Test-Path $stage) { Remove-Item -Recurse -Force $stage }
New-Item -ItemType Directory -Force -Path $stage, $Out | Out-Null

# 1. The editor, with its own .NET runtime: the PC needs no .NET to open it.
Write-Host '== publish KotoEditor (self-contained, win-x64)'
dotnet publish (Join-Path $root 'engine/editor/KotoEditor') -c Release -r win-x64 --self-contained -o (Join-Path $stage 'editor') -nologo -p:GenerateDocumentationFile=false
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed ($LASTEXITCODE)" }
Get-ChildItem (Join-Path $stage 'editor') -Filter '*.so' | Remove-Item
if (-not (Test-Path (Join-Path $stage 'editor/wgpu_native.dll'))) { throw 'the published editor has no wgpu_native.dll' }

# 2. The project: game/ and the engine source a Game.exe build compiles, laid out as in the repo, so the editor finds
#    engine/ above game/ the same way. No tests, no build output, no canon (canon/ never ships in this public repo).
Write-Host '== stage the project'
$project = Join-Path $stage 'project'
$skip = '[\\/](bin|obj|Library|Builds|TestResults)([\\/]|$)'
function Copy-Tree([string]$from, [string]$to) {
    $src = Join-Path $root $from
    Get-ChildItem -Path $src -Recurse -File | ForEach-Object {
        $rel = $_.FullName.Substring($src.Length).TrimStart('\', '/')
        if ($rel -notmatch $skip -and ('\' + $rel) -notmatch $skip) {
            $dest = Join-Path (Join-Path $project $to) $rel
            New-Item -ItemType Directory -Force -Path (Split-Path $dest) | Out-Null
            Copy-Item $_.FullName $dest
        }
    }
}
New-Item -ItemType Directory -Force -Path $project | Out-Null
foreach ($f in 'Directory.Build.props', 'Directory.Packages.props', 'global.json', '.editorconfig', 'LICENSE') {
    Copy-Item (Join-Path $root $f) (Join-Path $project $f)
}
Copy-Tree 'engine/src' 'engine/src'
Copy-Tree 'engine/schemas' 'engine/schemas'
New-Item -ItemType Directory -Force -Path (Join-Path $project 'engine/native/win-x64') | Out-Null
Copy-Item $wgpu (Join-Path $project 'engine/native/win-x64/wgpu_native.dll')
Copy-Item (Join-Path $root 'engine/native/win-x64/VERSION') (Join-Path $project 'engine/native/win-x64/VERSION')
foreach ($d in Get-ChildItem (Join-Path $root 'game') -Directory | Where-Object { $_.Name -notin 'tests', 'Library', 'Builds', 'bin', 'obj' }) {
    Copy-Tree "game/$($d.Name)" "game/$($d.Name)"
}
Get-ChildItem (Join-Path $root 'game') -File | ForEach-Object { Copy-Item $_.FullName (Join-Path $project "game/$($_.Name)") }
Copy-Item (Join-Path $PSScriptRoot 'README.txt') (Join-Path $project 'README.txt')

# 3. The installer.
Write-Host "== compile KotoSetup $Version $Channel"
$numeric = if ($Version -match '^\d+(\.\d+){0,3}$') { $Version } else { '0.0.0' }
& $iscc "/DStage=$stage" "/DAppVersion=$Version" "/DNumericVersion=$numeric" "/DChannel=$Channel" "/O$Out" (Join-Path $PSScriptRoot 'KotoSetup.iss')
if ($LASTEXITCODE -ne 0) { throw "ISCC failed ($LASTEXITCODE)" }
$exe = Join-Path $Out 'KotoSetup.exe'
Write-Host ("KotoSetup.exe: {0:N0} MB -> {1}" -f ((Get-Item $exe).Length / 1MB), $exe)
