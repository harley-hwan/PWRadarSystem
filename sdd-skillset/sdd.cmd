@echo off
rem SDD harness launcher. Usage: sdd.cmd help
rem -ExecutionPolicy Bypass applies to this one run only; the system policy is not changed.
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0sdd.ps1" %*
exit /b %ERRORLEVEL%
