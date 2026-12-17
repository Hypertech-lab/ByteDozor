[CmdletBinding()]
param([string]$Compiler,[string]$SigningThumbprint=$env:BYTEDOZOR_SIGN_CERT)
function Set-ByteDozorSignature([string]$FilePath){
    if(!$SigningThumbprint){return}
    if($SigningThumbprint -notmatch '^[A-Fa-f0-9]{40}$'){throw 'Invalid certificate thumbprint'}
    $cert=Get-ChildItem Cert:\CurrentUser\My,Cert:\LocalMachine\My -CodeSigningCert | Where-Object { $_.Thumbprint -eq $SigningThumbprint -and $_.HasPrivateKey } | Select-Object -First 1
    if(!$cert){throw 'Signing certificate not available'}
    $result=Set-AuthenticodeSignature -LiteralPath $FilePath -Certificate $cert -HashAlgorithm SHA256 -TimestampServer 'http://timestamp.digicert.com'
    if($result.Status -ne 'Valid' -or !$result.TimeStamperCertificate -or (Get-AuthenticodeSignature -LiteralPath $FilePath).Status -ne 'Valid'){throw "Signature verification failed for $FilePath"}
}
$ErrorActionPreference='Stop'
Set-Location -LiteralPath $PSScriptRoot
$version=([xml](Get-Content Directory.Build.props -Raw)).Project.PropertyGroup.Version
$out=Join-Path $PSScriptRoot 'artifacts'
$tools=Join-Path $out 'build-tools'
New-Item -ItemType Directory -Path $tools -Force | Out-Null
if(!$Compiler) {
    $Compiler=Join-Path $tools 'inno673\tools\ISCC.exe'
    if(!(Test-Path -LiteralPath $Compiler)){
        $zip=Join-Path $tools 'inno673.zip'
        Invoke-WebRequest 'https://api.nuget.org/v3-flatcontainer/tools.innosetup/6.7.3/tools.innosetup.6.7.3.nupkg' -OutFile $zip -UseBasicParsing
        if((Get-FileHash $zip).Hash -ne 'F780898E402FF80612CC8D9FCB8C6E02932BD1CB4C900FFDAA31F9341CFB49F4'){throw 'Inno Setup package checksum mismatch'}
        Expand-Archive -LiteralPath $zip -DestinationPath (Join-Path $tools 'inno673') -Force
    }
}
if((Get-AuthenticodeSignature -LiteralPath $Compiler).Status -ne 'Valid'){throw 'Invalid Inno Setup signature'}
$payload=Join-Path $out ('payload-'+[guid]::NewGuid().ToString('N').Substring(0,8))
dotnet publish src\ByteDozor.Windows\ByteDozor.Windows.csproj -c Release -r win-x64 --self-contained true -o $payload -p:DebugType=None -p:DebugSymbols=false --disable-build-servers -m:1
if($LASTEXITCODE){throw 'Application publish failed'}
$db=Join-Path $PSScriptRoot 'src\ByteDozor.Windows\Assets\countries.csv.gz'
dotnet build ByteDozor.slnx -c Release -m:1 --disable-build-servers
if($LASTEXITCODE){throw 'Test build failed'}
dotnet tests\ByteDozor.Tests\bin\Release\net10.0\ByteDozor.Tests.dll $db
if($LASTEXITCODE){throw 'Database validation failed'}
dotnet tests\ByteDozor.Windows.Tests\bin\Release\net10.0-windows\ByteDozor.Windows.Tests.dll --ui --plan --dropdowns
if($LASTEXITCODE){throw 'Windows checks failed'}
dotnet tests\ByteDozor.Windows.Tests\bin\Release\net10.0-windows\ByteDozor.Windows.Tests.dll --bounds
if($LASTEXITCODE){throw 'Window size checks failed'}
$target=$payload
. "$PSScriptRoot\installer\Copy-Licenses.ps1"
Set-ByteDozorSignature (Join-Path $payload 'ByteDozor.exe')
& $Compiler /Q "/DBuildVersion=$version" "/DPayload=$payload" "$PSScriptRoot\installer\ByteDozor.iss"
if($LASTEXITCODE){throw 'Installer compilation failed'}
Set-ByteDozorSignature (Join-Path $out "ByteDozor-Setup-$version.exe")
Get-FileHash -LiteralPath (Join-Path $out "ByteDozor-Setup-$version.exe") | Format-List Path,Hash
