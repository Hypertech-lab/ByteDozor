$ErrorActionPreference='Stop'
Set-Location -LiteralPath $PSScriptRoot
$target=Join-Path $PSScriptRoot 'artifacts\win-x64'
$check=Join-Path $PSScriptRoot 'artifacts\checks'
foreach($ext in 'exe','dll','deps.json'){
    Copy-Item -LiteralPath (Join-Path $check "ByteDozor.Windows.Tests.$ext") -Destination $target -Force
}
Copy-Item -LiteralPath (Join-Path $target 'ByteDozor.runtimeconfig.json') -Destination (Join-Path $target 'ByteDozor.Windows.Tests.runtimeconfig.json') -Force
foreach($file in 'Install.ps1','README.md','Check-Traffic.cmd','NOTICE.md'){
    Copy-Item -LiteralPath $file -Destination artifacts -Force
}
$packages=if($env:NUGET_PACKAGES){$env:NUGET_PACKAGES}else{Join-Path $HOME '.nuget\packages'}
$licenses=Join-Path $target 'licenses'
New-Item -ItemType Directory -Path $licenses -Force | Out-Null
Copy-Item -Path "licenses\*" -Destination $licenses -Force
$deps=Get-Content (Join-Path $target 'ByteDozor.deps.json') -Raw | ConvertFrom-Json
foreach($library in $deps.libraries.PSObject.Properties){
    $relative=$library.Value.path
    if ($library.Name.StartsWith('runtimepack.')) {$relative=$library.Name.Substring(12).ToLowerInvariant()}
    if (!$relative) {continue}
    $dir=Join-Path $packages $relative
    if(!(Test-Path -LiteralPath $dir)){continue}
    foreach ($file in Get-ChildItem -LiteralPath $dir -File | Where-Object Name -Match '^(LICENSE|THIRD-PARTY-NOTICES)'){
        Copy-Item -LiteralPath $file.FullName -Destination (Join-Path $licenses (($library.Name.Replace('/','-'))+'-'+$file.Name)) -Force
    }
}
$version=([xml](Get-Content Directory.Build.props -Raw)).Project.PropertyGroup.Version
$zip=Join-Path $PSScriptRoot "artifacts\ByteDozor-$version-win-x64.zip"
Compress-Archive -Path artifacts\win-x64,artifacts\Install.ps1,artifacts\README.md,artifacts\Check-Traffic.cmd,artifacts\NOTICE.md -DestinationPath $zip -Force
Get-FileHash -LiteralPath $zip
