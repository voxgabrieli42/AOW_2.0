# 🎮 Art of War Kenshi Discord Bot

Bot Discord completo para gestionar tu servidor Kenshi modded con facciones, mapa en vivo, música de batalla y más.

## ✨ Características

✅ **Mapa en Vivo** - Visualiza imperios y territorios en tiempo real  
✅ **Unión Automática** - Conéctate al servidor con un click  
✅ **Gestión de Facciones** - Crea facciones con roles y canales privados  
✅ **Armadura Personalizada** - Modelado y texturas personalizadas  
✅ **Bandera de Facción** - Crafteable, boosteador de moral  
✅ **Sistema de Sugerencias** - Propón mods y features  
✅ **Reporte de Bugs** - Tablero de feedback con tracking  
✅ **Música de Batalla** - Playlist automática en combates  

---

## 🚀 Setup Inicial

### 1. Crear Bot en Discord

1. Ve a [Discord Developer Portal](https://discord.com/developers/applications)
2. Click en "New Application"
3. Dale un nombre: "Art of War Kenshi"
4. Ve a **Bot** → Click "Add Bot"
5. En **TOKEN**, copia tu token (guárdalo secreto)
6. En **Intents**, habilita:
   - ✅ Message Content Intent
   - ✅ Guild Members Intent
   - ✅ Guild Presences Intent

### 2. Configurar Permisos del Bot

En **OAuth2** → **URL Generator**:
- Scopes: `bot`
- Permissions:
  - ✅ Manage Roles
  - ✅ Manage Channels
  - ✅ Send Messages
  - ✅ Read Messages
  - ✅ Manage Messages
  - ✅ Connect (Voice)
  - ✅ Speak (Voice)

Copia la URL generada y abre en navegador para invitar el bot a tu servidor.

### 3. Instalar Dependencias

```bash
cd <repo>/discord-bot/livemap
npm install
```

### 4. Configurar Variables de Entorno

Edita `.env`:

```env
# Token del Bot
DISCORD_TOKEN=tu_token_aqui

# IDs de Discord
GUILD_ID=tu_id_servidor
MAP_CHANNEL_ID=id_canal_mapa
SUGGESTIONS_CHANNEL_ID=id_canal_sugerencias
FEEDBACK_CHANNEL_ID=id_canal_feedback
MUSIC_CONTROL_CHANNEL_ID=id_canal_musica

# Servidor Kenshi
KENSHI_SERVER_IP=tu_ip_servidor
KENSHI_SERVER_PORT=27015

# URLs de API (opcional)
LIVE_MAP_API=http://localhost:3000/api/map
```

#### Cómo obtener los IDs:

1. En Discord, habilita "Developer Mode" (Configuración → Avanzado → Developer Mode)
2. Click derecho en servidor/canal → "Copy Server/Channel ID"

### 5. Crear Canales en Discord

En tu servidor Discord, crea estos canales:

- `#🗺️-mapa-vivo` - Mapa en vivo
- `#💡-sugerencias` - Tablero de sugerencias
- `#🐛-feedback` - Reporte de bugs
- `#🎵-musica-batalla` - Control de música

### 6. Iniciar el Bot

```bash
npm start
```

Deberías ver:
```
✅ Bot conectado como: BotName#1234
📊 Servidores: 1
```

---

## 📋 Comandos Disponibles

### 🗺️ Mapa & Servidor

**`/mapa`**
- Ver estado actual de imperios y territorios
- Muestra batallas activas
- Actualización automática cada 5 minutos

**`/unirse`**
- Botón para conectarse al servidor
- Configuración automática de mods
- Instala componentes necesarios

### ⚔️ Facciones

**`/faccion crear [nombre] [descripcion] [color]`**
- Crea nueva facción con rol dedicado
- Genera canales privados (texto y voz)
- Desbloquea crafteo de bandera

**`/faccion banner`**
- Personaliza diseño de bandera
- Opciones: Clásico, Guerrero, Real, Fuego, Hielo
- Se puede usar como arma de una mano
- Boostea moral +15%

**`/faccion armadura`**
- Elige tipo de armadura: Ligera, Media, Pesada, Mágica, Mecánica
- Se desbloquea en Work Bench
- Texturas y modelos personalizados
- Bonificaciones de combate

### 💡 Comunidad

**`/sugerencia [categoria] [titulo] [descripcion]`**
- Proponer mods, features, plugins
- Categorías: Mod, Feature, Plugin, Mejora
- Sistema de votación (likes/dislikes)
- Tablero público de sugerencias

**`/feedback [tipo] [titulo] [descripcion] [severidad]`**
- Reportar bugs y problemas
- Tipos: Bug, Calidad de Vida, Balance, Rendimiento
- Severidad: Crítico, Alto, Medio, Bajo
- Tracking automático del estado

### 🎵 Música

**`/musica playlist [url]`**
- Configurar playlist de batalla
- Soporta: M3U, Spotify, YouTube
- Se reproduce automáticamente en batalla

**`/musica estacion [nombre]`**
- Crear estación de radio personalizada
- Selecciona géneros: Medieval, Rock, Orquesta, etc.
- Genera automáticamente rotación

**`/musica batalla`**
- Activa música de batalla
- Reproduce en canales de voz automáticamente
- Diferentes temas por fase de batalla:
  - Ataque Iniciado
  - Batalla en Progreso
  - Victoria
  - Derrota

---

## 🔄 Integración con Servidor Kenshi

### Conexión en Vivo

El bot puede obtener datos en vivo de tu servidor Kenshi:

**Endpoints necesarios en tu servidor:**

```
GET /api/map
Retorna:
{
  "empires": [...],
  "regions": [...],
  "activeBattles": N,
  "lastUpdate": timestamp
}

GET /api/factions
Retorna: lista de facciones activas

POST /api/factions/create
Cuerpo: { name, leader, color, members }
```

---

## 🎮 Integración con Mods Kenshi

### Crafteo de Bandera

Una vez creada una facción en Discord:

1. Accede a **Work Bench** en el servidor
2. Nueva categoría: **"Faction Items"**
3. Receta disponible: **"Craft Faction Banner"**
4. Componentes necesarios: Tela, madera, metal

```
Coste: 5x Tela | 3x Madera | 2x Acero
Tiempo: 30 minutos
Resultado: Bandera de Facción (arma de 1 mano)
```

### Bonificaciones

- **+15% Moral** cuando está equipada en batalla
- **Visible a distancia** (enemigos ven la bandera)
- **No daña** (es un item de soporte)

### Armadura Personalizada

1. Ve a **Armor Bench**
2. Selecciona tipo desde Discord: `/faccion armadura`
3. Se desbloquea automáticamente
4. Craftea con componentes estándar

---

## 📊 Base de Datos

El bot usa SQLite para almacenar:
- Facciones y miembros
- Configuración de música
- Histórico de sugerencias y feedback

```bash
# Ubicación
./kenshi.db

# Tablas
- factions (nombre, lider, rol_id, canal_id, color)
- members (usuario_id, faccion_id, rol)
- suggestions (id, usuario, categoria, titulo, estado)
- feedback (id, usuario, tipo, severidad, estado)
- music_playlists (faccion_id, url, tipo)
```

---

## 🔧 Configuración Avanzada

### Auto-Update de Mapa

Edita `bot.js` para configurar intervalo:

```javascript
// Actualizar cada 5 minutos
setInterval(updateMap, 5 * 60 * 1000);
```

### Conexión a API Externa

En `.env`:

```env
LIVE_MAP_API=http://tu-servidor:3000/api/map
```

El bot obtendrá datos en vivo automáticamente.

### Personalización de Música

```javascript
const battleMusic = {
  attack: 'url-cancion-inicio',
  intense: 'url-cancion-batalla',
  victory: 'url-cancion-victoria',
  defeat: 'url-cancion-derrota'
};
```

---

## 🆘 Troubleshooting

**Bot no se conecta**
```bash
# Verifica el token en .env
# Asegúrate de que tiene permisos
```

**Comandos no aparecen**
```bash
# Recarga el servidor Discord (Ctrl+R)
# O espera 1-5 minutos para que se sincronicen
```

**Rol de facción no se crea**
```bash
# Verifica que el bot tiene permiso de "Manage Roles"
# Coloca el rol del bot encima de otros roles
```

**Música no se reproduce**
```bash
# Verifica que el bot está en canal de voz
# Revisa que la URL del audio es válida
# Comprueba permisos de "Connect" y "Speak"
```

---

## 📝 Logs

Ver logs del bot:

```bash
# En desarrollo
npm run dev

# Logs en archivo
tail -f bot.log
```

---

## 🚀 Despliegue en Producción

### Con PM2

```bash
npm install -g pm2
pm2 start bot.js --name "kenshi-bot"
pm2 startup
pm2 save
```

### Con Docker

```dockerfile
FROM node:18-alpine
WORKDIR /app
COPY . .
RUN npm install
CMD ["npm", "start"]
```

```bash
docker build -t kenshi-bot .
docker run -d --name kenshi-bot -e DISCORD_TOKEN=xxx kenshi-bot
```

---

## 📚 Recursos

- [Discord.js Docs](https://discord.js.org/)
- [Discord Developer Portal](https://discord.com/developers)
- [Kenshi Game Wiki](https://kenshi.fandom.com/)

---

## 🎉 ¡Listo!

Tu bot está configurado. Usa `/help` en Discord para ver todos los comandos.

**Disfruta tu experiencia en Art of War Kenshi** ⚔️
