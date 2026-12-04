[CmdletBinding()]
param(
    [Parameter(Mandatory)] [string] $PrivateKeyPath,
    [Parameter(Mandatory)] [ValidatePattern('^[A-Z0-9]{10,12}$')] [string] $KeyId,
    [Parameter(Mandatory)] [string] $IpaPath,
    [guid] $IssuerId,
    [ValidatePattern('^\d+\.\d+\.\d+$')] [string] $Version = '0.4.7',
    [ValidatePattern('^\d+$')] [string] $BuildNumber = '11',
    [guid] $StatusId,
    [guid] $ResumeId,
    [ValidateRange(1, 4)] [int] $ParallelParts = 3,
    [switch] $FinalizeOnly,
    [string] $AssetDescriptionPath,
    [switch] $CheckAccess
)

$ErrorActionPreference = 'Stop'
$appId = '6841429584'
$bundleId = 'br.com.nuvemjti.softphone'
$apiOrigin = 'https://api.appstoreconnect.apple.com'
$ipa = Get-Item -LiteralPath $IpaPath
$pem = if ($PrivateKeyPath.EndsWith('.dpapi', [StringComparison]::OrdinalIgnoreCase)) {
    $secret = (Get-Content -LiteralPath $PrivateKeyPath -Raw).Trim() | ConvertTo-SecureString
    [Net.NetworkCredential]::new('', $secret).Password
} else { [IO.File]::ReadAllText($PrivateKeyPath) }

Add-Type -TypeDefinition @'
using System;
using System.Security.Cryptography;
using System.Text;

