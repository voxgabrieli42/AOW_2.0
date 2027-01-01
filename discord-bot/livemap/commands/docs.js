import { SlashCommandBuilder, EmbedBuilder, ActionRowBuilder, ButtonBuilder, ButtonStyle } from 'discord.js';
import { urlMappings } from '../routes.js';

export default {
  data: new SlashCommandBuilder()
    .setName('docs')
    .setDescription('Ver documentación completa de endpoints')
    .addStringOption(option =>
      option
        .setName('endpoint')
        .setDescription('Endpoint específico para ver detalles')
        .setRequired(false)
        .addChoices(
          { name: 'Crear Facción', value: 'factionCreation' },
          { name: 'Gestionar Facción', value: 'factionManagement' },
          { name: 'Listar Facciones', value: 'factionList' },
          { name: 'Crear Ciudad', value: 'cityCreation' },
          { name: 'Música de Ciudad', value: 'cityMusic' }
        )
    ),

  async execute(interaction, client) {
    await interaction.deferReply();

    const mapping = urlMappings['art-of-war'];
    const selectedEndpoint = interaction.options.getString('endpoint');

    if (selectedEndpoint) {
      const endpoint = mapping.endpoints[selectedEndpoint];
      if (!endpoint) {
        await interaction.editReply('❌ Endpoint no encontrado');
        return;
      }

      // Crear embeds detallados
      const embeds = [];

      // Embed 1: Información General
      const generalEmbed = new EmbedBuilder()
        .setTitle(`📚 ${selectedEndpoint}`)
        .setColor(0x0099ff)
        .addFields(
          { name: 'Método', value: `\`${endpoint.method}\``, inline: true },
          { name: 'Ruta', value: `\`${endpoint.path}\``, inline: true },
          { name: 'Descripción', value: endpoint.description, inline: false },
          endpoint.requires ? {
            name: 'Parámetros Requeridos',
            value: endpoint.requires.map(p => `• \`${p}\``).join('\n'),
            inline: false
          } : { name: 'Parámetros', value: 'Ninguno', inline: false }
        );

      embeds.push(generalEmbed);

      // Embed 2: Ejemplo de Uso
      const exampleEmbed = new EmbedBuilder()
        .setTitle('💻 Ejemplo de Uso')
        .setColor(0x00aa00)
        .addFields({
          name: `${endpoint.method} ${endpoint.path}`,
          value: `\`\`\`json\n${endpoint.documentation.example}\n\`\`\``,
          inline: false
        });

      embeds.push(exampleEmbed);

      // Botones con enlaces
      const buttons = new ActionRowBuilder()
        .addComponents(
          new ButtonBuilder()
            .setLabel('📖 Tutorial')
            .setURL(endpoint.documentation.tutorial)
            .setStyle(ButtonStyle.Link),
          new ButtonBuilder()
            .setLabel('🎬 Demostración')
            .setURL(endpoint.documentation.demo)
            .setStyle(ButtonStyle.Link),
          new ButtonBuilder()
            .setLabel('📸 Screenshot')
            .setURL(endpoint.documentation.screenshot)
            .setStyle(ButtonStyle.Link)
        );

      await interaction.editReply({
        embeds: embeds,
        components: [buttons]
      });
      return;
    }

    // Mostrar índice de documentación
    const indexEmbed = new EmbedBuilder()
      .setTitle('📚 Documentación Completa')
      .setDescription('Sistema de gestión de facciones para Art of War: Kenshi')
      .setColor(0x9900ff)
      .addFields(
        {
          name: '🔗 Enlaces Principales',
          value: `[Wiki](${mapping.documentation.wiki})\n[API Docs](${mapping.documentation.apiDocs})\n[GitHub](${mapping.documentation.github})`,
          inline: true
        },
        {
          name: '📍 Versión',
          value: mapping.version,
          inline: true
        },
        {
          name: '🎯 Endpoints Disponibles',
          value: Object.keys(mapping.endpoints)
            .map((key, i) => `${i + 1}. \`${mapping.endpoints[key].method} ${mapping.endpoints[key].path}\``)
            .join('\n'),
          inline: false
        },
        {
          name: '📖 Cómo Usar',
          value: 'Usa `/docs endpoint:` seguido del nombre del endpoint para ver:\n• Parámetros requeridos\n• Ejemplos de uso\n• Enlaces a tutoriales\n• Demostraciones en video\n• Screenshots',
          inline: false
        }
      );

    await interaction.editReply({ embeds: [indexEmbed] });
  }
};
