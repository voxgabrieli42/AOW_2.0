# Kenshi Live Map Bot - Arquitectura Completa v2.0

## 📐 Diagrama de Arquitectura

```
┌─────────────────────────────────────────────────────────────────┐
│                     SERVIDOR KENSHI                             │
│  (Datos de facciones, batallas, eventos)                       │
└────────────────────────┬────────────────────────────────────────┘
                         │
                         │ CURL HTTP/HTTPS
                         │
        ┌────────────────▼────────────────────────┐
        │  TAILSCALE NETWORK                      │
        │  livemap.example.com          │
        │                                         │
        │  API Endpoints:                        │
        │  ├─ /api/livemap/factions             │
        │  ├─ /api/livemap/events               │
        │  └─ /api/livemap/status               │
        └────────────────┬────────────────────────┘
                         │
        ┌────────────────▼────────────────────────┐
        │  DISCORD LIVE MAP BOT (C++)            │
        │  kenshi_live_map_bot_v2                │
        │                                        │
        │  Features:                            │
        │  ├─ Automatic Updates (5s)           │
        │  ├─ Rich Presence                    │
        │  ├─ Interactive Buttons              │
        │  ├─ Retry Logic & Error Handling    │
        │  └─ Comprehensive Logging            │
        └────────────────┬────────────────────────┘
                         │
        ┌────────────────▼────────────────────────┐
        │      DISCORD SERVER                     │
        │                                        │
        │  Channel: #live-map                   │
        │  ├─ Faction Status Embeds             │
        │  ├─ Battle Events                     │
        │  ├─ Global Statistics                 │
        │  └─ Interactive Buttons               │
        │      ├─ 🔄 Refresh                   │
        │      ├─ 👥 Factions                  │
        │      └─ ⚔️ Battles                   │
        └────────────────────────────────────────┘
                         │
        ┌────────────────▼────────────────────────┐
        │     DISCORD USERS                      │
        │   (Real-time Live Map View)           │
        └────────────────────────────────────────┘
```

---

## 🔄 Data Flow

### Update Cycle (Every 5 Seconds)

```
1. Timer Trigger (5s interval)
           ↓
2. API Fetch Thread
   ├─ GET /api/livemap/factions (with retry)
   └─ GET /api/livemap/events (with retry)
           ↓
3. Data Validation & Parsing
   └─ JSON validation, error handling
           ↓
4. Embed Generation
   ├─ Faction Status (top 3)
   ├─ Battle Events
   ├─ Global Statistics
   └─ Update timestamp
           ↓
5. Discord Message Update
   ├─ Create message (first time)
   └─ Edit message (subsequent)
           ↓
6. Button Components
   ├─ Refresh button
   ├─ Faction details button
   └─ Battle history button
           ↓
7. User Sees Updated Map
   └─ Real-time Kenshi faction data
```

---

## 🔧 Technical Specifications

### Bot Implementation

**Language:** C++ 17
**Framework:** discord.cpp (D++ library)
**Dependencies:**
- libdpp (Discord library)
- libcurl (HTTP client)
- nlohmann/json (JSON parsing)
- pthread (threading)

### API Integration

**Protocol:** HTTPS
**Base URL:** https://livemap.example.com
**Network:** Tailscale VPN
**Update Interval:** 5 seconds
**Retry Logic:** 3 attempts with exponential backoff

### Rich Presence

**Type:** Game activity
**Display:** "Kenshi Live Battles"
**State:** "Monitoring Factions"
**Update Frequency:** Every bot startup

---

## 📊 Data Model

### Faction Object

```json
{
  "id": "capital_rebelde",
  "name": "Capital Rebelde",
  "leader": "Kai Ashborn",
  "territory_control": 35,
  "military_strength": 450,
  "morale": 85,
  "treasury": 15000,
  "cities": 3,
  "allies": ["Puerto del Este"],
  "enemies": ["Clan de las Sombras"],
  "status": "dominant"
}
```

### Battle Event Object

```json
{
  "id": "evt_001",
  "title": "Capital Rebelde Conquista Nuevo Territorio",
  "description": "Las fuerzas de Capital Rebelde avanzan",
  "location": "Región Central",
  "faction": "Capital Rebelde",
  "timestamp": "2026-12-08T18:30:00Z",
  "type": "conquest",
  "impact": "Mayor"
}
```

### Global Summary Object

```json
{
  "total_factions": 5,
  "active_wars": 2,
  "active_alliances": 2,
  "total_territory": 100,
  "average_morale": 61,
  "largest_military": 450
}
```

---

## 🛡️ Error Handling & Reliability

### Retry Logic

```
API Request
  │
  ├─ Success? → Return data
  │
  ├─ Timeout/Connection Error?
  │  └─ Wait 2s, Retry (up to 3 times)
  │
  └─ Parse Error?
     └─ Log error, use cached data, continue
```

