import { SlashCommandBuilder, EmbedBuilder, ActionRowBuilder, ButtonBuilder, ButtonStyle } from 'discord.js';
import LiveMapAPI from '../livemap.js';

const liveMapAPI = new LiveMapAPI();

export default {
  data: new SlashCommandBuilder()
    .setName('livemap')
    .setDescription('Kenshi Factions & Empires Live Map')
    .addStringOption(option =>
      option
        .setName('view')
        .setDescription('Type of view')
        .setRequired(false)
        .addChoices(
          { name: 'Full Report', value: 'report' },
          { name: 'Factions Status', value: 'factions' },
          { name: 'Recent Events', value: 'events' },
          { name: 'Territorial Control', value: 'control' }
        )
    ),

  async execute(interaction, client) {
    await interaction.deferReply();

    const view = interaction.options.getString('view') || 'report';
    const embeds = [];

    if (view === 'report' || view === null) {
      const mapData = await liveMapAPI.getMapData();
      const factions = await liveMapAPI.getFactionsStatus();
      const events = await liveMapAPI.getRecentEvents(3);

      const headerEmbed = new EmbedBuilder()
        .setTitle('KENSHI FACTIONS & EMPIRES')
        .setDescription('Live Political Map')
        .setColor(0x0099ff)
        .addFields(
          { name: 'Total Factions', value: `${factions.summary.total_factions}`, inline: true },
          { name: 'Active Wars', value: `${factions.summary.active_wars}`, inline: true },
          { name: 'Active Alliances', value: `${factions.summary.active_alliances}`, inline: true }
        )
        .setFooter({ text: `Last updated: ${new Date().toLocaleString()}` });

      embeds.push(headerEmbed);

      const factionsEmbed = new EmbedBuilder()
        .setTitle('Factions Status')
        .setColor(0xff6600)
        .addFields(
          ...factions.factions.map(faction => ({
            name: `${faction.name}`,
            value: `Leader: ${faction.leader}\nTerritory: ${faction.territory_control}% | Military: ${faction.military_strength}\nMorale: ${faction.morale}%\nStatus: ${faction.status}`,
            inline: true
          }))
        );

      embeds.push(factionsEmbed);

      if (events.length > 0) {
        const eventsEmbed = new EmbedBuilder()
          .setTitle('Recent Events')
          .setColor(0x9900ff)
          .setDescription(
            events.map(e =>
              `**${e.title}**\n${e.description}\n${e.location} | Impact: ${e.impact}`
            ).join('\n\n')
          );

        embeds.push(eventsEmbed);
      }

    } else if (view === 'factions') {
      const factions = await liveMapAPI.getFactionsStatus();

      const factionsEmbed = new EmbedBuilder()
        .setTitle('FACTIONS DETAILED STATUS')
        .setColor(0xff0000)
        .setDescription(`Total Factions: ${factions.summary.total_factions}`);

      for (const faction of factions.factions) {
        factionsEmbed.addFields({
          name: `${faction.name} - ${faction.status.toUpperCase()}`,
          value: `Leader: ${faction.leader}
Territory: ${faction.territory_control}%
Cities: ${faction.cities}
Military: ${faction.military_strength}
Morale: ${faction.morale}%
Treasury: ${faction.treasury}g
Allies: ${faction.allies.length > 0 ? faction.allies.join(', ') : 'None'}
Enemies: ${faction.enemies.length > 0 ? faction.enemies.join(', ') : 'None'}`,
          inline: false
        });
      }

      embeds.push(factionsEmbed);

    } else if (view === 'events') {
      const events = await liveMapAPI.getRecentEvents(10);

      const eventsEmbed = new EmbedBuilder()
        .setTitle('Recent Conflict Events')
        .setColor(0x0099ff)
        .setDescription(
          events.map(e =>
            `**${e.title}**\n${e.description}\nLocation: ${e.location} | Impact: ${e.impact}`
          ).join('\n\n')
        );

      embeds.push(eventsEmbed);

    } else if (view === 'control') {
      const mapData = await liveMapAPI.getMapData();

      const controlEmbed = new EmbedBuilder()
        .setTitle('Territorial Control Map')
        .setColor(0x00aa00)
        .setDescription('Current faction territorial dominance');

      for (const faction of mapData.dominantFactions) {
        const bar = createBar(faction.control);
        controlEmbed.addFields({
          name: faction.faction,
          value: `\`${bar}\` ${faction.control}%`,
          inline: false
        });
      }

      embeds.push(controlEmbed);
    }

    const buttons = new ActionRowBuilder()
      .addComponents(
        new ButtonBuilder()
          .setCustomId('livemap_report')
          .setLabel('Full Report')
          .setStyle(ButtonStyle.Primary),
        new ButtonBuilder()
          .setCustomId('livemap_factions')
          .setLabel('Factions')
          .setStyle(ButtonStyle.Danger),
        new ButtonBuilder()
          .setCustomId('livemap_events')
          .setLabel('Events')
          .setStyle(ButtonStyle.Secondary)
      );

    await interaction.editReply({
      embeds: embeds,
      components: [buttons]
    });
  }
};

function createBar(percentage) {
  const filled = Math.round(percentage / 10);
  const empty = 10 - filled;
  return 'X'.repeat(filled) + '-'.repeat(empty);
}

export function getLiveMapAPI() {
  return liveMapAPI;
}
