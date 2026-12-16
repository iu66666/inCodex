$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    & "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:winexe /win32icon:CodexMeter.ico /platform:x64 /optimize+ /r:System.Web.Extensions.dll /resource:bar.js,bar.js /out:..\CodexMeterLauncher.exe Launcher.cs Usage.cs Bridge.cs
    if ($LASTEXITCODE) { throw "Compilation failed" }
} finally { Pop-Location }
