#!/usr/bin/env bash
set -euo pipefail

if [[ "$(uname -s)" != Darwin ]]; then
    printf '%s\n' 'A compilação para iPhone deve rodar no macOS com Xcode.' >&2
    exit 1
fi

for tool in xcodegen xcodebuild; do
    if ! command -v "$tool" >/dev/null; then
        printf 'Ferramenta ausente: %s\n' "$tool" >&2
        exit 1
    fi
done

cd -- "$(dirname -- "${BASH_SOURCE[0]}")"
xcodebuild -version
xcodegen generate --spec project.yml
xcodebuild \
    -project NuvemJTiSoftphone.xcodeproj \
    -scheme NuvemJTiSoftphone \
    -configuration Release \
    -destination 'generic/platform=iOS' \
    -derivedDataPath .build/xcode \
    CODE_SIGNING_ALLOWED=NO \
    build
