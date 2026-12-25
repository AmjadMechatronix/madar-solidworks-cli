# Builds msw.exe beside this script. Nothing needs to be downloaded.
$ErrorActionPreference = 'Stop'
$redist = 'C:\Program Files\SOLIDWORKS Corp\SOLIDWORKS\api\redist'
$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
& $csc /nologo /codepage:65001 /platform:x64 /optimize+ /r:System.Drawing.dll "/link:$redist\SolidWorks.Interop.sldworks.dll" "/link:$redist\SolidWorks.Interop.swconst.dll" "/out:$PSScriptRoot\msw.exe" "$PSScriptRoot\src\Core.cs" "$PSScriptRoot\src\Read.cs" "$PSScriptRoot\src\Write.cs"
if ($LASTEXITCODE) { throw 'Build failed.' }
"Built: $PSScriptRoot\msw.exe"
