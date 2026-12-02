# ClothingStoreERP.Seed

Seed is a standalone console application for the deliberate creation of the initial Admin account. It reuses Infrastructure's `InitialAdminProvisioner`; it does not apply migrations and is never run by Web startup.

## Environment and configuration

Seed reads `ASPNETCORE_ENVIRONMENT` explicitly. `Development` selects only `src\ClothingStoreERP.Web\appsettings.Development.json`; `Production` selects only `src\ClothingStoreERP.Web\appsettings.json`. If the variable is unset, Seed uses `Production`. Any other value is rejected. It does not merge the two files, use connection-string environment variables, or fall back from Production to Development.

Each selected file must define `ConnectionStrings:DefaultConnection`. Seed locates the Web configuration directory relative to its executable location, not the current working directory. In a source checkout it finds `src\ClothingStoreERP.Web`; for deployment, keep the Web configuration directory beside the Seed deployment folder (or place the Web config beside the Seed executable). The customer deployment must supply the customer-specific connection string in the deployed Web `appsettings.json`.

Keep real credentials and sensitive connection strings out of source control. Restrict deployed appsettings file and directory permissions to the service/operator accounts that require access. Seed displays only the parsed SQL Server and database names, never the full connection string.

## Commands

Run from the repository root in PowerShell for local Development:

```powershell
$env:ASPNETCORE_ENVIRONMENT = 'Development'
dotnet run --project .\src\ClothingStoreERP.Seed\ClothingStoreERP.Seed.csproj
```

On the customer server or an authorized machine with SQL Server access, run the published Seed assembly with the deployed Web `appsettings.json`:

```powershell
$env:ASPNETCORE_ENVIRONMENT = 'Production'
dotnet C:\path\to\ClothingStoreERP.Seed.dll
```

The published Seed assembly and Web configuration must remain in the relative layout described above. No per-customer source change or rebuild is needed; update only the customer's deployed Web `appsettings.json` and protect it with server permissions.

## Operator interaction

Seed prints the target SQL Server and database and asks for target confirmation. It then asks for the Admin username, prompts twice for the password without echoing any characters, and requests a final confirmation before provisioning. Passwords are accepted only from these interactive prompts, not command-line arguments, URLs, or configuration. Declining a confirmation or entering mismatched passwords exits without invoking the provisioner.

The Identity schema must already exist. Provisioning retains the existing no-op, conflict, transaction rollback, SQL application lock, retry, registered password hasher, and narrowly scoped bootstrap password-policy behavior. Global Identity password and lockout settings are unchanged.

## Exit codes

| Code | Meaning |
|---:|---|
| 0 | Initial Admin created |
| 1 | Admin already exists; no changes |
| 2 | Configuration rejected |
| 3 | Username conflict; no changes |
| 4 | Provisioning failure |
| 5 | Operator cancelled; no changes |
