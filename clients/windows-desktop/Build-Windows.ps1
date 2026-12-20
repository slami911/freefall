$ErrorActionPreference = "Stop"
$project = Join-Path $PSScriptRoot "Freefall.Desktop.csproj"
if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
  Write-Error ".NET 10 SDK is required. Install it from https://dotnet.microsoft.com/download/dotnet/8.0"
}
Write-Host "Publishing Freefall Desktop for Windows x64..." -ForegroundColor Cyan
dotnet publish $project -c Release -r win-x64 --self-contained true /p:PublishSingleFile=true /p:DebugType=none /p:DebugSymbols=false
if ($LASTEXITCODE -ne 0) { throw "Build failed with exit code $LASTEXITCODE" }
$exe = Join-Path $PSScriptRoot "bin\Release\net10.0-windows\win-x64\publish\Freefall.Desktop.exe"
if (-not (Test-Path $exe)) { throw "Build completed but executable was not found: $exe" }
Write-Host "Ready: $exe" -ForegroundColor Green
Start-Process $exe
