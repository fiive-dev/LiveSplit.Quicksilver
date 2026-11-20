# Downloads a LiveSplit release and copies the two DLLs the component builds against into lib/.
# Usage: scripts/fetch-livesplit.ps1 [tag]   (no tag = latest release). Needs the gh CLI.
param([string]$Tag = "")
$ErrorActionPreference = "Stop"
$work = Join-Path ([System.IO.Path]::GetTempPath()) "livesplit-release"
Remove-Item -Recurse -Force $work -ErrorAction SilentlyContinue
New-Item -ItemType Directory $work | Out-Null

$ghArgs = @("release", "download")
if ($Tag) { $ghArgs += $Tag }
$ghArgs += @("--repo", "LiveSplit/LiveSplit", "--pattern", "*.zip", "--dir", $work)
& gh @ghArgs
if ($LASTEXITCODE -ne 0) { throw "Could not download the LiveSplit release." }

$zip = Get-ChildItem $work -Filter *.zip | Select-Object -First 1
Write-Host "LiveSplit release file: $($zip.Name)  SHA256 $((Get-FileHash $zip.FullName).Hash)"
Expand-Archive $zip.FullName -DestinationPath (Join-Path $work "x")

New-Item -ItemType Directory -Force lib | Out-Null
foreach ($name in "LiveSplit.Core.dll", "UpdateManager.dll") {
  $found = Get-ChildItem (Join-Path $work "x") -Recurse -Filter $name | Select-Object -First 1
  if (-not $found) { throw "$name is not in $($zip.Name)" }
  Copy-Item $found.FullName lib/
}
Get-ChildItem lib
