#requires -Version 7.4
[CmdletBinding()]
param()
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
$version=([xml](Get-Content "$root/Directory.Build.props" -Raw)).Project.PropertyGroup.Version
$release=Get-Content "$root/website/release.json" -Raw | ConvertFrom-Json
if($version -notmatch '^\d+\.\d+\.\d+$' -or $release.version -ne $version){throw 'Update website/release.json for this release.'}
$setup=Get-Item "$root/artifacts/ByteDozor-Setup-$version.exe"
if($setup.VersionInfo.FileVersion.Trim() -ne "$version.0" -or $setup.VersionInfo.ProductName.Trim() -ne 'БайтДозор'){throw 'Unexpected installer metadata'}
$payload=[ordered]@{
    Product='ByteDozor-win-x64'
    Version=$version
    Size=$setup.Length
    Sha256=(Get-FileHash $setup).Hash
    Notes=@($release.notes)
}
$data=[Text.Encoding]::UTF8.GetBytes(($payload | ConvertTo-Json -Compress))
$key=[Security.Cryptography.ECDsa]::Create()
try {
    $encrypted=[IO.File]::ReadAllBytes("$root/artifacts/updates-v1.dpapi")
    $secret=[Security.Cryptography.ProtectedData]::Unprotect($encrypted,$null,[Security.Cryptography.DataProtectionScope]::CurrentUser)
    try { $read=0; $key.ImportPkcs8PrivateKey($secret,[ref]$read) } finally { [Array]::Clear($secret) }
    if([Convert]::ToBase64String($key.ExportSubjectPublicKeyInfo()) -cne (Get-Content "$root/src/ByteDozor.Windows/Assets/UpdatePublic.txt" -Raw).Trim()){throw 'Wrong release identity'}
    $hash=[Security.Cryptography.HashAlgorithmName]::SHA256
    $signature=$key.SignData($data,$hash)
    if(!$key.VerifyData($data,$signature,$hash)){throw 'Signature failed verification'}
    @{payload=[Convert]::ToBase64String($data);signature=[Convert]::ToBase64String($signature)} |
        ConvertTo-Json -Compress | Set-Content "$root/artifacts/$($setup.Name).update.json" -Encoding utf8NoBOM
    Write-Host "Signed update for $version"
} finally { $key.Dispose() }
