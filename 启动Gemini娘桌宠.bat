@echo off
cd /d "%~dp0"
if not exist "bin\Release\net10.0-windows\GeminiNekoPet.exe" (
  dotnet build -c Release
  if errorlevel 1 (
    pause
    exit /b 1
  )
)
start "" "bin\Release\net10.0-windows\GeminiNekoPet.exe"
exit /b 0
