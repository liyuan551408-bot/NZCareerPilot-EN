param([string]$Role = 'postgres')
$ErrorActionPreference = 'Stop'
$dir = Join-Path $env:LOCALAPPDATA 'NZCareerPilot'
New-Item -ItemType Directory -Force -Path $dir | Out-Null
$cert = Join-Path $dir 'prod-ca-2021.crt'
Invoke-WebRequest -UseBasicParsing -Uri 'https://supabase-downloads.s3-ap-southeast-1.amazonaws.com/prod/ssl/prod-ca-2021.crt' -OutFile $cert
if ((Get-FileHash $cert).Hash -ne '700723581420DD1AC98FD7E9AC529F0EF210EADCAF87FC868A3AD7D114C2F3B7') {
    throw 'Unexpected Supabase CA certificate. Check the certificate in the Supabase dashboard.'
}
$connection = New-Object System.Data.Common.DbConnectionStringBuilder
$connection['Host'] = 'aws-0-eu-central-1.pooler.supabase.com'
$connection['Port'] = '5432'
$connection['Database'] = 'postgres'
$connection['Username'] = "$Role.cuubapewzgaefxuknmsj"
$connection['SSL Mode'] = 'VerifyFull'
$connection['Root Certificate'] = [string]$cert
$connection['Maximum Pool Size'] = '5'
$secret = Read-Host 'Supabase database password' -AsSecureString
if (!$secret.Length) { throw 'Password is required.' }
try {
    $connection['Password'] = [System.Net.NetworkCredential]::new('', $secret).Password
    & (Join-Path $PSScriptRoot 'Save-DevelopmentSecrets.ps1') -Values @{ 'ConnectionStrings:CareerPilot' = $connection.get_ConnectionString() }
} finally {
    $connection.Clear()
    $secret.Dispose()
}
