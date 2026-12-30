#!/bin/sh
# Rebuilds ScipIA from its sources on Linux. The first time needs internet for Avalonia.
set -e
Folder=$(cd "$(dirname "$0")/.." && pwd)
dotnet publish "$Folder/Sources/ScipIA.User.Console" -c Release -o "$Folder/App" -p:UseAppHost=false -p:DebugType=none
dotnet publish "$Folder/Sources/ScipIA.User.Desktop" -c Release -r linux-x64 --self-contained false -o "$Folder/App/Linux" -p:DebugType=none
echo "ScipIA est pret."
