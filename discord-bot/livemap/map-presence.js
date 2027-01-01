import fs from 'fs';
import path from 'path';

export class DiplomacyMapPresence {
  constructor() {
    this.updateInterval = 3 * 60 * 60 * 1000; // 3 horas en ms
    this.mapHistory = [];
    this.currentMap = null;
    this.lastUpdate = null;
    this.significantChanges = [];
  }

  // Simulación de datos del mapa del juego
  generateMapSnapshot() {
    return {
      timestamp: new Date().toISOString(),
      territories: [
        {
          id: 'central',
          name: 'Central Region',
          occupant: 'Capital Rebelde',
          occupantColor: '#FF5733',
          controlPercentage: 85,
          cities: 3,
          militaryStrength: 450,
          status: 'stable'
        },
        {
          id: 'north',
          name: 'Northern Wastelands',
          occupant: 'Fortaleza del Norte',
          occupantColor: '#00AAFF',
          controlPercentage: 72,
          cities: 2,
          militaryStrength: 320,
          status: 'conflict'
        },
        {
          id: 'east',
          name: 'Eastern Coast',
          occupant: 'Puerto del Este',
          occupantColor: '#00FF00',
          controlPercentage: 65,
          cities: 1,
          militaryStrength: 280,
          status: 'stable'
        },
        {
          id: 'west',
          name: 'Western Frontier',
          occupant: 'Faction X',
          occupantColor: '#FFAA00',
          controlPercentage: 45,
          cities: 0,
          militaryStrength: 150,
          status: 'unstable'
        },
        {
          id: 'south',
          name: 'Southern Badlands',
          occupant: 'Faction Y',
          occupantColor: '#AA00FF',
          controlPercentage: 30,
          cities: 0,
          militaryStrength: 100,
          status: 'civil_war'
        }
      ],
      statistics: {
        totalTerritories: 5,
        controlledTerritories: 5,
        totalCities: 6,
        activeBattles: 2,
        ceasefires: 1,
        civilWars: 1
      }
    };
  }

  // Detectar cambios significativos
  detectSignificantChanges(currentMap, previousMap) {
    const changes = [];

    if (!previousMap) {
      return [];
    }

    const prevTerritories = previousMap.territories;
    const currTerritories = currentMap.territories;

    for (const currTerritory of currTerritories) {
      const prevTerritory = prevTerritories.find(t => t.id === currTerritory.id);

      if (!prevTerritory) continue;

      // Cambio de ocupante
      if (prevTerritory.occupant !== currTerritory.occupant) {
        changes.push({
          type: 'occupation_change',
          territory: currTerritory.name,
          from: prevTerritory.occupant,
          to: currTerritory.occupant,
          severity: 'critical',
          emoji: '🚩'
        });
      }

      // Ciudad capturada/perdida
      if (prevTerritory.cities > currTerritory.cities) {
        changes.push({
          type: 'city_fallen',
          territory: currTerritory.name,
          faction: prevTerritory.occupant,
          citiesLost: prevTerritory.cities - currTerritory.cities,
          severity: 'critical',
          emoji: '💥'
        });
      }

      // Nueva ciudad
      if (prevTerritory.cities < currTerritory.cities) {
        changes.push({
          type: 'city_captured',
          territory: currTerritory.name,
          faction: currTerritory.occupant,
          citiesGained: currTerritory.cities - prevTerritory.cities,
          severity: 'major',
          emoji: '🏰'
        });
      }

      // Status cambió a guerra civil
      if (prevTerritory.status !== 'civil_war' && currTerritory.status === 'civil_war') {
        changes.push({
          type: 'civil_war_outbreak',
          territory: currTerritory.name,
          faction: currTerritory.occupant,
          severity: 'critical',
          emoji: '⚔️'
        });
      }

      // Cambio de estabilidad
      if (prevTerritory.status !== currTerritory.status) {
        changes.push({
          type: 'stability_change',
          territory: currTerritory.name,
          from: prevTerritory.status,
          to: currTerritory.status,
          severity: 'major',
          emoji: '📊'
        });
      }

      // Cambio en fuerza militar
      const militaryDiff = currTerritory.militaryStrength - prevTerritory.militaryStrength;
      if (Math.abs(militaryDiff) > 50) {
        changes.push({
          type: 'military_change',
          territory: currTerritory.name,
          faction: currTerritory.occupant,
          change: militaryDiff > 0 ? 'increased' : 'decreased',
          amount: Math.abs(militaryDiff),
          severity: militaryDiff > 100 ? 'major' : 'minor',
          emoji: militaryDiff > 0 ? '📈' : '📉'
        });
      }
    }

    return changes;
  }

  // Actualizar mapa y detectar cambios
  async updateMap() {
    const previousMap = this.currentMap;
    this.currentMap = this.generateMapSnapshot();
    this.lastUpdate = new Date();

    const changes = this.detectSignificantChanges(this.currentMap, previousMap);
    this.significantChanges = changes;

    this.mapHistory.push({
      map: this.currentMap,
      changes: changes,
      timestamp: this.lastUpdate
    });

    // Mantener solo últimas 10 actualizaciones
    if (this.mapHistory.length > 10) {
      this.mapHistory.shift();
    }

    return {
      success: true,
      map: this.currentMap,
      changes: changes,
      updateTime: this.lastUpdate
    };
  }

