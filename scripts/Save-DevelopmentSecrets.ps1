param([Parameter(Mandatory)][hashtable]$Values)
$ErrorActionPreference = 'Stop'
$api = Join-Path $PSScriptRoot '../backend/src/NZCareerPilot.Api'
$process = New-Object System.Diagnostics.Process
try {
    $json = $Values | ConvertTo-Json -Compress
    # Bypass Windows PowerShell 5.1's native pipeline and write BOM-free JSON.
    $process.StartInfo.FileName = (Get-Command dotnet.exe -CommandType Application | Select-Object -First 1).Source
    $process.StartInfo.WorkingDirectory = (Resolve-Path $api).Path
    $process.StartInfo.Arguments = 'user-secrets set'
    $process.StartInfo.UseShellExecute = $false
    $process.StartInfo.RedirectStandardInput = $true
    $process.StartInfo.CreateNoWindow = $true
    # .NET Framework initializes the redirected writer from Console.InputEncoding.
    $originalInputEncoding = [Console]::InputEncoding
    try {
        [Console]::InputEncoding = [Text.UTF8Encoding]::new($false)
        [void]$process.Start()
    } finally {
        [Console]::InputEncoding = $originalInputEncoding
    }
    $stream = $process.StandardInput.BaseStream
    try {
        $bytes = [Text.Encoding]::UTF8.GetBytes($json)
        $stream.Write($bytes, 0, $bytes.Length)
    } finally {
        $stream.Close()
    }
    $process.WaitForExit()
    if ($process.ExitCode -ne 0) { throw 'Failed to save User Secrets.' }
} finally {
    $process.Dispose()
}
