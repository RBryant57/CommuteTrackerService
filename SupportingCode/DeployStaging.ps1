cls

<#
.SYNOPSIS
    Publishes the CommuteTrackerService (ASP.NET Core) API and deploys it to its IIS staging folder.

.DESCRIPTION
    Runs 'dotnet publish' (Release) into a temporary folder, confirms the output contains the
    app and its web.config, takes the IIS application offline with app_offline.htm, replaces
    the contents of the destination folder with the new build, brings the application back
    online, and finishes with a smoke test against the API.

    The publish runs first, before the destination is touched, so a failed build aborts the
    deployment and leaves the currently deployed API intact.

    Staging URL: http://localhost:9000/CommuteTrackerService/api

.NOTES
    - Adjust $ProjectRoot below to match the location of CommuteTrackerService on your machine.
    - The .NET SDK matching the project's TargetFramework (net10.0) must be installed here, and the
      matching ASP.NET Core Hosting Bundle / runtime must be installed on the IIS server.
    - The IIS application's app pool should be set to "No Managed Code".
    - app_offline.htm is used instead of an app pool recycle: the ASP.NET Core Module shuts the
      app down when it appears, which releases the file locks on the DLLs, and it does not
      require knowing the app pool name.
    - If the deployment fails after the site has been taken offline, app_offline.htm is left in
      place on purpose, so IIS shows the offline page instead of a half-deployed API.
    - This script does not run EF Core migrations.
#>

$ErrorActionPreference = 'Stop'

# --- Configuration (adjust as needed) ---
$ProjectRoot        = "E:\YellowCaddisDevelopment\YCDProjects\YCDServices\CommuteTrackerService"
$ProjectFile        = Join-Path $ProjectRoot "CommuteTrackerService.csproj"
$PublishPath        = Join-Path $ProjectRoot "bin\publish-staging"
$DestinationPath    = "E:\YellowCaddisDevelopment\Webs\YCDServices\CommuteTrackerService"
$BuildConfiguration = "Release"
$ApiUrl             = "http://localhost:9000/CommuteTrackerService/api"
$SmokeTestPath      = "delayReasons"     # a simple GET that also exercises the database connection

# --- Publish the API ---
# Runs before anything on the server is touched. The output goes to a clean folder so stale
# files from an earlier publish can never end up in the deployment.
# Error handling is relaxed for the publish only, and success is judged by the exit code.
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
    throw "dotnet publish failed with exit code $publishExitCode. Deployment aborted; the existing API was not modified."
}

# --- Validate the publish output actually contains the app ---
# An empty or partial folder must never replace the live site.
foreach ($required in @("CommuteTrackerService.dll", "web.config")) {
    if (-not (Test-Path (Join-Path $PublishPath $required))) {
        Write-Error "Publish output is missing $required in: $PublishPath`nThe existing API was not modified."
        exit 1
    }
}

# --- Ensure destination exists ---
if (-not (Test-Path $DestinationPath)) {
    Write-Host "Destination folder does not exist, creating it: $DestinationPath"
    New-Item -ItemType Directory -Path $DestinationPath -Force | Out-Null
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
    throw
}

Write-Host "Deployment complete: $DestinationPath now contains the latest build." -ForegroundColor Green

# --- Smoke test ---
# The first request starts the app, so allow time and a few retries. A failure here is a
# warning, not an error: the deployment itself has already finished.
$smokeUrl = "$ApiUrl/$SmokeTestPath"
Write-Host "Smoke testing $smokeUrl ..."
$smokeOk = $false
for ($attempt = 1; $attempt -le 5; $attempt++) {
    try {
        $response = Invoke-WebRequest -Uri $smokeUrl -UseBasicParsing -TimeoutSec 30
        if ($response.StatusCode -eq 200) { $smokeOk = $true; break }
    }
    catch {
        Start-Sleep -Seconds 3
    }
}
if ($smokeOk) {
    Write-Host "Smoke test passed (HTTP 200)." -ForegroundColor Green
}
else {
    Write-Warning "Smoke test did not return HTTP 200 from $smokeUrl. Check IIS, the Hosting Bundle, and the database connection."
}
