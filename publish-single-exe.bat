@echo off
setlocal

set "ROOT=%~dp0"
set "PROJECT=%ROOT%iwakssh\iwakssh.csproj"
set "OUT_DIR=%ROOT%publish"
if not "%~2"=="" set "OUT_DIR=%~2"

echo ==================================================
echo   Publishing SSH iwak (Single-File EXE)
echo ==================================================
echo Project : %PROJECT%
echo Output  : %OUT_DIR%\SshIwak.exe
echo.

if /i "%OUT_DIR%"=="%ROOT%publish" (
    tasklist /fi "imagename eq SshIwak.exe" 2>nul | find /i "SshIwak.exe" >nul
    if not errorlevel 1 (
        echo [INFO] SshIwak.exe sedang berjalan dan mengunci file output.
        echo Menutup SshIwak.exe terlebih dahulu...
        taskkill /f /im SshIwak.exe >nul 2>&1
        timeout /t 1 /nobreak >nul
    )
)

if exist "%OUT_DIR%" (
    rmdir /s /q "%OUT_DIR%"
)

dotnet publish "%PROJECT%" ^
    -c Release ^
    -r win-x64 ^
    --self-contained true ^
    -p:PublishSingleFile=true ^
    -p:IncludeNativeLibrariesForSelfExtract=true ^
    -p:EnableCompressionInSingleFile=true ^
    -p:DebugType=None ^
    -p:DebugSymbols=false ^
    -o "%OUT_DIR%"

if errorlevel 1 (
    echo.
    echo [ERROR] Publish gagal. Pastikan .NET 8/9 SDK sudah terpasang dan file tidak terkunci.
    if /i not "%~1"=="--no-pause" pause
    exit /b 1
)

echo.
echo [SUCCESS] Single-file EXE berhasil dibuat!
dir "%OUT_DIR%\SshIwak.exe"
echo.

if /i not "%~1"=="--no-pause" pause
endlocal
