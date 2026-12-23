# Publishes a new version to GitHub releases, where the app finds it. WorkLapse can stay open while this runs.
#   .\release.ps1 1.2.0 "What changed, in a line or two"
param(
    [Parameter(Mandatory)][ValidatePattern('^\d+\.\d+\.\d+$')][string]$Version,
    [Parameter(Mandatory)][string]$Notes
)
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
Set-Location $PSScriptRoot
function Git { git.exe @args; if ($LASTEXITCODE -ne 0) { throw "git $($args[0]) failed." } }

$props = "$PSScriptRoot\Directory.Build.props"
$text = [IO.File]::ReadAllText($props)
$repo = ([uri][regex]::Match($text, '<RepositoryUrl>(.+?)</RepositoryUrl>').Groups[1].Value).AbsolutePath.Trim('/')
if (git.exe tag --list "v$Version") { throw "Version $Version already exists." }
if ((git.exe branch --show-current) -ne 'main') { throw 'Switch to the main branch first.' }

# 1. Build and test before anything is uploaded.
$new = [regex]::Replace($text, '<Version>.+?</Version>', "<Version>$Version</Version>")
if ($new -ne $text) { [IO.File]::WriteAllText($props, $new) }
$stage = "$env:USERPROFILE\WorkLapse\build\release"
if (Test-Path $stage) { Remove-Item $stage -Recurse -Force }
& "$PSScriptRoot\build.ps1" -Output "$stage\files"
dotnet run --project "$PSScriptRoot\tests\WorkLapse.Tests" -c Release | Select-Object -Last 1
if ($LASTEXITCODE -ne 0) { throw 'Tests failed, so nothing was published.' }
$zip = "$stage\WorkLapse.zip"
Compress-Archive "$stage\files\*" $zip   # for updates from inside the app
$inno = "$env:LOCALAPPDATA\Programs\Inno Setup 6", "${env:ProgramFiles(x86)}\Inno Setup 6" | ForEach-Object { "$_\ISCC.exe" } | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $inno) { throw 'Inno Setup 6 is needed to make the installer.' }
& $inno /Qp "/DVersion=$Version" "/DFiles=$stage\files" "/O$stage" "$PSScriptRoot\installer.iss"
if ($LASTEXITCODE -ne 0) { throw 'Making the installer failed.' }

# 2. Upload the code.
Git add -A
git.exe diff --cached --quiet
if ($LASTEXITCODE -ne 0) { Git commit -q -m "Version $Version" }
Git push -q origin main

# 3. Publish. It stays a draft until both files are there, so the app never sees half a release.
$login = "protocol=https`nhost=github.com`nusername=$($repo.Split('/')[0])`n`n" | git.exe credential fill
$token = ($login | Where-Object { $_ -like 'password=*' }) -replace '^password='
if (-not $token) { throw 'Not signed in to GitHub. Run: git credential-manager github login' }
$headers = @{ Authorization = "Bearer $token"; Accept = 'application/vnd.github+json'; 'User-Agent' = 'app-updater' }
$api = "https://api.github.com/repos/$repo/releases"
function Json($o) { , [Text.Encoding]::UTF8.GetBytes(($o | ConvertTo-Json)) }
$release = Invoke-RestMethod $api -Method Post -Headers $headers -ContentType 'application/json' -Body (Json @{ tag_name = "v$Version"; target_commitish = 'main'; name = "WorkLapse $Version"; body = $Notes; draft = $true })
$upload = $release.upload_url -replace '\{.*$'
foreach ($file in 'WorkLapse-Setup.exe', 'WorkLapse.zip') {
    $null = Invoke-RestMethod "$($upload)?name=$file" -Method Post -Headers $headers -ContentType 'application/octet-stream' -InFile "$stage\$file"
}
$done = Invoke-RestMethod "$api/$($release.id)" -Method Patch -Headers $headers -ContentType 'application/json' -Body (Json @{ draft = $false; make_latest = 'true' })
Git fetch -q --tags origin
Write-Host "Published: $($done.html_url)"
