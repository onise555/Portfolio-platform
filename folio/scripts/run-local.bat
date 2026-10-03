@echo off
rem Starts the API in Development with the values from folio\secrets.local.env, so the real
rem Telegram bot and SMTP are used. Then: node folio\scripts\seed-dev.mjs (first time only),
rem and the frontend with: cd folio-app && npx ng serve --port 4200
setlocal
set "ROOT=%~dp0.."
if not exist "%ROOT%\secrets.local.env" (
  echo secrets.local.env not found - run test-integrations.bat first.
  exit /b 1
)
for /f "usebackq eol=# tokens=1,* delims==" %%a in ("%ROOT%\secrets.local.env") do set "%%a=%%b"
set ASPNETCORE_ENVIRONMENT=Development
cd /d "%ROOT%"
dotnet run --project src\Folio.Api --no-launch-profile --urls http://localhost:5133
