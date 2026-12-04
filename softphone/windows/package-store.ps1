[CmdletBinding()]
param(
    [Parameter(Mandatory)] [string] $Payload,
    [Parameter(Mandatory)] [string] $MakeAppx,
    [Parameter(Mandatory)] [string] $Output,
    [Parameter(Mandatory)] [ValidatePattern('^[A-Za-z0-9.-]{3,50}$')] [string] $IdentityName,
    [Parameter(Mandatory)] [ValidateNotNullOrEmpty()] [string] $Publisher,
    [Parameter(Mandatory)] [ValidatePattern('^\d+\.\d+\.\d+\.0$')] [string] $Version
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$payload = (Resolve-Path -LiteralPath $Payload).Path
$makeAppx = (Resolve-Path -LiteralPath $MakeAppx).Path
$icon = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '../android/src/main/res/drawable-nodpi/app_icon.png')).Path
$executable = 'bin\NuvemJTi.Softphone.exe'
if (!(Test-Path -LiteralPath (Join-Path $payload $executable) -PathType Leaf)) {
    throw 'A pasta deve conter o aplicativo Windows gerado por build.ps1.'
}

$null = New-Item -ItemType Directory -Path $Output -Force
$output = (Resolve-Path -LiteralPath $Output).Path
$package = Join-Path $output "NuvemJTi-Softphone-$Version-x64.msix"
$stage = Join-Path $output ('store-payload-' + [Guid]::NewGuid().ToString('N'))
$assets = Join-Path $stage 'Assets'
$null = New-Item -ItemType Directory -Path $assets -Force

# Use the release's runtime layout. Do not copy temporary executables from test runs.
foreach ($directory in 'bin','lib','share') {
    $source = Join-Path $payload $directory
    $target = Join-Path $stage $directory
    $null = New-Item -ItemType Directory -Path $target
    Get-ChildItem -LiteralPath $source -Force | Where-Object {
        $directory -ne 'bin' -or $_.Extension -ne '.exe' -or $_.Name -eq 'NuvemJTi.Softphone.exe'
    } | Copy-Item -Destination $target -Recurse
}

$image = [Drawing.Image]::FromFile($icon)
try {
    foreach ($asset in @(@('StoreLogo', 50), @('Square44x44Logo', 44), @('Square150x150Logo', 150))) {
        $bitmap = [Drawing.Bitmap]::new([int] $asset[1], [int] $asset[1])
        try {
            $graphics = [Drawing.Graphics]::FromImage($bitmap)
            try {
                $graphics.InterpolationMode = [Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
                $graphics.DrawImage($image, 0, 0, $bitmap.Width, $bitmap.Height)
            } finally { $graphics.Dispose() }
            $bitmap.Save((Join-Path $assets ($asset[0] + '.png')), [Drawing.Imaging.ImageFormat]::Png)
        } finally { $bitmap.Dispose() }
    }
} finally { $image.Dispose() }

$escapedPublisher = [Security.SecurityElement]::Escape($Publisher)
$manifest = @"
<?xml version="1.0" encoding="utf-8"?>
<Package xmlns="http://schemas.microsoft.com/appx/manifest/foundation/windows10"
         xmlns:uap="http://schemas.microsoft.com/appx/manifest/uap/windows10"
         xmlns:rescap="http://schemas.microsoft.com/appx/manifest/foundation/windows10/restrictedcapabilities"
         IgnorableNamespaces="uap rescap">
  <Identity Name="$IdentityName" Publisher="$escapedPublisher" Version="$Version" ProcessorArchitecture="x64" />
  <Properties>
    <DisplayName>Softphone Nuvem JTi</DisplayName>
    <PublisherDisplayName>Nuvem JTi</PublisherDisplayName>
    <Logo>Assets\StoreLogo.png</Logo>
  </Properties>
  <Dependencies>
    <TargetDeviceFamily Name="Windows.Desktop" MinVersion="10.0.17763.0" MaxVersionTested="10.0.26100.0" />
  </Dependencies>
  <Resources>
    <Resource Language="pt-br" />
  </Resources>
  <Applications>
    <Application Id="Softphone" Executable="$executable" EntryPoint="Windows.FullTrustApplication">
      <uap:VisualElements DisplayName="Softphone Nuvem JTi" Description="Telefone do PABX Nuvem JTi"
                          Square44x44Logo="Assets\Square44x44Logo.png" Square150x150Logo="Assets\Square150x150Logo.png"
                          BackgroundColor="transparent" />
      <Extensions>
        <uap:Extension Category="windows.protocol">
          <uap:Protocol Name="nuvemjti" />
        </uap:Extension>
      </Extensions>
    </Application>
  </Applications>
  <Capabilities>
    <rescap:Capability Name="runFullTrust" />
  </Capabilities>
</Package>
"@
[IO.File]::WriteAllText((Join-Path $stage 'AppxManifest.xml'), $manifest, [Text.UTF8Encoding]::new($false))
& $makeAppx pack /d $stage /p $package /o | Out-Host
if ($LASTEXITCODE) { throw 'Não foi possível gerar o pacote MSIX.' }
Write-Output $package
