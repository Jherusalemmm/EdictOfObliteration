param(
    [Parameter(Mandatory = $true)]
    [ValidatePattern('^\d+\.\d+\.\d+$')]
    [string]$Version,
    [string]$Repository = ''
)
$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path $PSScriptRoot -Parent
$project = Join-Path $repoRoot 'src\SistemKontrolMerkezi\SistemKontrolMerkezi.csproj'
$output = Join-Path $repoRoot ('artifacts\' + $Version)
if (-not $PSBoundParameters.ContainsKey('Repository')) {
    $config = Get-Content -LiteralPath (Join-Path (Split-Path $project) 'Data\updates.json') -Raw | ConvertFrom-Json
    $Repository = $config.repository
}
if ($Repository -and $Repository -cnotmatch '\A[A-Za-z0-9][A-Za-z0-9-]*/(?!\.{1,2}\z)[A-Za-z0-9_.-]+\z') { throw 'Repository must be owner/repository.' }
if (Test-Path -LiteralPath $output) { throw "Output already exists: $output. Choose a new version or move the old output." }
dotnet publish $project -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:PublishTrimmed=false "-p:Version=$Version" -o $output
if ($LASTEXITCODE -ne 0) { throw 'Publish failed.' }
$exe = Join-Path $output 'EdictOfObliteration.exe'
$hash = (Get-FileHash -LiteralPath $exe -Algorithm SHA256).Hash.ToLowerInvariant()
[IO.File]::WriteAllText(($exe + '.sha256'), "$hash  EdictOfObliteration.exe`n", [Text.UTF8Encoding]::new($false))
@{ repository = $Repository } | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $output 'Data\updates.json') -Encoding utf8
Compress-Archive -Path (Join-Path $output '*') -DestinationPath (Join-Path $repoRoot "artifacts\EdictOfObliteration-$Version-win-x64.zip")
Write-Output "Release ready: $output"
