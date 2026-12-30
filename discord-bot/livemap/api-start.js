import app from './api-server.js';

const port = Number(process.env.PORT) || 4010;
app.listen(port, '127.0.0.1', () => console.log(`API en http://127.0.0.1:${port}`));
