import { SlashCommandBuilder, EmbedBuilder, ActionRowBuilder, ButtonBuilder, ButtonStyle, PermissionFlagsBits } from 'discord.js';
import ScribeBot from '../scribe.js';

const scribeBot = new ScribeBot();

export default {
  data: new SlashCommandBuilder()
    .setName('scribe')
    .setDescription('The Scribe Bot - Personal Historian & Bard')
    .addSubcommand(subcommand =>
      subcommand
        .setName('victory')
        .setDescription('Announce a triumphant victory!')
        .addStringOption(option =>
          option
            .setName('hero')
            .setDescription('Name of the hero')
            .setRequired(true)
        )
        .addStringOption(option =>
          option
            .setName('enemy')
            .setDescription('Enemy defeated')
            .setRequired(false)
        )
        .addIntegerOption(option =>
          option
            .setName('kills')
            .setDescription('Number of foes slain')
            .setRequired(false)
        )
    )
    .addSubcommand(subcommand =>
      subcommand
        .setName('escape')
        .setDescription('Recount a daring escape!')
        .addStringOption(option =>
          option
            .setName('hero')
            .setDescription('Name of the hero')
            .setRequired(true)
        )
        .addStringOption(option =>
          option
            .setName('threat')
            .setDescription('What they escaped from')
            .setRequired(false)
        )
    )
    .addSubcommand(subcommand =>
      subcommand
        .setName('conquest')
        .setDescription('Celebrate a territorial conquest!')
        .addStringOption(option =>
          option
            .setName('hero')
            .setDescription('Name of the conqueror')
            .setRequired(true)
        )
        .addStringOption(option =>
          option
            .setName('territory')
            .setDescription('Territory conquered')
            .setRequired(true)
        )
    )
    .addSubcommand(subcommand =>
      subcommand
        .setName('knight')
        .setDescription('Announce a knighting/nobility!')
        .addStringOption(option =>
          option
            .setName('hero')
            .setDescription('Name of the new noble')
            .setRequired(true)
        )
    )
    .addSubcommand(subcommand =>
      subcommand
        .setName('progress')
        .setDescription('Check progress toward knighthood')
        .addStringOption(option =>
          option
            .setName('hero')
            .setDescription('Hero to check')
            .setRequired(true)
        )
        .addIntegerOption(option =>
          option
            .setName('combat')
            .setDescription('Combat skill')
            .setMinValue(0)
            .setMaxValue(100)
            .setRequired(false)
        )
        .addIntegerOption(option =>
          option
            .setName('victories')
            .setDescription('Number of victories')
            .setMinValue(0)
            .setRequired(false)
        )
        .addIntegerOption(option =>
          option
            .setName('territories')
            .setDescription('Territories controlled')
            .setMinValue(0)
            .setRequired(false)
        )
        .addIntegerOption(option =>
          option
            .setName('army')
            .setDescription('Army size')
            .setMinValue(0)
            .setRequired(false)
        )
    )
    .addSubcommand(subcommand =>
      subcommand
        .setName('song')
        .setDescription('Sing an epic ballad!')
        .addStringOption(option =>
          option
            .setName('hero')
            .setDescription('Hero to sing about')
            .setRequired(true)
        )
    ),

  async execute(interaction, client) {
    // Check if user has eligible role or is admin
    const hasRole = interaction.member.permissions.has(PermissionFlagsBits.Administrator) ||
                    interaction.member.roles.cache.some(r => r.name.toLowerCase().includes('noble') ||
                                                              r.name.toLowerCase().includes('scribe'));

    if (!hasRole && interaction.options.getSubcommand() !== 'progress') {
      return interaction.reply({
        content: '🚫 Thou art not of sufficient standing to access the Scribe! Only the noble and worthy may command the historian.',
        ephemeral: true
      });
    }

    await interaction.deferReply();

    const subcommand = interaction.options.getSubcommand();
    const hero = interaction.options.getString('hero');

    let embed;
    let richPresence = null;

    switch (subcommand) {
      case 'victory': {
        const enemy = interaction.options.getString('enemy');
        const kills = interaction.options.getInteger('kills');

        const narrative = scribeBot.generateVictoryNarrative(hero, enemy, kills);

        embed = new EmbedBuilder()
          .setTitle('VICTORY! VICTORY!')
          .setDescription(narrative)
          .setColor(0xffd700);

        richPresence = scribeBot.getRichPresenceData(hero, 'Triumphant Victory!');
        break;
      }

      case 'escape': {
        const threat = interaction.options.getString('threat');
        const narrative = scribeBot.generateEscapeNarrative(hero, threat);

        embed = new EmbedBuilder()
          .setTitle('A DARING ESCAPE!')
          .setDescription(narrative)
          .setColor(0x00ff00);

        richPresence = scribeBot.getRichPresenceData(hero, 'Daring Escape!');
        break;
      }

      case 'conquest': {
        const territory = interaction.options.getString('territory');
        const narrative = scribeBot.generateConquestNarrative(hero, territory);

        embed = new EmbedBuilder()
          .setTitle('NEW LANDS CLAIMED!')
          .setDescription(narrative)
          .setColor(0xff6600);

        richPresence = scribeBot.getRichPresenceData(hero, `Conquered ${territory}`);
        break;
      }

      case 'knight': {
        const narrative = scribeBot.generateNobilityNarrative(hero);

        embed = new EmbedBuilder()
          .setTitle('KNIGHTED! NOBILITY BESTOWED!')
          .setDescription(narrative)
          .setColor(0x9900ff)
          .addFields(
            { name: 'New Title', value: scribeBot.generateEpithet(hero) }
          );

        richPresence = scribeBot.getRichPresenceData(hero, 'Elevated to Nobility!');
        break;
      }

      case 'progress': {
        const stats = {
          combatSkill: interaction.options.getInteger('combat') || 0,
          victories: interaction.options.getInteger('victories') || 0,
          territoriesControlled: interaction.options.getInteger('territories') || 0,
          armySize: interaction.options.getInteger('army') || 0
        };

        const report = scribeBot.generateProgressReport(hero, stats);

        embed = new EmbedBuilder()
          .setTitle('Path to Nobility')
          .setDescription(report)
          .setColor(0x0099ff);

        const isEligible = scribeBot.isEligibleForScribe(stats);
        if (isEligible) {
          embed.setColor(0xffd700);
        }
        break;
      }

      case 'song': {
        const song = scribeBot.generateEpicSong(hero);

        embed = new EmbedBuilder()
          .setTitle('THE SCRIBES BALLAD')
          .setDescription(song)
          .setColor(0x9900ff);

        richPresence = scribeBot.getRichPresenceData(hero, 'Immortalized in Song!');
        break;
      }
    }

    const buttons = new ActionRowBuilder()
      .addComponents(
        new ButtonBuilder()
          .setCustomId(`scribe_${hero}`)
          .setLabel('Recruit Scribe')
          .setStyle(ButtonStyle.Primary),
        new ButtonBuilder()
          .setCustomId(`scribe_song_${hero}`)
          .setLabel('Hear the Song')
          .setStyle(ButtonStyle.Secondary)
      );

    await interaction.editReply({
      embeds: [embed],
      components: [buttons]
    });
  }
};

export function getScribeBot() {
  return scribeBot;
}
