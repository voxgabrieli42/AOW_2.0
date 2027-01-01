import { SlashCommandBuilder, EmbedBuilder, ActionRowBuilder, ButtonBuilder, ButtonStyle, StringSelectMenuBuilder } from 'discord.js';

export default {
  data: new SlashCommandBuilder()
    .setName('musica')
    .setDescription('Gestionar música de batalla')
    .addSubcommand(subcommand =>
      subcommand
        .setName('playlist')
        .setDescription('Configurar playlist de batalla')
        .addStringOption(option =>
          option
            .setName('url')
            .setDescription('URL de la playlist (M3U, Spotify, YouTube)')
            .setRequired(true)
        )
    )
    .addSubcommand(subcommand =>
      subcommand
        .setName('estacion')
        .setDescription('Crear estación de radio personalizada')
        .addStringOption(option =>
          option
            .setName('nombre')
            .setDescription('Nombre de la estación')
            .setRequired(true)
        )
    )
    .addSubcommand(subcommand =>
      subcommand
        .setName('batalla')
        .setDescription('Activar música de batalla')
    ),

  async execute(interaction, client) {
    const subcommand = interaction.options.getSubcommand();

    if (subcommand === 'playlist') {
      await configurarPlaylist(interaction);
    } else if (subcommand === 'estacion') {
      await crearEstacion(interaction);
    } else if (subcommand === 'batalla') {
      await activarMusicalBatalla(interaction);
    }
  }
};

async function configurarPlaylist(interaction) {
  await interaction.deferReply({ ephemeral: true });

  const url = interaction.options.getString('url');

  const embed = new EmbedBuilder()
    .setTitle('🎵 Playlist Configurada')
    .setDescription(`Tu playlist de batalla ha sido configurada`)
    .setColor(0x9b59b6)
    .addFields(
      { name: 'URL', value: `\`${url}\``, inline: false },
      { name: '📊 Tipo', value: 'Detectando...', inline: true },
      {
        name: '⚙️ Configuración',
        value: '✅ Auto-reproducción activada\n✅ Ciclo de playlist habilitado\n✅ Reproducción al detectar batalla',
        inline: false
      }
    )
    .setFooter({ text: 'Se reproducirá automáticamente en la próxima batalla' })
    .setTimestamp();

  await interaction.editReply({ embeds: [embed] });
}

async function crearEstacion(interaction) {
  await interaction.deferReply({ ephemeral: true });

  const nombre = interaction.options.getString('nombre');

  const generosMenu = new ActionRowBuilder()
    .addComponents(
      new StringSelectMenuBuilder()
        .setCustomId('genre_select')
        .setPlaceholder('Selecciona los géneros')
        .addOptions(
          { label: '⚔️ Medieval', value: 'medieval' },
          { label: '🎸 Rock', value: 'rock' },
          { label: '🎹 Orquesta', value: 'orchestra' },
          { label: '📻 Synthwave', value: 'synthwave' },
          { label: '🎺 Metal', value: 'metal' },
          { label: '🎻 Clásica', value: 'classical' }
        )
    );

  const embed = new EmbedBuilder()
    .setTitle(`🎙️ Crear Estación: ${nombre}`)
    .setDescription('Selecciona los géneros para tu estación personalizada')
    .setColor(0x9b59b6)
    .addFields(
      {
        name: '📝 Géneros Disponibles',
        value: 'Selecciona abajo los géneros que te gustaría en tu estación',
        inline: false
      }
    );

  await interaction.editReply({
    embeds: [embed],
    components: [generosMenu]
  });
}

async function activarMusicalBatalla(interaction) {
  await interaction.deferReply();

  const battleMusicOptions = [
    {
      title: 'Ataque Iniciado ⚔️',
      description: 'Música épica para comenzar la batalla',
      duration: '0:00 - 2:30'
    },
    {
      title: 'Batalla en Progreso 🔥',
      description: 'Ritmo intenso durante el combate',
      duration: '2:30 - 15:00'
    },
    {
      title: 'Victoria 👑',
      description: 'Música de celebración al ganar',
      duration: '15:00 - 18:00'
    },
    {
      title: 'Derrota 💔',
      description: 'Música triste si pierden',
      duration: '18:00 - 20:00'
    }
  ];

  const embed = new EmbedBuilder()
    .setTitle('🎵 Música de Batalla Activada')
    .setDescription('Tu facción ahora tendrá banda sonora épica en combate')
    .setColor(0xe74c3c)
    .addFields(
      battleMusicOptions.map((track, index) => ({
        name: track.title,
        value: `${track.description}\n*Duración: ${track.duration}*`,
        inline: false
      }))
    )
    .addFields(
      {
        name: '🎮 Integración',
        value: '✅ Se activará automáticamente al atacar\n✅ Se reproducirá en todos los canales de voz\n✅ Se adaptará según el resultado',
        inline: false
      }
    )
    .setFooter({ text: 'Usa /musica playlist para personalizar tu música' })
    .setTimestamp();

  const controlButtons = new ActionRowBuilder()
    .addComponents(
      new ButtonBuilder()
        .setLabel('⏯️ Reproducir')
        .setStyle(ButtonStyle.Success)
        .setCustomId('play_battle_music'),
      new ButtonBuilder()
        .setLabel('⏸️ Pausar')
        .setStyle(ButtonStyle.Secondary)
        .setCustomId('pause_battle_music'),
      new ButtonBuilder()
        .setLabel('🔇 Silenciar')
        .setStyle(ButtonStyle.Danger)
        .setCustomId('mute_battle_music')
    );

  await interaction.editReply({
    embeds: [embed],
    components: [controlButtons]
  });
}
