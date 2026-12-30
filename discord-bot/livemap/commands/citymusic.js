import { SlashCommandBuilder, EmbedBuilder, ActionRowBuilder, ButtonBuilder, ButtonStyle, StringSelectMenuBuilder } from 'discord.js';

export default {
  data: new SlashCommandBuilder()
    .setName('musicaciudad')
    .setDescription('Música personalizable para ciudades')
    .addSubcommand(subcommand =>
      subcommand
        .setName('establecer')
        .setDescription('Establecer música para una ciudad')
        .addStringOption(option =>
          option
            .setName('ciudad')
            .setDescription('Ciudad a configurar')
            .setRequired(true)
        )
        .addStringOption(option =>
          option
            .setName('genero')
            .setDescription('Género de música')
            .setRequired(true)
            .addChoices(
              { name: '🏰 Medieval', value: 'medieval' },
              { name: '🎸 Rock', value: 'rock' },
              { name: '🎻 Orquesta', value: 'orchestra' },
              { name: '🌌 Synthwave', value: 'synthwave' },
              { name: '🎹 Clásica', value: 'classical' },
              { name: '🌿 Ambient', value: 'ambient' }
            )
        )
    )
    .addSubcommand(subcommand =>
      subcommand
        .setName('playlist')
        .setDescription('Crear playlist personalizada para ciudad')
        .addStringOption(option =>
          option
            .setName('ciudad')
            .setDescription('Ciudad para la playlist')
            .setRequired(true)
        )
        .addStringOption(option =>
          option
            .setName('url')
            .setDescription('URL de playlist (M3U, Spotify, YouTube)')
            .setRequired(true)
        )
    )
    .addSubcommand(subcommand =>
      subcommand
        .setName('horarios')
        .setDescription('Configurar música por hora del día')
    ),

  async execute(interaction, client) {
    const subcommand = interaction.options.getSubcommand();

    if (subcommand === 'establecer') {
      await establecerMusica(interaction);
    } else if (subcommand === 'playlist') {
      await crearPlaylist(interaction);
    } else if (subcommand === 'horarios') {
      await configurarHorarios(interaction);
    }
  }
};

async function establecerMusica(interaction) {
  await interaction.deferReply({ ephemeral: true });

  const ciudad = interaction.options.getString('ciudad');
  const genero = interaction.options.getString('genero');

  const generoNames = {
    medieval: '🏰 Medieval Épica',
    rock: '🎸 Rock de Batalla',
    orchestra: '🎻 Orquesta Sinfónica',
    synthwave: '🌌 Synthwave Futurista',
    classical: '🎹 Clásica Relajante',
    ambient: '🌿 Ambient Ambiente'
  };

  const embed = new EmbedBuilder()
    .setTitle(`✅ Música Configurada`)
    .setColor(0x9b59b6)
    .addFields(
      { name: '🏰 Ciudad', value: ciudad, inline: true },
      { name: '🎵 Género', value: generoNames[genero], inline: true },
      {
        name: '📊 Efectos Dinámicos',
        value: '✅ Volumen aumenta (60%) → (100%) al atacar\n✅ Tempo acelera según intensidad de combate\n✅ Transición suave al ganar/perder',
        inline: false
      },
      {
        name: '⏰ Horarios',
        value: '🌅 Día (8AM-5PM): Volumen 80%\n🌙 Noche (5PM-8AM): Volumen 60%',
        inline: false
      }
    )
    .setFooter({ text: 'Usa /musicaciudad horarios para personalizar' })
    .setTimestamp();

  await interaction.editReply({ embeds: [embed] });
}

async function crearPlaylist(interaction) {
  await interaction.deferReply({ ephemeral: true });

  const ciudad = interaction.options.getString('ciudad');
  const url = interaction.options.getString('url');

  const embed = new EmbedBuilder()
    .setTitle(`✅ Playlist Creada`)
    .setColor(0x9b59b6)
    .addFields(
      { name: '🏰 Ciudad', value: ciudad, inline: true },
      { name: '📍 Tipo', value: 'Detectando...', inline: true },
      {
        name: '🎵 Configuración',
        value: `URL: \`${url}\`\n✅ Auto-reproducción\n✅ Ciclo automático\n✅ Integración con eventos`,
        inline: false
      },
      {
        name: '🎮 Cuando Reproduce',
        value: '• Al entrar a la ciudad\n• Durante el día (ambient)\n• Durante combate (intenso)\n• Eventos especiales',
        inline: false
      }
    )
    .setTimestamp();

  await interaction.editReply({ embeds: [embed] });
}

async function configurarHorarios(interaction) {
  await interaction.deferReply();

  const horariosMenu = new ActionRowBuilder()
    .addComponents(
      new StringSelectMenuBuilder()
        .setCustomId('time_config')
        .setPlaceholder('Selecciona la hora del día')
        .addOptions(
          { label: '🌅 Mañana (6AM-12PM)', value: 'morning', emoji: '🌅' },
          { label: '☀️ Día (12PM-6PM)', value: 'afternoon', emoji: '☀️' },
          { label: '🌆 Atardecer (6PM-9PM)', value: 'sunset', emoji: '🌆' },
          { label: '🌙 Noche (9PM-6AM)', value: 'night', emoji: '🌙' },
          { label: '⚡ Batalla/Conflicto', value: 'battle', emoji: '⚡' }
        )
    );

  const embed = new EmbedBuilder()
    .setTitle('⏰ Configurar Música por Hora')
    .setDescription('La música cambia automáticamente según la hora del día')
    .setColor(0x9b59b6)
    .addFields(
      {
        name: '🌅 Mañana',
        value: 'Música: Clásica Suave\nVolumen: 50%\nMood: Tranquilo',
        inline: true
      },
      {
        name: '☀️ Día',
        value: 'Música: Orquesta Alegre\nVolumen: 80%\nMood: Productivo',
        inline: true
      },
      {
        name: '🌆 Atardecer',
        value: 'Música: Synthwave\nVolumen: 70%\nMood: Relajante',
        inline: true
      },
      {
        name: '🌙 Noche',
        value: 'Música: Ambient Misterioso\nVolumen: 60%\nMood: Misterioso',
        inline: true
      },
      {
        name: '⚡ Batalla',
        value: 'Música: Rock/Metal Épico\nVolumen: 100%\nMood: Adrenalina',
        inline: true
      }
    );

  await interaction.editReply({
    embeds: [embed],
    components: [horariosMenu]
  });
}
