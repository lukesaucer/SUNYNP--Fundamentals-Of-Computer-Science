#!/bin/bash

# Drone Swarm Project Build Script
# This script builds the Unity project for various platforms

set -e

# Colors for output
RED='\033[0;31m'
GREEN='\033[0;32m'
YELLOW='\033[1;33m'
BLUE='\033[0;34m'
NC='\033[0m' # No Color

# Script directory and project root
SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
PROJECT_ROOT="$(dirname "$SCRIPT_DIR")"
BUILDS_DIR="$PROJECT_ROOT/Builds"

# Required Unity version
REQUIRED_UNITY_VERSION="6000.0.36f1"

# Build targets
BUILD_WINDOWS=false
BUILD_MAC=false
BUILD_LINUX=false
BUILD_ALL=false
CLEAN_BUILD=false
BUILD_DEVELOPMENT=false

# Parse command line arguments
while [[ $# -gt 0 ]]; do
    case $1 in
        --help|-h)
            echo "Drone Swarm Project Build Script"
            echo ""
            echo "Usage: ./build.sh [OPTIONS]"
            echo ""
            echo "Build Targets:"
            echo "  --windows     Build for Windows (StandaloneWindows64)"
            echo "  --mac         Build for macOS (StandaloneOSX)"
            echo "  --linux       Build for Linux (StandaloneLinux64)"
            echo "  --all         Build for all platforms"
            echo ""
            echo "Options:"
            echo "  --help, -h    Show this help message"
            echo "  --clean       Clean build directory before building"
            echo "  --dev         Build in development mode (enables debugging)"
            echo ""
            echo "Examples:"
            echo "  ./build.sh --linux              # Build for Linux only"
            echo "  ./build.sh --all --clean        # Clean and build all platforms"
            echo "  ./build.sh --windows --dev      # Development build for Windows"
            exit 0
            ;;
        --windows)
            BUILD_WINDOWS=true
            shift
            ;;
        --mac)
            BUILD_MAC=true
            shift
            ;;
        --linux)
            BUILD_LINUX=true
            shift
            ;;
        --all)
            BUILD_ALL=true
            shift
            ;;
        --clean)
            CLEAN_BUILD=true
            shift
            ;;
        --dev)
            BUILD_DEVELOPMENT=true
            shift
            ;;
        *)
            echo -e "${RED}Unknown option: $1${NC}"
            echo "Use --help for usage information"
            exit 1
            ;;
    esac
done

# Print functions
print_header() {
    echo ""
    echo -e "${BLUE}===================================================${NC}"
    echo -e "${BLUE}  $1${NC}"
    echo -e "${BLUE}===================================================${NC}"
    echo ""
}

print_success() {
    echo -e "${GREEN}[OK]${NC} $1"
}

print_warning() {
    echo -e "${YELLOW}[WARNING]${NC} $1"
}

print_error() {
    echo -e "${RED}[ERROR]${NC} $1"
}

print_info() {
    echo -e "${BLUE}[INFO]${NC} $1"
}

# Detect OS
detect_os() {
    if [[ "$OSTYPE" == "linux-gnu"* ]]; then
        echo "linux"
    elif [[ "$OSTYPE" == "darwin"* ]]; then
        echo "macos"
    else
        echo "unknown"
    fi
}

# Find Unity Editor
find_unity_editor() {
    local version="$1"
    local os=$(detect_os)

    case $os in
        linux)
            local editor_path="$HOME/Unity/Hub/Editor/$version/Editor/Unity"
            if [[ -f "$editor_path" ]]; then
                echo "$editor_path"
            else
                echo ""
            fi
            ;;
        macos)
            local editor_path="/Applications/Unity/Hub/Editor/$version/Unity.app/Contents/MacOS/Unity"
            if [[ -f "$editor_path" ]]; then
                echo "$editor_path"
            else
                echo ""
            fi
            ;;
        *)
            echo ""
            ;;
    esac
}

# Clean build directory
clean_builds() {
    print_info "Cleaning build directory..."
    if [[ -d "$BUILDS_DIR" ]]; then
        rm -rf "$BUILDS_DIR"
        print_success "Build directory cleaned"
    else
        print_info "Build directory does not exist, nothing to clean"
    fi
}

# Create builds directory
ensure_builds_dir() {
    if [[ ! -d "$BUILDS_DIR" ]]; then
        mkdir -p "$BUILDS_DIR"
        print_info "Created Builds directory"
    fi
}

