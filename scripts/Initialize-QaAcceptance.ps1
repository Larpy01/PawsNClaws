#Requires -Version 5.1
[CmdletBinding()]
param(
    [string]$SqlServer = 'localhost',
    [string]$Database = 'PawsNClaws_QA',
    [string]$LocalAppDirectory = (Join-Path $PSScriptRoot '../PawsNClaws.Local'),
    [string]$LocalAppDll,
    [string]$SeedScript = (Join-Path $PSScriptRoot 'Seed-QaGroomingCatalog.sql'),
    [string]$CredentialFile = (Join-Path $env:LOCALAPPDATA 'PawsNClaws/qa-acceptance-credentials.clixml'),
    [Parameter(Mandatory)][switch]$Apply
)

$ErrorActionPreference = 'Stop'
if (-not $Apply -or $env:OS -ne 'Windows_NT' -or $Database -ine 'PawsNClaws_QA') {
    throw 'Run with -Apply on Windows against the PawsNClaws_QA database.'
}

$appDirectory = (Resolve-Path -LiteralPath $LocalAppDirectory).ProviderPath
if (-not $LocalAppDll) {
    $LocalAppDll = Join-Path $appDirectory 'bin/Release/net10.0/PawsNClaws.Local.dll'
}
$appDll = (Resolve-Path -LiteralPath $LocalAppDll).ProviderPath
$seed = Get-Content -LiteralPath $SeedScript -Raw
$actorDeclaration = 'DECLARE @ActorEmail nvarchar(256) = NULL;'
$dryRunDeclaration = 'DECLARE @DryRun bit = 1;'
if (-not $seed.Contains($actorDeclaration) -or -not $seed.Contains($dryRunDeclaration)) {
    throw 'The seed script must include its QA actor and dry-run declarations.'
}
$seed = $seed.Replace($actorDeclaration, 'DECLARE @ActorEmail nvarchar(256) = @QaActorEmail;')
$seed = $seed.Replace($dryRunDeclaration, 'DECLARE @DryRun bit = @QaDryRun;')

$accountSecrets = [ordered]@{
    'qa-manager@example.test' = 'PAWSNCLAWS_QA_MANAGER_PASSWORD'
    'qa-cashier@example.test' = 'PAWSNCLAWS_QA_CASHIER_PASSWORD'
    'qa-superadmin@example.test' = 'PAWSNCLAWS_QA_SUPERADMIN_PASSWORD'
}
$sqlOptions = [System.Data.SqlClient.SqlConnectionStringBuilder]::new()
$sqlOptions['Data Source'] = $SqlServer
$sqlOptions['Initial Catalog'] = $Database
$sqlOptions['Integrated Security'] = $true
$sqlOptions['Encrypt'] = $true
$sqlOptions['TrustServerCertificate'] = $SqlServer -match '^(localhost|127\.0\.0\.1|\.)([\\,]|$)'
$sqlOptions['Connect Timeout'] = 10
$sqlOptions['Pooling'] = $false
$connectionString = $sqlOptions.ConnectionString

function Invoke-QaSeed([bool]$DryRun) {
    $connection = [System.Data.SqlClient.SqlConnection]::new($connectionString)
    try {
        $connection.Open()
        $command = $connection.CreateCommand()
        try {
            $command.CommandText = $seed
            $command.CommandTimeout = 60
            $command.Parameters.Add('@QaActorEmail', [System.Data.SqlDbType]::NVarChar, 256).Value = 'qa-manager@example.test'
            $command.Parameters.Add('@QaDryRun', [System.Data.SqlDbType]::Bit).Value = $DryRun
            $reader = $command.ExecuteReader()
            try {
                if (-not $reader.Read()) { throw 'The seed script returned no result.' }
                [pscustomobject]@{
                    DryRun = [bool]$reader['DryRun']
                    ProductsProcessed = [int]$reader['ProductsProcessed']
                    ExistingProductsSkipped = [int]$reader['ExistingProductsSkipped']
                    SyntheticUnitsProcessed = [decimal]$reader['SyntheticUnitsProcessed']
                }
            }
            finally { $reader.Dispose() }
        }
        finally { $command.Dispose() }
    }
    finally { $connection.Dispose() }
}

