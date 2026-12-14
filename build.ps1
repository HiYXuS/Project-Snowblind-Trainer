# Builds the trainer and replaces "Snowblind Trainer.exe" on the Desktop with the new build.
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot

if (-not (Test-Path "$root\app.ico") -or
    (Get-Item "$root\assets\a1-logo.png").LastWriteTime -gt (Get-Item "$root\app.ico").LastWriteTime) {
    dotnet run --project "$root\tools\IconGen" -c Release -- "$root\assets\a1-logo.png" "$root\app.ico"
    if ($LASTEXITCODE -ne 0) { throw 'Icon generation failed' }
}

dotnet build "$root\SnowblindTrainer.csproj" -c Release -o "$root\bin\out" -nologo
if ($LASTEXITCODE -ne 0) { throw 'Build failed' }

$desktop = [Environment]::GetFolderPath('Desktop')
$target = Join-Path $desktop 'Snowblind Trainer.exe'
if (Test-Path $target) { Remove-Item $target -Force }
Copy-Item "$root\bin\out\Snowblind Trainer.exe" $target
Write-Host "Deployed: $target"
