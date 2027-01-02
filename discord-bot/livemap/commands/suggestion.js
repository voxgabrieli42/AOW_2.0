import { SlashCommandBuilder, EmbedBuilder, ActionRowBuilder, ButtonBuilder, ButtonStyle } from 'discord.js';

export default {
  data: new SlashCommandBuilder()
    .setName('sugerencia')
    .setDescription('Enviar una sugerencia para mods, features o plugins')
    .addStringOption(option =>
      option
        .setName('categoria')
        .setDescription('Categoría de la sugerencia')
        .setRequired(true)
        .addChoices(
          { name: 'Mod', value: 'mod' },
          { name: 'Feature', value: 'feature' },
          { name: 'Plugin', value: 'plugin' },
          { name: 'Mejora', value: 'upgrade' }
        )
    )
    .addStringOption(option =>
      option
        .setName('titulo')
        .setDescription('Título de la sugerencia')
        .setRequired(true)
    )
    .addStringOption(option =>
      option
        .setName('descripcion')
        .setDescription('Descripción detallada')
        .setRequired(true)
    ),

  async execute(interaction) {
    await interaction.deferReply({ ephemeral: true });

    const categoria = interaction.options.getString('categoria');
    const titulo = interaction.options.getString('titulo');
    const descripcion = interaction.options.getString('descripcion');
    const user = interaction.user;

    try {
      const suggestionsChannel = await interaction.client.channels.fetch(
        process.env.SUGGESTIONS_CHANNEL_ID
      );

      const embed = new EmbedBuilder()
        .setTitle(`💡 ${titulo}`)
        .setDescription(descripcion)
        .setColor(0x3498db)
        .addFields(
          { name: 'Categoría', value: `**${categoria.toUpperCase()}**`, inline: true },
          { name: 'Autor', value: user.tag, inline: true },
          { name: 'Estado', value: '⏳ Pendiente de Revisión', inline: true }
        )
        .setFooter({ text: `ID: ${Date.now()}` })
        .setTimestamp();

      const buttons = new ActionRowBuilder()
        .addComponents(
          new ButtonBuilder()
            .setLabel('👍 Me Gusta')
            .setStyle(ButtonStyle.Success)
            .setCustomId(`like_${Date.now()}`),
          new ButtonBuilder()
            .setLabel('👎 No Me Gusta')
            .setStyle(ButtonStyle.Danger)
            .setCustomId(`dislike_${Date.now()}`),
          new ButtonBuilder()
            .setLabel('💬 Comentar')
            .setStyle(ButtonStyle.Secondary)
            .setCustomId(`comment_${Date.now()}`)
        );

      await suggestionsChannel.send({ embeds: [embed], components: [buttons] });

      await interaction.editReply({
        embeds: [
          new EmbedBuilder()
            .setTitle('✅ Sugerencia Enviada')
            .setDescription('Tu sugerencia ha sido enviada al tablero de sugerencias.')
            .setColor(0x2ecc71)
        ]
      });
    } catch (error) {
      console.error('Error en sugerencia:', error);
      await interaction.editReply('❌ Error al enviar la sugerencia');
    }
  }
};
