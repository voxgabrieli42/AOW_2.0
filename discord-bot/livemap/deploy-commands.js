import { REST, Routes } from 'discord.js';
import { config } from 'dotenv';
import fs from 'fs';
import path from 'path';
import { fileURLToPath } from 'url';

config();

const __filename = fileURLToPath(import.meta.url);
const __dirname = path.dirname(__filename);

const token = process.env.DISCORD_TOKEN;
const clientId = process.env.DISCORD_CLIENT_ID;
const guildId = process.env.GUILD_ID;

const commands = [];
const commandsPath = path.join(__dirname, 'commands');
const commandFiles = fs.readdirSync(commandsPath).filter(file => file.endsWith('.js'));

console.log('📋 Cargando comandos...');

(async () => {
  for (const file of commandFiles) {
    const filePath = path.join(commandsPath, file);
    const { default: command } = await import(`file://${filePath}`);
    if ('data' in command && 'execute' in command) {
      commands.push(command.data.toJSON());
      console.log(`✅ ${command.data.name}`);
    } else {
      console.log(`⚠️ ${file} no tiene data o execute`);
    }
  }

  const rest = new REST({ version: '10' }).setToken(token);

  try {
    console.log('\n🔄 Registrando comandos en servidor...');

    const data = await rest.put(
      Routes.applicationGuildCommands(clientId, guildId),
      { body: commands },
    );

    console.log(`\n✅ ${data.length} comandos registrados exitosamente!`);
    console.log('\nComandos registrados:');
    data.forEach(cmd => console.log(`  ✓ /${cmd.name}`));

  } catch (error) {
    console.error('❌ Error registrando comandos:', error);
  }
})();