function Initialize-QaAcceptance {
    $credentialPath = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($CredentialFile)
    if (-not (Test-Path -LiteralPath $credentialPath -PathType Leaf)) {
        $connection = [System.Data.SqlClient.SqlConnection]::new($connectionString)
        try {
            $connection.Open()
            $command = $connection.CreateCommand()
            try {
                $command.CommandText = @'
    SELECT COUNT(*) FROM dbo.AspNetUsers
    WHERE NormalizedEmail IN (N'QA-MANAGER@EXAMPLE.TEST', N'QA-CASHIER@EXAMPLE.TEST', N'QA-SUPERADMIN@EXAMPLE.TEST')
       OR NormalizedUserName IN (N'QA-MANAGER@EXAMPLE.TEST', N'QA-CASHIER@EXAMPLE.TEST', N'QA-SUPERADMIN@EXAMPLE.TEST');
'@
                if ([int]$command.ExecuteScalar() -ne 0) {
                    throw 'QA staff accounts already exist. Supply their original DPAPI credential file with -CredentialFile.'
                }
            }
            finally { $command.Dispose() }
        }
        finally { $connection.Dispose() }

        [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($credentialPath))
        $passwords = @{}
        $random = [Security.Cryptography.RandomNumberGenerator]::Create()
        try {
            foreach ($email in $accountSecrets.Keys) {
                $bytes = [byte[]]::new(32)
                $random.GetBytes($bytes)
                $passwords[$email] = ConvertTo-SecureString ('Qa!9' + [Convert]::ToBase64String($bytes)) -AsPlainText -Force
                [Array]::Clear($bytes, 0, $bytes.Length)
            }
        }
        finally { $random.Dispose() }

        $temporaryFile = "$credentialPath.$([Guid]::NewGuid().ToString('N')).tmp"
        try {
            [pscustomobject]@{ Server = $SqlServer; Database = $Database; Passwords = $passwords } |
                Export-Clixml -LiteralPath $temporaryFile
            # Write before account creation, then publish atomically without replacing another operator's file.
            [IO.File]::Move($temporaryFile, $credentialPath)
        }
        finally {
            if (Test-Path -LiteralPath $temporaryFile) { Remove-Item -LiteralPath $temporaryFile }
        }
    }

    $credentialSet = Import-Clixml -LiteralPath $credentialPath
    if ($credentialSet.Server -ine $SqlServer -or $credentialSet.Database -ine $Database) {
        throw 'Choose a credential file for the selected SQL Server and QA database.'
    }
    foreach ($email in $accountSecrets.Keys) {
        if ($credentialSet.Passwords[$email] -isnot [Security.SecureString]) {
            throw 'The QA credential file is missing a protected staff password.'
        }
    }

    $provisioningEnvironment = @{
        ASPNETCORE_ENVIRONMENT = 'Production'
        DOTNET_ENVIRONMENT = 'Production'
        ConnectionStrings__LocalConnection = $connectionString
        PAWSNCLAWS_QA_PROVISION = '1'
        PAWSNCLAWS_QA_LOCAL_DATABASE = $Database
    }
    $savedEnvironment = @{}
    try {
        foreach ($name in @($provisioningEnvironment.Keys) + @($accountSecrets.Values)) {
            $savedEnvironment[$name] = [Environment]::GetEnvironmentVariable($name)
        }
        foreach ($name in $provisioningEnvironment.Keys) {
            [Environment]::SetEnvironmentVariable($name, $provisioningEnvironment[$name])
        }
        foreach ($email in $accountSecrets.Keys) {
            $password = [pscredential]::new($email, $credentialSet.Passwords[$email])
            [Environment]::SetEnvironmentVariable($accountSecrets[$email], $password.GetNetworkCredential().Password)
        }
        Push-Location -LiteralPath $appDirectory
        try {
            & dotnet $appDll --provision-qa-accounts
            if ($LASTEXITCODE -ne 0) { throw "QA staff provisioning failed with exit code $LASTEXITCODE." }
        }
        finally { Pop-Location }
    }
    finally {
        foreach ($name in $savedEnvironment.Keys) {
            [Environment]::SetEnvironmentVariable($name, $savedEnvironment[$name])
        }
    }

    $preview = Invoke-QaSeed -DryRun $true
    if (-not $preview.DryRun) { throw 'The QA preview did not report a dry run.' }
    Write-Host "Catalog preview processed $($preview.ProductsProcessed) fixtures and would record $($preview.SyntheticUnitsProcessed) synthetic units."

    $committed = Invoke-QaSeed -DryRun $false
    if ($committed.DryRun) { throw 'The QA catalog commit returned a dry-run result.' }
    Write-Host "Catalog commit recorded $($committed.ProductsProcessed) fixtures and $($committed.SyntheticUnitsProcessed) synthetic units."

    $replay = Invoke-QaSeed -DryRun $false
    if ($replay.DryRun -or $replay.ProductsProcessed -ne 0 -or $replay.SyntheticUnitsProcessed -ne 0) {
        throw 'The catalog replay did not return zero changes.'
    }
    Write-Host "Catalog replay verified zero changes. Staff credentials are protected at $credentialPath."
}

$lockConnection = [System.Data.SqlClient.SqlConnection]::new($connectionString)
try {
    $lockConnection.Open()
    $lockCommand = $lockConnection.CreateCommand()
    try {
        $lockCommand.CommandText = @"
DECLARE @Result int;
EXEC @Result = sys.sp_getapplock
    @Resource = N'PawsNClaws QA acceptance initialization',
    @LockMode = N'Exclusive',
    @LockOwner = N'Session',
    @LockTimeout = 10000;
SELECT @Result;
"@
        if ([int]$lockCommand.ExecuteScalar() -lt 0) {
            throw 'Another operator may be initializing this QA database. Retry after it finishes.'
        }
    }
    finally { $lockCommand.Dispose() }

    Initialize-QaAcceptance
}
finally { $lockConnection.Dispose() }
