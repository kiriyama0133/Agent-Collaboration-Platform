# Force console output to UTF-8 just in case
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8

Write-Host ">>> Reloading solution..." -ForegroundColor Cyan

$packagesPath = "packages"
$solutionName = "Platform"
$slnxPath = "$solutionName.slnx"

# 1. Check .NET SDK for .slnx support
try {
    dotnet new sln -n "TempCheck" --format slnx -o "$env:TEMP" | Out-Null
    Remove-Item "$env:TEMP\TempCheck.slnx" -Force -ErrorAction SilentlyContinue
} catch {
    Write-Host "ERROR: Current .NET SDK does not support --format slnx." -ForegroundColor Red
    exit 1
}

# 2. Rename duplicate Host.csproj
Write-Host ">>> Checking for duplicate Host.csproj..." -ForegroundColor Cyan
Get-ChildItem -Path $packagesPath -Filter "Host.csproj" -Recurse | ForEach-Object {
    $parentFolder = $_.Directory.Name 
    $serviceName = $_.Directory.Parent.Parent.Name 
    if ($serviceName -eq "src") { $serviceName = $_.Directory.Parent.Parent.Parent.Name }

    $newFileName = "$serviceName.$parentFolder.csproj"
    if ($_.Name -ne $newFileName) {
        Write-Host "  -> Renaming: $($_.Name) to $newFileName" -ForegroundColor Yellow
        Rename-Item -Path $_.FullName -NewName $newFileName -Force
    }
}

# 3. Recreate .slnx
Write-Host ">>> Recreating $slnxPath..." -ForegroundColor Cyan
if (Test-Path $slnxPath) { Remove-Item $slnxPath -Force }
dotnet new sln -n $solutionName --format slnx | Out-Null

# 4. Add all C# projects (including AppHost & packages)
$searchPaths = @($packagesPath)
if (Test-Path "AppHost") { $searchPaths += "AppHost" }
$allProjects = Get-ChildItem -Path $searchPaths -Filter "*.csproj" -Recurse | Select-Object -ExpandProperty FullName
if ($allProjects.Count -gt 0) {
    dotnet sln $slnxPath add $allProjects | Out-Null
    Write-Host ">>> Added $($allProjects.Count) projects to solution." -ForegroundColor Green
}

# 5. Inject Solution Items (Files & Folders)
Write-Host ">>> Injecting Solution Items..." -ForegroundColor Cyan
[xml]$xml = Get-Content $slnxPath -Raw

# Helper function to add files
function Add-SlnxFile {
    param($xml, $folderPath, $filePath)
    
    $folderNode = $xml.Solution.Folder | Where-Object { $_.Name -eq $folderPath }
    if ($null -eq $folderNode) {
        $folderNode = $xml.CreateElement("Folder")
        $folderNode.SetAttribute("Name", $folderPath)
        $xml.Solution.AppendChild($folderNode) | Out-Null
    }
    
    $fileNode = $xml.CreateElement("File")
    $fileNode.SetAttribute("Path", $filePath)
    $folderNode.AppendChild($fileNode) | Out-Null
}

# Add root files
if (Test-Path "AGENTS.md") { Add-SlnxFile $xml "/Solution Items/" "AGENTS.md" }
if (Test-Path "package.json") { Add-SlnxFile $xml "/Solution Items/" "package.json" }

# Add docs folder (*.md only)
if (Test-Path "docs") {
    Get-ChildItem -Path "docs" -Filter "*.md" -Recurse | ForEach-Object {
        $relPath = $_.FullName.Replace((Get-Location).Path + "\", "").Replace("\", "/")
        Add-SlnxFile $xml "/docs/" $relPath
    }
}

# Add scripts folder
if (Test-Path "scripts/dotnet/project-reload.ps1") {
    Add-SlnxFile $xml "/Scripts/Dotnet/" "scripts/dotnet/project-reload.ps1"
}

# Save XML
$xml.Save((Resolve-Path $slnxPath))

Write-Host ">>> Done! $slnxPath has been successfully updated." -ForegroundColor Green