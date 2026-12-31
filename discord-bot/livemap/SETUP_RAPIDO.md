# ⚡ Setup Rápido - Art of War Kenshi Bot

## 3 Pasos para Empezar (10 minutos)

### PASO 1️⃣: Crear Bot en Discord

1. Abre: https://discord.com/developers/applications
2. Click "New Application" → Nombre: "Art of War Kenshi"
3. Tab "Bot" → "Add Bot"
4. **Copia el TOKEN** (úsalo en .env)
5. Tab "OAuth2" → "URL Generator"
   - Scopes: `bot`
   - Permissions: `Manage Roles`, `Manage Channels`, `Send Messages`, `Read Messages`, `Connect`, `Speak`
6. Copia la URL y abre en navegador para **invitar bot a tu servidor**

### PASO 2️⃣: Configurar Variables

Edita `.env`:

```env
DISCORD_TOKEN=tu_token_del_bot
GUILD_ID=id_de_tu_servidor_discord
MAP_CHANNEL_ID=id_canal_mapa
SUGGESTIONS_CHANNEL_ID=id_canal_sugerencias
FEEDBACK_CHANNEL_ID=id_canal_feedback
MUSIC_CONTROL_CHANNEL_ID=id_canal_musica
KENSHI_SERVER_IP=tu_ip_servidor
KENSHI_SERVER_PORT=27015
```

**Cómo obtener IDs:**
- En Discord, Configuración → Avanzado → Developer Mode ✅
- Click derecho en servidor/canal → "Copy ID"

### PASO 3️⃣: Ejecutar Bot

```bash
npm install
npm start
```

✅ **¡Listo!** El bot está conectado.

---

## 🎯 Primeros Pasos

En Discord, escribe:

```
/help
```

Verás todos los comandos disponibles.

---

## 📝 Crear Canales (Recomendado)

En tu servidor Discord, crea:

| Canal | Propósito |
|---|---|
| `#🗺️-mapa-vivo` | Mapa en vivo |
| `#💡-sugerencias` | Sugerencias de mods |
| `#🐛-feedback` | Reporte de bugs |
| `#🎵-musica-batalla` | Control de música |

---

## ✅ Verificar que Funciona

En Discord:
1. `/help` - Debe mostrar los comandos
2. `/mapa` - Debe mostrar mapa en vivo
3. `/faccion crear [nombre] [desc] [color]` - Crear facción
4. `/sugerencia mod "Mi Sugerencia" "Descripción"`  - Sugerencia

---

## 🚀 Despliegue con PM2

```bash
npm install -g pm2
pm2 start bot.js --name "kenshi-bot"
pm2 startup
pm2 save
```

---

## ❓ Problemas Comunes

| Problema | Solución |
|---|---|
| Comandos no aparecen | Recarga Discord (Ctrl+R) o espera 5 min |
| "Invalid Token" | Verifica token en .env |
| Bot no se conecta | Verifica permisos en Discord Developer |
| Rol no se crea | Coloca rol del bot encima de otros |

---

## 📚 Documentación Completa

Lee `README.md` para:
- Configuración avanzada
- Integración con servidor Kenshi
- Crafteo de items
- Música de batalla

---

**¡A jugar!** ⚔️
