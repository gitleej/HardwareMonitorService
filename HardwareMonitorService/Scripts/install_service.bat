@echo off
set SERVICE_NAME=HardwareMonitorService
set EXE_PATH=%~dp0..\HardwareMonitorService.exe

sc create %SERVICE_NAME% binPath= "%EXE_PATH%" start= auto
sc description %SERVICE_NAME% "Intel CPU and motherboard temperature monitoring service"
sc failure %SERVICE_NAME% reset= 0 actions= restart/5000/restart/5000/restart/5000
sc start %SERVICE_NAME%

pause