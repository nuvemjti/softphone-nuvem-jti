param(
    [Parameter(Mandatory)] [string] $Msi,
    [Parameter(Mandatory)] [string] $ReportDirectory,
    [switch] $UnsignedLabBuild
)

$ErrorActionPreference = 'Stop'
$Msi = (Resolve-Path -LiteralPath $Msi).Path
$signature = Get-AuthenticodeSignature -LiteralPath $Msi
if ($signature.Status -ne 'Valid' -and !($UnsignedLabBuild -and $signature.Status -eq 'NotSigned')) {
    throw "Assinatura do MSI: $($signature.Status)."
}

$profile = Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'Nuvem JTi/Softphone'
$protocol = 'Registry::HKEY_CURRENT_USER\Software\Classes\nuvemjti'
$app = Join-Path $profile 'Application/bin/NuvemJTi.Softphone.exe'
$shortcuts = @(
    Join-Path ([Environment]::GetFolderPath('Programs')) 'Softphone Nuvem JTi.lnk'
    Join-Path ([Environment]::GetFolderPath('DesktopDirectory')) 'Softphone Nuvem JTi.lnk'
)
foreach ($path in @($profile, $protocol) + $shortcuts) {
    if (Test-Path -LiteralPath $path) { throw 'Execute a homologação num usuário Windows sem uma instalação anterior.' }
}

$null = New-Item -ItemType Directory -Path $ReportDirectory -Force
$report = (Resolve-Path -LiteralPath $ReportDirectory).Path
$testId = [guid]::NewGuid().ToString('N')
$installLog = Join-Path $report "$testId-install.log"
$uninstallLog = Join-Path $report "$testId-uninstall.log"
$coreLog = Join-Path $report "$testId-core.log"
$marker = Join-Path $profile "homologacao-$testId.txt"

function Invoke-Msi([string] $Operation, [string] $Log) {
    $arguments = '{0} "{1}" /qn /norestart /l*v "{2}"' -f $Operation, $Msi, $Log
    $proc = Start-Process "$env:WINDIR/System32/msiexec.exe" -ArgumentList $arguments -WindowStyle Hidden -Wait -PassThru
    if ($proc.ExitCode -ne 0) { throw "Windows Installer retornou $($proc.ExitCode). Consulte $Log." }
}

Invoke-Msi '/i' $installLog
try {
    if (!(Test-Path -LiteralPath $app)) { throw 'Executável não foi instalado no perfil.' }
    if ($signature.Status -eq 'Valid' -and (Get-AuthenticodeSignature -LiteralPath $app).Status -ne 'Valid') {
        throw 'O executável instalado não tem assinatura válida.'
    }
    $shell = New-Object -ComObject WScript.Shell
    foreach ($shortcut in $shortcuts) {
        if (!(Test-Path -LiteralPath $shortcut) -or $shell.CreateShortcut($shortcut).TargetPath -ne $app) {
            throw "Atalho inválido: $shortcut."
        }
    }
    $openCommand = (Get-Item -LiteralPath "$protocol\shell\open\command").GetValue('')
    if ($openCommand -ne ('"{0}" "%1"' -f $app)) { throw 'Associação do link de ativação incorreta.' }

    $coreProcess = Start-Process $app -ArgumentList ('--sdk-check "{0}"' -f $coreLog) -WindowStyle Hidden -PassThru
    if (!$coreProcess.WaitForExit(15000)) {
        Stop-Process -Id $coreProcess.Id
        throw 'Tempo excedido ao iniciar o motor de telefonia.'
    }
    if ($coreProcess.ExitCode -ne 0 -or (Get-Content -LiteralPath $coreLog -Tail 1) -notmatch '^\d+\.\d+\.\d+') {
        throw 'O motor de telefonia não iniciou.'
    }
    Set-Content -LiteralPath $marker -Value $testId
} finally {
    Invoke-Msi '/x' $uninstallLog
}

foreach ($path in @($app, "$protocol\shell\open\command") + $shortcuts) {
    if (Test-Path -LiteralPath $path) { throw "A desinstalação deixou esta entrada: $path." }
}
if (!(Test-Path -LiteralPath $marker) -or (Get-Content -LiteralPath $marker -Raw).Trim() -ne $testId) {
    throw 'A desinstalação não preservou o conteúdo criado no perfil do softphone.'
}
Remove-Item -LiteralPath $marker
'PASS instalação por usuário, atalhos, link de ativação, motor de telefonia e desinstalação com preservação do perfil.'
