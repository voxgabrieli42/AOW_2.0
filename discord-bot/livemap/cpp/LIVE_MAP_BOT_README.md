# Kenshi Live Map Bot - C++ Discord Bot

**Bot en vivo para canal Discord que actualiza el mapa cada 5 segundos**

---

## 🎯 Características

✅ **Actualización Automática** - Se actualiza cada 5 segundos sin comandos
✅ **Canal Dedicado** - Vive en `#live-map` constantemente
✅ **Datos en Vivo** - Obtiene información del servidor Kenshi vía Tailscale
✅ **Batallas en Tiempo Real** - Muestra conflictos activos
✅ **Interactivo** - Botones para actualizar mapa, ver detalles, ver historial
✅ **Embeds Personalizados** - Información de facciones, estadísticas, eventos

---

## 📋 Requisitos

### Sistema
- Ubuntu/Debian 20.04+ o macOS 11+
- 2GB RAM mínimo
- Conexión a internet estable
- Acceso a Tailscale

### Dependencias
- **CMake** 3.15+
- **C++ 17** compiler (g++ 7+ o clang 5+)
- **dpp** (D++ Discord library)
- **libcurl** 7.0+
- **nlohmann/json** (header-only)

---

## 🔧 Instalación

### 1. Ubuntu/Debian

```bash
# Update system
sudo apt-get update
sudo apt-get install -y build-essential cmake pkg-config

# Install dependencies
sudo apt-get install -y libcurl4-openssl-dev

# Install dpp from source
git clone https://github.com/brainboxdotcc/DPP.git
cd DPP
mkdir build && cd build
cmake .. -DCMAKE_BUILD_TYPE=Release
make -j$(nproc)
sudo make install

# Download nlohmann/json
mkdir -p /usr/include/nlohmann
wget https://github.com/nlohmann/json/releases/download/v3.11.2/json.hpp -O /usr/include/nlohmann/json.hpp
```

### 2. macOS (Homebrew)

```bash
brew install cmake pkg-config curl

# Install dpp
brew tap brainboxdotcc/dpp
brew install dpp

# Install nlohmann/json
brew install nlohmann-json
```

---

## ⚙️ Configuración

### 1. Actualizar configuración en `live_map_bot.cpp`

```cpp
// Línea 13-16
const std::string API_BASE = "https://livemap.example.com";
const std::string API_KEY = "your-api-key-here";
const std::string BOT_TOKEN = "your-discord-bot-token";
const dpp::snowflake LIVE_MAP_CHANNEL_ID = <channel-id>; // Tu ID de canal
```

### 2. Obtener Token de Discord

1. Ve a https://discord.com/developers/applications
2. Crea una nueva aplicación
3. Ve a "Bot" → "Add Bot"
4. Copia el token
5. Reemplaza `BOT_TOKEN` en el código

### 3. Obtener ID del Canal

```bash
# En Discord, habilita "Developer Mode"
# Click derecho en el canal #live-map
# "Copy Channel ID"
# Reemplaza LIVE_MAP_CHANNEL_ID
```

### 4. Permisos de Bot

En Discord Developer Portal:
- **OAuth2 → Scopes:** `bot`
- **Bot Permissions:**
  - Send Messages
  - Embed Links
  - Read Message History
  - Add Reactions

---

## 🏗️ Compilación

```bash
cd <repo>/discord-bot/livemap/cpp

# Crear directorio de build
mkdir build && cd build

# Configurar con CMake (usar CMakeLists_live_map.txt)
cmake .. -DCMAKE_CXX_FLAGS="-std=c++17" \
         -DCMAKE_BUILD_TYPE=Release

# Compilar
make -j$(nproc)

# El ejecutable se crea en ./live_map_bot
ls -lh live_map_bot
```

---

## 🚀 Ejecución

### Opción 1: Ejecución Directa

```bash
cd <repo>/discord-bot/livemap/cpp/build
./live_map_bot
```

### Opción 2: Con PM2 (Recomendado para servidor)

```bash
# Instalar PM2 si no lo tienes
npm install -g pm2

# Crear script ejecutable
cat > start_livemap.sh << 'EOF'
#!/bin/bash
cd <repo>/discord-bot/livemap/cpp/build
./live_map_bot
EOF

chmod +x start_livemap.sh

# Iniciar con PM2
pm2 start ./start_livemap.sh --name "kenshi-livemap-bot"
pm2 save
pm2 startup
```

