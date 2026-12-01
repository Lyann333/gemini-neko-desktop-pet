@echo off
chcp 65001 >nul
cd /d "%~dp0"
echo ======================================================
echo   Gemini Neko Pet - Frame Sequence / Video Importer
echo ======================================================
set "INFILE=%~1"
if "%INFILE%"=="" set /p "INFILE=请把精灵图(.png/.jpg)或视频(.mp4/.webm)拖入窗口并回车: "
set "INFILE=%INFILE:"=%"
echo 可选动作名: idle / walk / wave / bow / think / stretch / eat / sleep / lifted / xd / celebrate / shy / angry / dizzy
set /p "ACT=请输入动作名称 (例如 walk): "
set /p "M=导入类型 [1=4x2精灵图, 2=4x3精灵图, 3=视频抽帧(12fps)]: "
if "%M%"=="3" (
  powershell -ExecutionPolicy Bypass -File "tools\import_animation.ps1" -Mode video -InputFile "%INFILE%" -Action "%ACT%" -Fps 12 -Bg auto
) else if "%M%"=="2" (
  powershell -ExecutionPolicy Bypass -File "tools\import_animation.ps1" -Mode sheet -InputFile "%INFILE%" -Action "%ACT%" -Cols 4 -Rows 3 -Bg auto
) else (
  powershell -ExecutionPolicy Bypass -File "tools\import_animation.ps1" -Mode sheet -InputFile "%INFILE%" -Action "%ACT%" -Cols 4 -Rows 2 -Bg auto
)
echo.
pause