### Logging Levels

- **INFO:** Major events (bot connect, message create, updates)
- **DEBUG:** Detailed operations (fetch, parse, update cycles)
- **ERROR:** Failures and exceptions

### Failsafes

- Message edit failure → Log and continue (don't crash)
- API unavailable → Use retry logic
- JSON parse error → Skip update, don't crash
- Null data → Check and validate before use

---

## 🎮 Discord Integration

### Slash Command Support

(Future versions can add slash commands)

```
/map-status        → Show current map status
/faction [name]    → Show specific faction details
/battle-history    → Show recent battles
/update-manual     → Manually trigger update
```

### Button Interactions

- **Refresh** - Forces immediate update
- **Factions** - Shows detailed faction information
- **Battles** - Shows recent battle history

### Permissions Required

- `Send Messages`
- `Embed Links`
- `Read Message History`
- `Add Reactions`

---

## 📈 Performance Metrics

### Resource Usage (Expected)

- **Memory:** ~150-200 MB
- **CPU:** <1% (idle), <5% (during update)
- **Network:** ~50 KB per update cycle
- **API Calls:** 2 per 5 seconds (480/hour)

### Scalability

- **Max Update Rate:** 1 update/second (minimum)
- **Max Factions:** Unlimited (scales with API)
- **Max Battle Events:** Limited by Discord embed size (~2000 chars)
- **Bot Instances:** Multiple can run on different channels

---

## 🔒 Security Considerations

### API Authentication

- Uses `X-API-Key` header
- Key stored in environment variable
- Never logged or displayed

### Discord Bot Token

- Stored in `DISCORD_BOT_TOKEN` environment variable
- Never hardcoded in production
- Should be rotated regularly

### Data Privacy

- No personal data collected
- Only game faction data transmitted
- Logs contain no sensitive information

---

## 🚀 Deployment Options

### Option 1: Standalone Binary

```bash
./kenshi_livemap_bot
```

### Option 2: Systemd Service

```bash
sudo systemctl start kenshi-livemap
sudo systemctl enable kenshi-livemap  # Auto-start on boot
```

### Option 3: PM2 Process Manager

```bash
pm2 start ./kenshi_livemap_bot --name "kenshi-livemap"
pm2 save
pm2 startup
```

### Option 4: Docker Container

```dockerfile
FROM ubuntu:24.04
RUN apt-get update && apt-get install -y libcurl4 libssl3
COPY ./kenshi_livemap_bot /app/
WORKDIR /app
CMD ["./kenshi_livemap_bot"]
```

---

## 📝 Configuration

### Environment Variables

```bash
export DISCORD_BOT_TOKEN="your-token-here"
export API_BASE="http://localhost:3000"  # Optional
export UPDATE_INTERVAL="5"               # Seconds (optional)
```

### Runtime Parameters

Currently compiled-in constants (can be made configurable):

- `UPDATE_INTERVAL_SECONDS`: 5 seconds
- `MAX_RETRIES`: 3 attempts
- `LIVE_MAP_CHANNEL_ID`: <channel-id>
- `API_BASE`: http://localhost:3000

---

## 🔄 Comparison with battlemap.online

### Similarities

✅ RESTful API structure
✅ Real-time data updates
✅ Retry logic with exponential backoff
✅ Error handling and logging
✅ Support for multiple data types

### Differences

| Feature | battlemap.online | Kenshi Bot |
|---------|-----------------|-----------|
| Data Source | Real-world conflict | Game factions |
| Update Interval | Varies | Fixed 5s |
| Display Platform | Web browser | Discord |
| Interactive Elements | Map zoom/pan | Discord buttons |
| Authentication | API Key required | Bot token only |
| Scaling | Global coverage | Game-specific |

---

## 📚 Code Structure

```
kenshi_live_map_bot_v2.cpp
├── Includes & Namespaces
├── Configuration Constants
├── Logger Class
├── KenshiAPIClient Class
│   ├── API Request Methods
│   ├── Retry Logic
│   └─ Error Handling
├── MapState Structure
├── Embed Generator
├── Update Function
├── Update Loop Thread
├── Button Handlers
└── Main Bot Function
```

---

## 🎯 Future Enhancements

### Planned Features

- [ ] Slash command support
- [ ] Territory map visualization
- [ ] Battle alerts/notifications
- [ ] Faction role assignments
- [ ] Multi-language support
- [ ] Custom embeds per faction
- [ ] Voice channel status
- [ ] Database persistence

### Optimization Opportunities

- [ ] Incremental updates (only changed factions)
- [ ] Webhook integration
- [ ] WebSocket support for real-time push
- [ ] Caching layer
- [ ] Load balancing for multiple bots

---

**Version:** 2.0.0
**Last Updated:** 2026-12-08
**Status:** 🟢 Ready for Compilation
