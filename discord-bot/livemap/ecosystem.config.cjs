module.exports = {
  apps: [
    { name: 'livemap-api', script: 'api-start.js', cwd: __dirname, max_memory_restart: '300M' },
    { name: 'livemap-bot', script: './run-livemap-cpp.sh', cwd: __dirname, interpreter: 'bash', restart_delay: 5000, max_memory_restart: '300M' }
  ]
};
