param(
    [Parameter(Mandatory)] [string] $Sdk,
    [Parameter(Mandatory)] [string] $Output,
    [Parameter(Mandatory)] [string] $Wix,
    [version] $Version = '0.4.5',
    [switch] $VoiceOnly,
    [string] $VideoRuntime,
    [string] $SignTool,
    [ValidatePattern('^[a-fA-F0-9]{40}$')] [string] $SigningThumbprint,
    [uri] $TimestampUrl,
    [switch] $MachineCertificate
)
$ErrorActionPreference = 'Stop'
$Wix = (Resolve-Path -LiteralPath $Wix).Path
if ($Version.Build -lt 0 -or $Version.Revision -ne -1) { throw 'Use uma versão no formato major.minor.build.' }
$signingRequested = $SignTool -or $SigningThumbprint -or $TimestampUrl -or $MachineCertificate
if ($signingRequested) {
    if (!$SignTool -or !$SigningThumbprint -or !$TimestampUrl -or $TimestampUrl.Scheme -ne 'https') {
        throw 'Informe SignTool, SigningThumbprint e TimestampUrl (HTTPS) para assinar.'
    }
    $SignTool = (Resolve-Path -LiteralPath $SignTool).Path
    $store = if ($MachineCertificate) { 'Cert:/LocalMachine/My' } else { 'Cert:/CurrentUser/My' }
    $certificate = Get-Item -LiteralPath "$store/$SigningThumbprint" -ErrorAction Stop
    if (!$certificate.HasPrivateKey -or $certificate.NotBefore -gt (Get-Date) -or $certificate.NotAfter -le (Get-Date)) {
        throw 'O certificado de assinatura deve estar válido e ter uma chave privada acessível.'
    }
}

function Set-ReleaseSignature([string] $File) {
    $signOptions = @('sign', '/sha1', $SigningThumbprint, '/fd', 'SHA256',
        '/tr', $TimestampUrl.AbsoluteUri, '/td', 'SHA256')
    if ($MachineCertificate) { $signOptions += '/sm' }
    & $SignTool @signOptions $File | Out-Host
    if ($LASTEXITCODE -ne 0) { throw "Falha ao assinar $File." }
    & $SignTool verify /pa /all /tw $File | Out-Host
    if ($LASTEXITCODE -ne 0) { throw "Falha ao validar a assinatura e o carimbo de tempo de $File." }
}

$csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$Sdk = (Resolve-Path -LiteralPath $Sdk).Path
if (!(Test-Path -LiteralPath (Join-Path $Sdk 'bin/liblinphone.dll'))) { throw 'SDK x64 da Liblinphone ausente.' }
if (!$VoiceOnly) {
    if (!$VideoRuntime) { throw 'Informe -VideoRuntime com libEGL.dll, libGLESv2.dll e LICENSE da distribuição gráfica x64.' }
    $VideoRuntime = (Resolve-Path -LiteralPath $VideoRuntime).Path
    foreach ($file in @('libEGL.dll', 'libGLESv2.dll', 'LICENSE')) {
        if (!(Test-Path -LiteralPath (Join-Path $VideoRuntime $file) -PathType Leaf)) {
            throw "Dependência de vídeo ausente em VideoRuntime: $file"
        }
    }
}
$null = New-Item -ItemType Directory -Force -Path $Output
$Output = (Resolve-Path -LiteralPath $Output).Path
$stage = Join-Path $Output ('payload-' + [Guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $stage
$bin = Join-Path $stage 'bin'
$null = New-Item -ItemType Directory -Path $bin
$app = Join-Path $bin 'NuvemJTi.Softphone.exe'
$setup = Join-Path $Output "NuvemJTi-Softphone-$Version-x64.msi"
$versionSource = Join-Path $stage 'BuildVersion.cs'
Set-Content -LiteralPath $versionSource -Encoding ascii -Value "[assembly: System.Reflection.AssemblyInformationalVersion(`"$Version`")]"

$sources = Get-ChildItem $PSScriptRoot -Filter '*.cs' | Where-Object Name -ne 'Installer.cs' | Select-Object -ExpandProperty FullName
$light = (Resolve-Path (Join-Path $PSScriptRoot '../assets/logo-light.png')).Path
$dark = (Resolve-Path (Join-Path $PSScriptRoot '../assets/logo-dark.png')).Path
$icon = (Resolve-Path (Join-Path $PSScriptRoot 'app.ico')).Path
$features = @()
if ($VoiceOnly) { $features += '/define:VOICE_ONLY' }
& $csc /nologo /codepage:65001 /platform:x64 /target:winexe /optimize+ "/out:$app" "/win32icon:$icon" "/resource:$light,logo-light.png" "/resource:$dark,logo-dark.png" '/reference:System.Windows.Forms.dll,System.Drawing.dll,System.Web.dll,System.Web.Extensions.dll,System.Security.dll,System.Net.Http.dll' @features @sources $versionSource
if ($LASTEXITCODE) { throw 'Falha na compilação do cliente Windows.' }
if ($signingRequested) { Set-ReleaseSignature $app }
Copy-Item -LiteralPath (Join-Path $PSScriptRoot '../assets/camera-off.jpg') -Destination $bin
Get-ChildItem -LiteralPath (Join-Path $Sdk 'bin') -Filter '*.dll' -File |
    Where-Object { $_.Name -notmatch '^(Qt|liblinphone\+\+|crashpad)' } |
    Copy-Item -Destination $bin
if (!$VoiceOnly) {
    foreach ($file in @('libEGL.dll', 'libGLESv2.dll')) {
        Copy-Item -LiteralPath (Join-Path $VideoRuntime $file) -Destination $bin
    }
    Copy-Item -LiteralPath (Join-Path $VideoRuntime 'LICENSE') -Destination (Join-Path $bin 'video-runtime-license.txt')
    $notices = Join-Path $VideoRuntime 'LICENSES.chromium.html'
    if (Test-Path -LiteralPath $notices -PathType Leaf) {
        Copy-Item -LiteralPath $notices -Destination (Join-Path $bin 'video-runtime-notices.html')
    }
}
$media = Join-Path $stage 'lib/mediastreamer/plugins'
$null = New-Item -ItemType Directory -Force -Path $media
Get-ChildItem -Path (Join-Path $Sdk 'lib/mediastreamer/plugins/*.dll') |
    Where-Object { $_.Name -notin @('libmsopenh264.dll', 'libmsqogl.dll') } |
    Copy-Item -Destination $media
$share = Join-Path $stage 'share'
$null = New-Item -ItemType Directory -Path $share
Copy-Item -LiteralPath (Join-Path $Sdk 'share/linphone'), (Join-Path $Sdk 'share/sounds'), (Join-Path $Sdk 'share/belr') -Recurse -Destination $share
$manifest = Join-Path $Output "files-$($stage | Split-Path -Leaf).wxs"
& (Join-Path $PSScriptRoot 'package-files.ps1') -Payload $stage -Manifest $manifest
$productObject = [IO.Path]::ChangeExtension($manifest, 'product.wixobj')
$filesObject = [IO.Path]::ChangeExtension($manifest, 'wixobj')
$productSource = Join-Path $PSScriptRoot 'installer.wxs'
$candle = Join-Path $Wix 'candle.exe'
$light = Join-Path $Wix 'light.exe'
& $candle -nologo -arch x64 "-dVersion=$Version" "-dPhoneIcon=$icon" -out $productObject $productSource
if ($LASTEXITCODE) { throw 'Falha ao compilar o manifesto do instalador Windows.' }
& $candle -nologo -arch x64 -out $filesObject $manifest
if ($LASTEXITCODE) { throw 'Falha ao compilar a lista de arquivos do instalador Windows.' }
& $light -nologo -out $setup $productObject $filesObject
if ($LASTEXITCODE) { throw 'Falha ao montar o MSI do Softphone.' }
if ($signingRequested) { Set-ReleaseSignature $setup }
Write-Output $setup
