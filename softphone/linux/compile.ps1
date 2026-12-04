param([Parameter(Mandatory)][string] $Output)
$ErrorActionPreference='Stop'
$null=New-Item -ItemType Directory -Force -Path $Output
$Output=(Resolve-Path -LiteralPath $Output).Path
$windows=Join-Path $PSScriptRoot '../windows'
$assets=Join-Path $PSScriptRoot '../assets'
$app=Join-Path $Output 'NuvemJTi.Softphone.exe'
$packageScript=Join-Path $PSScriptRoot 'package.sh'
$versionLine=Select-String -LiteralPath $packageScript -Pattern '^version=(\d+\.\d+\.\d+)$'
if(!$versionLine){throw 'Versão do pacote Linux ausente.'}
$version=$versionLine.Matches[0].Groups[1].Value
$versionSource=Join-Path $Output 'BuildVersion.cs'
Set-Content -LiteralPath $versionSource -Encoding ascii -Value "[assembly: System.Reflection.AssemblyInformationalVersion(`"$version`")]"
$sourceIcon=(Resolve-Path (Join-Path $PSScriptRoot '../android/src/main/res/drawable-nodpi/app_icon.png')).Path
$icon=Join-Path $Output 'phone-icon.ico'
Add-Type -AssemblyName System.Drawing
$bitmap=[Drawing.Bitmap]::new($sourceIcon)
try {
    $small=[Drawing.Bitmap]::new($bitmap,32,32)
    try {
        $linuxIcon=[Drawing.Icon]::FromHandle($small.GetHicon())
        $stream=[IO.File]::Create($icon)
        try { $linuxIcon.Save($stream) } finally { $stream.Dispose(); $linuxIcon.Dispose() }
    } finally { $small.Dispose() }
} finally { $bitmap.Dispose() }
$light=(Resolve-Path (Join-Path $assets 'logo-light.png')).Path
$dark=(Resolve-Path (Join-Path $assets 'logo-dark.png')).Path
$sources=Get-ChildItem $windows -Filter '*.cs' | Where-Object Name -ne 'Installer.cs' | Select-Object -ExpandProperty FullName
$csc=Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
& $csc /nologo /codepage:65001 /target:winexe /platform:x64 /optimize+ "/out:$app" "/resource:$icon,phone-icon.ico" "/resource:$light,logo-light.png" "/resource:$dark,logo-dark.png" /reference:System.Windows.Forms.dll,System.Drawing.dll,System.Web.dll,System.Web.Extensions.dll,System.Security.dll,System.Net.Http.dll @sources $versionSource
if($LASTEXITCODE){throw 'Falha ao gerar o executável compartilhado.'}
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'app.exe.config') -Destination "$app.config"
Copy-Item -LiteralPath $sourceIcon -Destination (Join-Path $Output 'application.png')
Copy-Item -LiteralPath (Join-Path $assets 'camera-off.jpg') -Destination $Output
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'nuvemjti-softphone'),(Join-Path $PSScriptRoot 'nuvemjti-softphone.desktop'),(Join-Path $PSScriptRoot 'package.sh') -Destination $Output
