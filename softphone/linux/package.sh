#!/bin/bash
set -euo pipefail

source_dir=$(cd -- "$(dirname -- "$0")" && pwd)
out=$(realpath -m -- "${1:?Indique o diretório de saída}")
version=0.4.31
scratch=$(mktemp -d)
trap 'rm -rf -- "$scratch"' EXIT
umask 022
root="$scratch/root"
mkdir -p "$out" "$root/DEBIAN"
install -Dm644 "$source_dir/NuvemJTi.Softphone.exe" "$root/opt/nuvemjti-softphone/bin/NuvemJTi.Softphone.exe"
install -Dm644 "$source_dir/NuvemJTi.Softphone.exe.config" "$root/opt/nuvemjti-softphone/bin/NuvemJTi.Softphone.exe.config"
install -Dm644 "$source_dir/camera-off.jpg" "$root/opt/nuvemjti-softphone/bin/camera-off.jpg"
install -Dm755 "$source_dir/nuvemjti-softphone" "$root/usr/bin/nuvemjti-softphone"
install -Dm644 "$source_dir/nuvemjti-softphone.desktop" "$root/usr/share/applications/nuvemjti-softphone.desktop"
install -Dm644 "$source_dir/application.png" "$root/usr/share/icons/hicolor/256x256/apps/nuvemjti-softphone.png"
cat > "$root/DEBIAN/control" <<CONTROL
Package: nuvemjti-softphone
Version: $version
Section: comm
Priority: optional
Architecture: amd64
Maintainer: Nuvem JTi
Depends: mono-runtime, libmono-system-windows-forms4.0-cil, libmono-system-web-extensions4.0-cil, libmono-system-net-http4.0-cil, libgdiplus, liblinphone10 (>= 5.1), linphone-common, libbctoolbox1, ca-certificates
Description: Softphone Nuvem JTi
 Telefone do PABX com discador, chamadas e contatos.
CONTROL
dpkg-deb --root-owner-group --build "$root" "$out/NuvemJTi-Softphone-Linux-amd64.deb"
if [[ ${PACKAGE_FORMATS:-both} == deb ]]; then exit 0; fi

mkdir -p "$scratch"/rpm/{BUILD,BUILDROOT,RPMS,SOURCES,SPECS,SRPMS}
tar -czf "$scratch/rpm/SOURCES/softphone.tar.gz" -C "$root" usr opt
cat > "$scratch/rpm/SPECS/softphone.spec" <<SPEC
Name: nuvemjti-softphone
Version: $version
Release: 1
Summary: Softphone Nuvem JTi
License: AGPL-3.0-only
BuildArch: x86_64
Requires: mono-core, mono-winforms, mono-web, libgdiplus, ca-certificates
Requires: liblinphone.so.10()(64bit), libbctoolbox.so.1()(64bit)
Source0: softphone.tar.gz

%description
Telefone do PABX com discador, chamadas e contatos.

%install
mkdir -p %{buildroot}
tar -xzf %{SOURCE0} -C %{buildroot}

%files
/opt/nuvemjti-softphone
/usr/bin/nuvemjti-softphone
/usr/share/applications/nuvemjti-softphone.desktop
/usr/share/icons/hicolor/256x256/apps/nuvemjti-softphone.png
SPEC
"${RPMBUILD:-rpmbuild}" --define "_topdir $scratch/rpm" --define '__os_install_post %{nil}' --define '_build_id_links none' -bb "$scratch/rpm/SPECS/softphone.spec"
install -m644 "$scratch/rpm/RPMS/x86_64/nuvemjti-softphone-$version-1.x86_64.rpm" "$out/NuvemJTi-Softphone-Linux-x86_64.rpm"
