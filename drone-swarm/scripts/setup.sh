#!/bin/bash

# Drone Swarm Project Setup Script
# This script checks and installs prerequisites for the Unity drone swarm project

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

# Required Unity version (read from ProjectVersion.txt)
REQUIRED_UNITY_VERSION="6000.0.36f1"

# Flags
SKIP_INSTALL=false
CHECK_ONLY=false
OPEN_PROJECT=false

# Parse command line arguments
while [[ $# -gt 0 ]]; do
    case $1 in
        --help|-h)
            echo "Drone Swarm Project Setup Script"
            echo ""
            echo "Usage: ./setup.sh [OPTIONS]"
            echo ""
            echo "Options:"
            echo "  --help, -h       Show this help message"
            echo "  --check          Only check prerequisites (don't install)"
            echo "  --open           Open project in Unity after setup"
            echo "  --skip-install   Skip auto-installation prompts"
            echo ""
            echo "This script will:"
            echo "  1. Check/install Git"
            echo "  2. Check/install Unity Hub"
            echo "  3. Check/install Unity $REQUIRED_UNITY_VERSION"
            echo "  4. Validate project structure"
            echo "  5. Optionally open the project in Unity"
            exit 0
            ;;
        --check)
            CHECK_ONLY=true
            shift
            ;;
        --open)
            OPEN_PROJECT=true
            shift
            ;;
        --skip-install)
            SKIP_INSTALL=true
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
        if command -v apt &> /dev/null; then
            echo "debian"
        elif command -v dnf &> /dev/null; then
            echo "fedora"
        elif command -v pacman &> /dev/null; then
            echo "arch"
        else
            echo "linux-unknown"
        fi
    elif [[ "$OSTYPE" == "darwin"* ]]; then
        echo "macos"
    else
        echo "unknown"
    fi
}

# Prompt user for confirmation
confirm() {
    if $SKIP_INSTALL || $CHECK_ONLY; then
        return 1
    fi
    read -p "$1 [y/N] " -n 1 -r
    echo
    [[ $REPLY =~ ^[Yy]$ ]]
}

# Check if command exists
command_exists() {
    command -v "$1" &> /dev/null
}

# Install Git
install_git() {
    local os=$(detect_os)
    print_info "Attempting to install Git..."

    case $os in
        debian)
            sudo apt update && sudo apt install -y git
            ;;
        fedora)
            sudo dnf install -y git
            ;;
        arch)
            sudo pacman -S --noconfirm git
            ;;
        macos)
            if command_exists brew; then
                brew install git
            else
                print_error "Homebrew not found. Please install Homebrew first:"
                echo "  /bin/bash -c \"\$(curl -fsSL https://raw.githubusercontent.com/Homebrew/install/HEAD/install.sh)\""
                return 1
            fi
            ;;
        *)
            print_error "Unable to auto-install Git on this system."
            echo "Please install Git manually from: https://git-scm.com/downloads"
            return 1
            ;;
    esac
}

# Install Unity Hub
install_unity_hub() {
    local os=$(detect_os)
    print_info "Attempting to install Unity Hub..."

    case $os in
        debian)
            # Add Unity Hub repository
            wget -qO - https://hub.unity3d.com/linux/keys/public | sudo gpg --dearmor -o /usr/share/keyrings/Unity_Technologies_ApS.gpg
            echo "deb [signed-by=/usr/share/keyrings/Unity_Technologies_ApS.gpg] https://hub.unity3d.com/linux/repos/deb stable main" | sudo tee /etc/apt/sources.list.d/unityhub.list
            sudo apt update && sudo apt install -y unityhub
            ;;
        fedora)
            # Unity Hub via Flatpak or manual download
            if command_exists flatpak; then
                flatpak install -y flathub com.unity.UnityHub
            else
                print_error "Please install Unity Hub manually from: https://unity.com/download"
                return 1
            fi
            ;;
        arch)
            # Unity Hub from AUR
            if command_exists yay; then
                yay -S --noconfirm unityhub
            elif command_exists paru; then
                paru -S --noconfirm unityhub
            else
                print_error "Please install Unity Hub from AUR using your preferred AUR helper"
                return 1
            fi
            ;;
        macos)
            if command_exists brew; then
                brew install --cask unity-hub
            else
                print_error "Homebrew not found. Please install Unity Hub manually from: https://unity.com/download"
                return 1
            fi
            ;;
        *)
            print_error "Unable to auto-install Unity Hub on this system."
            echo "Please download from: https://unity.com/download"
            return 1
            ;;
    esac
}

