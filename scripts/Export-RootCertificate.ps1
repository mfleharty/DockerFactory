<#
.SYNOPSIS
Copies a trusted root certificate from the Windows store into certs/ as PEM,
so the Docker images trust it too. See certs/README.md.

.EXAMPLE
./scripts/Export-RootCertificate.ps1 -Match Aurascape
#>
param(
    [Parameter(Mandatory)]
    [string] $Match
)

$found = Get-ChildItem Cert:\LocalMachine\Root, Cert:\CurrentUser\Root |
    Where-Object Subject -match $Match |
    Sort-Object Thumbprint -Unique

if (-not $found) {
    Write-Error "No trusted root certificate has '$Match' in its subject."
    exit 1
}

$certs = Join-Path $PSScriptRoot '..\certs'
foreach ($cert in $found) {
    $name = ($cert.GetNameInfo('SimpleName', $false) -replace '[^A-Za-z0-9.-]+', '-').Trim('-')
    $path = Join-Path $certs "$name.crt"
    $pem = "-----BEGIN CERTIFICATE-----`n" +
        [Convert]::ToBase64String($cert.RawData, 'InsertLineBreaks').Replace("`r`n", "`n") +
        "`n-----END CERTIFICATE-----`n"
    [IO.File]::WriteAllText($path, $pem)
    Write-Host "Wrote $(Resolve-Path $path)  ($($cert.Subject), expires $($cert.NotAfter.ToString('yyyy-MM-dd')))"
}
