<#
.SYNOPSIS
  Packages a Matte Studio player build into the release files:
    MatteStudio-<version>-portable.zip, MatteStudio-<version>-setup.exe (if Inno Setup is available)
    and SHA256SUMS.txt.
  Used both locally and by .github/workflows/release.yml.

.EXAMPLE
  pwsh installer/package.ps1 -AppDir Builds/MatteStudio -Version 1.0.0
#>
param(
    # Folder of the Unity player build (contains MatteStudio.exe).
    [Parameter(Mandatory)] [string] $AppDir,
    # Version X.Y.Z or X.Y.Z-beta.N (in GitHub Actions it comes from the release tag).
    [string] $Version = '1.0.0',
    # The virtual camera DLL. In GitHub Actions, the one just built from Tools/VirtualCamera/Source.
    [string] $CameraDll = "$PSScriptRoot/../Tools/VirtualCamera/UnityCaptureFilter64.dll",
    # Where the release files go.
    [string] $OutDir = "$PSScriptRoot/../Builds/release",
    # ISCC.exe of Inno Setup 6. Searched in the usual places if not given.
    [string] $Iscc,
    # Fail instead of skipping the installer when Inno Setup is missing (used in CI).
    [switch] $RequireInstaller
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

if ($Version -notmatch '^(\d+\.\d+\.\d+)(-beta\.\d+)?$') { throw "Version must look like 1.2.3 or 1.2.3-beta.4, got '$Version'." }
$numericVersion = $Matches[1] # Inno Setup needs a purely numeric version; the full one goes in the names
$repo = (Resolve-Path "$PSScriptRoot/..").Path
$AppDir = (Resolve-Path $AppDir).Path
if (-not (Test-Path "$AppDir/MatteStudio.exe")) { throw "No MatteStudio.exe in $AppDir (build the player with that name)." }
New-Item -ItemType Directory -Force $OutDir | Out-Null
$OutDir = (Resolve-Path $OutDir).Path
$utf8Bom = New-Object System.Text.UTF8Encoding($true)

# 1. Stage the portable folder: the player (without Unity's "don't ship" folders) + the camera.
$stage = Join-Path $OutDir 'MatteStudio'
if (Test-Path $stage) { Remove-Item -Recurse -Force $stage }
New-Item -ItemType Directory $stage | Out-Null
Get-ChildItem $AppDir | Where-Object { $_.Name -notmatch '_(BackUpThisFolder_ButDontShipItWithYourGame|BurstDebugInformation_DoNotShip)$' } |
    Copy-Item -Destination $stage -Recurse

$camera = New-Item -ItemType Directory (Join-Path $stage 'VirtualCamera')
Copy-Item $CameraDll, "$repo/Tools/VirtualCamera/Install.bat", "$repo/Tools/VirtualCamera/Uninstall.bat",
          "$repo/Tools/VirtualCamera/LICENSE-UnityCapture.txt" -Destination $camera

# 2. README, LICENSES and CREDITS (UTF-8 with BOM so the installer shows accents correctly).
$readme = (Get-Content -Raw "$PSScriptRoot/README-portable.txt").Replace('{VERSION}', $Version)
[IO.File]::WriteAllText("$stage/README.txt", $readme, $utf8Bom)

$licenses = [Text.StringBuilder]::new()
$sections = @(
    @{ Title = 'Matte Studio'; Path = "$repo/LICENSE" },
    @{ Title = 'Unity Capture (virtual camera filter, MIT)'; Path = "$repo/Tools/VirtualCamera/LICENSE-UnityCapture.txt" },
    @{ Title = 'Inter font (SIL Open Font License 1.1)'; Path = "$repo/Assets/Shared/Resources/Fonts/Inter-LICENSE.txt" },
    @{ Title = 'Noto Sans SC font (SIL Open Font License 1.1)'; Path = "$repo/Assets/Shared/Resources/Fonts/NotoSansSC-LICENSE.txt" },
    @{ Title = 'MediaPipe Selfie Segmentation model by Google (Apache License 2.0; converted from LiteRT to ONNX, weights unchanged)'; Path = "$repo/Assets/Shared/Resources/SelfieSegmenter-LICENSE.txt" }
)
foreach ($section in $sections) {
    if (-not (Test-Path $section.Path)) { Write-Warning "Missing $($section.Path); left out of LICENSES.txt."; continue }
    [void]$licenses.AppendLine("==== $($section.Title) ====").AppendLine().AppendLine((Get-Content -Raw $section.Path).Trim()).AppendLine().AppendLine()
}
[IO.File]::WriteAllText("$stage/LICENSES.txt", $licenses.ToString(), $utf8Bom)

# The root CREDITS.md if there is one; otherwise each scene's Art/CREDITS.md.
$credits = if (Test-Path "$repo/CREDITS.md") { Get-Content -Raw "$repo/CREDITS.md" } else {
    (Get-ChildItem "$repo/Assets/*/Art/CREDITS.md" | ForEach-Object { (Get-Content -Raw $_.FullName).Trim() }) -join "`r`n`r`n"
}
[IO.File]::WriteAllText("$stage/CREDITS.txt", $credits, $utf8Bom)

# 3. Portable zip, with the Matte Studio folder at its root.
$zip = Join-Path $OutDir "MatteStudio-$Version-portable.zip"
if (Test-Path $zip) { Remove-Item $zip }
Add-Type -AssemblyName System.IO.Compression.FileSystem
[IO.Compression.ZipFile]::CreateFromDirectory($stage, $zip, [IO.Compression.CompressionLevel]::Optimal, $true)
$files = @($zip)

# 4. Installer, if Inno Setup is available.
if (-not $Iscc) {
    $candidates = @((Get-Command iscc -ErrorAction SilentlyContinue)?.Source,
                    "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe", "$env:ProgramFiles\Inno Setup 6\ISCC.exe",
                    "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe")
    $Iscc = $candidates | Where-Object { $_ -and (Test-Path $_) } | Select-Object -First 1
}
if ($Iscc) {
    $setup = Join-Path $OutDir "MatteStudio-$Version-setup.exe"
    if (Test-Path $setup) { Remove-Item $setup }
    & $Iscc /Q "/DAppVersion=$numericVersion" "/DFullVersion=$Version" "/DSourceDir=$stage" "/DOutputDir=$OutDir" "$PSScriptRoot/MatteStudio.iss"
    if ($LASTEXITCODE -ne 0) { throw "ISCC failed ($LASTEXITCODE)." }
    $files += $setup
} elseif ($RequireInstaller) {
    throw 'Inno Setup (ISCC.exe) not found.'
} else {
    Write-Warning 'Inno Setup (ISCC.exe) not found: skipping the installer.'
}

# 5. SHA256SUMS.txt in the usual "hash  name" format (sha256sum -c can check it), LF line ends.
$sums = foreach ($file in $files) { '{0}  {1}' -f (Get-FileHash $file -Algorithm SHA256).Hash.ToLower(), (Split-Path $file -Leaf) }
[IO.File]::WriteAllText("$OutDir/SHA256SUMS.txt", ($sums -join "`n") + "`n", (New-Object System.Text.UTF8Encoding($false)))

Get-Content "$OutDir/SHA256SUMS.txt"
