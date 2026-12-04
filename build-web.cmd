@echo off
rem Baut den .NET-WebAssembly-Slicer-Kern aus src\Slicer.cs + src\Lang.cs nach docs\_framework\
cd /d "%~dp0"
dotnet publish web\wasm\SeamlessSlicerWasm.csproj -c Release -o web\wasm\out %*
if errorlevel 1 (echo. & echo WEB-BUILD FEHLGESCHLAGEN & exit /b 1)
if not exist docs\_framework mkdir docs\_framework
del /q docs\_framework\* 2>nul
copy /y web\wasm\out\wwwroot\_framework\*.js docs\_framework\ >nul
copy /y web\wasm\out\wwwroot\_framework\*.wasm docs\_framework\ >nul
echo Fertig: docs\_framework\ aktualisiert.
