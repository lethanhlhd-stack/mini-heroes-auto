param([Parameter(Mandatory=$true)][string]$OutputPath)

$startInfo = [System.Diagnostics.ProcessStartInfo]::new('C:\LDPlayer\LDPlayer9\adb.exe', '-s emulator-5554 exec-out screencap -p')
$startInfo.UseShellExecute = $false
$startInfo.RedirectStandardOutput = $true
$startInfo.CreateNoWindow = $true
$process = [System.Diagnostics.Process]::Start($startInfo)
$stream = [System.IO.File]::Create([System.IO.Path]::GetFullPath($OutputPath))
try {
    $process.StandardOutput.BaseStream.CopyTo($stream)
    $process.WaitForExit()
    if ($process.ExitCode -ne 0) { throw 'ADB screenshot failed.' }
} finally {
    $stream.Dispose()
    $process.Dispose()
}
