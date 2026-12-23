$ErrorActionPreference = "Stop"
$Root = Split-Path -Parent $PSScriptRoot
$Csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$DummyExe = Join-Path $PSScriptRoot "DummyWindow.exe"
$TestExe = Join-Path $PSScriptRoot "TestRunner.exe"

& $Csc /nologo /target:winexe /codepage:65001 /out:$DummyExe /r:System.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll (Join-Path $PSScriptRoot "DummyWindow.cs")
if ($LASTEXITCODE -ne 0) { throw "Failed compiling DummyWindow.exe" }

$CoreSources = @(
    "src\Core\NativeMethods.cs",
    "src\Core\Models.cs",
    "src\Core\SteamDetector.cs",
    "src\Core\ProcessDetector.cs",
    "src\Core\AudioController.cs",
    "src\Core\WindowHider.cs",
    "src\Core\HotkeyManager.cs",
    "src\Core\StateStore.cs"
) | ForEach-Object { Join-Path $Root $_ }

& $Csc /nologo /target:exe /codepage:65001 /out:$TestExe /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Web.Extensions.dll (Join-Path $PSScriptRoot "RunTests.cs") @CoreSources
if ($LASTEXITCODE -ne 0) { throw "Failed compiling TestRunner.exe" }

& $TestExe $DummyExe
$code = $LASTEXITCODE
Remove-Item $DummyExe, $TestExe -ErrorAction SilentlyContinue
exit $code
