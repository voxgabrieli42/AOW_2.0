#!/usr/bin/env bash
# Lanza el bot C++ leyendo el token de ~/.env.services (el token nunca se guarda en la config de pm2)
cd "$(dirname "$0")"
TOKEN="$(grep '^LIVEMAP_BOT_TOKEN=' "$HOME/.env.services" | cut -d= -f2- | tr -d '"\r')"
if [ -z "$TOKEN" ]; then echo "LIVEMAP_BOT_TOKEN no encontrado en ~/.env.services" >&2; exit 1; fi
export DISCORD_BOT_TOKEN="$TOKEN"
exec cpp/build/kenshi_livemap_bot
