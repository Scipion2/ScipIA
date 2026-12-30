@echo off
rem Rebuilds ScipIA from its sources on Windows. The first time needs internet for Avalonia.
setlocal
set "Root=%~dp0.."
dotnet publish "%Root%\Sources\ScipIA.User.Console" -c Release -o "%Root%\App" -p:UseAppHost=false -p:DebugType=none || goto :Failed
dotnet publish "%Root%\Sources\ScipIA.User.Desktop" -c Release -r win-x64 --self-contained false -o "%Root%\App\Windows" -p:DebugType=none || goto :Failed
dotnet publish "%Root%\Sources\ScipIA.Launcher" -c Release -r win-x64 --self-contained false -o "%Root%\Launcher" -p:DebugType=none || goto :Failed
echo.
echo ScipIA est pret.
pause
exit /b 0
:Failed
echo.
echo La compilation a echoue. Copie le texte ci-dessus.
pause
exit /b 1
