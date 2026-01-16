# Drone Swarm Project Build Script for Windows
# This script builds the Unity project for various platforms

param(
    [switch]$Help,
    [switch]$Windows,
    [switch]$Mac,
    [switch]$Linux,
    [switch]$All,
    [switch]$Clean,
    [switch]$Dev
)

# Required Unity version
$RequiredUnityVersion = "6000.0.36f1"

# Script and project paths
$ScriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$ProjectRoot = Split-Path -Parent $ScriptDir
$BuildsDir = Join-Path $ProjectRoot "Builds"

# Color functions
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
    Write-Host "Drone Swarm Project Build Script"
    Write-Host ""
    Write-Host "Usage: .\build.ps1 [OPTIONS]"
    Write-Host ""
    Write-Host "Build Targets:"
    Write-Host "  -Windows      Build for Windows (StandaloneWindows64)"
    Write-Host "  -Mac          Build for macOS (StandaloneOSX)"
    Write-Host "  -Linux        Build for Linux (StandaloneLinux64)"
    Write-Host "  -All          Build for all platforms"
    Write-Host ""
    Write-Host "Options:"
    Write-Host "  -Help         Show this help message"
    Write-Host "  -Clean        Clean build directory before building"
    Write-Host "  -Dev          Build in development mode (enables debugging)"
    Write-Host ""
    Write-Host "Examples:"
    Write-Host "  .\build.ps1 -Windows              # Build for Windows only"
    Write-Host "  .\build.ps1 -All -Clean           # Clean and build all platforms"
    Write-Host "  .\build.ps1 -Windows -Dev         # Development build for Windows"
    exit 0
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

function Clear-BuildDirectory {
    Write-Info "Cleaning build directory..."
    if (Test-Path $BuildsDir) {
        Remove-Item -Path $BuildsDir -Recurse -Force
        Write-Success "Build directory cleaned"
    }
    else {
        Write-Info "Build directory does not exist, nothing to clean"
    }
}

function Ensure-BuildsDirectory {
    if (-not (Test-Path $BuildsDir)) {
        New-Item -ItemType Directory -Path $BuildsDir | Out-Null
        Write-Info "Created Builds directory"
    }
}

function Build-Target {
    param(
        [string]$TargetName,
        [string]$OutputName,
        [string]$BuildTargetUnity
    )

    Write-Info "Building for $TargetName..."

    $unityPath = Find-UnityEditor -Version $RequiredUnityVersion
    if (-not $unityPath) {
        Write-Error "Unity $RequiredUnityVersion not found. Please run setup.ps1 first."
        return $false
    }

    $targetDir = Join-Path $BuildsDir $TargetName
    $outputPath = Join-Path $targetDir $OutputName
    $logFile = Join-Path $targetDir "build.log"

    # Create target directory
    if (-not (Test-Path $targetDir)) {
        New-Item -ItemType Directory -Path $targetDir | Out-Null
    }

    # Build arguments
    $buildArgs = @(
        "-batchmode",
        "-nographics",
        "-quit",
        "-projectPath", "`"$ProjectRoot`"",
        "-buildTarget", $BuildTargetUnity,
        "-executeMethod", "BuildScript.Build",
        "-buildPath", "`"$outputPath`"",
        "-logFile", "`"$logFile`""
    )

    if ($Dev) {
        $buildArgs += "-development"
    }

    Write-Info "Running Unity build..."
    Write-Info "Log file: $logFile"

    # Run Unity build
    $process = Start-Process -FilePath $unityPath -ArgumentList $buildArgs -Wait -PassThru -NoNewWindow

    if ($process.ExitCode -eq 0) {
        if (Test-Path $outputPath) {
            Write-Success "Build completed successfully: $outputPath"
            return $true
        }
        else {
            Write-Warning "Unity exited successfully but output not found at expected location"
            Write-Info "Check the log file for details: $logFile"
            return $true
        }
    }
    else {
        Write-Error "Build failed with exit code $($process.ExitCode)"
        Write-Info "Check the log file for details: $logFile"
        return $false
    }
}

function Build-Windows {
    return Build-Target -TargetName "Windows" -OutputName "DroneSwarm.exe" -BuildTargetUnity "Win64"
}

function Build-MacOS {
    return Build-Target -TargetName "macOS" -OutputName "DroneSwarm.app" -BuildTargetUnity "OSXUniversal"
}

function Build-Linux {
    return Build-Target -TargetName "Linux" -OutputName "DroneSwarm" -BuildTargetUnity "Linux64"
}

# Main execution
function Main {
    if ($Help) {
        Show-Help
        return
    }

    Write-Header "Drone Swarm Build System"

    # Check if any build target is specified
    if (-not $Windows -and -not $Mac -and -not $Linux -and -not $All) {
        Write-Error "No build target specified."
        Write-Host ""
        Write-Host "Please specify at least one build target:"
        Write-Host "  -Windows      Build for Windows"
        Write-Host "  -Mac          Build for macOS"
        Write-Host "  -Linux        Build for Linux"
        Write-Host "  -All          Build for all platforms"
        Write-Host ""
        Write-Host "Use -Help for more information."
        exit 1
    }

    # Set all targets if -All is specified
    if ($All) {
        $script:Windows = $true
        $script:Mac = $true
        $script:Linux = $true
    }

    # Check Unity installation
    $unityPath = Find-UnityEditor -Version $RequiredUnityVersion
    if (-not $unityPath) {
        Write-Error "Unity $RequiredUnityVersion not found."
        Write-Host "Please run .\scripts\setup.ps1 to install Unity."
        exit 1
    }

    Write-Info "Using Unity: $unityPath"
    Write-Info "Project: $ProjectRoot"
    Write-Info "Output: $BuildsDir"

    if ($Dev) {
        Write-Info "Build type: Development"
    }
    else {
        Write-Info "Build type: Release"
    }

    Write-Host ""

    # Clean if requested
    if ($Clean) {
        Clear-BuildDirectory
        Write-Host ""
    }

    # Ensure builds directory exists
    Ensure-BuildsDirectory

    # Track build results
    $buildSuccess = $true

    # Build each target
    if ($Windows) {
        Write-Header "Building for Windows"
        if (-not (Build-Windows)) { $buildSuccess = $false }
        Write-Host ""
    }

    if ($Mac) {
        Write-Header "Building for macOS"
        if (-not (Build-MacOS)) { $buildSuccess = $false }
        Write-Host ""
    }

    if ($Linux) {
        Write-Header "Building for Linux"
        if (-not (Build-Linux)) { $buildSuccess = $false }
        Write-Host ""
    }

    # Summary
    Write-Header "Build Summary"

    if ($buildSuccess) {
        Write-Success "All builds completed successfully!"
        Write-Host ""
        Write-Host "Build outputs are located in:"
        Write-Host "  $BuildsDir"
        Write-Host ""

        if (Test-Path $BuildsDir) {
            Get-ChildItem $BuildsDir | Format-Table Name, LastWriteTime
        }

        exit 0
    }
    else {
        Write-Error "One or more builds failed."
        Write-Host "Check the log files in $BuildsDir for details."
        exit 1
    }
}

# Run main
Main
