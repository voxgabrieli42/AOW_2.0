#!/bin/bash

set -e

echo "================================"
echo "Kenshi Live Map Bot Compiler"
echo "================================"
echo ""

# Colors
RED='\033[0;31m'
GREEN='\033[0;32m'
YELLOW='\033[1;33m'
NC='\033[0m' # No Color

log_info() {
    echo -e "${GREEN}[INFO]${NC} $1"
}

log_error() {
    echo -e "${RED}[ERROR]${NC} $1"
}

log_warn() {
    echo -e "${YELLOW}[WARN]${NC} $1"
}

# Step 1: Check if dpp is already installed
log_info "Checking for dpp installation..."
if pkg-config --exists dpp; then
    log_info "✅ dpp already installed"
else
    log_warn "dpp not found, compiling from source..."

    # Step 1a: Compile dpp
    if [ ! -d "/tmp/DPP" ]; then
        log_info "Cloning dpp repository..."
        cd /tmp
        git clone https://github.com/brainboxdotcc/DPP.git
    fi

    cd /tmp/DPP/build

    if [ ! -f "Makefile" ]; then
        log_info "Configuring dpp build..."
        cmake .. -DCMAKE_BUILD_TYPE=Release -DCMAKE_CXX_STANDARD=17
    fi

    log_info "Compiling dpp (this may take 5-10 minutes)..."
    make -j$(nproc)

    log_info "Installing dpp..."
    sudo make install

    log_info "✅ dpp compilation and installation complete"
fi

# Step 2: Configure nlohmann/json if needed
if [ ! -f "/usr/include/nlohmann/json.hpp" ]; then
    log_warn "Installing nlohmann/json..."
    sudo mkdir -p /usr/include/nlohmann
    sudo wget https://github.com/nlohmann/json/releases/download/v3.11.2/json.hpp \
         -O /usr/include/nlohmann/json.hpp 2>/dev/null || \
    sudo curl -L https://github.com/nlohmann/json/releases/download/v3.11.2/json.hpp \
         -o /usr/include/nlohmann/json.hpp
fi

# Step 3: Build our bot
SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
BOT_DIR="$SCRIPT_DIR"

log_info "Creating build directory..."
mkdir -p "$BOT_DIR/build"
cd "$BOT_DIR/build"

log_info "Configuring bot build..."
cmake .. -DCMAKE_BUILD_TYPE=Release -f "$BOT_DIR/CMakeLists_v2.txt"

log_info "Compiling Kenshi Live Map Bot..."
make -j$(nproc)

# Step 4: Verify build
if [ -f "./kenshi_livemap_bot" ]; then
    log_info "✅ Build successful!"
    echo ""
    echo "================================"
    echo "Build Complete!"
    echo "================================"
    echo "Bot executable: $(pwd)/kenshi_livemap_bot"
    echo "Size: $(ls -lh ./kenshi_livemap_bot | awk '{print $5}')"
    echo ""
    echo "Before running, set environment variable:"
    echo "  export DISCORD_BOT_TOKEN='your-bot-token-here'"
    echo ""
    echo "Then run:"
    echo "  cd $(pwd)"
    echo "  ./kenshi_livemap_bot"
    echo ""
else
    log_error "Build failed - executable not found"
    exit 1
fi
