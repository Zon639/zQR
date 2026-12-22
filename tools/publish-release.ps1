# Đưa phiên bản hiện tại (số trong zQR.csproj) lên GitHub Releases. Lệnh cài một dòng luôn lấy bản mới nhất ở đó.
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$version = ([xml](Get-Content "$root\windows\zQR\zQR.csproj" -Raw)).Project.PropertyGroup.Version

& "$PSScriptRoot\build-installer.ps1"
$work = "$root\installer\obj"
New-Item -ItemType Directory -Force $work | Out-Null
# Tên file cố định để đường dẫn releases/latest/download/... không đổi giữa các phiên bản.
Copy-Item "$root\dist\zQR-Setup-$version.exe" "$work\zQR-Setup.exe"
Set-Content "$work\zQR-Setup.exe.sha256" (Get-FileHash "$work\zQR-Setup.exe" -Algorithm SHA256).Hash -Encoding ASCII

gh release create "v$version" "$work\zQR-Setup.exe" "$work\zQR-Setup.exe.sha256" --repo Zon639/zQR --title "zQR $version" --notes "Cài hoặc cập nhật: xem README."
if ($LASTEXITCODE -ne 0) { throw 'Chưa đưa được bản phát hành lên GitHub.' }
Remove-Item $work -Recurse -Force