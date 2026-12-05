@echo off
REM =====================================================================
REM  Install frps as a Windows service on the CLOUD server.
REM  Requirements: frps.exe + frps.toml + nssm.exe in this folder.
REM  nssm download: https://nssm.cc/download  (nssm.exe in win64\x64)
REM  Run this script as Administrator.
REM =====================================================================
setlocal
cd /d "%~dp0"

if not exist "frps.exe"  ( echo [ERROR] frps.exe not found in %CD% & pause & exit /b 1 )
if not exist "frps.toml" ( echo [ERROR] frps.toml not found in %CD% & pause & exit /b 1 )
if not exist "nssm.exe"  ( echo [ERROR] nssm.exe not found. Download from https://nssm.cc/download & pause & exit /b 1 )

set SVC=frps

sc query %SVC% >nul 2>&1
if not errorlevel 1 (
    echo [INFO] service %SVC% already exists, removing old one...
    nssm stop %SVC% >nul 2>&1
    nssm remove %SVC% confirm >nul 2>&1
    timeout /t 2 >nul
)

echo [INFO] installing service %SVC% ...
nssm install %SVC% "%CD%\frps.exe" -c "%CD%\frps.toml"
nssm set %SVC% AppDirectory "%CD%"
nssm set %SVC% Start SERVICE_AUTO_START
nssm set %SVC% DisplayName "FRP Server (cloud gateway)"
nssm set %SVC% Description "Tunnel gateway for on-site monitoring system"
nssm set %SVC% AppStdout "%CD%\frps.out.log"
nssm set %SVC% AppStderr "%CD%\frps.err.log"
nssm set %SVC% AppRotateFiles 1
nssm set %SVC% AppRotateBytes 5242880

nssm start %SVC%
timeout /t 3 >nul

sc query %SVC% | findstr /i "RUNNING" >nul
if errorlevel 1 (
    echo [WARN] service installed but not running. Check frps.err.log
) else (
    echo [OK] frps is running.
    echo      Dashboard: http://127.0.0.1:7500
)

echo.
echo Remember to open these ports in the cloud security group:
echo   443/tcp  - public, for phones and WeChat
echo   7001/tcp - only the factory egress IP (frpc connects here)
pause
