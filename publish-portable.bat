@echo off
REM ============================================================================
REM AI Status Monitor — portable folder + ZIP build
REM
REM Produces AIStatusMonitor-portable\ (266 files, ~173 MB) and zips it to
REM AIStatusMonitor-portable.zip (~70 MB).
REM
REM Use this when the single-file build's self-extraction step is blocked on
REM the target machine (antivirus, AppLocker, MOTW). The folder layout has
REM every dependency physically present so nothing extracts at runtime.
REM
REM End user: unzip into a folder, run AIStatusMonitor.exe from inside it.
REM ============================================================================

setlocal
cd /d "%~dp0"

if exist AIStatusMonitor-portable     rmdir /S /Q AIStatusMonitor-portable
if exist AIStatusMonitor-portable.zip del AIStatusMonitor-portable.zip

echo.
echo [1/2] Publishing self-contained folder layout...
dotnet publish AiMonitor\AiMonitor.csproj ^
    -c Release ^
    -r win-x64 ^
    -p:PublishSingleFile=false ^
    -p:SelfContained=true ^
    -p:DebugType=none ^
    -p:DebugSymbols=false ^
    -o AIStatusMonitor-portable ^
    -nologo
if errorlevel 1 (
    echo.
    echo PUBLISH FAILED. Aborting.
    exit /b 1
)

echo.
echo [2/2] Zipping the portable folder...
powershell -NoProfile -Command "Compress-Archive -Path 'AIStatusMonitor-portable\*' -DestinationPath 'AIStatusMonitor-portable.zip' -CompressionLevel Optimal -Force"
if errorlevel 1 (
    echo.
    echo ZIP FAILED. Aborting.
    exit /b 1
)

echo.
echo ============================================================================
echo  Portable build complete.
echo.
dir AIStatusMonitor-portable.zip | findstr "AIStatusMonitor"
echo.
echo  Distribution: ship AIStatusMonitor-portable.zip
echo  User unzips into a folder and runs AIStatusMonitor.exe from inside it.
echo ============================================================================
endlocal
