@echo off
rem Runs every ScipIA test on Windows.
setlocal
dotnet run --project "%~dp0..\Tests\ScipIA.Tests" -c Release
dotnet run --project "%~dp0..\Tests\ScipIA.User.Tests" -c Release
dotnet run --project "%~dp0..\Tests\ScipIA.Phone.Tests" -c Release
echo.
pause
