@echo off
rem Tests the Telegram bot and SMTP from this machine and writes folio\secrets.local.env.
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0test-integrations.ps1"
pause
