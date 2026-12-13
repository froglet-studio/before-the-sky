# Fetch the pinned wgpu-native release into engine/native/<rid>/, checked against its SHA-256.
#   pwsh engine/tools/fetch-wgpu.ps1            Windows x64 (the default)
#   pwsh engine/tools/fetch-wgpu.ps1 -Rid linux-x64
# Koto.Gpu's bindings (engine/src/Koto.Gpu/Native.cs) are written for exactly this release: change both together,
# with the new hashes, and log it in docs/koto/DECISIONS.md.
param([ValidateSet('win-x64', 'linux-x64')][string]$Rid = 'win-x64')
$ErrorActionPreference = 'Stop'

$Version = 'v29.0.0.0'
$Assets = @{
    'win-x64'   = @{ Zip = 'wgpu-windows-x86_64-msvc-release.zip'; Sha = '6ec736b6e7c7259ee5d13cdd06eac4407d1f38539b2e555cbe7040e6098f9dd9'; Lib = 'wgpu_native.dll' }
    'linux-x64' = @{ Zip = 'wgpu-linux-x86_64-release.zip'; Sha = 'cf614af80f23c6364a13f6569e7ae4ca7367ebf6062e3d3d6e80e205264636b4'; Lib = 'libwgpu_native.so' }
}
$a = $Assets[$Rid]
$out = Join-Path $PSScriptRoot "../native/$Rid"
$lib = Join-Path $out $a.Lib
$stamp = Join-Path $out 'VERSION'
if ((Test-Path $lib) -and (Test-Path $stamp) -and ((Get-Content $stamp -Raw).Trim() -eq $Version)) {
    Write-Host "wgpu-native $Version already in $out"
    exit 0
}

$tmp = Join-Path ([IO.Path]::GetTempPath()) "koto-wgpu-$([Guid]::NewGuid())"
New-Item -ItemType Directory -Path $tmp | Out-Null
try {
    $zip = Join-Path $tmp $a.Zip
    $url = "https://github.com/gfx-rs/wgpu-native/releases/download/$Version/$($a.Zip)"
    Write-Host "fetching $url"
    Invoke-WebRequest -Uri $url -OutFile $zip -UseBasicParsing
    $sha = (Get-FileHash -Algorithm SHA256 $zip).Hash.ToLowerInvariant()
    if ($sha -ne $a.Sha) { throw "SHA-256 mismatch for $($a.Zip): got $sha, want $($a.Sha)" }
    Expand-Archive -Path $zip -DestinationPath (Join-Path $tmp 'x')
    New-Item -ItemType Directory -Force -Path $out | Out-Null
    Copy-Item (Join-Path $tmp "x/lib/$($a.Lib)") $lib -Force
    Remove-Item -Recurse -Force (Join-Path $out 'include') -ErrorAction SilentlyContinue
    Copy-Item (Join-Path $tmp 'x/include/webgpu') (Join-Path $out 'include') -Recurse -Force
    Set-Content -Path $stamp -Value $Version
    Write-Host "wgpu-native $Version -> $out"
}
finally {
    Remove-Item -Recurse -Force $tmp
}
