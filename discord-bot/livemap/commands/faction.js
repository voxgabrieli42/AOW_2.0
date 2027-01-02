import { SlashCommandBuilder, EmbedBuilder, PermissionFlagsBits, ChannelType, ActionRowBuilder, StringSelectMenuBuilder } from 'discord.js';

export default {
  data: new SlashCommandBuilder()
    .setName('faccion')
    .setDescription('Crear o gestionar tu facción')
    .addSubcommand(subcommand =>
      subcommand
        .setName('crear')
        .setDescription('Crear una nueva facción')
        .addStringOption(option =>
          option
            .setName('nombre')
            .setDescription('Nombre de la facción')
            .setRequired(true)
        )
        .addStringOption(option =>
          option
            .setName('descripcion')
            .setDescription('Descripción de la facción')
            .setRequired(true)
        )
        .addStringOption(option =>
          option
            .setName('color')
            .setDescription('Color hex de la facción (ej: #FF5733)')
            .setRequired(true)
        )
    )
    .addSubcommand(subcommand =>
      subcommand
        .setName('banner')
        .setDescription('Personalizar el banner de tu facción')
    )
    .addSubcommand(subcommand =>
      subcommand
        .setName('armadura')
        .setDescription('Configurar armadura personalizada')
    ),

  async execute(interaction, client) {
    const subcommand = interaction.options.getSubcommand();

    if (subcommand === 'crear') {
      await crearFaccion(interaction, client);
    } else if (subcommand === 'banner') {
      await personalizarBanner(interaction);
    } else if (subcommand === 'armadura') {
      await configurarArmadura(interaction);
    }
  }
};

async function crearFaccion(interaction, client) {
  await interaction.deferReply();

  const nombre = interaction.options.getString('nombre');
  const descripcion = interaction.options.getString('descripcion');
  const color = interaction.options.getString('color');

  try {
    // Validar color hex
    if (!/^#[0-9A-F]{6}$/i.test(color)) {
      return await interaction.editReply('❌ Color inválido. Usa formato hex: #RRGGBB');
    }

    const guild = interaction.guild;
    const user = interaction.user;

    // Crear rol de facción
    const role = await guild.roles.create({
      name: `[Facción] ${nombre}`,
      color: color,
      permissions: []
    });

    // Crear categoría para la facción
    const category = await guild.channels.create({
      name: `${nombre} HQ`,
      type: ChannelType.GuildCategory,
      permissionOverwrites: [
        {
          id: guild.id,
          deny: ['ViewChannel']
        },
        {
          id: role.id,
          allow: ['ViewChannel', 'SendMessages', 'Connect']
        }
      ]
    });

    // Crear canales privados
    const textChannel = await guild.channels.create({
      name: 'general',
      type: ChannelType.GuildText,
      parent: category.id
    });

    const voiceChannel = await guild.channels.create({
      name: 'Voz - War Room',
      type: ChannelType.GuildVoice,
      parent: category.id
    });

    // Asignar rol al creador
    await interaction.member.roles.add(role);

    // Crear embed de confirmación
    const embed = new EmbedBuilder()
      .setTitle(`✅ Facción Creada: ${nombre}`)
      .setColor(color)
      .setDescription(descripcion)
      .addFields(
        { name: '👑 Líder', value: user.tag, inline: true },
        { name: '📊 Miembros', value: '1', inline: true },
        { name: '🗡️ Estado', value: 'Activa', inline: true },
        {
          name: '🎁 Bonificaciones Desbloqueadas',
          value: '✅ Crafting de Bandera\n✅ Armadura Personalizada\n✅ Canales Privados',
          inline: false
        },
        {
          name: '📚 Recursos Disponibles',
          value: `${textChannel}\n${voiceChannel}\nRol: ${role}`,
          inline: false
        }
      )
      .setFooter({ text: 'Usa /faccion banner para personalizar tu bandera' })
      .setTimestamp();

    await interaction.editReply({ embeds: [embed] });
  } catch (error) {
    console.error('Error creando facción:', error);
    await interaction.editReply('❌ Error al crear la facción');
  }
}

async function personalizarBanner(interaction) {
  await interaction.deferReply();

  const bannerOptions = new ActionRowBuilder()
    .addComponents(
      new StringSelectMenuBuilder()
        .setCustomId('banner_style')
        .setPlaceholder('Selecciona el estilo de banner')
        .addOptions(
          { label: '🏴 Clásico', value: 'classic', description: 'Bandera tradicional' },
          { label: '⚔️ Guerrero', value: 'warrior', description: 'Tema guerrero' },
          { label: '👑 Real', value: 'royal', description: 'Estilo real' },
          { label: '🔥 Fuego', value: 'fire', description: 'Tema fuego' },
          { label: '❄️ Hielo', value: 'ice', description: 'Tema hielo' }
        )
    );

  const embed = new EmbedBuilder()
    .setTitle('🎨 Personalizar Banner')
    .setDescription('Selecciona el estilo de tu bandera de facción\n\n**Beneficios:**\n✅ Se puede usar como arma de una mano\n✅ Boostea moral del equipo (+15%)\n✅ Visible en batalla')
    .setColor(0x9b59b6);

  await interaction.editReply({
    embeds: [embed],
    components: [bannerOptions]
  });
}

async function configurarArmadura(interaction) {
  await interaction.deferReply();

  const armorOptions = new ActionRowBuilder()
    .addComponents(
      new StringSelectMenuBuilder()
        .setCustomId('armor_style')
        .setPlaceholder('Selecciona el tipo de armadura')
        .addOptions(
          { label: '🛡️ Ligera', value: 'light', description: 'Movilidad +20%' },
          { label: '⚙️ Media', value: 'medium', description: 'Balance equilibrado' },
          { label: '🏰 Pesada', value: 'heavy', description: 'Defensa +30%' },
          { label: '🧙 Mágica', value: 'magical', description: 'Resistencia a magia' },
          { label: '🤖 Mecánica', value: 'mechanical', description: 'Mod tech' }
        )
    );

  const embed = new EmbedBuilder()
    .setTitle('🛡️ Configurar Armadura Personalizada')
    .setDescription('Elige el estilo de armadura para tu facción\n\n**Características:**\n✅ Modelos 3D personalizados\n✅ Texturas únicas\n✅ Se desbloquea en Work Bench\n✅ Bonificaciones de combate')
    .setColor(0xe74c3c);

  await interaction.editReply({
    embeds: [embed],
    components: [armorOptions]
  });
}
