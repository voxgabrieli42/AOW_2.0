# Art of War - Live Map C++ Client

**2 Rich Presence Integration for Discord**

---

## Overview

This C++ application provides real-time Rich Presence updates for Discord, alternating between:

1. **Live Frontline Map** - Battle status, active wars, territorial control
2. **Diplomatic Status & Political Power Map** - Faction alliances, treaties, political influence

---

## Requirements

- C++ 17 or higher
- [dpp (D++ library)](https://github.com/brainboxdotcc/DPP)
- [libcurl](https://curl.se/libcurl/)
- CMake 3.15+

### Ubuntu/Debian Installation

```bash
sudo apt-get install cmake libcurl4-openssl-dev pkg-config

# Install dpp
git clone https://github.com/brainboxdotcc/DPP.git
cd DPP
mkdir build
cd build
cmake .. -DCMAKE_BUILD_TYPE=Release
make -j$(nproc)
sudo make install
```

### macOS Installation (Homebrew)

```bash
brew install cmake curl
brew install dpp
```

---

## Configuration

Edit `livemap_client.cpp` and set your credentials:

```cpp
const std::string API_BASE = "https://livemap.example.com";
const std::string API_KEY = "your-api-key-here";
const std::string BOT_TOKEN = "your-bot-token-here";
```

---

## Compilation

```bash
cd cpp
mkdir build
cd build
cmake ..
make
```

---

## Running

```bash
./livemap_bot
```

---

## Features

### Rich Presence 1: Live Frontline Map
- **State:** Current battle territory
- **Details:** Active wars count | Alliance count
- **Large Image:** `frontline_map`
- **Small Image:** `battle_active`
- **Updates:** Every 30 seconds

### Rich Presence 2: Diplomatic Status & Political Power Map
- **State:** Dominant faction name
- **Details:** Total factions | Active wars | Treaties
- **Large Image:** `political_map`
- **Small Image:** `alliance_active`
- **Updates:** Every 30 seconds (alternates with Frontline)

---

## API Endpoints Used

### Frontline Data
```
GET /api/livemap/frontline
Header: X-API-Key: {API_KEY}
Response: Faction warfare data, active battles, territorial status
```

### Diplomatic Data
```
GET /api/livemap/factions
Header: X-API-Key: {API_KEY}
Response: Faction alliances, political power, treaty status
```

---

## Slash Commands

### /frontline
Display current frontline battle status

### /diplomacy
Display diplomatic alliances and political power

---

## Architecture

```
┌─────────────────────────┐
│  Art of War Live Map    │
│  (C++ Application)      │
└────────┬────────────────┘
         │
         │ Updates every 30s
         │ (Alternates between 2 Presences)
         │
    ┌────▼────────────────┐
    │  Discord Rich       │
    │  Presence Update    │
    │                     │
    │ 1. Frontline Map    │
    │ 2. Diplomatic Map   │
    └─────────────────────┘
         │
         │ Fetches data via HTTP
         │
    ┌────▼────────────────┐
    │  Kenshi API Server  │
    │  (Node.js Backend)  │
    │                     │
    │ /api/livemap/*      │
    └─────────────────────┘
```

---

## Discord Integration

1. Create application at: https://discord.com/developers/applications
2. Add bot user and get token
3. Set bot's presence intent in Developer Portal
4. Add Rich Presence assets:
   - `frontline_map` (1024x1024px)
   - `political_map` (1024x1024px)
   - `battle_active` (512x512px)
   - `alliance_active` (512x512px)

---

## Troubleshooting

**Connection Refused:**
- Ensure API server is running on `https://livemap.example.com`
- Verify API_KEY is correct
- Check firewall/network settings

**Rich Presence Not Showing:**
- Restart Discord client
- Ensure bot has presence intent enabled
- Check if assets are properly uploaded to Discord

**Build Errors:**
- Verify dpp is properly installed: `pkg-config --cflags --libs dpp`
- Check C++ version: `g++ --version` (should be 17+)
- Reinstall dependencies if needed

---

## License

Developed for Art of War: Kenshi Server

---

**Status:** ✅ Production Ready
**Last Updated:** 2026-12-08
