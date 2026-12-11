# Đóng gói một file exe tự chạy (kèm .NET) vào dist\release\ và tự kiểm tra bản đó ở thư mục trống.
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
dotnet publish CampaignPoE2.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeAllContentForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:PublishReadyToRun=false -p:DebugType=none -o dist\release --source https://api.nuget.org/v3/index.json -nologo -v q
if ($LASTEXITCODE -ne 0) { throw "build loi" }
$solo = Join-Path $PSScriptRoot ('obj\solo-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Force $solo | Out-Null
Copy-Item dist\release\CampaignPoE2.exe $solo
$p = Start-Process -FilePath "$solo\CampaignPoE2.exe" -ArgumentList '--selftest', "`"$solo\out`"" -Wait -PassThru
if ($p.ExitCode -ne 0) { throw "exe loi khi chay thu: $($p.ExitCode)" }
Get-Content "$solo\out\selftest.txt" -Encoding UTF8
Remove-Item -Recurse -Force $solo
