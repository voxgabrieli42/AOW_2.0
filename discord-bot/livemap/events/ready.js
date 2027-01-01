export default {
  name: 'ready',
  once: true,
  execute(client) {
    console.log(`✅ Bot conectado como: ${client.user.tag}`);
    console.log(`📊 Servidores: ${client.guilds.cache.size}`);

    client.user.setActivity('Art of War Kenshi | /help para comandos', {
      type: 'WATCHING'
    });
  }
};