# Find Unity Hub executable
find_unity_hub() {
    local os=$(detect_os)

    case $os in
        debian|fedora|arch|linux-unknown)
            # Check common Linux locations
            if [[ -f "/opt/unityhub/unityhub" ]]; then
                echo "/opt/unityhub/unityhub"
            elif [[ -f "$HOME/Unity/Hub/UnityHub.AppImage" ]]; then
                echo "$HOME/Unity/Hub/UnityHub.AppImage"
            elif command_exists unityhub; then
                echo "unityhub"
            else
                echo ""
            fi
            ;;
        macos)
            if [[ -d "/Applications/Unity Hub.app" ]]; then
                echo "/Applications/Unity Hub.app/Contents/MacOS/Unity Hub"
            else
                echo ""
            fi
            ;;
        *)
            echo ""
            ;;
    esac
}

# Find Unity Editor executable
find_unity_editor() {
    local version="$1"
    local os=$(detect_os)

    case $os in
        debian|fedora|arch|linux-unknown)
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

# Install Unity Editor version via Unity Hub
install_unity_version() {
    local version="$1"
    local hub_path=$(find_unity_hub)

    if [[ -z "$hub_path" ]]; then
        print_error "Unity Hub not found. Cannot install Unity Editor."
        return 1
    fi

    print_info "Installing Unity $version via Unity Hub..."
    print_info "This may take a while depending on your internet connection..."

    # Unity Hub CLI command to install editor
    "$hub_path" -- --headless install --version "$version" --module mac-il2cpp --module windows-il2cpp --module linux-il2cpp 2>/dev/null || \
    "$hub_path" -- --headless install --version "$version" 2>/dev/null || {
        print_warning "Automatic installation via CLI failed."
        print_info "Please install Unity $version manually through Unity Hub."
        return 1
    }
}

# Check Git
check_git() {
    print_info "Checking Git installation..."

    if command_exists git; then
        local git_version=$(git --version | awk '{print $3}')
        print_success "Git is installed (version $git_version)"
        return 0
    else
        print_error "Git is not installed"

        if confirm "Would you like to install Git?"; then
            install_git
            if command_exists git; then
                print_success "Git installed successfully"
                return 0
            fi
        fi

        echo ""
        echo "Please install Git manually:"
        echo "  - Linux (Debian/Ubuntu): sudo apt install git"
        echo "  - Linux (Fedora): sudo dnf install git"
        echo "  - macOS: brew install git"
        echo "  - Or download from: https://git-scm.com/downloads"
        return 1
    fi
}

# Check Unity Hub
check_unity_hub() {
    print_info "Checking Unity Hub installation..."

    local hub_path=$(find_unity_hub)

    if [[ -n "$hub_path" ]]; then
        print_success "Unity Hub is installed"
        return 0
    else
        print_error "Unity Hub is not installed"

        if confirm "Would you like to install Unity Hub?"; then
            install_unity_hub
            hub_path=$(find_unity_hub)
            if [[ -n "$hub_path" ]]; then
                print_success "Unity Hub installed successfully"
                return 0
            fi
        fi

        echo ""
        echo "Please install Unity Hub manually:"
        echo "  - Linux: https://unity.com/download#how-get-started"
        echo "  - macOS: brew install --cask unity-hub"
        echo "  - Or download from: https://unity.com/download"
        return 1
    fi
}

