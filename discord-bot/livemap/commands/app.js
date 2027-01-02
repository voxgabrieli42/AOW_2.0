import { SlashCommandBuilder, EmbedBuilder, ActionRowBuilder, ButtonBuilder, ButtonStyle } from 'discord.js';
import { appMappings, getAllAppFeatures } from '../app-features.js';

export default {
  data: new SlashCommandBuilder()
    .setName('app')
    .setDescription('Información sobre Art of War.exe')
    .addStringOption(option =>
      option
        .setName('feature')
        .setDescription('Característica específica')
        .setRequired(false)
        .addChoices(
          { name: 'Server Status', value: 'serverStatus' },
          { name: 'Faction Status', value: 'factionStatus' },
          { name: 'Character Profile', value: 'characterProfile' },
          { name: 'Mod Download', value: 'modDownload' },
          { name: 'Faction Join', value: 'factionJoin' },
          { name: 'Announcements', value: 'announcementBot' },
          { name: 'Calendar', value: 'kenshiCalendar' }
        )
    ),

  async execute(interaction, client) {
    await interaction.deferReply();

    const app = appMappings['art-of-war-exe'];
    const selectedFeature = interaction.options.getString('feature');

    if (selectedFeature) {
      const feature = app.features[selectedFeature];
      if (!feature) {
        await interaction.editReply('❌ Característica no encontrada');
        return;
      }

      const embeds = [];

      // Embed 1: Información General
      const featureEmbed = new EmbedBuilder()
        .setTitle(`${feature.icon} ${feature.name}`)
        .setDescription(feature.description)
        .setColor(0x0099ff)
        .addFields(
          {
            name: 'Endpoint',
            value: `\`${feature.endpoint}\``,
            inline: false
          },
          {
            name: '📺 Muestra',
            value: feature.displays.map(d => `• ${d}`).join('\n'),
            inline: false
          },
          feature.features ? {
            name: '✨ Características',
            value: feature.features.map(f => `• ${f}`).join('\n'),
            inline: false
          } : {
            name: 'Tipos de Eventos',
            value: feature.eventTypes ? feature.eventTypes.map(e => `• ${e}`).join('\n') : 'N/A',
            inline: false
          }
        );

      embeds.push(featureEmbed);

      // Embed 2: Ejemplo
      const exampleEmbed = new EmbedBuilder()
        .setTitle('💻 Ejemplo de Respuesta')
        .setColor(0x00aa00)
        .addFields({
          name: 'JSON Response',
          value: `\`\`\`json\n${feature.documentation.example}\n\`\`\``,
          inline: false
        });

      embeds.push(exampleEmbed);

      // Botones
      const buttons = new ActionRowBuilder()
        .addComponents(
          new ButtonBuilder()
            .setLabel('📖 Tutorial')
            .setURL(feature.documentation.tutorial)
            .setStyle(ButtonStyle.Link),
          new ButtonBuilder()
            .setLabel('🎬 Demo')
            .setURL(feature.documentation.demo)
            .setStyle(ButtonStyle.Link),
          new ButtonBuilder()
            .setLabel('📸 Screenshot')
            .setURL(feature.documentation.screenshot)
            .setStyle(ButtonStyle.Link)
        );

      await interaction.editReply({
        embeds: embeds,
        components: [buttons]
      });
      return;
    }

    // Mostrar índice de características
    const features = getAllAppFeatures();

    const indexEmbed = new EmbedBuilder()
      .setTitle('🎮 Art of War.exe')
      .setDescription('Game Server Preparation & Management Interface')
      .setColor(0x9900ff)
      .addFields(
        {
          name: '📱 Plataforma',
          value: app.platform,
          inline: true
        },
        {
          name: '📦 Versión',
          value: app.version,
          inline: true
        },
        {
          name: '🔗 Enlaces',
          value: `[Wiki](${app.documentation.wiki})\n[Guía](${app.documentation.userGuide})\n[GitHub](${app.documentation.github})`,
          inline: true
        },
        {
          name: '✨ Características Principales',
          value: features.map(f => `${f.icon} **${f.name}** - ${f.description}`).join('\n\n'),
          inline: false
        },
        {
          name: '📖 Cómo Usar',
          value: 'Usa `/app feature:` para ver documentación completa de cada característica:\n• Parámetros\n• Ejemplos JSON\n• Tutoriales\n• Videos demo\n• Screenshots',
          inline: false
        }
      );

    await interaction.editReply({ embeds: [indexEmbed] });
  }
};
