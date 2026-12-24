param(
    [Parameter(Mandatory)]
    [ValidateSet('register', 'login')]
    [string]$Action
)
$ErrorActionPreference = 'Stop'
$email = Read-Host 'Email'
$password = Read-Host 'Account password (not the database password)' -AsSecureString
try {
    $body = @{
        email = $email.Trim()
        password = [System.Net.NetworkCredential]::new('', $password).Password
    } | ConvertTo-Json -Compress
    $session = Invoke-RestMethod -Method Post -Uri "http://localhost:5144/api/v1/auth/$Action" `
        -ContentType 'application/json; charset=utf-8' -Body ([Text.Encoding]::UTF8.GetBytes($body))
    if ($session.confirmationRequired) {
        Write-Host 'Confirm your email before logging in.'
    } elseif ($session.accessToken) {
        # Capture the result in a variable. Do not print the bearer token.
        @{ Authorization = "Bearer $($session.accessToken)" }
    } else {
        throw 'No session returned.'
    }
} finally {
    $password.Dispose()
    $body = $null
    $session = $null
}
