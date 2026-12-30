#!/bin/sh
# Builds the Windows installer on Linux: Creer-Installateur.sh RUNTIME_ZIP TARGET_EXE
# RUNTIME_ZIP is the official dotnet-runtime-10.x-win-x64.zip of Microsoft, checked against its published hash.
set -e
Folder=$(cd "$(dirname "$0")/.." && pwd)
Content=$(mktemp -d)
Version=$(sed -n 's/.*<Version>\(.*\)<\/Version>.*/\1/p' "$Folder/Directory.Build.props")

for Item in App Launcher Sources Tests ScipIA.root LISEZMOI.md Directory.Build.props; do
    cp -r "$Folder/$Item" "$Content/"
done

# The key that signs the phone application stays out of the installer
mkdir -p "$Content/Telephone" "$Content/App/dotnet"
cp "$Folder/Telephone/ScipIA.apk" "$Content/Telephone/"
unzip -q "$1" -d "$Content/App/dotnet"

cd "$Folder/Installation"
makensis -V2 "-DVERSION=$Version" "-DCONTENT=$Content" "-DTARGET=$2" ScipIA.nsi
rm -r "$Content"
echo "$2"
