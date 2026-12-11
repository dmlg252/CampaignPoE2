# Build + tự kiểm tra + đóng gói vào dist\
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
dotnet publish CampaignPoE2.csproj -c Release -o dist --source https://api.nuget.org/v3/index.json -nologo -v q
if ($LASTEXITCODE -ne 0) { throw "build loi" }
$out = Join-Path $PSScriptRoot 'obj\selftest'
$p = Start-Process -FilePath dist\CampaignPoE2.exe -ArgumentList '--selftest', "`"$out`"" -Wait -PassThru
Get-Content (Join-Path $out 'selftest.txt') -Encoding UTF8
exit $p.ExitCode
