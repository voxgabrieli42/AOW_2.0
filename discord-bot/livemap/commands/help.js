import { SlashCommandBuilder, EmbedBuilder } from 'discord.js';

export default {
  data: new SlashCommandBuilder()
    .setName('help')
    .setDescription('Mostrar todos los comandos disponibles'),

  async execute(interaction) {
    const embeds = [
      new EmbedBuilder()
        .setTitle('📖 Comandos Disponibles - Art of War Kenshi Bot')
        .setColor(0x1f8b4c)
        .setDescription('Aquí están todos los comandos que puedes usar')
        .addFields(
          {
            name: '🗺️ Mapa & Servidor',
            value: '`/mapa` - Ver mapa en vivo con estados de imperios\n`/unirse` - Únete al servidor automáticamente',
            inline: false
          },
          {
            name: '⚔️ Facciones',
            value: '`/faccion crear` - Crear una nueva facción\n`/faccion banner` - Personalizar bandera\n`/faccion armadura` - Configurar armadura personalizada',
            inline: false
          },
          {
            name: '💡 Comunidad',
            value: '`/sugerencia` - Enviar sugerencia para mods/features\n`/feedback` - Reportar bugs o QoL',
            inline: false
          },
          {
            name: '🎵 Música',
            value: '`/musica playlist` - Configurar playlist\n`/musica estacion` - Crear estación personalizada\n`/musica batalla` - Activar música de batalla',
            inline: false
          },
          {
            name: '❓ Otros',
            value: '`/help` - Este comando',
            inline: false
          }
        )
        .setFooter({ text: '¡Usa los comandos en Discord para interactuar!' })
        .setTimestamp(),

      new EmbedBuilder()
        .setTitle('⚙️ Características del Bot')
        .setColor(0x2ecc71)
        .addFields(
          {
            name: '✅ Mapa en Vivo',
            value: 'Visualiza los territorios controlados por cada imperio en tiempo real'
          },
          {
            name: '✅ Unión Automática',
            value: 'Conéctate al servidor con un click y configura automáticamente los mods'
          },
          {
            name: '✅ Gestión de Facciones',
            value: 'Crea facciones con roles, canales privados y armadura personalizada'
          },
          {
            name: '✅ Sistema de Sugerencias',
            value: 'Propón nuevos mods, features y plugins para el servidor'
          },
          {
            name: '✅ Reporte de Bugs',
            value: 'Reporta problemas y sugerencias de calidad de vida'
          },
          {
            name: '✅ Música de Batalla',
            value: 'Playlist personalizada que se reproduce durante combates'
          }
        )
    ];

    await interaction.reply({ embeds, ephemeral: true });
  }
};
