#!/bin/sh
# Prepares the files of a GitHub release: Preparer-Version.sh INSTALLER_EXE PHONE_APK TARGET_FOLDER "NOTES"
# Cles/mise-a-jour.pem signs the version. This key is never published.
set -e
Folder=$(cd "$(dirname "$0")/.." && pwd)
Version=$(sed -n 's/.*<Version>\(.*\)<\/Version>.*/\1/p' "$Folder/Directory.Build.props")
mkdir -p "$3"
cp "$1" "$3/ScipIA-Installateur.exe"
cp "$2" "$3/ScipIA.apk"
Notes=$(printf '%s' "$4" | python3 -c 'import json,sys;print(json.dumps(sys.stdin.read()))')
Size=$(wc -c < "$1" | tr -d ' ')
Hash=$(sha256sum "$1" | cut -d' ' -f1)
printf '{"Version":"%s","Notes":%s,"Installer":{"FileName":"ScipIA-Installateur.exe","Size":%s,"Hash":"%s"}}' "$Version" "$Notes" "$Size" "$Hash" > "$3/version.json"
openssl dgst -sha256 -sign "$Folder/Cles/mise-a-jour.pem" "$3/version.json" | base64 -w0 > "$3/version.sig"
echo "Version $Version prete dans $3 : publier ces quatre fichiers sous le nom v$Version."
