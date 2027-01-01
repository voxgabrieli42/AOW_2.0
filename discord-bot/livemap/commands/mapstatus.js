import { SlashCommandBuilder, EmbedBuilder, ActionRowBuilder, ButtonBuilder, ButtonStyle } from 'discord.js';
import DiplomacyMapPresence from '../map-presence.js';

const mapPresence = new DiplomacyMapPresence();

export default {
  data: new SlashCommandBuilder()
    .setName('mapstatus')
    .setDescription('Ver estado actual del mapa de diplomacia'),

  async execute(interaction, client) {
    await interaction.deferReply();

    // Asegurar que el mapa está inicializado
    if (!mapPresence.currentMap) {
      await mapPresence.updateMap();
    }

    const embeds = [];

    // Embed 1: Estado del Mapa
    const mapEmbed = new EmbedBuilder()
      .setTitle('🗺️ Diplomacy Map Status')
      .setColor(0x0099ff)
      .setDescription(mapPresence.generateMapDescription())
      .setFooter({
        text: `Last updated: ${mapPresence.lastUpdate?.toLocaleString()}`
      });

    embeds.push(mapEmbed);

    // Embed 2: Cambios Significativos
    const changesReport = mapPresence.generateChangesReport();
    const changesEmbed = new EmbedBuilder()
      .setTitle('⚠️ Map Changes')
      .setDescription(changesReport)
      .setColor(mapPresence.significantChanges.length > 0 ? 0xff9900 : 0x00aa00);

    embeds.push(changesEmbed);

    // Embed 3: Estadísticas Detalladas
    const stats = mapPresence.currentMap.statistics;
    const statsEmbed = new EmbedBuilder()
      .setTitle('📊 Statistics')
      .setColor(0x9900ff)
      .addFields(
        { name: '🌍 Total Territories', value: `${stats.totalTerritories}`, inline: true },
        { name: '🏙️ Total Cities', value: `${stats.totalCities}`, inline: true },
        { name: '⚔️ Active Battles', value: `${stats.activeBattles}`, inline: true },
        { name: '🤝 Ceasefires', value: `${stats.ceasefires}`, inline: true },
        { name: '💥 Civil Wars', value: `${stats.civilWars}`, inline: true },
        { name: '📈 Control Rate', value: `${Math.round((stats.controlledTerritories / stats.totalTerritories) * 100)}%`, inline: true }
      );

    embeds.push(statsEmbed);

    // Botones de acción
    const buttons = new ActionRowBuilder()
      .addComponents(
        new ButtonBuilder()
          .setCustomId('map_refresh')
          .setLabel('🔄 Refresh')
          .setStyle(ButtonStyle.Primary),
        new ButtonBuilder()
          .setCustomId('map_history')
          .setLabel('📜 History')
          .setStyle(ButtonStyle.Secondary),
        new ButtonBuilder()
          .setLabel('🌐 Full Map')
          .setURL(`${process.env.LIVEMAP_PUBLIC_URL || 'http://127.0.0.1:4010'}/map`)
          .setStyle(ButtonStyle.Link)
      );

    await interaction.editReply({
      embeds: embeds,
      components: [buttons]
    });

    // Manejar clicks en botones
    const filter = i => i.user.id === interaction.user.id;
    const collector = interaction.channel?.createMessageComponentCollector({ filter, time: 60000 });

    if (collector) {
      collector.on('collect', async i => {
        if (i.customId === 'map_refresh') {
          await i.deferUpdate();
          await mapPresence.updateMap();

          // Reenviar embeds actualizados
          const updatedMapEmbed = new EmbedBuilder()
            .setTitle('🗺️ Diplomacy Map Status')
            .setColor(0x0099ff)
            .setDescription(mapPresence.generateMapDescription())
            .setFooter({ text: `Last updated: ${mapPresence.lastUpdate?.toLocaleString()}` });

          const updatedChangesEmbed = new EmbedBuilder()
            .setTitle('⚠️ Map Changes')
            .setDescription(mapPresence.generateChangesReport())
            .setColor(mapPresence.significantChanges.length > 0 ? 0xff9900 : 0x00aa00);

          await interaction.editReply({
            embeds: [updatedMapEmbed, updatedChangesEmbed, statsEmbed],
            components: [buttons]
          });
        } else if (i.customId === 'map_history') {
          await i.deferUpdate();

          const historyEmbed = new EmbedBuilder()
            .setTitle('📜 Map History')
            .setColor(0x9900ff)
            .setDescription(
              mapPresence.mapHistory.length > 0
                ? mapPresence.mapHistory.map((h, idx) =>
                    `**Update ${mapPresence.mapHistory.length - idx}** (${h.timestamp})\n` +
                    `Changes: ${h.changes.length || 'None'}`
                  ).join('\n\n')
                : 'No history available'
            );

          await interaction.editReply({
            embeds: [historyEmbed],
            components: [buttons]
          });
        }
      });
    }
  }
};

export function getMapPresence() {
  return mapPresence;
}
