@echo off
REM ============================================================================
REM AI Status Monitor — single self-contained .exe build
REM
REM Produces AiMonitor\publish\AIStatusMonitor.exe — ~72 MB, bundles the .NET
REM 10 runtime + WPF native libraries + every dependency. Runs on any
REM Windows 10/11 x64 machine without .NET preinstalled.
REM
REM Drop the resulting .exe into ..\..\release\<version>\ when satisfied.
REM ============================================================================

setlocal
cd /d "%~dp0"

echo.
echo [1/2] Restoring + building AiMonitor (Release)...
dotnet build AiMonitor\AiMonitor.csproj -c Release -nologo
if errorlevel 1 (
    echo.
    echo BUILD FAILED. Aborting.
    exit /b 1
)

echo.
echo [2/2] Publishing self-contained single-file .exe...
dotnet publish AiMonitor\AiMonitor.csproj ^
    -c Release ^
    -r win-x64 ^
    --self-contained true ^
    -p:PublishSingleFile=true ^
    -p:IncludeNativeLibrariesForSelfExtract=true ^
    -p:EnableCompressionInSingleFile=true ^
    -p:DebugType=none ^
    -p:DebugSymbols=false ^
    -o AiMonitor\publish ^
    -nologo
if errorlevel 1 (
    echo.
    echo PUBLISH FAILED. Aborting.
    exit /b 1
)

echo.
echo ============================================================================
echo  Build complete.
echo  Output: AiMonitor\publish\AIStatusMonitor.exe
echo.
dir AiMonitor\publish\AIStatusMonitor.exe | findstr "AIStatusMonitor"
echo.
echo  Next step: copy this .exe into ..\..\release\<version>\
echo ============================================================================
endlocal
