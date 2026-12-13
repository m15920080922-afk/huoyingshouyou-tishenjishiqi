@echo off
setlocal
set "CSC=C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" (
  echo [ERROR] 64-bit .NET Framework 4.x C# compiler not found.
  exit /b 1
)

set "OUTDIR=%~1"
if "%OUTDIR%"=="" set "OUTDIR=%~dp0dist"
if not exist "%OUTDIR%" mkdir "%OUTDIR%"

"%CSC%" /nologo /platform:x64 /target:winexe /optimize+ /codepage:65001 /utf8output ^
  /win32manifest:"%~dp0app.manifest" ^
  /r:System.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll ^
  /out:"%OUTDIR%\huoyingjishiqi.exe" ^
  "%~dp0src\Native.cs" ^
  "%~dp0src\D3D11Types.cs" ^
  "%~dp0src\D3D11Api.cs" ^
  "%~dp0src\GlassParams.cs" ^
  "%~dp0src\Shaders.cs" ^
  "%~dp0src\DesktopCapture.cs" ^
  "%~dp0src\MuMuTracker.cs" ^
  "%~dp0src\DigitTemplates.cs" ^
  "%~dp0src\BeanDetector.cs" ^
  "%~dp0src\ClockReader.cs" ^
  "%~dp0src\SideIdentifier.cs" ^
  "%~dp0src\SubstitutionEngine.cs" ^
  "%~dp0src\HudOverlayPainter.cs" ^
  "%~dp0src\GlassRenderer.cs" ^
  "%~dp0src\SettingsStore.cs" ^
  "%~dp0src\TrayHelper.cs" ^
  "%~dp0src\RegionSelectOverlay.cs" ^
  "%~dp0src\Program.cs"

if errorlevel 1 exit /b 1
echo Build succeeded: %OUTDIR%\huoyingjishiqi.exe
exit /b 0
