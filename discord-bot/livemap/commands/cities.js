import { SlashCommandBuilder, EmbedBuilder, ActionRowBuilder, StringSelectMenuBuilder } from 'discord.js';

export default {
  data: new SlashCommandBuilder()
    .setName('ciudades')
    .setDescription('Ver y gestionar ciudades de tu facción')
    .addSubcommand(subcommand =>
      subcommand
        .setName('listar')
        .setDescription('Listar todas las ciudades de tu facción')
    )
    .addSubcommand(subcommand =>
      subcommand
        .setName('crear')
        .setDescription('Crear una nueva ciudad para tu facción')
        .addStringOption(option =>
          option
            .setName('nombre')
            .setDescription('Nombre de la ciudad')
            .setRequired(true)
        )
        .addStringOption(option =>
          option
            .setName('ubicacion')
            .setDescription('Ubicación en el mapa')
            .setRequired(true)
        )
    )
    .addSubcommand(subcommand =>
      subcommand
        .setName('musica')
        .setDescription('Configurar música de ciudad')
    ),

  async execute(interaction, client) {
    const subcommand = interaction.options.getSubcommand();

    if (subcommand === 'listar') {
      await listarCiudades(interaction);
    } else if (subcommand === 'crear') {
      await crearCiudad(interaction);
    } else if (subcommand === 'musica') {
      await configurarMusicaCiudad(interaction);
    }
  }
};

async function listarCiudades(interaction) {
  await interaction.deferReply();

  // Simulación de ciudades de facción
  const ciudades = [
    {
      nombre: 'Capital Rebelde',
      ubicacion: 'Región Central',
      poblacion: 450,
      nivel: 5,
      construcciones: ['Muralla', 'Ayuntamiento', 'Barraca', 'Hospital'],
      musica: '🎵 Medieval Épica'
    },
    {
      nombre: 'Fortaleza del Norte',
      ubicacion: 'Las Montañas del Norte',
      poblacion: 280,
      nivel: 3,
      construcciones: ['Muralla', 'Barraca', 'Almacén'],
      musica: '🎵 Rock de Batalla'
    },
    {
      nombre: 'Puerto del Este',
      ubicacion: 'Costa Este',
      poblacion: 320,
      nivel: 4,
      construcciones: ['Muralla', 'Muelle', 'Mercado', 'Taberna'],
      musica: '🎵 Aventura Marinera'
    }
  ];

  const embeds = ciudades.map((ciudad, index) =>
    new EmbedBuilder()
      .setTitle(`🏰 ${ciudad.nombre}`)
      .setColor(0x8b4513)
      .addFields(
        { name: '📍 Ubicación', value: ciudad.ubicacion, inline: true },
        { name: '👥 Población', value: `${ciudad.poblacion} habitantes`, inline: true },
        { name: '📊 Nivel', value: `Nivel ${ciudad.nivel}`, inline: true },
        {
          name: '🏗️ Construcciones',
          value: ciudad.construcciones.join(', '),
          inline: false
        },
        {
          name: '🎵 Música',
          value: ciudad.musica,
          inline: false
        }
      )
      .setFooter({ text: `Ciudad ${index + 1}/${ciudades.length}` })
  );

  const embed = new EmbedBuilder()
    .setTitle('🏰 Ciudades de tu Facción')
    .setColor(0x8b4513)
    .setDescription(`Tu facción tiene **${ciudades.length} ciudades** activas`)
    .addFields(
      {
        name: '📊 Resumen',
        value: `Total Población: ${ciudades.reduce((a, c) => a + c.poblacion, 0)}\nCiudades Nivel 5+: 1\nCiudades Nivel 3-4: 2`,
        inline: false
      },
      {
        name: '🎯 Próximas Mejoras',
        value: '• Capital: Upgrade a Nivel 6\n• Puerto: Agregar Faro',
        inline: false
      }
    );

  await interaction.editReply({ embeds: [embed] });
}

async function crearCiudad(interaction) {
  await interaction.deferReply({ ephemeral: true });

  const nombre = interaction.options.getString('nombre');
  const ubicacion = interaction.options.getString('ubicacion');

  const embed = new EmbedBuilder()
    .setTitle(`✅ Ciudad Creada: ${nombre}`)
    .setColor(0x2ecc71)
    .addFields(
      { name: '🏰 Nombre', value: nombre, inline: true },
      { name: '📍 Ubicación', value: ubicacion, inline: true },
      {
        name: '🎁 Bonificaciones Iniciales',
        value: '✅ Muralla Básica\n✅ Almacén de Recursos\n✅ Espacio para 20 habitantes',
        inline: false
      },
      {
        name: '📋 Próximos Pasos',
        value: '1. Reclutar ciudadanos\n2. Construir viviendas\n3. Configurar música de ciudad',
        inline: false
      }
    )
    .setFooter({ text: 'Usa /ciudades musica para personalizar' })
    .setTimestamp();

  await interaction.editReply({ embeds: [embed] });
}

async function configurarMusicaCiudad(interaction) {
  await interaction.deferReply();

  const ciudadMenu = new ActionRowBuilder()
    .addComponents(
      new StringSelectMenuBuilder()
        .setCustomId('city_music_select')
        .setPlaceholder('Selecciona una ciudad')
        .addOptions(
          { label: 'Capital Rebelde', value: 'capital', emoji: '👑' },
          { label: 'Fortaleza del Norte', value: 'fortress', emoji: '❄️' },
          { label: 'Puerto del Este', value: 'port', emoji: '⛵' }
        )
    );

  const embed = new EmbedBuilder()
    .setTitle('🎵 Configurar Música de Ciudad')
    .setDescription('Selecciona una ciudad para personalizar su música')
    .setColor(0x9b59b6)
    .addFields(
      {
        name: '🎼 Géneros Disponibles',
        value: '• Medieval\n• Rock\n• Orquesta\n• Synthwave\n• Clásica\n• Ambient',
        inline: false
      },
      {
        name: '💡 Efectos',
        value: '✅ La música cambia según la hora del día\n✅ Volumen aumenta durante conflictos\n✅ Transiciones suaves entre géneros',
        inline: false
      }
    );

  await interaction.editReply({
    embeds: [embed],
    components: [ciudadMenu]
  });
}
