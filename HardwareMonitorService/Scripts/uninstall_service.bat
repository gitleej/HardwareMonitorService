@echo off
set SERVICE_NAME=HardwareMonitorService

sc stop %SERVICE_NAME%
timeout /t 2 /nobreak >nul
sc delete %SERVICE_NAME%

pause