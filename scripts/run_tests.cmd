@echo off
setlocal EnableExtensions EnableDelayedExpansion

set "REPO_ROOT=%~dp0.."
pushd "%REPO_ROOT%" || exit /b 1

set "NO_BUILD=0"
set "TEST_ARGS="
:parse_args
if "%~1"=="" goto :args_done
if /i "%~1"=="--no-build" (
    set "NO_BUILD=1"
) else (
    set "TEST_ARGS=!TEST_ARGS! %1"
)
shift
goto :parse_args
:args_done

set "CSC=C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
set "WPF_DIR=C:\Windows\Microsoft.NET\Framework64\v4.0.30319\WPF"
set "BUILD_DIR=%CD%\build"

if "!NO_BUILD!"=="0" (
    call "%CD%\scripts\build.cmd"
    if !ERRORLEVEL! NEQ 0 (
        echo [ERROR] Pre-test build failed.
        popd
        exit /b !ERRORLEVEL!
    )
)

if not exist "%BUILD_DIR%\BraltiDNS.Core.dll" (
    echo [ERROR] Missing build\BraltiDNS.Core.dll. Run scripts\build.cmd first.
    popd
    exit /b 1
)

if not exist "%CD%\tests" (
    echo [ERROR] Tests directory not found.
    popd
    exit /b 1
)

set "TEST_RSP=%BUILD_DIR%\_tests.rsp"
if exist "%TEST_RSP%" del /f /q "%TEST_RSP%"

set "TEST_COUNT=0"
for /r "%CD%\tests" %%F in (*.cs) do (
    echo "%%~fF">> "%TEST_RSP%"
    set /a TEST_COUNT+=1
)

if !TEST_COUNT! EQU 0 (
    echo [ERROR] No test source files found under tests\.
    del /f /q "%TEST_RSP%" 2>nul
    popd
    exit /b 1
)

if exist "%BUILD_DIR%\BraltiDnsService.exe" echo /r:"%BUILD_DIR%\BraltiDnsService.exe">> "%TEST_RSP%"
if exist "%BUILD_DIR%\BraltiDNS.exe" echo /r:"%BUILD_DIR%\BraltiDNS.exe">> "%TEST_RSP%"

echo [TEST] Compiling build\BraltiDNS.Tests.exe ...
"%CSC%" /nologo /target:exe /platform:x64 /optimize+ /warnaserror+ /codepage:65001 /utf8output ^
    /out:"%BUILD_DIR%\BraltiDNS.Tests.exe" ^
    /r:"%BUILD_DIR%\BraltiDNS.Core.dll" ^
    /r:System.dll ^
    /r:System.Core.dll ^
    /r:System.Runtime.Serialization.dll ^
    /r:System.ServiceProcess.dll ^
    /r:System.Xaml.dll ^
    /r:"%WPF_DIR%\WindowsBase.dll" ^
    /r:"%WPF_DIR%\PresentationCore.dll" ^
    /r:"%WPF_DIR%\PresentationFramework.dll" ^
    /r:System.Windows.Forms.dll ^
    /r:System.Drawing.dll ^
    @"%TEST_RSP%"
set "RC=!ERRORLEVEL!"
del /f /q "%TEST_RSP%" 2>nul
if !RC! NEQ 0 (
    echo [ERROR] Failed to compile BraltiDNS.Tests.exe ^(exit !RC!^).
    popd
    exit /b !RC!
)

echo [TEST] Running build\BraltiDNS.Tests.exe ...
"%BUILD_DIR%\BraltiDNS.Tests.exe"!TEST_ARGS!
set "RC=!ERRORLEVEL!"
popd
exit /b !RC!
