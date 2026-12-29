$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$proj = Split-Path -Parent $MyInvocation.MyCommand.Path
$out = Join-Path $proj 'RightLangPlus.exe'

$sources = @(
    (Join-Path $proj 'Kedmanee.cs'),
    (Join-Path $proj 'DictionaryEngine.cs'),
    (Join-Path $proj 'KeyboardHook.cs'),
    (Join-Path $proj 'AutoUpdater.cs'),
    (Join-Path $proj 'Program.cs')
)

$wpf = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\WPF'
& $csc /nologo /target:winexe /out:$out `
    /reference:System.Windows.Forms.dll `
    /reference:System.Drawing.dll `
    /reference:"$wpf\UIAutomationClient.dll" `
    /reference:"$wpf\UIAutomationTypes.dll" `
    $sources
if ($LASTEXITCODE -eq 0) {
    Write-Output "Build succeeded: $out"
} else {
    Write-Error "Build failed with exit code $LASTEXITCODE"
    exit $LASTEXITCODE
}
