import { SlashCommandBuilder, EmbedBuilder, ActionRowBuilder, ButtonBuilder, ButtonStyle } from 'discord.js';

export default {
  data: new SlashCommandBuilder()
    .setName('unirse')
    .setDescription('Únete al servidor de Kenshi - Art of War'),

  async execute(interaction) {
    await interaction.deferReply();

    const serverIP = process.env.KENSHI_SERVER_IP || '127.0.0.1';
    const serverPort = process.env.KENSHI_SERVER_PORT || '27015';
    const joinURL = `steam://connect/${serverIP}:${serverPort}`;

    const embed = new EmbedBuilder()
      .setTitle('🎮 Únete al Servidor')
      .setColor(0x2ecc71)
      .setDescription('**Art of War Kenshi** - Servidor Modded')
      .addFields(
        { name: '📍 IP del Servidor', value: `\`${serverIP}:${serverPort}\``, inline: true },
        { name: '👥 Jugadores Conectados', value: 'Cargando...', inline: true },
        {
          name: '📋 Requisitos',
          value: '✅ Kenshi (Steam)\n✅ Mods instalados\n✅ 50GB espacio libre',
          inline: false
        },
        {
          name: '🛠️ Configuración Automática',
          value: 'El bot instalará automáticamente:\n• Mods esenciales\n• Texturas personalizadas\n• Configuración de facciones',
          inline: false
        }
      )
      .setFooter({ text: 'Haz click en "Unirse" para iniciar la conexión' })
      .setTimestamp();

    const button = new ActionRowBuilder()
      .addComponents(
        new ButtonBuilder()
          .setLabel('🚀 Unirse Ahora')
          .setStyle(ButtonStyle.Link)
          .setURL(joinURL),
        new ButtonBuilder()
          .setLabel('⚙️ Configuración Automática')
          .setStyle(ButtonStyle.Primary)
          .setCustomId('auto_config')
      );

    await interaction.editReply({
      embeds: [embed],
      components: [button]
    });
  }
};
