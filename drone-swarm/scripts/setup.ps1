# Drone Swarm Project Setup Script for Windows
# This script checks and installs prerequisites for the Unity drone swarm project

param(
    [switch]$Help,
    [switch]$Check,
    [switch]$Open,
    [switch]$SkipInstall
)

# Required Unity version
$RequiredUnityVersion = "6000.0.36f1"

# Script and project paths
$ScriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$ProjectRoot = Split-Path -Parent $ScriptDir

# Color functions
function Write-ColorOutput {
    param(
        [string]$Message,
        [string]$Color = "White"
    )
    Write-Host $Message -ForegroundColor $Color
}

function Write-Success {
    param([string]$Message)
    Write-Host "[OK] " -ForegroundColor Green -NoNewline
    Write-Host $Message
}

function Write-Warning {
    param([string]$Message)
    Write-Host "[WARNING] " -ForegroundColor Yellow -NoNewline
    Write-Host $Message
}

function Write-Error {
    param([string]$Message)
    Write-Host "[ERROR] " -ForegroundColor Red -NoNewline
    Write-Host $Message
}

function Write-Info {
    param([string]$Message)
    Write-Host "[INFO] " -ForegroundColor Cyan -NoNewline
    Write-Host $Message
}

function Write-Header {
    param([string]$Title)
    Write-Host ""
    Write-Host "===================================================" -ForegroundColor Blue
    Write-Host "  $Title" -ForegroundColor Blue
    Write-Host "===================================================" -ForegroundColor Blue
    Write-Host ""
}

function Show-Help {
    Write-Host "Drone Swarm Project Setup Script"
    Write-Host ""
    Write-Host "Usage: .\setup.ps1 [OPTIONS]"
    Write-Host ""
    Write-Host "Options:"
    Write-Host "  -Help          Show this help message"
    Write-Host "  -Check         Only check prerequisites (don't install)"
    Write-Host "  -Open          Open project in Unity after setup"
    Write-Host "  -SkipInstall   Skip auto-installation prompts"
    Write-Host ""
    Write-Host "This script will:"
    Write-Host "  1. Check/install Git"
    Write-Host "  2. Check/install Unity Hub"
    Write-Host "  3. Check/install Unity $RequiredUnityVersion"
    Write-Host "  4. Validate project structure"
    Write-Host "  5. Optionally open the project in Unity"
    exit 0
}

function Test-Command {
    param([string]$Command)
    $null = Get-Command $Command -ErrorAction SilentlyContinue
    return $?
}

function Request-Confirmation {
    param([string]$Message)

    if ($SkipInstall -or $Check) {
        return $false
    }

    $response = Read-Host "$Message [y/N]"
    return $response -match '^[Yy]$'
}

function Test-WingetAvailable {
    return Test-Command "winget"
}

function Install-Git {
    Write-Info "Attempting to install Git..."

    if (Test-WingetAvailable) {
        winget install --id Git.Git -e --source winget --accept-package-agreements --accept-source-agreements
        if ($LASTEXITCODE -eq 0) {
            # Refresh PATH
            $env:Path = [System.Environment]::GetEnvironmentVariable("Path", "Machine") + ";" + [System.Environment]::GetEnvironmentVariable("Path", "User")
            return $true
        }
    }

    Write-Error "Unable to auto-install Git."
    Write-Host "Please download Git from: https://git-scm.com/download/win"
    return $false
}

function Install-UnityHub {
    Write-Info "Attempting to install Unity Hub..."

    if (Test-WingetAvailable) {
        winget install --id Unity.UnityHub -e --source winget --accept-package-agreements --accept-source-agreements
        if ($LASTEXITCODE -eq 0) {
            return $true
        }
    }

    Write-Error "Unable to auto-install Unity Hub."
    Write-Host "Please download Unity Hub from: https://unity.com/download"
    return $false
}

