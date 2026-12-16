[CmdletBinding()]
param([string]$GeoFile, [string]$Compiler)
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
$geo=Join-Path $payload 'GeoIP'
New-Item -ItemType Directory -Path $geo -Force | Out-Null
$db=Join-Path $geo 'dbip-country.csv.gz'
if($GeoFile) {Copy-Item -LiteralPath $GeoFile -Destination $db}
else {
    $month=[DateTime]::UtcNow.ToString('yyyy-MM',[CultureInfo]::InvariantCulture)
    Invoke-WebRequest "https://download.db-ip.com/free/dbip-country-lite-$month.csv.gz" -OutFile $db -UseBasicParsing
}
dotnet build ByteDozor.slnx -c Release -m:1 --disable-build-servers
if($LASTEXITCODE){throw 'Test build failed'}
dotnet tests\ByteDozor.Tests\bin\Release\net10.0\ByteDozor.Tests.dll $db
if($LASTEXITCODE){throw 'Database validation failed'}
dotnet tests\ByteDozor.Windows.Tests\bin\Release\net10.0-windows\ByteDozor.Windows.Tests.dll --ui --plan $db
if($LASTEXITCODE){throw 'Windows checks failed'}
$target=$payload
. "$PSScriptRoot\installer\Copy-Licenses.ps1"
& $Compiler /Q "/DBuildVersion=$version" "/DPayload=$payload" "$PSScriptRoot\installer\ByteDozor.iss"
if($LASTEXITCODE){throw 'Installer compilation failed'}
Get-FileHash -LiteralPath (Join-Path $out 'ByteDozor-Setup.exe') | Format-List Path,Hash
