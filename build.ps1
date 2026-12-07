$ErrorActionPreference = 'Stop'

$here = Split-Path -Parent $MyInvocation.MyCommand.Path
$project = Join-Path $here 'SakuraIsComing'
$output = Join-Path $here 'dist'

Write-Host 'Publishing Sakura Is Coming...' -ForegroundColor Magenta

dotnet publish (Join-Path $project 'SakuraIsComing.csproj') `
    -c Release `
    -r win-x64 `
    --self-contained true `
    -p:PublishSingleFile=true `
    -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:EnableCompressionInSingleFile=true `
    -o $output

$exe = Join-Path $output 'SakuraIsComing.exe'
if (Test-Path $exe) {
    $size = [math]::Round((Get-Item $exe).Length / 1MB, 1)
    Write-Host "Done: $exe ($size MB)" -ForegroundColor Green
} else {
    Write-Host 'Build finished but the exe is missing.' -ForegroundColor Red
}