  // Generar descripción textual del mapa
  generateMapDescription() {
    if (!this.currentMap) {
      return 'No map data available';
    }

    const stats = this.currentMap.statistics;
    let description = `🗺️ **Diplomacy Map Status**\n\n`;
    description += `**Territories:** ${stats.controlledTerritories}/${stats.totalTerritories}\n`;
    description += `**Cities:** ${stats.totalCities}\n`;
    description += `**Active Battles:** ${stats.activeBattles}\n`;
    description += `**Civil Wars:** ${stats.civilWars}\n\n`;

    description += `**Territory Control:**\n`;
    for (const territory of this.currentMap.territories) {
      const bar = this.generateBar(territory.controlPercentage);
      description += `${territory.name}: ${bar} ${territory.controlPercentage}%\n`;
      description += `  └─ ${territory.occupant} (${territory.cities} cities, ${territory.militaryStrength} units)\n`;
    }

    return description;
  }

  // Generar barra de progreso
  generateBar(percentage, length = 10) {
    const filled = Math.round((percentage / 100) * length);
    const empty = length - filled;
    return '█'.repeat(filled) + '░'.repeat(empty);
  }

  // Generar reporte de cambios
  generateChangesReport() {
    if (this.significantChanges.length === 0) {
      return '✅ No significant changes in the last update';
    }

    let report = `⚠️ **Significant Changes Detected**\n\n`;

    // Agrupar por severidad
    const critical = this.significantChanges.filter(c => c.severity === 'critical');
    const major = this.significantChanges.filter(c => c.severity === 'major');
    const minor = this.significantChanges.filter(c => c.severity === 'minor');

    if (critical.length > 0) {
      report += `🔴 **CRITICAL:**\n`;
      for (const change of critical) {
        report += `${change.emoji} ${this.formatChange(change)}\n`;
      }
      report += '\n';
    }

    if (major.length > 0) {
      report += `🟠 **MAJOR:**\n`;
      for (const change of major) {
        report += `${change.emoji} ${this.formatChange(change)}\n`;
      }
      report += '\n';
    }

    if (minor.length > 0) {
      report += `🟡 **MINOR:**\n`;
      for (const change of minor) {
        report += `${change.emoji} ${this.formatChange(change)}\n`;
      }
    }

    return report;
  }

  // Formatear cambio individual
  formatChange(change) {
    switch (change.type) {
      case 'occupation_change':
        return `${change.territory}: ${change.from} → ${change.to}`;
      case 'city_fallen':
        return `${change.territory}: ${change.citiesLost} city/cities lost by ${change.faction}`;
      case 'city_captured':
        return `${change.territory}: ${change.citiesGained} new city/cities for ${change.faction}`;
      case 'civil_war_outbreak':
        return `${change.territory}: Civil war outbreak in ${change.faction}`;
      case 'stability_change':
        return `${change.territory}: Status ${change.from} → ${change.to}`;
      case 'military_change':
        return `${change.territory}: Military ${change.change} by ${change.amount} units`;
      default:
        return 'Unknown change';
    }
  }

  // Obtener datos para Discord Rich Presence
  getRichPresenceData() {
    if (!this.currentMap) {
      return null;
    }

    const stats = this.currentMap.statistics;
    const topFaction = this.currentMap.territories.reduce((prev, current) =>
      (prev.controlPercentage > current.controlPercentage) ? prev : current
    );

    return {
      state: `${topFaction.occupant} in control`,
      details: `${stats.activeBattles} active battles • ${stats.civilWars} civil wars`,
      largeImageKey: 'diplomacy_map',
      largeImageText: `Territories: ${stats.controlledTerritories}/${stats.totalTerritories}`,
      startTimestamp: Math.floor(this.lastUpdate.getTime() / 1000),
      buttons: [
        {
          label: 'View Full Map',
          url: `${process.env.LIVEMAP_PUBLIC_URL || 'http://127.0.0.1:4010'}/map`
        },
        {
          label: 'Join Server',
          url: `steam://connect/${process.env.KENSHI_SERVER_IP || '127.0.0.1'}:${process.env.KENSHI_SERVER_PORT || '27015'}`
        }
      ]
    };
  }

  // Iniciar actualizador automático
  startAutoUpdate(client) {
    console.log('🗺️ Starting Diplomacy Map Auto-Update (every 3 hours)');

    // Actualizar inmediatamente
    this.updateMap();

    // Luego cada 3 horas
    setInterval(async () => {
      await this.updateMap();
      console.log('🗺️ Diplomacy map updated');

      // Si hay cambios significativos, notificar
      if (this.significantChanges.length > 0 && client) {
        this.notifySignificantChanges(client);
      }
    }, this.updateInterval);
  }

  // Notificar cambios significativos a Discord
  async notifySignificantChanges(client) {
    // Este método será usado para enviar anuncios
    console.log('📢 Significant changes detected, ready to announce');
  }
}

export default DiplomacyMapPresence;
