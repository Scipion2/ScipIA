#!/bin/sh
# Starts ScipIA on Linux. "scipia.sh console" opens the text interface.
Folder=$(cd "$(dirname "$0")/.." && pwd)
if [ "$1" = "console" ] || [ ! -f "$Folder/App/Linux/ScipIA.User.Desktop.dll" ]; then
    [ "$1" = "console" ] && shift
    exec dotnet "$Folder/App/ScipIA.User.Console.dll" "$@"
fi
exec dotnet "$Folder/App/Linux/ScipIA.User.Desktop.dll"
