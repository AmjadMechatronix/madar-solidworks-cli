# Removes only what MadarSW created. Design files are never touched.
$ErrorActionPreference = 'Stop'
$dest  = Join-Path $env:USERPROFILE 'MadarSW'
$skill = Join-Path $env:USERPROFILE '.claude\skills\madar-solidworks'
if (Test-Path -LiteralPath "$dest\msw.exe") {
    & "$dest\msw.exe" stop
    if ($LASTEXITCODE) { throw 'The background SOLIDWORKS could not be closed; nothing was removed.' }
}
foreach ($f in "$dest\msw.exe", "$dest\usage.csv", "$dest\worker.txt", "$skill\SKILL.md") { if (Test-Path -LiteralPath $f) { Remove-Item -LiteralPath $f } }
if (Test-Path -LiteralPath "$dest\cache") { Remove-Item -LiteralPath "$dest\cache" -Recurse }
foreach ($d in $dest, $skill) { if ((Test-Path -LiteralPath $d) -and -not (Get-ChildItem -LiteralPath $d -Force)) { Remove-Item -LiteralPath $d } }
"Removed."
