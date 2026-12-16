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
