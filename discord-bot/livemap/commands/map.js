import { SlashCommandBuilder, EmbedBuilder } from 'discord.js';

export default {
  data: new SlashCommandBuilder()
    .setName('mapa')
    .setDescription('Ver el mapa en vivo con los imperios actuales'),

  async execute(interaction, client) {
    await interaction.deferReply();

    try {
      // Simulación de datos de mapa en vivo
      // En producción, obtendrías esto de tu servidor Kenshi
      const mapData = {
        empires: [
          { name: 'Holy Nation', color: '#FFD700', regions: 15, morale: 85 },
          { name: 'Anti-Slavers', color: '#FF6B6B', regions: 12, morale: 70 },
          { name: 'Shek Kingdom', color: '#4ECDC4', regions: 18, morale: 92 },
          { name: 'UC', color: '#45B7D1', regions: 20, morale: 88 },
          { name: 'Faction Rebelde', color: '#96CEB4', regions: 8, morale: 65 }
        ],
        lastUpdate: new Date().toLocaleTimeString('es-ES'),
        activeBattles: 3,
        totalRegions: 73
      };

      const embed = new EmbedBuilder()
        .setTitle('🗺️ Mapa en Vivo - Art of War Kenshi')
        .setColor(0x1f8b4c)
        .setDescription('Estado actual de los imperios y facciones')
        .addFields(
          { name: 'Batallas Activas', value: `⚔️ ${mapData.activeBattles}`, inline: true },
          { name: 'Regiones Totales', value: `🏰 ${mapData.totalRegions}`, inline: true },
          { name: 'Última Actualización', value: mapData.lastUpdate, inline: false },
          {
            name: '📊 Estados de Imperios',
            value: mapData.empires
              .map(e => `**${e.name}**: ${e.regions} regiones | 💪 Moral: ${e.morale}%`)
              .join('\n'),
            inline: false
          }
        )
        .setFooter({ text: 'Actualización automática cada 5 minutos' })
        .setTimestamp();

      await interaction.editReply({ embeds: [embed] });
    } catch (error) {
      console.error('Error en comando mapa:', error);
      await interaction.editReply('❌ Error al obtener datos del mapa');
    }
  }
};
