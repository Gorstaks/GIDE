@echo off
setlocal
if /i "%~1"=="full" set GIDE_FULL=1
pushd "%~dp0"
if not exist dist mkdir dist
if not exist dist\addon-fit.js powershell.exe -NoProfile -File "%~dp0terminal-deps.ps1"
if errorlevel 1 exit /b 1
"%windir%\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /debug:full /target:exe /main:GIDE.GIDEMainForm /platform:x64 /out:dist\Check.exe /r:dist\Microsoft.Web.WebView2.Core.dll /r:dist\Microsoft.Web.WebView2.WinForms.dll /r:System.Net.Http.dll /r:System.Web.Extensions.dll /r:System.Management.dll *.cs tests\*.cs
if errorlevel 1 exit /b 1
if /i "%~1"=="compile" exit /b 0
dist\Check.exe
set "result=%errorlevel%"
popd
exit /b %result%