function Find-UnityHub {
    $possiblePaths = @(
        "${env:ProgramFiles}\Unity Hub\Unity Hub.exe",
        "${env:LOCALAPPDATA}\Programs\Unity Hub\Unity Hub.exe",
        "C:\Program Files\Unity Hub\Unity Hub.exe"
    )

    foreach ($path in $possiblePaths) {
        if (Test-Path $path) {
            return $path
        }
    }

    return $null
}

function Find-UnityEditor {
    param([string]$Version)

    $possiblePaths = @(
        "${env:ProgramFiles}\Unity\Hub\Editor\$Version\Editor\Unity.exe",
        "C:\Program Files\Unity\Hub\Editor\$Version\Editor\Unity.exe"
    )

    foreach ($path in $possiblePaths) {
        if (Test-Path $path) {
            return $path
        }
    }

    return $null
}

function Install-UnityVersion {
    param([string]$Version)

    $hubPath = Find-UnityHub
    if (-not $hubPath) {
        Write-Error "Unity Hub not found. Cannot install Unity Editor."
        return $false
    }

    Write-Info "Installing Unity $Version via Unity Hub..."
    Write-Info "This may take a while depending on your internet connection..."

    try {
        # Unity Hub CLI command
        $process = Start-Process -FilePath $hubPath -ArgumentList "-- --headless install --version $Version" -Wait -PassThru -NoNewWindow
        if ($process.ExitCode -eq 0) {
            return $true
        }
    }
    catch {
        Write-Warning "Automatic installation via CLI failed."
    }

    Write-Info "Please install Unity $Version manually through Unity Hub."
    return $false
}

function Test-Git {
    Write-Info "Checking Git installation..."

    if (Test-Command "git") {
        $gitVersion = git --version
        Write-Success "Git is installed ($gitVersion)"
        return $true
    }

    Write-Error "Git is not installed"

    if (Request-Confirmation "Would you like to install Git?") {
        if (Install-Git) {
            if (Test-Command "git") {
                Write-Success "Git installed successfully"
                return $true
            }
        }
    }

    Write-Host ""
    Write-Host "Please install Git manually:"
    Write-Host "  - Using winget: winget install --id Git.Git -e"
    Write-Host "  - Or download from: https://git-scm.com/download/win"
    return $false
}

function Test-UnityHub {
    Write-Info "Checking Unity Hub installation..."

    $hubPath = Find-UnityHub
    if ($hubPath) {
        Write-Success "Unity Hub is installed"
        return $true
    }

    Write-Error "Unity Hub is not installed"

    if (Request-Confirmation "Would you like to install Unity Hub?") {
        if (Install-UnityHub) {
            Start-Sleep -Seconds 2
            $hubPath = Find-UnityHub
            if ($hubPath) {
                Write-Success "Unity Hub installed successfully"
                return $true
            }
        }
    }

    Write-Host ""
    Write-Host "Please install Unity Hub manually:"
    Write-Host "  - Using winget: winget install --id Unity.UnityHub -e"
    Write-Host "  - Or download from: https://unity.com/download"
    return $false
}

function Test-UnityVersion {
    Write-Info "Checking Unity Editor $RequiredUnityVersion..."

    $editorPath = Find-UnityEditor -Version $RequiredUnityVersion
    if ($editorPath) {
        Write-Success "Unity $RequiredUnityVersion is installed"
        return $true
    }

    Write-Error "Unity $RequiredUnityVersion is not installed"

    if (Request-Confirmation "Would you like to install Unity $RequiredUnityVersion via Unity Hub?") {
        if (Install-UnityVersion -Version $RequiredUnityVersion) {
            $editorPath = Find-UnityEditor -Version $RequiredUnityVersion
            if ($editorPath) {
                Write-Success "Unity $RequiredUnityVersion installed successfully"
                return $true
            }
        }
    }

    Write-Host ""
    Write-Host "Please install Unity $RequiredUnityVersion manually:"
    Write-Host "  1. Open Unity Hub"
    Write-Host "  2. Go to Installs tab"
    Write-Host "  3. Click 'Install Editor'"
    Write-Host "  4. Select version $RequiredUnityVersion"
    return $false
}

