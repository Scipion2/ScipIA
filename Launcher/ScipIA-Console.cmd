@echo off
rem Opens the text interface of ScipIA.
setlocal
set "Dotnet=dotnet"
if exist "%~dp0..\App\dotnet\dotnet.exe" set "Dotnet=%~dp0..\App\dotnet\dotnet.exe"
"%Dotnet%" "%~dp0..\App\ScipIA.User.Console.dll" %*
if errorlevel 1 pause
