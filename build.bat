@echo off
chcp 65001 >nul
cd /d "%~dp0"
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" set CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe
"%CSC%" /nologo /target:winexe /optimize+ /codepage:65001 /win32icon:src\app.ico /r:System.Windows.Forms.dll /r:System.Drawing.dll /out:WoWSettingsCopier.exe src\Program.cs
if errorlevel 1 (echo. & echo Помилка збірки & pause & exit /b 1)
echo. & echo Готово: WoWSettingsCopier.exe
pause
