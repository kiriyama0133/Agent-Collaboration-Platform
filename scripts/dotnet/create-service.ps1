# ==========================================
# Tool Script: Create a new microservice and reload solution
# ==========================================
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8

$templateShortName = "gencos.cleanarchitecture"
$localTemplatePath = Join-Path $PSScriptRoot "..\..\packages\MafService"
$packagesPath = "packages"

Write-Host ">>> Checking if '$templateShortName' template is installed..." -ForegroundColor Cyan

# 1. Check if the template is installed
$installedTemplates = dotnet new list $templateShortName 2>&1 | Out-String
if ($installedTemplates -match $templateShortName) {
    Write-Host "  -> Template '$templateShortName' found!" -ForegroundColor Green
}
else {
    Write-Host "  -> Template NOT found. Installing from '$localTemplatePath'..." -ForegroundColor Yellow
    try {
        dotnet new install $localTemplatePath --force
        Write-Host "  -> Template installed successfully!" -ForegroundColor Green
    }
    catch {
        Write-Host "  -> ERROR: Failed to install template from '$localTemplatePath'." -ForegroundColor Red
        Write-Host $_.Exception.Message
        exit 1
    }
}

# 2. Prompt for project name
Write-Host ""
$ProjectName = Read-Host "Please enter the new microservice name (e.g., UserServer)"

# Validate input
if ([string]::IsNullOrWhiteSpace($ProjectName)) {
    Write-Host "ERROR: Project name cannot be empty." -ForegroundColor Red
    exit 1
}

$targetPath = Join-Path $packagesPath $ProjectName
if (Test-Path $targetPath) {
    Write-Host "ERROR: Directory '$targetPath' already exists. Aborting to prevent overwrite." -ForegroundColor Red
    exit 1
}

# 3. Create the project
Write-Host ">>> Creating project '$ProjectName' in '$targetPath'..." -ForegroundColor Cyan

try {
    dotnet new $templateShortName -n $ProjectName -o $targetPath
    Write-Host "  -> Project created successfully!" -ForegroundColor Green
}
catch {
    Write-Host "ERROR: Failed to create project using template '$templateShortName'." -ForegroundColor Red
    Write-Host "Please verify the template short name by running 'dotnet new list'." -ForegroundColor Yellow
    Write-Host $_.Exception.Message
    exit 1
}

# 4. Run the reload script
Write-Host ">>> Triggering project-reload.ps1 to refresh the solution..." -ForegroundColor Cyan
$reloadScript = Join-Path $PSScriptRoot "project-reload.ps1"

if (Test-Path $reloadScript) {
    & $reloadScript
}
else {
    Write-Host "WARNING: project-reload.ps1 not found at $reloadScript. Please reload manually." -ForegroundColor Yellow
}

Write-Host "🎉 All done! Open Platform.slnx in Visual Studio to see the new project." -ForegroundColor Magenta
