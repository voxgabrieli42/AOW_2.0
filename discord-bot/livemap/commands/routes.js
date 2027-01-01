import { SlashCommandBuilder, EmbedBuilder } from 'discord.js';
import { urlMappings, getAllRoutesByPrefix } from '../routes.js';

export default {
  data: new SlashCommandBuilder()
    .setName('rutas')
    .setDescription('Ver rutas y endpoints disponibles')
    .addStringOption(option =>
      option
        .setName('prefijo')
        .setDescription('Prefijo para filtrar rutas')
        .setRequired(false)
        .addChoices(
          { name: 'faction_creation', value: 'faction_creation' }
        )
    ),

  async execute(interaction, client) {
    await interaction.deferReply({ ephemeral: true });

    const prefix = interaction.options.getString('prefijo');

    if (prefix) {
      const routes = getAllRoutesByPrefix(prefix);

      if (routes.length === 0) {
        await interaction.editReply({
          content: `❌ No se encontraron rutas con el prefijo \`${prefix}\``
        });
        return;
      }

      const embed = new EmbedBuilder()
        .setTitle(`🛣️ Rutas: ${routes[0].mappingName}`)
        .setDescription(`Prefijo: \`${prefix}\``)
        .setColor(0x00aa00)
        .addFields(
          ...routes.map(route => ({
            name: `${route.name}`,
            value: `\`${route.method} ${route.path}\`\n${route.description}`,
            inline: false
          }))
        )
        .setFooter({ text: `Base URL: ${routes[0].baseUrl}` });

      await interaction.editReply({ embeds: [embed] });
      return;
    }

    // Mostrar todas las rutas si no hay prefijo
    const fields = [];
    for (const [mappingKey, mapping] of Object.entries(urlMappings)) {
      const endpointCount = Object.keys(mapping.endpoints).length;
      fields.push({
        name: `📍 ${mapping.name}`,
        value: `${mapping.description}\n**Endpoints:** ${endpointCount}\n\`Usa /rutas prefijo:${Object.values(mapping.endpoints)[0]?.prefix}\``,
        inline: false
      });
    }

    const embed = new EmbedBuilder()
      .setTitle('🗺️ Mapeo de Rutas Disponibles')
      .setColor(0x0099ff)
      .addFields(...fields)
      .setFooter({ text: 'Usa /rutas prefijo: para ver detalles específicos' });

    await interaction.editReply({ embeds: [embed] });
  }
};
