@echo off
chcp 65001 >nul
cd /d "%~dp0"
echo ======================================================
echo   Gemini Neko Pet - Google Flow (Veo) Video Importer
echo ======================================================
set "INFILE=%~1"
if "%INFILE%"=="" set /p "INFILE=请把 Google Flow 导出的 .mp4 / .webm 视频拖入窗口并回车: "
set "INFILE=%INFILE:"=%"
echo 可选动作名: idle / walk / lifted / wave / bow / eat / sleep / xd / celebrate / angry / shy / think / stretch / dizzy / heart / drink / read / coding
set /p "ACT=请输入动作名称 (例如 idle 或 heart): "
powershell -ExecutionPolicy Bypass -File "tools\import_veo_video.ps1" -InputVideo "%INFILE%" -Action "%ACT%" -Fps 18
echo.
pause
