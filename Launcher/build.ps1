$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    & "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:winexe /win32icon:inCodex.ico /platform:x64 /optimize+ /r:System.Web.Extensions.dll /resource:bar.js,bar.js /out:..\inCodex.exe Launcher.cs Usage.cs Bridge.cs TaskbarIdentity.cs
    if ($LASTEXITCODE) { throw "Compilation failed" }
} finally { Pop-Location }