function Test-ProjectStructure {
    Write-Info "Validating project structure..."

    $hasErrors = $false

    # Check essential directories
    if (Test-Path "$ProjectRoot\Assets") {
        Write-Success "Assets directory exists"
    }
    else {
        Write-Error "Assets directory not found"
        $hasErrors = $true
    }

    if (Test-Path "$ProjectRoot\ProjectSettings") {
        Write-Success "ProjectSettings directory exists"
    }
    else {
        Write-Error "ProjectSettings directory not found"
        $hasErrors = $true
    }

    if (Test-Path "$ProjectRoot\Packages") {
        Write-Success "Packages directory exists"
    }
    else {
        Write-Error "Packages directory not found"
        $hasErrors = $true
    }

    # Check manifest.json
    if (Test-Path "$ProjectRoot\Packages\manifest.json") {
        Write-Success "Package manifest exists"
    }
    else {
        Write-Error "Package manifest not found"
        $hasErrors = $true
    }

    # Check ProjectVersion.txt
    $versionFile = "$ProjectRoot\ProjectSettings\ProjectVersion.txt"
    if (Test-Path $versionFile) {
        $content = Get-Content $versionFile -Raw
        if ($content -match "m_EditorVersion:\s*(\S+)") {
            $projectVersion = $Matches[1]
            if ($projectVersion -eq $RequiredUnityVersion) {
                Write-Success "Project version matches required version ($projectVersion)"
            }
            else {
                Write-Warning "Project version ($projectVersion) differs from expected ($RequiredUnityVersion)"
            }
        }
    }
    else {
        Write-Error "ProjectVersion.txt not found"
        $hasErrors = $true
    }

    return -not $hasErrors
}

function Open-UnityProject {
    Write-Info "Opening project in Unity..."

    $editorPath = Find-UnityEditor -Version $RequiredUnityVersion
    if (-not $editorPath) {
        Write-Error "Unity Editor not found. Cannot open project."
        return $false
    }

    Write-Info "Launching Unity Editor..."
    Start-Process -FilePath $editorPath -ArgumentList "-projectPath `"$ProjectRoot`""
    Write-Success "Unity is starting. This may take a moment..."
    return $true
}

# Main execution
function Main {
    if ($Help) {
        Show-Help
        return
    }

    Write-Header "Drone Swarm Project Setup"

    Write-Host "Project Root: $ProjectRoot"
    Write-Host "Required Unity Version: $RequiredUnityVersion"
    Write-Host "Windows Version: $([System.Environment]::OSVersion.Version)"
    Write-Host ""

    $allChecksPassed = $true

    # Run checks
    Write-Header "Checking Prerequisites"

    if (-not (Test-Git)) { $allChecksPassed = $false }
    Write-Host ""
    if (-not (Test-UnityHub)) { $allChecksPassed = $false }
    Write-Host ""
    if (-not (Test-UnityVersion)) { $allChecksPassed = $false }
    Write-Host ""

    Write-Header "Validating Project"
    if (-not (Test-ProjectStructure)) { $allChecksPassed = $false }
    Write-Host ""

    # Summary
    Write-Header "Setup Summary"

    if ($allChecksPassed) {
        Write-Success "All prerequisites are installed and project is valid!"
        Write-Host ""

        if ($Open) {
            Open-UnityProject
        }
        else {
            Write-Host "To open the project in Unity, run:"
            Write-Host "  .\scripts\setup.ps1 -Open"
            Write-Host ""
            Write-Host "Or open Unity Hub and add this project:"
            Write-Host "  $ProjectRoot"
        }

        Write-Host ""
        Write-Host "To build the project, run:"
        Write-Host "  .\scripts\build.ps1 -Help"

        exit 0
    }
    else {
        Write-Error "Some prerequisites are missing or project validation failed."
        Write-Host ""
        Write-Host "Please resolve the issues above and run this script again."
        exit 1
    }
}

# Run main
Main
