[CmdletBinding()]
param(
    [string] $PublishPath = (Join-Path $PSScriptRoot '../PawsNClaws.Local/bin/qa-publish')
)

$ErrorActionPreference = 'Stop'
$site = (Resolve-Path -LiteralPath 'C:\Sites\PawsNClaws-QA').ProviderPath
$release = (Resolve-Path -LiteralPath $PublishPath).ProviderPath
$configPath = Join-Path $site 'web.config'
$markerPath = Join-Path $site 'app_offline.htm'
[xml] $config = Get-Content -LiteralPath $configPath -Raw
$environment = $config.SelectSingleNode('//aspNetCore/environmentVariables')
if ($null -eq $environment) { throw 'The QA site must have existing IIS environment variables.' }

$connection = $environment.SelectSingleNode("environmentVariable[@name='ConnectionStrings__LocalConnection']")
$connectionBuilder = [System.Data.Common.DbConnectionStringBuilder]::new()
if ($null -ne $connection) { $connectionBuilder.set_ConnectionString($connection.GetAttribute('value')) }
$database = if ($connectionBuilder.ContainsKey('Database')) {
    $connectionBuilder.get_Item('Database')
}
elseif ($connectionBuilder.ContainsKey('Initial Catalog')) {
    $connectionBuilder.get_Item('Initial Catalog')
}
if ($database -ine 'PawsNClaws_QA') { throw 'The IIS connection string must target PawsNClaws_QA.' }
if (Test-Path -LiteralPath $markerPath) { throw 'The site already has an app_offline.htm file.' }
if (!(Test-Path -LiteralPath (Join-Path $release 'PawsNClaws.Local.dll') -PathType Leaf) -or
    !(Test-Path -LiteralPath (Join-Path $release 'appsettings.QA.json') -PathType Leaf)) {
    throw 'The QA publish folder must contain the app DLL and appsettings.QA.json.'
}
if ($release -ieq $site -or $release.StartsWith("$site\", [StringComparison]::OrdinalIgnoreCase) -or
    $site.StartsWith("$release\", [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Use a publish folder separate from the IIS site directory.'
}

foreach ($setting in @{
    DOTNET_ENVIRONMENT = 'QA'
    ASPNETCORE_ENVIRONMENT = 'QA'
    TextBee__Enabled = 'false'
    Grooming__HomeService__DepositPercent = '50'
}.GetEnumerator()) {
    $node = $environment.SelectSingleNode("environmentVariable[@name='$($setting.Key)']")
    if ($null -eq $node) {
        $node = $config.CreateElement('environmentVariable')
        $node.SetAttribute('name', $setting.Key)
        [void] $environment.AppendChild($node)
    }
    $node.SetAttribute('value', $setting.Value)
}

$backup = Join-Path ([IO.Path]::GetTempPath()) "PawsNClaws-QA-deploy-$([guid]::NewGuid().ToString('N'))"
[void] [IO.Directory]::CreateDirectory($backup)
$files = @(Get-ChildItem -LiteralPath $release -Recurse -File | Where-Object {
    $_.Name -notin 'web.config', 'app_offline.htm' -and
    ($_.Name -notlike 'appsettings*.json' -or $_.Name -eq 'appsettings.QA.json')
})
$changes = [Collections.Generic.List[object]]::new()
Copy-Item -LiteralPath $configPath -Destination (Join-Path $backup 'web.config')

New-Item -Path $markerPath -ItemType File -Value 'QA update in progress.' | Out-Null
try {
    foreach ($file in $files) {
        $relative = $file.FullName.Substring($release.Length + 1)
        $destination = Join-Path $site $relative
        $previous = $null
        if (Test-Path -LiteralPath $destination -PathType Leaf) {
            $previous = Join-Path $backup $relative
            [void] [IO.Directory]::CreateDirectory((Split-Path -Parent $previous))
            Copy-Item -LiteralPath $destination -Destination $previous
        }
        $changes.Add(@{ Destination = $destination; Previous = $previous })
        [void] [IO.Directory]::CreateDirectory((Split-Path -Parent $destination))
        for ($attempt = 1; ; $attempt++) {
            try {
                Copy-Item -LiteralPath $file.FullName -Destination $destination -Force
                break
            }
            catch {
                if ($attempt -ge 10) { throw }
                Start-Sleep -Seconds 1
            }
        }
    }
    $config.Save($configPath)
}
catch {
    try {
        foreach ($change in $changes) {
            if ($change.Previous) {
                Copy-Item -LiteralPath $change.Previous -Destination $change.Destination -Force
            }
            elseif (Test-Path -LiteralPath $change.Destination -PathType Leaf) {
                Remove-Item -LiteralPath $change.Destination
            }
        }
        Copy-Item -LiteralPath (Join-Path $backup 'web.config') -Destination $configPath -Force
    }
    catch {
        throw "Deployment and rollback failed. The QA site is offline. Backup files are in $backup. $($_.Exception.Message)"
    }
    Remove-Item -LiteralPath $markerPath
    throw
}
Remove-Item -LiteralPath $markerPath
Write-Output "QA release copied. Previous files are in $backup."