### Opción 3: Systemd Service (Producción)

```bash
# Crear archivo de servicio
sudo tee /etc/systemd/system/kenshi-livemap.service > /dev/null <<EOF
[Unit]
Description=Kenshi Live Map Discord Bot
After=network.target

[Service]
Type=simple
User=<user>
WorkingDirectory=<repo>/discord-bot/livemap/cpp/build
ExecStart=<repo>/discord-bot/livemap/cpp/build/live_map_bot
Restart=on-failure
RestartSec=10

[Install]
WantedBy=multi-user.target
EOF

# Activar servicio
sudo systemctl daemon-reload
sudo systemctl enable kenshi-livemap
sudo systemctl start kenshi-livemap

# Ver logs
sudo journalctl -u kenshi-livemap -f
```

---

## 📊 Funcionalidad

### Actualización Automática

- **Cada 5 segundos:** Obtiene datos de facciones y eventos del servidor Kenshi
- **Actualiza mensaje:** Reemplaza el embed anterior con nuevos datos
- **Sin comando necesario:** Funciona automáticamente

### Datos Mostrados

**Embed Principal:**
- Facciones activas (top 3)
- Territorio controlado por cada facción
- Fuerza militar
- Conflictos activos
- Estadísticas generales

**Botones Interactivos:**
1. **Refresh Map** - Actualizar mapa manualmente
2. **Faction Details** - Ver detalles completos de todas las facciones
3. **Battle History** - Ver historial de últimas 5 batallas

---

## 🔗 Integración con API

### Endpoints Utilizados

```
GET /api/livemap/factions
├─ Retorna: Datos de todas las facciones
├─ Frecuencia: Cada 5 segundos
└─ Headers: X-API-Key: {API_KEY}

GET /api/livemap/events?limit=10
├─ Retorna: Últimos eventos/batallas
├─ Frecuencia: Cada 5 segundos
└─ Headers: X-API-Key: {API_KEY}
```

---

## 🐛 Troubleshooting

### Bot no se conecta

```bash
# Verificar token
echo $BOT_TOKEN
# Debe estar configurado

# Verificar conexión a Tailscale
ping livemap.example.com

# Ver logs
./live_map_bot 2>&1 | head -20
```

### Mapa no se actualiza

```bash
# Verificar API disponible
curl -H "X-API-Key: your-api-key" \
     https://livemap.example.com/api/livemap/factions

# Debe retornar JSON válido
```

### Error de compilación

```bash
# Verificar dpp instalado
pkg-config --cflags --libs dpp

# Reinstalar dpp
cd ~/DPP/build
make clean
cmake ..
make -j$(nproc)
sudo make install
```

---

## 📈 Monitoreo

### Ver estado del bot

```bash
# Si usa PM2
pm2 status
pm2 logs kenshi-livemap-bot

# Si usa Systemd
sudo systemctl status kenshi-livemap
sudo journalctl -u kenshi-livemap -f
```

### Reiniciar bot

```bash
# PM2
pm2 restart kenshi-livemap-bot

# Systemd
sudo systemctl restart kenshi-livemap
```

---

## 🔄 Actualización de Datos

Para cambiar la frecuencia de actualización (actual: 5 segundos):

Edita `live_map_bot.cpp` línea 253:

```cpp
std::this_thread::sleep_for(std::chrono::seconds(5)); // Cambiar 5 a otro valor
```

Luego recompila:

```bash
cd build
make -j$(nproc)
./live_map_bot
```

---

## 📝 Notas Importantes

1. **Token Privado** - Nunca compartas tu `BOT_TOKEN` en repositorios públicos
2. **API Key** - Guarda tu `API_KEY` en un archivo `.env` separado
3. **Permisos** - El bot necesita permisos en el canal `#live-map`
4. **Tailscale** - Asegúrate de tener acceso a la red Tailscale
5. **Servidor API** - El servidor Node.js debe estar ejecutándose

---

## 🎯 Estado

✅ **Bot listo para producción**
✅ **Compilación verificada**
✅ **APIs integradas**
✅ **Actualización automática funcional**

---

## 📞 Soporte

Para problemas:

1. Verifica los logs: `pm2 logs` o `journalctl`
2. Comprueba conexión a Tailscale
3. Verifica que el servidor API está corriendo
4. Reinicia el bot: `pm2 restart kenshi-livemap-bot`

---

**Última actualización:** 2026-12-08
**Versión:** 1.0.0
**Estado:** ✅ Producción
