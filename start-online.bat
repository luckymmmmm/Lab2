@echo off
where cloudflared >nul 2>nul || (echo Install first: winget install --id Cloudflare.cloudflared & pause & exit /b 1)
cd /d "%~dp0LanChat.Web"
set ASPNETCORE_ENVIRONMENT=Production
start "LanChat server" cmd /k dotnet run -c Release --no-launch-profile --urls http://localhost:5171
cloudflared tunnel --url http://localhost:5171
pause
