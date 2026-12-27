$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$refs = @('/r:System.Web.Extensions.dll','/r:System.Net.Http.dll','/r:System.Security.dll','/r:System.Windows.Forms.dll','/r:System.Drawing.dll','/r:Microsoft.CSharp.dll')
& $csc /nologo /target:exe /out:GU-Twitch-CLI.exe @refs Core.cs Twitch.cs CLI.cs
if ($LASTEXITCODE) { throw 'CLI build failed' }
& $csc /nologo /target:winexe /out:GU-Twitch.exe @refs /resource:Overlay.html,Overlay.html Core.cs Twitch.cs Overlay.cs UI.cs
if ($LASTEXITCODE) { throw 'UI build failed' }
$res=@('/resource:GU-Twitch.exe,Payload.GU-Twitch.exe','/resource:GU-Twitch-CLI.exe,Payload.GU-Twitch-CLI.exe','/resource:README.txt,Payload.README.txt')
& $csc /nologo /target:winexe /out:GU-Twitch-Setup.exe @refs @res Core.cs Twitch.cs SteamLaunch.cs Setup.cs
if ($LASTEXITCODE) { throw 'Installer build failed' }
& $csc /nologo /target:exe /out:SetupTest.exe @refs @res Core.cs Twitch.cs SteamLaunch.cs Setup.cs
if ($LASTEXITCODE) { throw 'Test build failed' }
& .\GU-Twitch-CLI.exe --selftest
if ($LASTEXITCODE) { throw 'Local test failed' }
& .\SetupTest.exe --selftest
if ($LASTEXITCODE) { throw 'Installer test failed' }


& $csc /nologo /target:exe /out:OverlayTest.exe @refs /resource:Overlay.html,Overlay.html Core.cs Twitch.cs Overlay.cs OverlayTest.cs
if ($LASTEXITCODE) { throw 'Overlay test build failed' }
& .\OverlayTest.exe
if ($LASTEXITCODE) { throw 'Overlay test failed' }