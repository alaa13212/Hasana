# Downloads the pinned Tailwind standalone CLI (checksum-verified) and daisyUI unless they are already there.
param(
    [Parameter(Mandatory)] [string] $TailwindVersion,
    [Parameter(Mandatory)] [string] $DaisyUIVersion,
    [Parameter(Mandatory)] [string] $ProjectDirectory
)
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
$tools = Join-Path $ProjectDirectory 'Tools'
$styles = Join-Path $ProjectDirectory 'Styles'
New-Item -ItemType Directory -Force $tools | Out-Null

$asset = 'tailwindcss-windows-x64.exe'
$executable = Join-Path $tools 'tailwindcss.exe'
$marker = Join-Path $tools 'tailwindcss.version'
$wanted = "$TailwindVersion $asset"
$current = if (Test-Path $marker) { (Get-Content $marker -Raw).Trim() } else { '' }
if (-not (Test-Path $executable) -or $current -ne $wanted) {
    Write-Host "check-tailwind: downloading Tailwind CLI $TailwindVersion ($asset)"
    $release = "https://github.com/tailwindlabs/tailwindcss/releases/download/$TailwindVersion"
    $download = Join-Path $tools $asset
    $sums = Join-Path $tools 'sha256sums.txt'
    Invoke-WebRequest "$release/$asset" -OutFile $download
    Invoke-WebRequest "$release/sha256sums.txt" -OutFile $sums
    $line = Get-Content $sums | Where-Object { $_ -match " \./$([regex]::Escape($asset))$" } | Select-Object -First 1
    $expected = if ($line) { ($line -split ' ')[0] } else { '' }
    $actual = (Get-FileHash $download -Algorithm SHA256).Hash.ToLowerInvariant()
    if (-not $expected -or $expected -ne $actual) {
        Remove-Item $download -Force
        throw "check-tailwind: checksum mismatch for $asset"
    }
    Move-Item $download $executable -Force
    Set-Content $marker $wanted
}

$daisyMarker = Join-Path $tools 'daisyui.version'
$daisyCurrent = if (Test-Path $daisyMarker) { (Get-Content $daisyMarker -Raw).Trim() } else { '' }
$plugin = Join-Path $styles 'daisyui.mjs'
$theme = Join-Path $styles 'daisyui-theme.mjs'
if (-not (Test-Path $plugin) -or -not (Test-Path $theme) -or $daisyCurrent -ne $DaisyUIVersion) {
    Write-Host "check-tailwind: downloading daisyUI $DaisyUIVersion"
    $release = "https://github.com/saadeghi/daisyui/releases/download/$DaisyUIVersion"
    Invoke-WebRequest "$release/daisyui.mjs" -OutFile $plugin
    Invoke-WebRequest "$release/daisyui-theme.mjs" -OutFile $theme
    Set-Content $daisyMarker $DaisyUIVersion
}
