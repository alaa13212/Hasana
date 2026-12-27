# Downloads the pinned Tailwind standalone CLI and daisyUI unless they are already there. Fails when a download does not match
# its checksum in checksums.txt.
param(
    [Parameter(Mandatory)] [string] $TailwindVersion,
    [Parameter(Mandatory)] [string] $DaisyUIVersion,
    [Parameter(Mandatory)] [string] $ProjectDirectory
)
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
$tools = Join-Path $ProjectDirectory 'Tools'
$styles = Join-Path $ProjectDirectory 'Styles'
$checksums = Join-Path $PSScriptRoot 'checksums.txt'
New-Item -ItemType Directory -Force $tools | Out-Null

# Returns the stored checksum of a file.
function Get-StoredChecksum([string] $Version, [string] $File) {
    foreach ($line in Get-Content $checksums) {
        $checksum, $lineVersion, $lineFile = -split $line
        if ($lineVersion -ceq $Version -and $lineFile -ceq $File) { return $checksum }
    }
    throw "check-tailwind: no checksum for $File $Version in $checksums"
}

# Downloads a file into Tools and deletes it again unless it matches.
function Save-CheckedFile([string] $Release, [string] $File, [string] $Checksum) {
    $download = Join-Path $tools $File
    Invoke-WebRequest "$Release/$File" -OutFile $download
    $actual = (Get-FileHash $download -Algorithm SHA256).Hash.ToLowerInvariant()
    if ($Checksum -cne $actual) {
        Remove-Item $download -Force
        throw "check-tailwind: checksum mismatch for ${File}: expected $Checksum, got $actual"
    }
}

$asset = 'tailwindcss-windows-x64.exe'
$executable = Join-Path $tools 'tailwindcss.exe'
$marker = Join-Path $tools 'tailwindcss.version'
$checksum = Get-StoredChecksum $TailwindVersion $asset
$wanted = "$TailwindVersion $asset $checksum"
$current = if (Test-Path $marker) { (Get-Content $marker -Raw).Trim() } else { '' }
if (-not (Test-Path $executable) -or $current -ne $wanted) {
    Write-Host "check-tailwind: downloading Tailwind CLI $TailwindVersion ($asset)"
    Save-CheckedFile "https://github.com/tailwindlabs/tailwindcss/releases/download/$TailwindVersion" $asset $checksum
    Move-Item (Join-Path $tools $asset) $executable -Force
    Set-Content $marker $wanted
}

$daisyMarker = Join-Path $tools 'daisyui.version'
$daisyCurrent = if (Test-Path $daisyMarker) { (Get-Content $daisyMarker -Raw).Trim() } else { '' }
$plugin = Join-Path $styles 'daisyui.mjs'
$theme = Join-Path $styles 'daisyui-theme.mjs'
$pluginChecksum = Get-StoredChecksum $DaisyUIVersion 'daisyui.mjs'
$themeChecksum = Get-StoredChecksum $DaisyUIVersion 'daisyui-theme.mjs'
$daisyWanted = "$DaisyUIVersion $pluginChecksum $themeChecksum"
if (-not (Test-Path $plugin) -or -not (Test-Path $theme) -or $daisyCurrent -ne $daisyWanted) {
    Write-Host "check-tailwind: downloading daisyUI $DaisyUIVersion"
    $release = "https://github.com/saadeghi/daisyui/releases/download/$DaisyUIVersion"
    Save-CheckedFile $release 'daisyui.mjs' $pluginChecksum
    Save-CheckedFile $release 'daisyui-theme.mjs' $themeChecksum
    Move-Item (Join-Path $tools 'daisyui.mjs') $plugin -Force
    Move-Item (Join-Path $tools 'daisyui-theme.mjs') $theme -Force
    Set-Content $daisyMarker $daisyWanted
}
