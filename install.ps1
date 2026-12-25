# Installs MadarSW for the current Windows user. No administrator rights, downloads or registry changes.
$ErrorActionPreference = 'Stop'
$dest  = Join-Path $env:USERPROFILE 'MadarSW'
$skill = Join-Path $env:USERPROFILE '.claude\skills\madar-solidworks'
$utf8  = New-Object System.Text.UTF8Encoding($false)
if (-not (Test-Path -LiteralPath "$PSScriptRoot\msw.exe")) { & "$PSScriptRoot\build.ps1" }
New-Item -ItemType Directory -Force -Path $dest, $skill | Out-Null
Copy-Item -LiteralPath "$PSScriptRoot\msw.exe" -Destination "$dest\msw.exe" -Force
$text = [IO.File]::ReadAllText("$PSScriptRoot\skill\SKILL.md", $utf8).Replace('{{EXE}}', "$dest\msw.exe")
[IO.File]::WriteAllText("$skill\SKILL.md", $text, $utf8)
$same = (Get-FileHash -LiteralPath "$PSScriptRoot\msw.exe").Hash -eq (Get-FileHash -LiteralPath "$dest\msw.exe").Hash
& "$dest\msw.exe" recipe | Out-Null
if (-not $same -or $LASTEXITCODE) { throw 'Installation check failed.' }
"Installed and checked."
"Program: $dest\msw.exe"
"Skill:   $skill\SKILL.md"
