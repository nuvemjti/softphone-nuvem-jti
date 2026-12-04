param(
    [Parameter(Mandatory)][string] $SdkSource,
    [Parameter(Mandatory)][string] $StockAar,
    [Parameter(Mandatory)][string] $Ndk,
    [Parameter(Mandatory)][string] $Jdk,
    [Parameter(Mandatory)][string] $OutputAar
)

$ErrorActionPreference = 'Stop'
$source = (Resolve-Path -LiteralPath $SdkSource).Path
$stock = (Resolve-Path -LiteralPath $StockAar).Path
$output = [IO.Path]::GetFullPath($OutputAar)
if ($output -eq $stock) { throw 'O AAR original precisa de um caminho separado.' }
$repo = $source.Replace('\', '/')
$expectedCommit = '68c218e0c15a3845b818c231da7ead995378f93d'
$actualCommit = & git -c "safe.directory=$repo" -C $source rev-parse HEAD
if ($LASTEXITCODE -ne 0 -or $actualCommit -ne $expectedCommit) {
    throw 'Use o código-fonte da tag 5.5.45 do linphone-sdk.'
}

$bin = Join-Path (Resolve-Path -LiteralPath $Ndk).Path 'toolchains/llvm/prebuilt/windows-x86_64/bin'
$jar = Join-Path (Resolve-Path -LiteralPath $Jdk).Path 'bin/jar.exe'
$staging = Join-Path (Split-Path -Parent $output) ('camera2-build-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Force -Path $staging | Out-Null
$archive = Join-Path $staging 'capture-source.tar'
& git -c "safe.directory=$repo" -C $source archive --format=tar -o $archive HEAD msandroidcamera2/android-camera2-capture.cpp
if ($LASTEXITCODE -ne 0) { throw 'Falha ao extrair o plugin da versão fixada.' }
& tar.exe -xf $archive -C $staging
if ($LASTEXITCODE -ne 0) { throw 'Falha ao preparar o código-fonte do plugin.' }
$patch = Join-Path $PSScriptRoot 'camera2-single-output.patch'
& git -C $staging apply --no-index --unidiff-zero --ignore-space-change $patch
if ($LASTEXITCODE -ne 0) { throw 'Falha ao aplicar a correção Camera2.' }

[IO.Compression.ZipFile]::ExtractToDirectory($stock, (Join-Path $staging 'sdk'))
$jni = Join-Path $staging 'jni'
$targets = @{
    'arm64-v8a'   = 'aarch64-linux-android24'
    'armeabi-v7a' = 'armv7a-linux-androideabi24'
    'x86'         = 'i686-linux-android24'
    'x86_64'      = 'x86_64-linux-android24'
}
$cameraSource = Join-Path $staging 'msandroidcamera2/android-camera2-capture.cpp'
$entries = foreach ($abi in ($targets.Keys | Sort-Object)) {
    $stockLibraries = Join-Path $staging "sdk/jni/$abi"
    $abiOutput = Join-Path $jni $abi
    New-Item -ItemType Directory -Force -Path $abiOutput | Out-Null
    $plugin = Join-Path $abiOutput 'libmsandroidcamera2.so'
    & "$bin/clang++.exe" "--target=$($targets[$abi])" -std=c++17 -O2 -fPIC -shared `
        '-Wl,--no-undefined,-soname,libmsandroidcamera2.so,-z,max-page-size=16384' `
        "-I$source/mediastreamer2/include" "-I$source/ortp/include" "-I$source/bctoolbox/include" `
        "-L$stockLibraries" $cameraSource -lmediastreamer2 -lbctoolbox -lortp -lcamera2ndk -lmediandk -landroid -llog -o $plugin
    if ($LASTEXITCODE -ne 0) { throw "Falha ao compilar o plugin para $abi." }
    $headers = & "$bin/llvm-readelf.exe" --dyn-syms --program-headers $plugin
    if ($LASTEXITCODE -ne 0 -or -not ($headers -match 'libmsandroidcamera2_init') -or
        ($headers -match '^\s*LOAD\s+' | Where-Object { $_ -notmatch '\s0x4000\s*$' })) {
        throw "Símbolo de inicialização ou alinhamento ELF inválido para $abi."
    }
    "jni/$abi/libmsandroidcamera2.so"
}

$patched = Join-Path $staging 'linphone-camera2.aar'
Copy-Item -LiteralPath $stock -Destination $patched
Push-Location -LiteralPath $staging
try {
    & $jar --update --file $patched @entries
    if ($LASTEXITCODE -ne 0) { throw 'Falha ao empacotar o novo plugin no AAR.' }
} finally {
    Pop-Location
}
Copy-Item -LiteralPath $patched -Destination $output
Get-FileHash -LiteralPath $output -Algorithm SHA256