# Build for a specific target
build_target() {
    local target=$1
    local output_name=$2
    local build_target_unity=$3

    print_info "Building for $target..."

    local unity_path=$(find_unity_editor "$REQUIRED_UNITY_VERSION")

    if [[ -z "$unity_path" ]]; then
        print_error "Unity $REQUIRED_UNITY_VERSION not found. Please run setup.sh first."
        return 1
    fi

    local output_path="$BUILDS_DIR/$target/$output_name"
    local log_file="$BUILDS_DIR/$target/build.log"

    # Create target directory
    mkdir -p "$BUILDS_DIR/$target"

    # Build command arguments
    local build_args="-batchmode -nographics -quit"
    build_args="$build_args -projectPath \"$PROJECT_ROOT\""
    build_args="$build_args -buildTarget $build_target_unity"
    build_args="$build_args -executeMethod BuildScript.Build"
    build_args="$build_args -buildPath \"$output_path\""
    build_args="$build_args -logFile \"$log_file\""

    if $BUILD_DEVELOPMENT; then
        build_args="$build_args -development"
    fi

    print_info "Running Unity build..."
    print_info "Log file: $log_file"

    # Run Unity build
    eval "$unity_path" $build_args

    local exit_code=$?

    if [[ $exit_code -eq 0 ]]; then
        if [[ -e "$output_path" ]] || [[ -d "$output_path" ]]; then
            print_success "Build completed successfully: $output_path"
        else
            print_warning "Unity exited successfully but output not found at expected location"
            print_info "Check the log file for details: $log_file"
        fi
    else
        print_error "Build failed with exit code $exit_code"
        print_info "Check the log file for details: $log_file"
        return 1
    fi
}

# Build for Windows
build_windows() {
    build_target "Windows" "DroneSwarm.exe" "Win64"
}

# Build for macOS
build_macos() {
    build_target "macOS" "DroneSwarm.app" "OSXUniversal"
}

# Build for Linux
build_linux() {
    build_target "Linux" "DroneSwarm" "Linux64"
}

# Main execution
main() {
    print_header "Drone Swarm Build System"

    # Check if any build target is specified
    if ! $BUILD_WINDOWS && ! $BUILD_MAC && ! $BUILD_LINUX && ! $BUILD_ALL; then
        print_error "No build target specified."
        echo ""
        echo "Please specify at least one build target:"
        echo "  --windows     Build for Windows"
        echo "  --mac         Build for macOS"
        echo "  --linux       Build for Linux"
        echo "  --all         Build for all platforms"
        echo ""
        echo "Use --help for more information."
        exit 1
    fi

    # Set all targets if --all is specified
    if $BUILD_ALL; then
        BUILD_WINDOWS=true
        BUILD_MAC=true
        BUILD_LINUX=true
    fi

    # Check Unity installation
    local unity_path=$(find_unity_editor "$REQUIRED_UNITY_VERSION")
    if [[ -z "$unity_path" ]]; then
        print_error "Unity $REQUIRED_UNITY_VERSION not found."
        echo "Please run ./scripts/setup.sh to install Unity."
        exit 1
    fi

    print_info "Using Unity: $unity_path"
    print_info "Project: $PROJECT_ROOT"
    print_info "Output: $BUILDS_DIR"

    if $BUILD_DEVELOPMENT; then
        print_info "Build type: Development"
    else
        print_info "Build type: Release"
    fi

    echo ""

    # Clean if requested
    if $CLEAN_BUILD; then
        clean_builds
        echo ""
    fi

    # Ensure builds directory exists
    ensure_builds_dir

    # Track build results
    local build_success=true

    # Build each target
    if $BUILD_WINDOWS; then
        print_header "Building for Windows"
        build_windows || build_success=false
        echo ""
    fi

    if $BUILD_MAC; then
        print_header "Building for macOS"
        build_macos || build_success=false
        echo ""
    fi

    if $BUILD_LINUX; then
        print_header "Building for Linux"
        build_linux || build_success=false
        echo ""
    fi

    # Summary
    print_header "Build Summary"

    if $build_success; then
        print_success "All builds completed successfully!"
        echo ""
        echo "Build outputs are located in:"
        echo "  $BUILDS_DIR"
        echo ""
        ls -la "$BUILDS_DIR" 2>/dev/null || true
        exit 0
    else
        print_error "One or more builds failed."
        echo "Check the log files in $BUILDS_DIR for details."
        exit 1
    fi
}

# Run main
main
