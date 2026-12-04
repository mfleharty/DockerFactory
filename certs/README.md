# Extra root certificates

Put PEM files named `*.crt` here, and the orchestrator and worker images will
trust them. They are gitignored: this repository is public, and a company's
root certificate says which network security product it uses.

**Why:** some company networks inspect HTTPS and re-sign it with their own root
certificate. Windows already trusts that certificate, but a Linux container
does not. The symptom is `x509: certificate signed by unknown authority`
(gh, git) or `unable to get local issuer certificate` (curl) for github.com
or api.anthropic.com.

**Export the certificate from Windows**, matching part of its name. Then rebuild:

```powershell
./scripts/Export-RootCertificate.ps1 -Match Aurascape
docker compose build orchestrator worker
```

With no `.crt` files here, the images build and work as they would on a
network with no inspection.
