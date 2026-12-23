<#
.SYNOPSIS
    Publishes the CommuteTrackerService (ASP.NET Core) API and deploys it to its PRODUCTION IIS folder.

.DESCRIPTION
    1. Runs 'dotnet publish' (Release) into a clean temporary folder.
    2. Confirms the output contains the app and its web.config.
    3. Asks for confirmation (skip with -Force).
    4. Backs up the current production files.
    5. Takes the IIS application offline with app_offline.htm, replaces the destination
       contents with the new build, and brings the application back online.
    6. Smoke tests the API and reports the deployed version and database connection.

    The publish runs first and the backup runs before anything is changed, so a failed build
    aborts the deployment and leaves production untouched.

    Production URL: http://localhost:8000/CommuteTrackerService/api

.PARAMETER Force
    Skip the "type deploy to continue" confirmation (for unattended runs).

.NOTES
    - Adjust $ProjectRoot below to match the location of CommuteTrackerService on your machine.
    - The .NET SDK matching the project's TargetFramework (net10.0) must be installed here, and the
      matching ASP.NET Core Hosting Bundle / runtime must be installed on the IIS server.
    - The IIS application's app pool should be set to "No Managed Code".
    - app_offline.htm is used instead of an app pool recycle: the ASP.NET Core Module shuts the
      app down when it appears, which releases the file locks on the DLLs.
    - Backups go to $BackupRoot (inside the project's git-ignored bin folder, so they are never
      served by IIS). The newest $BackupsToKeep are kept. They contain appsettings.json, so treat
      them like the live site.
    - To roll back: take the site offline (create app_offline.htm in the destination), copy the
      contents of the backup folder over the destination, then delete app_offline.htm.
    - If the deployment fails after the site has been taken offline, app_offline.htm is left in
      place on purpose, so IIS shows the offline page instead of a half-deployed API.
    - This script does not run EF Core migrations.
#>

[CmdletBinding()]
param(
    [switch]$Force
)

cls

$ErrorActionPreference = 'Stop'

# --- Configuration (adjust as needed) ---
$ProjectRoot        = "E:\YellowCaddisDevelopment\YCDProjects\YCDServices\CommuteTrackerService"
$ProjectFile        = Join-Path $ProjectRoot "CommuteTrackerService.csproj"
$PublishPath        = Join-Path $ProjectRoot "bin\publish-production"
$DestinationPath    = "E:\Webs\YCDServices\CommuteTrackerService"
$BackupRoot         = Join-Path $ProjectRoot "bin\deploy-backups\production"
$BackupsToKeep      = 5
$BuildConfiguration = "Release"
$ApiUrl             = "http://localhost:8000/CommuteTrackerService/api"

# --- Pre-flight: the production folder must already exist ---
# It is created by setting up the IIS application. A missing folder usually means a typo in
# $DestinationPath, and creating it here would deploy to a place IIS does not serve.
if (-not (Test-Path $DestinationPath)) {
    throw "Production folder not found: $DestinationPath`nCreate the IIS application first, or correct `$DestinationPath. Nothing was changed."
}

# --- Publish the API ---
# Output goes to a clean folder so stale files from an earlier publish can never end up in the
# deployment. Error handling is relaxed for the publish only, and success is judged by the exit code.
Write-Host "Publishing CommuteTrackerService ($BuildConfiguration) from $ProjectRoot ..."
if (Test-Path $PublishPath) {
    Remove-Item -Path $PublishPath -Recurse -Force
}
Push-Location $ProjectRoot
$previousErrorAction = $ErrorActionPreference
$ErrorActionPreference = 'Continue'
try {
    dotnet publish $ProjectFile --configuration $BuildConfiguration --output $PublishPath --nologo
    $publishExitCode = $LASTEXITCODE
}
finally {
    $ErrorActionPreference = $previousErrorAction
    Pop-Location
}
if ($publishExitCode -ne 0) {
    throw "dotnet publish failed with exit code $publishExitCode. Deployment aborted; production was not modified."
}

# --- Validate the publish output actually contains the app ---
# An empty or partial folder must never replace the live site.
foreach ($required in @("CommuteTrackerService.dll", "web.config")) {
    if (-not (Test-Path (Join-Path $PublishPath $required))) {
        throw "Publish output is missing $required in: $PublishPath`nDeployment aborted; production was not modified."
    }
}

# --- Confirm before touching production ---
if (-not $Force) {
    Write-Host ""
    Write-Host "The build succeeded. About to REPLACE the PRODUCTION API at:" -ForegroundColor Yellow
    Write-Host "  $DestinationPath" -ForegroundColor Yellow
    $answer = Read-Host "Type 'deploy' to continue"
    if ($answer -ne "deploy") {
        Write-Host "Cancelled. Production was not modified."
        return
    }
}

