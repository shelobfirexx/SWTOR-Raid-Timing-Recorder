$ErrorActionPreference='Stop'
Set-Location -LiteralPath $PSScriptRoot
$csc="$env:windir\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if ((Get-FileHash -LiteralPath PresentMon.exe).Hash -ne '809C339627136CB618B1C702A330045614D90BED42A9A4C74F0D817D8142845A') {throw 'Unexpected frame capture helper'}
$opts=@('/nologo','/platform:x64','/optimize+','/codepage:65001','/reference:System.IO.Compression.dll','/reference:System.IO.Compression.FileSystem.dll','/resource:PresentMon.exe,pm','/resource:PresentMon-LICENSE.txt,license','PathStats.cs','Capture.cs','Logs.cs','Session.cs','Recorder.cs','Volunteer.cs','Quickbars.cs','CombatInput.cs','Alignment.cs','ShortcutHealth.cs','Evidence.cs','Ground.cs','ButtonMap.cs','/reference:System.Security.dll','/reference:System.Xml.dll')
& $csc /target:winexe /win32icon:timing.ico /win32manifest:app.manifest /out:SWTOR-Raid-Timing.exe @opts
if ($LASTEXITCODE -ne 0) { throw 'Build failed' }
if(Test-Path -LiteralPath 'Checks.cs'){
 & $csc /target:exe /main:Checks /out:Checks.exe @opts Checks.cs InputChecks.cs ReplayPulls.cs GroundChecks.cs HealthChecks.cs VolunteerChecks.cs
 if ($LASTEXITCODE -ne 0){throw 'Checks build failed'}
}

