@echo off
setlocal
rem Compila el launcher y deja "Ashenor Launcher.exe" y su .config en esta carpeta.
rem Requisitos: .NET SDK 6 o posterior y .NET Framework 4.8 (incluido en Windows 10/11).
rem Si ya existe un "Ashenor Launcher.exe.config" con valores del administrador, se conserva.
cd /d "%~dp0"
dotnet build "src\JohtoLauncher\JohtoLauncher.csproj" -c Release -nologo -v q -p:DebugType=none -o "%~dp0bin-release" || goto :error
copy /y "bin-release\Ashenor Launcher.exe" "%~dp0Ashenor Launcher.exe" >nul || goto :error
findstr /c:"MicrosoftClientId" "%~dp0Ashenor Launcher.exe.config" >nul 2>&1 || copy /y "bin-release\Ashenor Launcher.exe.config" "%~dp0Ashenor Launcher.exe.config" >nul || goto :error
rmdir /s /q "bin-release"
echo Listo: %~dp0Ashenor Launcher.exe
exit /b 0
:error
echo La compilacion ha fallado.
exit /b 1