public static class SoftphoneAppleToken {
    public static string Sign(string data, string pem) {
        using (var key = ECDsa.Create()) {
            key.ImportFromPem(pem);
            if (key.KeySize != 256) throw new ArgumentException("Expected a P-256 key.");
            return Convert.ToBase64String(key.SignData(Encoding.UTF8.GetBytes(data), HashAlgorithmName.SHA256,
                DSASignatureFormat.IeeeP1363FixedFieldConcatenation)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        }
    }
}
'@

function Encode-TokenPart([hashtable] $Part) {
    $bytes = [Text.Encoding]::UTF8.GetBytes(($Part | ConvertTo-Json -Compress))
    [Convert]::ToBase64String($bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_')
}

function Invoke-AppleApi([string] $Method, [string] $Path, [hashtable] $Body) {
    $now = [DateTimeOffset]::UtcNow.ToUnixTimeSeconds()
    $jwtHeader = Encode-TokenPart @{ alg = 'ES256'; kid = $KeyId; typ = 'JWT' }
    $claims = @{ aud = 'appstoreconnect-v1'; iat = $now; exp = $now + 600 }
    if (!$IssuerId -or $IssuerId -eq [guid]::Empty) { $claims.sub = 'user' }
    else { $claims.iss = $IssuerId.ToString() }
    $jwtClaims = Encode-TokenPart $claims
    $unsigned = "$jwtHeader.$jwtClaims"
    $signature = [SoftphoneAppleToken]::Sign($unsigned, $pem)
    $request = @{
        Method = $Method; Uri = "$apiOrigin$Path"; TimeoutSec = 30; MaximumRedirection = 0
        Headers = @{ Authorization = "Bearer $unsigned.$signature"; Accept = 'application/json' }
    }
    if ($Body) {
        $request.ContentType = 'application/json'
        $request.Body = $Body | ConvertTo-Json -Depth 10 -Compress
    }
    try { Invoke-RestMethod @request }
    catch {
        $status = if ($_.Exception.Response) { [int]$_.Exception.Response.StatusCode } else { 'connection' }
        $errors = try {
            ($_.ErrorDetails.Message | ConvertFrom-Json -ErrorAction Stop).errors | ForEach-Object {
                "$($_.code) $($_.source.pointer) $($_.detail)"
            }
        } catch { '' }
        throw "Apple $Method $Path falhou ($status $errors)."
    }
}

function Send-BuildAsset([IO.FileInfo] $File, [string] $Type, [string] $Uti, [string] $BuildUploadId) {
    $existing = if ($ResumeId -and $ResumeId -ne [guid]::Empty) {
        (Invoke-AppleApi 'GET' "/v1/buildUploads/$BuildUploadId/buildUploadFiles").data |
            Where-Object { $_.attributes.assetType -eq $Type -and $_.attributes.fileName -eq $File.Name -and $_.attributes.fileSize -eq $File.Length }
    }
    if (@($existing | Where-Object { $_ }).Count -gt 1) { throw 'Há mais de uma reserva para este arquivo.' }
    $reservation = if ($existing) { @{ data = $existing } } else {
        Invoke-AppleApi 'POST' '/v1/buildUploadFiles' @{
            data = @{
                type = 'buildUploadFiles'; attributes = @{ assetType = $Type; uti = $Uti; fileName = $File.Name; fileSize = $File.Length }
                relationships = @{ buildUpload = @{ data = @{ type = 'buildUploads'; id = $BuildUploadId } } }
            }
        }
    }
    $id = $reservation.data.id
    $operations = @($reservation.data.attributes.uploadOperations | Sort-Object offset)
    if (!$id -or !$operations.Count) { throw 'A Apple retornou uma reserva incompleta.' }
    $cursor = 0L
    foreach ($operation in $operations) {
        $url = [uri]$operation.url
        if ($url.Scheme -cne 'https' -or $url.UserInfo -or $operation.method -cne 'PUT' -or
            $operation.offset -ne $cursor -or $operation.length -le 0 -or $operation.length -gt ($File.Length - $cursor)) {
            throw 'Plano de upload inválido.'
        }
        $cursor += $operation.length
    }
    if ($cursor -ne $File.Length) { throw 'O plano de upload não cobre o arquivo completo.' }

    if (!$FinalizeOnly) {
    $stream = $File.OpenRead()
    $handler = [Net.Http.HttpClientHandler]::new()
    $handler.AllowAutoRedirect = $false
    $client = [Net.Http.HttpClient]::new($handler)
    $client.Timeout = [TimeSpan]::FromMinutes(15)
    try {
        for ($start = 0; $start -lt $operations.Count; $start += $ParallelParts) {
            $requests = [Collections.Generic.List[object]]::new()
            try {
                $end = [Math]::Min($start + $ParallelParts, $operations.Count)
                for ($part = $start; $part -lt $end; $part++) {
                    $operation = $operations[$part]
                    $bytes = [byte[]]::new([int]$operation.length)
                    $stream.ReadExactly($bytes)
                    $request = [Net.Http.HttpRequestMessage]::new([Net.Http.HttpMethod]::Put, [uri]$operation.url)
                    $entry = @{ Number = $part + 1; Request = $request; Task = $null }
                    $requests.Add($entry)
                    $request.Content = [Net.Http.ByteArrayContent]::new($bytes)
                    foreach ($header in $operation.requestHeaders) {
                        if (!$request.Headers.TryAddWithoutValidation($header.name, $header.value) -and
                            !$request.Content.Headers.TryAddWithoutValidation($header.name, $header.value)) {
                            throw 'Cabeçalho de upload incompatível.'
                        }
                    }
                    $entry.Task = $client.SendAsync($request)
                }
                foreach ($entry in $requests) {
                    $response = $entry.Task.GetAwaiter().GetResult()
                    try {
                        if (!$response.IsSuccessStatusCode) { throw "O upload da parte $($entry.Number) falhou (HTTP $([int]$response.StatusCode))." }
                        Write-Output "Parte $($entry.Number)/$($operations.Count) recebida."
                    } finally { $response.Dispose() }
                }
            } finally { foreach ($entry in $requests) { $entry.Request.Dispose() } }
        }
    } finally { $client.Dispose(); $stream.Dispose() }
    }

    $digest = (Get-FileHash -LiteralPath $File.FullName -Algorithm MD5).Hash.ToLowerInvariant()
    $null = Invoke-AppleApi 'PATCH' "/v1/buildUploadFiles/$id" @{
        data = @{ type = 'buildUploadFiles'; id = $id; attributes = @{
            uploaded = $true; sourceFileChecksums = @{ file = @{ algorithm = 'MD5'; hash = $digest } }
        } }
    }
    Write-Output "Recebido pela Apple $Type ($($File.Length) bytes)."
}

$app = Invoke-AppleApi 'GET' "/v1/apps/$appId"
if ($app.data.attributes.bundleId -cne $bundleId) { throw 'O App Store Connect retornou outro aplicativo.' }
if ($CheckAccess) { Write-Output 'Acesso ao Softphone confirmado.'; return }
if ($FinalizeOnly -and !$ResumeId) { throw 'Informe o envio existente para finalizar.' }
$previousId = if ($ResumeId) { $ResumeId } else { $StatusId }
if ($previousId) {
    $matching = Invoke-AppleApi 'GET' "/v1/apps/$appId/buildUploads?filter%5BcfBundleShortVersionString%5D=$Version&filter%5BcfBundleVersion%5D=$BuildNumber&filter%5Bplatform%5D=IOS&limit=100"
    if ($previousId.ToString() -notin $matching.data.id) { throw 'O envio informado não pertence à versão do Softphone indicada.' }
}
if ($StatusId -and $StatusId -ne [guid]::Empty) {
    $current = Invoke-AppleApi 'GET' "/v1/buildUploads/$StatusId"
    $current.data.attributes.state | ConvertTo-Json -Depth 6
    $assets = Invoke-AppleApi 'GET' "/v1/buildUploads/$StatusId/buildUploadFiles"
    $assets.data | ForEach-Object {
        $file = $_.attributes
        [pscustomobject]@{
            Name = $file.fileName; Bytes = $file.fileSize; State = $file.assetDeliveryState.state
            TransferParts = @($file.uploadOperations | Where-Object { $_ }).Count
        }
    }
    return
}

$build = if ($ResumeId -and $ResumeId -ne [guid]::Empty) {
    Invoke-AppleApi 'GET' "/v1/buildUploads/$ResumeId"
} else { Invoke-AppleApi 'POST' '/v1/buildUploads' @{
    data = @{
        type = 'buildUploads'; attributes = @{ cfBundleShortVersionString = $Version; cfBundleVersion = $BuildNumber; platform = 'IOS' }
        relationships = @{ app = @{ data = @{ type = 'apps'; id = $appId } } }
    }
} }
$buildId = $build.data.id
if (!$buildId) { throw 'A Apple não retornou o identificador do envio.' }
if ($build.data.attributes.cfBundleShortVersionString -ne $Version -or $build.data.attributes.cfBundleVersion -ne $BuildNumber) {
    throw 'A versão ou o número do build retornado pela Apple não corresponde ao arquivo informado.'
}
Write-Output "Envio App Store Connect $buildId"
if ($AssetDescriptionPath) { Send-BuildAsset (Get-Item -LiteralPath $AssetDescriptionPath) 'ASSET_DESCRIPTION' 'com.apple.xml-property-list' $buildId }
Send-BuildAsset $ipa 'ASSET' 'com.apple.ipa' $buildId
$current = Invoke-AppleApi 'GET' "/v1/buildUploads/$buildId"
Write-Output "Estado $($current.data.attributes.state.state)"