# --- Back up the current production files (while the site is still live) ---
$backupPath = $null
$existing = @(Get-ChildItem -Path $DestinationPath -Force | Where-Object { $_.Name -ne "app_offline.htm" })
if ($existing.Count -gt 0) {
    $backupPath = Join-Path $BackupRoot (Get-Date -Format "yyyyMMdd-HHmmss")
    Write-Host "Backing up the current production files to $backupPath ..."
    New-Item -ItemType Directory -Path $backupPath -Force | Out-Null
    $existing | Copy-Item -Destination $backupPath -Recurse -Force
}
else {
    Write-Host "The production folder is empty, so there is nothing to back up."
}

$AppOfflineFile = Join-Path $DestinationPath "app_offline.htm"

try {
    # --- Take the application offline to release file locks ---
    Write-Host "Taking the application offline (app_offline.htm) ..."
    Set-Content -Path $AppOfflineFile -Value "<html><body><h1>CommuteTrackerService is being updated.</h1><p>Please try again in a moment.</p></body></html>" -Encoding UTF8
    Start-Sleep -Seconds 5

    # --- Clear existing destination contents (avoids stale build artifacts) ---
    # Everything except app_offline.htm is removed. Retries cover a worker process that is
    # slow to let go of its files.
    Write-Host "Clearing existing contents of $DestinationPath ..."
    $maxAttempts = 10
    for ($attempt = 1; $attempt -le $maxAttempts; $attempt++) {
        try {
            Get-ChildItem -Path $DestinationPath -Force |
                Where-Object { $_.Name -ne "app_offline.htm" } |
                Remove-Item -Recurse -Force -ErrorAction Stop
            break
        }
        catch {
            if ($attempt -eq $maxAttempts) { throw }
            Write-Host "Files still in use, retrying ($attempt/$maxAttempts) ..."
            Start-Sleep -Seconds 2
        }
    }

    # --- Move new build output into place ---
    Write-Host "Moving build output from $PublishPath to $DestinationPath ..."
    Get-ChildItem -Path $PublishPath -Force | Move-Item -Destination $DestinationPath -Force

    # --- Bring the application back online ---
    Remove-Item -Path $AppOfflineFile -Force
}
catch {
    Write-Warning "Deployment failed part-way. app_offline.htm was left in $DestinationPath so the site shows the offline page instead of a half-deployed API."
    if ($backupPath) {
        Write-Warning "The previous version is backed up at: $backupPath"
    }
    throw
}

Write-Host "Deployment complete: $DestinationPath now contains the latest build." -ForegroundColor Green

# --- Keep only the newest backups ---
if (Test-Path $BackupRoot) {
    Get-ChildItem -Path $BackupRoot -Directory |
        Sort-Object Name -Descending |
        Select-Object -Skip $BackupsToKeep |
        Remove-Item -Recurse -Force
}

# --- Smoke test ---
# The first request starts the app, so allow time and a few retries. serviceInfo also opens a
# database connection, so a pass means the app is running AND can reach its database. A failure
# here is a warning, not an error: the deployment itself has already finished.
$smokeUrl = "$ApiUrl/serviceInfo"
Write-Host "Smoke testing $smokeUrl ..."
$info = $null
for ($attempt = 1; $attempt -le 5; $attempt++) {
    try {
        $response = Invoke-WebRequest -Uri $smokeUrl -UseBasicParsing -TimeoutSec 30
        if ($response.StatusCode -eq 200) {
            $info = $response.Content | ConvertFrom-Json
            break
        }
    }
    catch {
        Start-Sleep -Seconds 3
    }
}

if ($null -eq $info) {
    Write-Warning "The smoke test did not get HTTP 200 from $smokeUrl. Check IIS, the Hosting Bundle, and the database connection."
    if ($backupPath) {
        Write-Warning "To roll back, restore the files from: $backupPath"
    }
}
else {
    Write-Host "Deployed version : $($info.service.version)  (commit $($info.service.commit))"
    Write-Host "Database         : $($info.database.name) on $($info.database.server)"
    if ($info.database.connected) {
        Write-Host "Database connection OK ($($info.database.responseMs) ms)." -ForegroundColor Green
    }
    else {
        Write-Warning "The API is running but cannot connect to its database: $($info.database.error)"
        if ($backupPath) {
            Write-Warning "To roll back, restore the files from: $backupPath"
        }
    }
}
