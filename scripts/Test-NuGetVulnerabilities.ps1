[CmdletBinding()]
param()

$repository = Split-Path -Parent $PSScriptRoot
$solution = Join-Path $repository 'PawsNClaws.slnx'

# Scan the existing restore without changing dependencies or installing packages.
$output = dotnet package list --project "$solution" --no-restore --vulnerable --include-transitive --format json --output-version 1
$status = $LASTEXITCODE
$output | Write-Output
if ($status -ne 0) { exit $status }

$report = $output | Out-String | ConvertFrom-Json -ErrorAction Stop
if ($report.version -ne 1 -or !$report.projects) {
    throw 'NuGet did not return a dependency audit for the solution.'
}
$problems = foreach ($item in @($report) + @($report.projects)) {
    foreach ($problem in $item.problems) {
        if ($null -ne $problem) { $problem }
    }
}
if ($problems) {
    Write-Error 'NuGet reported problems during the dependency audit. Review the report before treating it as complete.'
    exit 1
}

foreach ($project in $report.projects) {
    foreach ($framework in $project.frameworks) {
        $packages = @($framework.topLevelPackages) + @($framework.transitivePackages)
        if ($packages | Where-Object { $_.vulnerabilities }) { exit 1 }
    }
}

exit 0
