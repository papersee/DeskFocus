$ErrorActionPreference = "Stop"
$Root = Split-Path -Parent $MyInvocation.MyCommand.Path
$Csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$DistDir = Join-Path $Root "dist"
New-Item -ItemType Directory -Force -Path $DistDir | Out-Null
$OutExe = Join-Path $DistDir "DeskFocus.exe"
$IcoPath = Join-Path $Root "assets\deskfocus.ico"
$ManifestPath = Join-Path $Root "assets\app.manifest"

if (-not (Test-Path $Csc)) {
    throw "Cannot find .NET Framework C# compiler at $Csc"
}

python (Join-Path $Root "assets\generate_icon.py")

$Sources = @(
    "src\AssemblyInfo.cs",
    "src\Program.cs",
    "src\Core\NativeMethods.cs",
    "src\Core\Models.cs",
    "src\Core\SteamDetector.cs",
    "src\Core\ProcessDetector.cs",
    "src\Core\AudioController.cs",
    "src\Core\WindowHider.cs",
    "src\Core\HotkeyManager.cs",
    "src\Core\StateStore.cs",
    "src\UI\Theme.cs",
    "src\UI\HotkeyBox.cs",
    "src\UI\MainForm.cs"
) | ForEach-Object { Join-Path $Root $_ }

$ArgsList = @(
    "/nologo",
    "/target:winexe",
    "/optimize+",
    "/platform:anycpu",
    "/codepage:65001",
    "/out:$OutExe",
    "/win32icon:$IcoPath",
    "/win32manifest:$ManifestPath",
    "/r:System.dll",
    "/r:System.Core.dll",
    "/r:System.Drawing.dll",
    "/r:System.Windows.Forms.dll",
    "/r:System.Web.Extensions.dll"
) + $Sources

Write-Host "Compiling DeskFocus.exe..."
& $Csc @ArgsList
if ($LASTEXITCODE -ne 0) {
    throw "Compilation failed with exit code $LASTEXITCODE"
}

$fi = Get-Item $OutExe
Write-Host ("Build succeeded: {0} ({1:N1} KB)" -f $fi.FullName, ($fi.Length / 1024.0))
