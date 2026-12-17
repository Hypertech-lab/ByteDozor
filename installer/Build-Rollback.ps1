[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$PreviousPayload,
    [string]$Compiler
)
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
if(!$Compiler){$Compiler=Join-Path $root 'artifacts\build-tools\inno673\tools\ISCC.exe'}
if((Get-AuthenticodeSignature -LiteralPath $Compiler).Status -ne 'Valid'){throw 'Invalid Inno Setup signature'}
$dir=(Resolve-Path -LiteralPath $PreviousPayload).Path
$program=Get-Item -LiteralPath (Join-Path $dir 'ByteDozor.exe')
if($program.VersionInfo.ProductVersion -ne '0.15.0'){throw 'Use the original clean 0.15.0 payload directory.'}
foreach($file in Get-ChildItem -LiteralPath $dir -File -Recurse){
    if($file.Name -match '^(settings|activity|status|shield|traffic)\.' -or $file.Extension -in '.pfx','.bak','.tmp','.log','.db','.key'){throw 'Unexpected private or runtime data in payload'}
}
$version=([xml](Get-Content (Join-Path $root 'Directory.Build.props') -Raw)).Project.PropertyGroup.Version
if($version -notmatch '^\d+\.\d+\.\d+$'){throw 'Invalid release version'}
$out=Join-Path $root "artifacts\$version"
New-Item -Path $out -ItemType Directory -Force | Out-Null
& $Compiler /Q "/O$out" "/DBuildVersion=0.15.0" "/DRollbackFrom=$version" "/DPayload=$dir" "$PSScriptRoot\ByteDozor.iss"
if($LASTEXITCODE){throw 'Rollback installer compilation failed.'}
Get-FileHash -LiteralPath (Join-Path $out 'ByteDozor-Rollback-0.15.0.exe')
