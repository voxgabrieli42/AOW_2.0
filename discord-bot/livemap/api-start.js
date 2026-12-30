import 'dotenv/config'; // first import: routes.js / livemap.js read their env vars when loaded
import app from './api-server.js';

const port = Number(process.env.PORT) || 4010;
const server = app.listen(port, '127.0.0.1', err => { if (!err) console.log(`API en http://127.0.0.1:${port}`); });
server.on('error', err => { console.error('API no pudo iniciar:', err.message); process.exit(1); });