# Check Unity Editor version
check_unity_version() {
    print_info "Checking Unity Editor $REQUIRED_UNITY_VERSION..."

    local editor_path=$(find_unity_editor "$REQUIRED_UNITY_VERSION")

    if [[ -n "$editor_path" ]]; then
        print_success "Unity $REQUIRED_UNITY_VERSION is installed"
        return 0
    else
        print_error "Unity $REQUIRED_UNITY_VERSION is not installed"

        if confirm "Would you like to install Unity $REQUIRED_UNITY_VERSION via Unity Hub?"; then
            install_unity_version "$REQUIRED_UNITY_VERSION"
            editor_path=$(find_unity_editor "$REQUIRED_UNITY_VERSION")
            if [[ -n "$editor_path" ]]; then
                print_success "Unity $REQUIRED_UNITY_VERSION installed successfully"
                return 0
            fi
        fi

        echo ""
        echo "Please install Unity $REQUIRED_UNITY_VERSION manually:"
        echo "  1. Open Unity Hub"
        echo "  2. Go to Installs tab"
        echo "  3. Click 'Install Editor'"
        echo "  4. Select version $REQUIRED_UNITY_VERSION"
        return 1
    fi
}

# Validate project structure
validate_project() {
    print_info "Validating project structure..."

    local has_errors=false

    # Check for essential directories
    if [[ -d "$PROJECT_ROOT/Assets" ]]; then
        print_success "Assets directory exists"
    else
        print_error "Assets directory not found"
        has_errors=true
    fi

    if [[ -d "$PROJECT_ROOT/ProjectSettings" ]]; then
        print_success "ProjectSettings directory exists"
    else
        print_error "ProjectSettings directory not found"
        has_errors=true
    fi

    if [[ -d "$PROJECT_ROOT/Packages" ]]; then
        print_success "Packages directory exists"
    else
        print_error "Packages directory not found"
        has_errors=true
    fi

    # Check for manifest.json
    if [[ -f "$PROJECT_ROOT/Packages/manifest.json" ]]; then
        print_success "Package manifest exists"
    else
        print_error "Package manifest not found"
        has_errors=true
    fi

    # Check ProjectVersion.txt
    if [[ -f "$PROJECT_ROOT/ProjectSettings/ProjectVersion.txt" ]]; then
        local project_version=$(grep "m_EditorVersion:" "$PROJECT_ROOT/ProjectSettings/ProjectVersion.txt" | awk '{print $2}')
        if [[ "$project_version" == "$REQUIRED_UNITY_VERSION" ]]; then
            print_success "Project version matches required version ($project_version)"
        else
            print_warning "Project version ($project_version) differs from expected ($REQUIRED_UNITY_VERSION)"
        fi
    else
        print_error "ProjectVersion.txt not found"
        has_errors=true
    fi

    if $has_errors; then
        return 1
    fi
    return 0
}

# Open project in Unity
open_project() {
    print_info "Opening project in Unity..."

    local editor_path=$(find_unity_editor "$REQUIRED_UNITY_VERSION")

    if [[ -z "$editor_path" ]]; then
        print_error "Unity Editor not found. Cannot open project."
        return 1
    fi

    print_info "Launching Unity Editor..."
    "$editor_path" -projectPath "$PROJECT_ROOT" &
    print_success "Unity is starting. This may take a moment..."
}

# Main execution
main() {
    print_header "Drone Swarm Project Setup"

    echo "Project Root: $PROJECT_ROOT"
    echo "Required Unity Version: $REQUIRED_UNITY_VERSION"
    echo "OS: $(detect_os)"
    echo ""

    local all_checks_passed=true

    # Run checks
    print_header "Checking Prerequisites"

    check_git || all_checks_passed=false
    echo ""
    check_unity_hub || all_checks_passed=false
    echo ""
    check_unity_version || all_checks_passed=false
    echo ""

    print_header "Validating Project"
    validate_project || all_checks_passed=false
    echo ""

    # Summary
    print_header "Setup Summary"

    if $all_checks_passed; then
        print_success "All prerequisites are installed and project is valid!"
        echo ""

        if $OPEN_PROJECT; then
            open_project
        else
            echo "To open the project in Unity, run:"
            echo "  ./scripts/setup.sh --open"
            echo ""
            echo "Or open Unity Hub and add this project:"
            echo "  $PROJECT_ROOT"
        fi

        echo ""
        echo "To build the project, run:"
        echo "  ./scripts/build.sh --help"

        exit 0
    else
        print_error "Some prerequisites are missing or project validation failed."
        echo ""
        echo "Please resolve the issues above and run this script again."
        exit 1
    fi
}

# Run main
main
