@echo off
REM =====================================================================
REM  Install frpc as a Windows service on the FACTORY (intranet) server.
REM  Requirements: frpc.exe + frpc.toml + nssm.exe in this folder.
REM  nssm download: https://nssm.cc/download  (nssm.exe in win64\x64)
REM  Run this script as Administrator.
REM
REM  Before running: edit frpc.toml -> serverAddr = cloud public IP
REM =====================================================================
setlocal
cd /d "%~dp0"

if not exist "frpc.exe"  ( echo [ERROR] frpc.exe not found in %CD% & pause & exit /b 1 )
if not exist "frpc.toml" ( echo [ERROR] frpc.toml not found in %CD% & pause & exit /b 1 )
if not exist "nssm.exe"  ( echo [ERROR] nssm.exe not found. Download from https://nssm.cc/download & pause & exit /b 1 )

findstr /c:"1.2.3.4" frpc.toml >nul
if not errorlevel 1 (
    echo [ERROR] frpc.toml still contains placeholder 1.2.3.4
    echo         Edit serverAddr to the cloud public IP first.
    pause
    exit /b 1
)

set SVC=frpc

sc query %SVC% >nul 2>&1
if not errorlevel 1 (
    echo [INFO] service %SVC% already exists, removing old one...
    nssm stop %SVC% >nul 2>&1
    nssm remove %SVC% confirm >nul 2>&1
    timeout /t 2 >nul
)

echo [INFO] installing service %SVC% ...
nssm install %SVC% "%CD%\frpc.exe" -c "%CD%\frpc.toml"
nssm set %SVC% AppDirectory "%CD%"
nssm set %SVC% Start SERVICE_AUTO_START
nssm set %SVC% DisplayName "FRP Client (factory tunnel)"
nssm set %SVC% Description "Outbound tunnel to cloud gateway"
nssm set %SVC% AppStdout "%CD%\frpc.out.log"
nssm set %SVC% AppStderr "%CD%\frpc.err.log"
nssm set %SVC% AppRotateFiles 1
nssm set %SVC% AppRotateBytes 5242880

nssm start %SVC%
timeout /t 3 >nul

sc query %SVC% | findstr /i "RUNNING" >nul
if errorlevel 1 (
    echo [WARN] service installed but not running. Check frpc.err.log
) else (
    echo [OK] frpc is running. Check C:\frp\frpc.log for "start proxy success"
)

echo.
echo Verify tunnel:
echo   1. on this machine: netstat -ano ^| findstr 7001   (ESTABLISHED expected)
echo   2. on cloud: open http://127.0.0.1:7500 behind the login page
echo   3. from 4G phone: https://your-domain
pause
