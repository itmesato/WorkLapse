# Builds WorkLapse into %USERPROFILE%\WorkLapse\App. Needs the .NET 10 SDK and the Visual Studio C++ tools.
param([string]$Output = "$env:USERPROFILE\WorkLapse\App")
$ErrorActionPreference = 'Stop'
$env:PATH += ";${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer"   # the native build looks for vswhere here
$env:DOTNET_CLI_TELEMETRY_OPTOUT = 1; $env:DOTNET_NOLOGO = 1
foreach ($project in 'Recorder', 'Viewer') {
    # The Viewer brings its own .NET, so people don't have to install it. The Recorder is native and needs none.
    $extra = if ($project -eq 'Viewer') { '--self-contained' } else { '-v:quiet' }
    dotnet publish "$PSScriptRoot\src\WorkLapse.$project" -c Release -o $Output -v quiet $extra
    if ($LASTEXITCODE -ne 0) { throw "Building the $project failed. If it says a file is in use, quit WorkLapse from the tray first." }
}
Remove-Item "$Output\*.pdb"
if (-not $PSBoundParameters.ContainsKey('Output')) {
    $link = (New-Object -ComObject WScript.Shell).CreateShortcut("$PSScriptRoot\WorkLapse.lnk")
    $link.TargetPath = "$Output\WorkLapse.exe"
    $link.WorkingDirectory = $Output
    $link.Description = 'Open WorkLapse'
    $link.Save()
}
Write-Host "Ready: $Output\WorkLapse.exe"
