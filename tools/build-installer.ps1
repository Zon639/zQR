# Tạo bộ cài dist\zQR-Setup-<phiên bản>.exe. Bộ cài kèm sẵn .NET nên máy đích không cần cài gì thêm.
# Chỉ cần .NET SDK; trình cài được biên dịch bằng csc.exe có sẵn trong Windows.
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$installer = "$root\installer"
$work = "$installer\obj"
$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$version = ([xml](Get-Content "$root\windows\zQR\zQR.csproj" -Raw)).Project.PropertyGroup.Version

function Invoke-Checked([scriptblock]$command) {
    & $command
    if ($LASTEXITCODE -ne 0) { throw "Lệnh lỗi (mã $LASTEXITCODE): $command" }
}

if (Test-Path $work) { Remove-Item $work -Recurse -Force }
New-Item -ItemType Directory -Force "$work\app\licenses", "$root\dist" | Out-Null

# 1. App kèm .NET
Invoke-Checked { dotnet publish "$root\windows\zQR" -c Release --self-contained -p:DebugType=none -o "$work\app" -v q --nologo }

# 2. Giấy phép của các thành phần đi kèm
Copy-Item "$installer\licenses\*" "$work\app\licenses"
$packages = (dotnet nuget locals global-packages --list) -replace '^[^:]*:\s*', ''
$runtime = (Get-Content "$work\app\zQR.runtimeconfig.json" -Raw | ConvertFrom-Json).runtimeOptions.includedFrameworks[0].version
$pack = Join-Path $packages "microsoft.netcore.app.runtime.win-x64\$runtime"
Copy-Item "$pack\LICENSE.TXT" "$work\app\licenses\dotnet-LICENSE.txt"
Copy-Item "$pack\THIRD-PARTY-NOTICES.TXT" "$work\app\licenses\dotnet-THIRD-PARTY-NOTICES.txt"

# 3. Trình gỡ, rồi gói tất cả vào trình cài
Set-Content "$work\Version.cs" -Encoding UTF8 @"
using System.Reflection;
[assembly: AssemblyTitle("zQR Setup")]
[assembly: AssemblyProduct("zQR")]
[assembly: AssemblyVersion("$version.0")]
[assembly: AssemblyFileVersion("$version.0")]
"@
$common = '/nologo', '/target:winexe', '/platform:x64', '/optimize+', '/codepage:65001', "/win32icon:$root\windows\zQR\zQR.ico",
    "/win32manifest:$installer\setup.manifest", '/r:System.IO.Compression.dll', '/r:System.IO.Compression.FileSystem.dll'
Invoke-Checked { & $csc $common "/out:$work\app\Uninstall.exe" "$installer\Setup.cs" "$work\Version.cs" }

Add-Type -AssemblyName System.IO.Compression.FileSystem
[IO.Compression.ZipFile]::CreateFromDirectory("$work\app", "$work\payload.zip", 'Optimal', $false)

$output = "$root\dist\zQR-Setup-$version.exe"
Invoke-Checked { & $csc $common "/out:$output" "/resource:$work\payload.zip,payload.zip" "$installer\Setup.cs" "$work\Version.cs" }
Remove-Item $work -Recurse -Force
'{0}  ({1:N1} MB)' -f $output, ((Get-Item $output).Length / 1MB)