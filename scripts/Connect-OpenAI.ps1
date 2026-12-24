$ErrorActionPreference = 'Stop'
$secret = Read-Host 'OpenAI API key' -AsSecureString
try {
    $key = [System.Net.NetworkCredential]::new('', $secret).Password.Trim()
    if (!$key -or $key -match '\s') { throw 'Enter a non-empty API key without spaces.' }
    & (Join-Path $PSScriptRoot 'Save-DevelopmentSecrets.ps1') -Values @{ 'OpenAI:ApiKey' = $key }
} finally {
    $key = $null
    $secret.Dispose()
}
