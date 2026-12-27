# Build and test

On Windows with .NET Framework 4.8, open PowerShell in this folder and run:

```powershell
.\Build.ps1
```

This compiles the WinForms connector, CLI and installer with the installed Microsoft C# compiler. It runs broker/IPC tests and a fake game installation/uninstallation test. No package manager, external libraries or game installation is needed for the offline tests.

Additional PKCE callback test:

```powershell
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
& $csc /nologo /target:exe /out:OAuthTest.exe /r:System.Web.Extensions.dll /r:System.Net.Http.dll /r:System.Security.dll Core.cs Twitch.cs OAuthTest.cs
.\OAuthTest.exe
```

The OAuth fixture temporarily listens on localhost:3000 and performs an unauthenticated HTTPS request to Twitch's validation endpoint. No Twitch login or real token is required. Close any application already using the port first. A 401 status is expected without credentials. The fixture never modifies Steam or the real game.

Output: GU-Twitch-Setup.exe, GU-Twitch.exe and GU-Twitch-CLI.exe. The setup embeds the latter two and README.txt. The source folder should never contain user settings, OAuth credentials, session invitations, saves, or Steam configuration files.
The build also includes the OBS overlay and runs its 18 offline tests.
