import { SlashCommandBuilder, EmbedBuilder, ActionRowBuilder, ButtonBuilder, ButtonStyle } from 'discord.js';

export default {
  data: new SlashCommandBuilder()
    .setName('feedback')
    .setDescription('Reportar un bug o sugerencia de QoL')
    .addStringOption(option =>
      option
        .setName('tipo')
        .setDescription('Tipo de reporte')
        .setRequired(true)
        .addChoices(
          { name: 'Bug', value: 'bug' },
          { name: 'Calidad de Vida', value: 'qol' },
          { name: 'Balance', value: 'balance' },
          { name: 'Rendimiento', value: 'performance' }
        )
    )
    .addStringOption(option =>
      option
        .setName('titulo')
        .setDescription('Título del reporte')
        .setRequired(true)
    )
    .addStringOption(option =>
      option
        .setName('descripcion')
        .setDescription('Descripción detallada del problema')
        .setRequired(true)
    )
    .addStringOption(option =>
      option
        .setName('severidad')
        .setDescription('Severidad del problema')
        .setRequired(false)
        .addChoices(
          { name: '🔴 Crítico', value: 'critical' },
          { name: '🟠 Alto', value: 'high' },
          { name: '🟡 Medio', value: 'medium' },
          { name: '🟢 Bajo', value: 'low' }
        )
    ),

  async execute(interaction) {
    await interaction.deferReply({ ephemeral: true });

    const tipo = interaction.options.getString('tipo');
    const titulo = interaction.options.getString('titulo');
    const descripcion = interaction.options.getString('descripcion');
    const severidad = interaction.options.getString('severidad') || 'medium';
    const user = interaction.user;

    try {
      const feedbackChannel = await interaction.client.channels.fetch(
        process.env.FEEDBACK_CHANNEL_ID
      );

      const severityEmoji = {
        critical: '🔴',
        high: '🟠',
        medium: '🟡',
        low: '🟢'
      };

      const colorMap = {
        bug: 0xe74c3c,
        qol: 0x3498db,
        balance: 0xf39c12,
        performance: 0x2ecc71
      };

      const embed = new EmbedBuilder()
        .setTitle(`${severityEmoji[severidad]} ${titulo}`)
        .setDescription(descripcion)
        .setColor(colorMap[tipo])
        .addFields(
          { name: 'Tipo', value: `**${tipo.toUpperCase()}**`, inline: true },
          { name: 'Severidad', value: `**${severidad}**`, inline: true },
          { name: 'Autor', value: user.tag, inline: true },
          { name: 'Estado', value: '⏳ Pendiente de Revisión', inline: false }
        )
        .setFooter({ text: `ID: ${Date.now()} | Sistema Automático` })
        .setTimestamp();

      const buttons = new ActionRowBuilder()
        .addComponents(
          new ButtonBuilder()
            .setLabel('✅ Resuelto')
            .setStyle(ButtonStyle.Success)
            .setCustomId(`resolved_${Date.now()}`),
          new ButtonBuilder()
            .setLabel('🔄 En Progreso')
            .setStyle(ButtonStyle.Secondary)
            .setCustomId(`progress_${Date.now()}`),
          new ButtonBuilder()
            .setLabel('❌ Rechazado')
            .setStyle(ButtonStyle.Danger)
            .setCustomId(`rejected_${Date.now()}`),
          new ButtonBuilder()
            .setLabel('💬 Comentar')
            .setStyle(ButtonStyle.Primary)
            .setCustomId(`comment_feedback_${Date.now()}`)
        );

      const message = await feedbackChannel.send({
        embeds: [embed],
        components: [buttons]
      });

      await interaction.editReply({
        embeds: [
          new EmbedBuilder()
            .setTitle('✅ Feedback Enviado')
            .setDescription(`Tu reporte ha sido registrado.\n**ID:** ${message.id}`)
            .setColor(0x2ecc71)
            .addFields(
              { name: 'Tipo', value: tipo, inline: true },
              { name: 'Severidad', value: severidad, inline: true }
            )
        ]
      });
    } catch (error) {
      console.error('Error en feedback:', error);
      await interaction.editReply('❌ Error al enviar el feedback');
    }
  }
};
