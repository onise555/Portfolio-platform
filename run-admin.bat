@echo off
rem One double-click: the API, the dev data, the front end, and the browser on /admin/login.
rem Needs .NET 8 SDK and Node 20+ on PATH. Secrets (folio\secrets.local.env) are optional:
rem without them Telegram and SMTP stay switched off, everything else works.
setlocal
set "ROOT=%~dp0"
cd /d "%ROOT%"

if exist "folio\secrets.local.env" (
  for /f "usebackq eol=# tokens=1,* delims==" %%a in ("folio\secrets.local.env") do set "%%a=%%b"
)
set ASPNETCORE_ENVIRONMENT=Development

echo [1/4] API on http://localhost:5133 (its own window)
start "Folio API" cmd /k "cd /d "%ROOT%folio" && dotnet run --project src\Folio.Api --no-launch-profile --urls http://localhost:5133"

echo        waiting for the API...
:wait
timeout /t 3 /nobreak >nul
curl -s -o nul http://localhost:5133/swagger/v1/swagger.json || goto wait

echo [2/4] dev data (skipped when the portfolio already exists)
node folio\scripts\seed-dev.mjs --add-missing

if not exist "folio-app\node_modules" (
  echo [3/4] npm install (first time only)
  cd /d "%ROOT%folio-app" && call npm install && cd /d "%ROOT%"
) else (
  echo [3/4] npm packages present
)

echo [4/4] front end on http://localhost:4200 (its own window)
start "Folio front end" cmd /k "cd /d "%ROOT%folio-app" && npx ng serve --port 4200"
timeout /t 25 /nobreak >nul
start "" http://localhost:4200/admin/login
echo.
echo Sign in: onise@example.com / correct horse battery staple
echo Close the two windows to stop.
endlocal
