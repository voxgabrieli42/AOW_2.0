import { SlashCommandBuilder, EmbedBuilder, AttachmentBuilder } from 'discord.js';
import KenshiVisualMap from '../visual-map.js';
import LiveMapAPI from '../livemap.js';

const visualMap = new KenshiVisualMap();
const liveMapAPI = new LiveMapAPI();

export default {
  data: new SlashCommandBuilder()
    .setName('mapvisual')
    .setDescription('Display visual Kenshi Political Map'),

  async execute(interaction, client) {
    await interaction.deferReply();

    try {
      // Get current faction data
      const factionData = await liveMapAPI.getFactionsStatus();

      const res = await fetch(`${process.env.LIVEMAP_API_URL || 'http://127.0.0.1:4010'}/api/map/png`);
      if (!res.ok) throw new Error(`map render: ${res.status}`);
      const png = Buffer.from(await res.arrayBuffer());

      // Create embed with map
      const embed = new EmbedBuilder()
        .setTitle('Kenshi Political Map')
        .setDescription('Real-time territorial control and political status')
        .setColor(0x00aa00)
        .setImage('attachment://kenshi-map.png')
        .setFooter({ text: `Last updated: ${new Date().toLocaleString()}` });

      // Create attachment
      const attachment = new AttachmentBuilder(png, {
        name: 'kenshi-map.png'
      });

      // Send message with map
      await interaction.editReply({
        embeds: [embed],
        files: [attachment]
      });

    } catch (error) {
      console.error('Error generating map:', error);

      // Fallback to ASCII map
      const asciiMap = visualMap.generateASCIIMap();
      await interaction.editReply({
        content: `\`\`\`\n${asciiMap}\n\`\`\``
      });
    }
  }
};

export function getVisualMap() {
  return visualMap;
}
