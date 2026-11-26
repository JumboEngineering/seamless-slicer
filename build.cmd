@echo off
rem Baut SeamlessSlicer.exe mit dem in Windows enthaltenen C#-Compiler (.NET Framework 4.x)
cd /d "%~dp0"
"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /codepage:65001 /optimize+ /target:winexe /platform:x64 /out:SeamlessSlicer.exe /win32icon:app.ico /r:System.Windows.Forms.dll /r:System.Drawing.dll src\*.cs
if errorlevel 1 (echo. & echo BUILD FEHLGESCHLAGEN & exit /b 1)
echo Fertig: SeamlessSlicer.exe
