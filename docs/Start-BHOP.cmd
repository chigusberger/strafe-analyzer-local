@echo off
setlocal
cd /d "C:\CSS_BHOP" || goto missing
if not exist "srcds.exe" goto missing
if not exist "cstrike\addons\sourcemod\plugins\strafe_local.smx" goto missing
if not exist "cstrike\maps\bhop_bfur.bsp" goto missing
echo Strafe Analyzer Local - CS:S x64 with local BHOP server
echo Close the old server first. Use quit in its server console.
echo In the new server console check: sm plugins info strafe_local
".\srcds.exe" -console -game cstrike -insecure -nomaster -tickrate 100 -port 27015 -maxplayers 16 +sv_lan 1 +map bhop_bfur
if errorlevel 1 pause
exit /b
:missing
echo Check C:\CSS_BHOP, srcds.exe, strafe_local.smx and bhop_bfur.bsp.
pause
exit /b 1
