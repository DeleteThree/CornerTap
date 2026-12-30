@echo off
setlocal
cd /d "%~dp0"
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" (
  echo Could not find the .NET Framework 4 compiler: %CSC%
  if not "%1"=="nopause" pause
  exit /b 1
)
"%CSC%" /nologo /target:winexe /platform:x64 /out:CornerTap.exe /r:System.Windows.Forms.dll /r:System.Drawing.dll /win32icon:CornerTap.ico /resource:CornerTap.ico,CornerTap.ico CornerTap.cs
if errorlevel 1 (
  echo Build failed. If CornerTap is running, exit it first.
  if not "%1"=="nopause" pause
  exit /b 1
)
echo Built CornerTap.exe
if not "%1"=="nopause" pause