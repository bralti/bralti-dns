@echo off
setlocal EnableExtensions EnableDelayedExpansion

set "REPO_ROOT=%~dp0.."
pushd "%REPO_ROOT%" || exit /b 1

set "CORE_ONLY=0"
:parse_args
if "%~1"=="" goto :args_done
if /i "%~1"=="--core-only" set "CORE_ONLY=1"
shift
goto :parse_args
:args_done

set "CSC=C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
set "WPF_DIR=C:\Windows\Microsoft.NET\Framework64\v4.0.30319\WPF"
set "BUILD_DIR=%CD%\build"

if not exist "%CSC%" (
    echo [ERROR] C# 5 compiler not found at "%CSC%".
    popd
    exit /b 1
)

if not exist "%BUILD_DIR%" mkdir "%BUILD_DIR%"

REM ========================================================================
REM 1. Build BraltiDNS.Core.dll
REM ========================================================================
echo [BUILD] Compiling build\BraltiDNS.Core.dll ...
set "CORE_RSP=%BUILD_DIR%\_core.rsp"
if exist "%CORE_RSP%" del /f /q "%CORE_RSP%"

set "CORE_COUNT=0"
for /r "%CD%\src_app\BraltiDNS.Core" %%F in (*.cs) do (
    echo "%%~fF">> "%CORE_RSP%"
    set /a CORE_COUNT+=1
)

if !CORE_COUNT! EQU 0 (
    echo [ERROR] No source files found under src_app\BraltiDNS.Core.
    goto :fail
)

"%CSC%" /nologo /target:library /platform:x64 /optimize+ /warnaserror+ /codepage:65001 /utf8output ^
    /out:"%BUILD_DIR%\BraltiDNS.Core.dll" ^
    /r:System.dll ^
    /r:System.Core.dll ^
    /r:System.Runtime.Serialization.dll ^
    /r:System.ServiceProcess.dll ^
    @"%CORE_RSP%"
set "RC=!ERRORLEVEL!"
del /f /q "%CORE_RSP%" 2>nul
if !RC! NEQ 0 (
    echo [ERROR] Failed to compile BraltiDNS.Core.dll ^(exit !RC!^).
    goto :fail
)
echo [OK] build\BraltiDNS.Core.dll

if "!CORE_ONLY!"=="1" goto :copy_assets

REM ========================================================================
REM 2. Build BraltiDnsService.exe
REM ========================================================================
echo [BUILD] Compiling build\BraltiDnsService.exe ...
set "SVC_RSP=%BUILD_DIR%\_service.rsp"
if exist "%SVC_RSP%" del /f /q "%SVC_RSP%"

set "SVC_COUNT=0"
if exist "%CD%\src_app\BraltiDNS.Service" (
    for /r "%CD%\src_app\BraltiDNS.Service" %%F in (*.cs) do (
        echo "%%~fF">> "%SVC_RSP%"
        set /a SVC_COUNT+=1
    )
)

if !SVC_COUNT! EQU 0 (
    echo [ERROR] No source files found under src_app\BraltiDNS.Service. Use --core-only for Wave 1 builds.
    goto :fail
)

set "SVC_MANIFEST=%CD%\src_app\BraltiDNS.Service\app.manifest"
if exist "%SVC_MANIFEST%" echo /win32manifest:"%SVC_MANIFEST%">> "%SVC_RSP%"

"%CSC%" /nologo /target:exe /platform:x64 /optimize+ /warnaserror+ /codepage:65001 /utf8output ^
    /out:"%BUILD_DIR%\BraltiDnsService.exe" ^
    /r:"%BUILD_DIR%\BraltiDNS.Core.dll" ^
    /r:System.dll ^
    /r:System.Core.dll ^
    /r:System.Runtime.Serialization.dll ^
    /r:System.ServiceProcess.dll ^
    @"%SVC_RSP%"
set "RC=!ERRORLEVEL!"
del /f /q "%SVC_RSP%" 2>nul
if !RC! NEQ 0 (
    echo [ERROR] Failed to compile BraltiDnsService.exe ^(exit !RC!^).
    goto :fail
)
echo [OK] build\BraltiDnsService.exe

REM ========================================================================
REM 3. Build BraltiDNS.exe (WPF SoftwareOnly + Tray)
REM ========================================================================
echo [BUILD] Compiling build\BraltiDNS.exe ...
set "UI_RSP=%BUILD_DIR%\_ui.rsp"
if exist "%UI_RSP%" del /f /q "%UI_RSP%"

set "UI_COUNT=0"
if exist "%CD%\src_app\BraltiDNS.UI" (
    for /r "%CD%\src_app\BraltiDNS.UI" %%F in (*.cs) do (
        echo "%%~fF">> "%UI_RSP%"
        set /a UI_COUNT+=1
    )
)

if !UI_COUNT! EQU 0 (
    echo [ERROR] No source files found under src_app\BraltiDNS.UI.
    goto :fail
)

set "UI_MANIFEST=%CD%\src_app\BraltiDNS.UI\app.manifest"
if exist "%UI_MANIFEST%" echo /win32manifest:"%UI_MANIFEST%">> "%UI_RSP%"

set "UI_ICON=%CD%\src\icon.ico"
if exist "%UI_ICON%" echo /win32icon:"%UI_ICON%">> "%UI_RSP%"

"%CSC%" /nologo /target:winexe /platform:x64 /optimize+ /warnaserror+ /codepage:65001 /utf8output ^
    /out:"%BUILD_DIR%\BraltiDNS.exe" ^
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
    @"%UI_RSP%"
set "RC=!ERRORLEVEL!"
del /f /q "%UI_RSP%" 2>nul
if !RC! NEQ 0 (
    echo [ERROR] Failed to compile BraltiDNS.exe ^(exit !RC!^).
    goto :fail
)
echo [OK] build\BraltiDNS.exe

REM ========================================================================
REM 4. Copy Engine Binaries (x86_64) & License Notices
REM ========================================================================
:copy_assets
if not exist "%BUILD_DIR%\x86_64" mkdir "%BUILD_DIR%\x86_64"
if exist "%CD%\x86_64\*" (
    xcopy /y /q "%CD%\x86_64\*" "%BUILD_DIR%\x86_64\" >nul
    if !ERRORLEVEL! NEQ 0 (
        echo [ERROR] Failed to copy x86_64 engine binaries.
        goto :fail
    )
)

if exist "%CD%\LICENSE" copy /y "%CD%\LICENSE" "%BUILD_DIR%\LICENSE" >nul
if exist "%CD%\NOTICE" copy /y "%CD%\NOTICE" "%BUILD_DIR%\NOTICE" >nul

if not exist "%BUILD_DIR%\licenses" mkdir "%BUILD_DIR%\licenses"
if exist "%CD%\licenses\*" (
    xcopy /y /q "%CD%\licenses\*" "%BUILD_DIR%\licenses\" >nul
    if !ERRORLEVEL! NEQ 0 (
        echo [ERROR] Failed to copy license notices.
        goto :fail
    )
)

echo [SUCCESS] Build completed cleanly.
popd
exit /b 0

:fail
if exist "%BUILD_DIR%\_core.rsp" del /f /q "%BUILD_DIR%\_core.rsp" 2>nul
if exist "%BUILD_DIR%\_service.rsp" del /f /q "%BUILD_DIR%\_service.rsp" 2>nul
if exist "%BUILD_DIR%\_ui.rsp" del /f /q "%BUILD_DIR%\_ui.rsp" 2>nul
popd
exit /b 1
