param([string]$SdkBin,[string]$SigningThumbprint,[switch]$RequiresSetup)
$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
if(!$SdkBin){
    $sdkRoot=Join-Path ${env:ProgramFiles(x86)} 'Windows Kits\10\bin'
    $SdkBin=(Get-ChildItem $sdkRoot -Directory | Sort-Object Name -Descending | ForEach-Object {Join-Path $_.FullName 'x64'} | Where-Object {Test-Path (Join-Path $_ 'makeappx.exe')} | Select-Object -First 1)
}
if(!$SdkBin -or !(Test-Path (Join-Path $SdkBin 'makeappx.exe'))){throw 'Install Windows SDK or pass -SdkBin.'}
$csc=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$runtime=(Get-ChildItem (Join-Path $env:WINDIR 'Microsoft.NET\assembly\GAC_MSIL\System.Runtime.WindowsRuntime') -Recurse -Filter System.Runtime.WindowsRuntime.dll | Select-Object -First 1).FullName
$refs=@("/r:$runtime",'/r:System.Drawing.dll','/r:System.Windows.Forms.dll','/r:System.Core.dll','/r:System.Runtime.Serialization.dll','/r:System.Security.dll','/r:System.IO.Compression.dll','/r:System.IO.Compression.FileSystem.dll','/r:System.Xml.dll')
$refs+=Get-ChildItem (Join-Path $env:WINDIR 'System32\WinMetadata') -Filter '*.winmd' | ForEach-Object {"/r:"+$_.FullName}
$refs+=Get-ChildItem (Join-Path $env:WINDIR 'Microsoft.NET\assembly\GAC_MSIL\System.Runtime\*\System.Runtime.dll') | ForEach-Object {"/r:"+$_.FullName}
$manifest=[xml](Get-Content packaging\AppxManifest.xml -Raw)
$version=[string]$manifest.Package.Identity.Version
foreach($file in 'src\Area74Updates.cs','src\Area74SetupCore.cs','src\Area74SetupVersion.cs'){if(!(Get-Content $file -Raw).Contains($version)){throw "Version mismatch in $file"}}
New-Item -ItemType Directory -Force dist,dist\package,dist\package\Assets | Out-Null
Copy-Item packaging\AppxManifest.xml dist\package\AppxManifest.xml -Force
foreach($asset in 'Icon.png','Store.png','Tile.png','icons.ttf','plex.ttf','plexbold.ttf','FA-license.txt','IBM-license.txt','Chaos-logo-license.txt'){Copy-Item "assets\$asset" dist\package\Assets/ -Force}
& $csc /nologo /utf8output /platform:x64 /target:winexe /optimize+ /out:dist\package\Area74.exe /resource:assets\badge.png,badge.png /resource:assets\chaos-logo.png,chaos.png @refs src\Hud.cs src\Area74Steam.cs src\Area74Updates.cs
if($LASTEXITCODE -ne 0){throw 'HUD compilation failed.'}
$sign=Join-Path $SdkBin 'signtool.exe'
function Sign-File([string]$File){if($SigningThumbprint){& $sign sign /fd SHA256 /sha1 $SigningThumbprint /s My $File; if($LASTEXITCODE -ne 0){throw "Signing failed: $File"}}}
Sign-File 'dist\package\Area74.exe'
& (Join-Path $SdkBin 'makeappx.exe') pack /d dist\package /p dist\Area74.msix /o
if($LASTEXITCODE -ne 0){throw 'MSIX packing failed.'}
Sign-File 'dist\Area74.msix'
$setupRefs=@('/r:System.Core.dll','/r:System.Windows.Forms.dll','/r:System.Drawing.dll','/r:System.Xml.dll','/r:System.Runtime.Serialization.dll','/r:System.Security.dll','/r:System.IO.Compression.dll','/r:System.IO.Compression.FileSystem.dll','/resource:dist\Area74.msix,area74.msix','/resource:packaging\Area74-Publisher.cer,area74.cer','/resource:font\Area74Mini63.ttf,area74.font','/resource:assets\Tile.png,area74.badge','/resource:assets\Area74.ico,area74.ico')
& $csc /nologo /utf8output /platform:x64 /target:winexe /optimize+ /main:SetupProgram /win32icon:assets\Area74.ico /out:dist\Area74-Setup.exe @setupRefs src\Area74Setup.cs src\Area74SetupCore.cs src\Area74Steam.cs src\Area74Updates.cs src\Area74SetupVersion.cs
if($LASTEXITCODE -ne 0){throw 'Setup compilation failed.'}
Sign-File 'dist\Area74-Setup.exe'
if($SigningThumbprint){
    foreach($file in 'dist\Area74.msix','dist\Area74-Setup.exe'){& $sign verify /pa $file;if($LASTEXITCODE -ne 0){throw "Signature verification failed: $file"}}
    $json=@{version=$version;sha256=(Get-FileHash dist\Area74.msix -Algorithm SHA256).Hash.ToLowerInvariant();setup_sha256=(Get-FileHash dist\Area74-Setup.exe -Algorithm SHA256).Hash.ToLowerInvariant();requires_setup=[bool]$RequiresSetup}|ConvertTo-Json -Compress
    [IO.File]::WriteAllText((Join-Path $PSScriptRoot 'dist\update.json'),$json,(New-Object Text.UTF8Encoding($false)))
}else{Write-Host 'Unsigned development artifacts built. Do not publish them as updates.'}

