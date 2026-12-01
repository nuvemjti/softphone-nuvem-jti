param(
    [Parameter(Mandatory)] [string] $Payload,
    [Parameter(Mandatory)] [string] $Manifest
)

$ErrorActionPreference = 'Stop'
$wixNamespace = 'http://schemas.microsoft.com/wix/2006/wi'
[xml] $document = '<Wix xmlns="http://schemas.microsoft.com/wix/2006/wi"><Fragment><DirectoryRef Id="InstallFolder"/><ComponentGroup Id="SoftphoneFiles"/></Fragment></Wix>'
$ns = [Xml.XmlNamespaceManager]::new($document.NameTable)
$ns.AddNamespace('w', $wixNamespace)
$root = $document.SelectSingleNode('//w:DirectoryRef', $ns)
$group = $document.SelectSingleNode('//w:ComponentGroup', $ns)

function Add-WixElement($Parent, [string] $Name, [hashtable] $Attributes) {
    $element = $document.CreateElement($Name, $wixNamespace)
    foreach ($key in $Attributes.Keys) {
        $element.SetAttribute($key, [string] $Attributes[$key])
    }
    return $Parent.AppendChild($element)
}

function Get-PathId([string] $Path) {
    $bytes = [Text.Encoding]::UTF8.GetBytes($Path.Replace('\', '/').ToLowerInvariant())
    $sha = [Security.Cryptography.SHA256]::Create()
    try {
        return $sha.ComputeHash($bytes)
    } finally {
        $sha.Dispose()
    }
}

function Add-PayloadDirectory([IO.DirectoryInfo] $Folder, $Parent, [string] $Path) {
    $digest = Get-PathId "Nuvem JTi Softphone:$Path"
    $guid = [guid]::new([byte[]] $digest[0..15])
    $suffix = $guid.ToString('N')
    $directoryId = if ($Path -eq 'bin') { 'BinFolder' } else { "Dir_$suffix" }
    $directory = Add-WixElement $Parent Directory @{ Id = $directoryId; Name = $Folder.Name }
    $componentId = "Component_$suffix"
    $component = Add-WixElement $directory Component @{ Id = $componentId; Guid = $guid.ToString(); Win64 = 'yes' }
    $null = Add-WixElement $component RegistryValue @{
        Root = 'HKCU'; Key = 'Software\Nuvem JTi\Softphone\Installer\Payload'
        Name = $suffix; Type = 'integer'; Value = '1'; KeyPath = 'yes'
    }
    $null = Add-WixElement $component RemoveFolder @{ Id = "Clean_$suffix"; On = 'uninstall' }
    $null = Add-WixElement $group ComponentRef @{ Id = $componentId }

    foreach ($file in Get-ChildItem -LiteralPath $Folder.FullName -File | Sort-Object Name) {
        $fileId = if ($Path -eq 'bin' -and $file.Name -eq 'NuvemJTi.Softphone.exe') {
            'SoftphoneExe'
        } else {
            $hash = Get-PathId "$Path/$($file.Name)"
            'File_' + ([guid]::new([byte[]] $hash[0..15])).ToString('N')
        }
        $null = Add-WixElement $component File @{ Id = $fileId; Source = $file.FullName }
    }
    foreach ($child in Get-ChildItem -LiteralPath $Folder.FullName -Directory | Sort-Object Name) {
        Add-PayloadDirectory $child $directory "$Path/$($child.Name)"
    }
}

foreach ($folder in Get-ChildItem -LiteralPath $Payload -Directory | Sort-Object Name) {
    Add-PayloadDirectory $folder $root $folder.Name
}
$document.Save($Manifest)
