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
. "$PSScriptRoot\installer\Copy-Licenses.ps1"
$version=([xml](Get-Content Directory.Build.props -Raw)).Project.PropertyGroup.Version
$zip=Join-Path $PSScriptRoot "artifacts\ByteDozor-$version-win-x64.zip"
Compress-Archive -Path artifacts\win-x64,artifacts\Install.ps1,artifacts\README.md,artifacts\Check-Traffic.cmd,artifacts\NOTICE.md -DestinationPath $zip -Force
Get-FileHash -LiteralPath $zip
