#!/usr/bin/env bash
set -euo pipefail
umask 077

: "${RUNNER_TEMP:?Execute no agente macOS da compilação}"
: "${APPLE_DISTRIBUTION_P12_BASE64:?Configure o certificado de distribuição}"
: "${APPLE_DISTRIBUTION_P12_PASSWORD:?Configure a senha do certificado}"
: "${APPLE_APPSTORE_PROFILE_BASE64:?Configure o perfil App Store Connect}"

cd -- "$(dirname -- "${BASH_SOURCE[0]}")"
bundle_id=br.com.nuvemjti.softphone
scratch=$(mktemp -d "${RUNNER_TEMP%/}/softphone-signing.XXXXXX")
keychain="$scratch/build.keychain-db"
installed_profile=
cleanup() {
    security delete-keychain "$keychain" >/dev/null 2>&1 || true
    if [[ -n "$installed_profile" ]]; then rm -f -- "$installed_profile"; fi
    rm -f -- "$scratch/distribution.p12" "$scratch/distribution.mobileprovision" "$scratch/profile.plist" "$scratch/export.plist"
    rm -f -- "$scratch/keychain-import.p12" "$scratch/wwdr-g3.cer" "$scratch/distribution-leaf.pem"
    rmdir "$scratch" 2>/dev/null || true
}
trap cleanup EXIT

printf '%s' "$APPLE_DISTRIBUTION_P12_BASE64" | base64 -D > "$scratch/distribution.p12"
printf '%s' "$APPLE_APPSTORE_PROFILE_BASE64" | base64 -D > "$scratch/distribution.mobileprovision"
security cms -D -i "$scratch/distribution.mobileprovision" > "$scratch/profile.plist"
read_profile() { /usr/libexec/PlistBuddy -c "Print :$1" "$scratch/profile.plist"; }
uuid=$(read_profile UUID)
team=$(read_profile TeamIdentifier:0)
app_identifier=$(read_profile Entitlements:application-identifier)
if [[ ! "$uuid" =~ ^[0-9A-Fa-f-]{36}$ || ! "$team" =~ ^[A-Z0-9]{10}$ ||
      "${app_identifier#*.}" != "$bundle_id" || "$(read_profile Entitlements:get-task-allow)" != false ]]; then
    printf '%s\n' 'O perfil de distribuição não corresponde ao softphone.' >&2
    exit 1
fi
if read_profile ProvisionedDevices >/dev/null 2>&1 || [[ "$(read_profile ProvisionsAllDevices 2>/dev/null || true)" == true ]]; then
    printf '%s\n' 'Use um perfil App Store Connect.' >&2
    exit 1
fi

profile_dir="$HOME/Library/Developer/Xcode/UserData/Provisioning Profiles"
mkdir -p "$profile_dir"
profile_path="$profile_dir/$uuid.mobileprovision"
if [[ -e "$profile_path" ]]; then
    printf '%s\n' 'O perfil já existe no agente. Use um agente descartável.' >&2
    exit 1
fi
cp "$scratch/distribution.mobileprovision" "$profile_path"
installed_profile=$profile_path

keychain_password=$(openssl rand -hex 24)
security create-keychain -p "$keychain_password" "$keychain"
security set-keychain-settings -lut 3600 "$keychain"
security unlock-keychain -p "$keychain_password" "$keychain"
# Rewrap the input for Apple's keychain importer without writing an unencrypted key to disk.
openssl3="$(brew --prefix openssl@3)/bin/openssl"
"$openssl3" pkcs12 -in "$scratch/distribution.p12" -clcerts -nokeys -passin env:APPLE_DISTRIBUTION_P12_PASSWORD \
    -out "$scratch/distribution-leaf.pem"
"$openssl3" pkcs12 -in "$scratch/distribution.p12" -nocerts -noenc -passin env:APPLE_DISTRIBUTION_P12_PASSWORD |
    "$openssl3" pkcs12 -export -in "$scratch/distribution-leaf.pem" -inkey /dev/stdin \
        -keypbe PBE-SHA1-3DES -certpbe PBE-SHA1-3DES -macalg sha1 \
        -passout env:APPLE_DISTRIBUTION_P12_PASSWORD -out "$scratch/keychain-import.p12"
curl --fail --silent --show-error --proto '=https' --output "$scratch/wwdr-g3.cer" \
    'https://www.apple.com/certificateauthority/AppleWWDRCAG3.cer'
security import "$scratch/wwdr-g3.cer" -k "$keychain"
security import "$scratch/keychain-import.p12" -k "$keychain" -P "$APPLE_DISTRIBUTION_P12_PASSWORD" -T /usr/bin/codesign
security set-key-partition-list -S apple-tool:,apple:,codesign: -s -k "$keychain_password" "$keychain" >/dev/null
security list-keychains -d user -s "$keychain"
security find-identity -v -p codesigning "$keychain" | grep -F 'Apple Distribution' >/dev/null
unset APPLE_DISTRIBUTION_P12_BASE64 APPLE_DISTRIBUTION_P12_PASSWORD APPLE_APPSTORE_PROFILE_BASE64 keychain_password

xcodegen generate --spec project.yml
archive="$PWD/.build/testflight/NuvemJTiSoftphone.xcarchive"
xcodebuild -project NuvemJTiSoftphone.xcodeproj -scheme NuvemJTiSoftphone \
    -configuration Release -destination 'generic/platform=iOS' -archivePath "$archive" \
    DEVELOPMENT_TEAM="$team" CODE_SIGN_STYLE=Manual CODE_SIGN_IDENTITY='Apple Distribution' \
    PROVISIONING_PROFILE_SPECIFIER="$uuid" archive
codesign --verify --deep --strict "$archive/Products/Applications/NuvemJTiSoftphone.app"
expected_version=$(awk -F '"' '/^[[:space:]]*MARKETING_VERSION:/ {print $2}' project.yml)
expected_build=$(awk -F '"' '/^[[:space:]]*CURRENT_PROJECT_VERSION:/ {print $2}' project.yml)

cat > "$scratch/export.plist" <<PLIST
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0"><dict>
    <key>method</key><string>app-store-connect</string>
    <key>destination</key><string>export</string>
    <key>generateAppStoreInformation</key><true/>
    <key>teamID</key><string>$team</string>
    <key>signingStyle</key><string>manual</string>
    <key>signingCertificate</key><string>Apple Distribution</string>
    <key>manageAppVersionAndBuildNumber</key><false/>
    <key>provisioningProfiles</key><dict><key>$bundle_id</key><string>$uuid</string></dict>
</dict></plist>
PLIST
xcodebuild -exportArchive -archivePath "$archive" -exportOptionsPlist "$scratch/export.plist" \
    -exportPath "$PWD/.build/testflight/export"
ipa="$PWD/.build/testflight/export/NuvemJTiSoftphone.ipa"
unzip -p "$ipa" 'Payload/NuvemJTiSoftphone.app/Info.plist' > "$scratch/exported-info.plist"
test "$(plutil -extract CFBundleShortVersionString raw "$scratch/exported-info.plist")" = "$expected_version"
test "$(plutil -extract CFBundleVersion raw "$scratch/exported-info.plist")" = "$expected_build"
for orientation in Portrait PortraitUpsideDown LandscapeLeft LandscapeRight; do
    /usr/libexec/PlistBuddy -c 'Print :UISupportedInterfaceOrientations~ipad' "$scratch/exported-info.plist" |
        grep -Eq "^[[:space:]]*UIInterfaceOrientation$orientation$"
done
