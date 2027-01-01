import express from 'express';
import cors from 'cors';
import LiveMapAPI from './livemap.js';

const app = express();
const liveMapAPI = new LiveMapAPI();

// Middleware
// Read-only API: browsers on other origins may GET, never write.
app.use(cors({ methods: ['GET', 'HEAD'] }));
app.use(express.json());

// API Endpoints

/**
 * GET /api/livemap/status
 * Obtener estado completo del mapa
 */
app.get('/api/livemap/status', async (req, res) => {
  try {
    const data = await liveMapAPI.getAPIData();
    res.json({
      success: true,
      data: data
    });
  } catch (error) {
    res.status(500).json({
      success: false,
      error: error.message
    });
  }
});

/**
 * GET /api/livemap/factions
 */
app.get('/api/livemap/factions', async (req, res) => {
  res.json(await liveMapAPI.getFactionsStatus());
});

/**
 * GET /api/livemap/events
 * Obtener eventos recientes
 */
app.get('/api/livemap/events', async (req, res) => {
  try {
    const limit = Math.min(Math.max(parseInt(req.query.limit, 10) || 20, 1), 100);
    const events = await liveMapAPI.getRecentEvents(limit);
    res.json({
      success: true,
      data: events
    });
  } catch (error) {
    res.status(500).json({
      success: false,
      error: error.message
    });
  }
});

/**
 * GET /api/livemap/map
 * Obtener datos del mapa
 */
app.get('/api/livemap/map', async (req, res) => {
  try {
    const map = await liveMapAPI.getMapData();
    res.json({
      success: true,
      data: map
    });
  } catch (error) {
    res.status(500).json({
      success: false,
      error: error.message
    });
  }
});

/**
 * GET /api/livemap/report
 * Obtener reporte textual
 */
app.get('/api/livemap/report', async (req, res) => {
  try {
    const report = await liveMapAPI.generateMapReport();
    res.json({
      success: true,
      data: {
        report: report,
        timestamp: new Date()
      }
    });
  } catch (error) {
    res.status(500).json({
      success: false,
      error: error.message
    });
  }
});

/**
 * POST /api/livemap/cache/clear
 * Limpiar caché
 */
app.post('/api/livemap/cache/clear', (req, res) => {
  // Needs LIVEMAP_ADMIN_TOKEN (sent as `x-admin-token`); disabled while it is unset.
  const token = process.env.LIVEMAP_ADMIN_TOKEN;
  if (!token || req.get('x-admin-token') !== token) {
    return res.status(403).json({ success: false, error: 'forbidden' });
  }
  liveMapAPI.clearCache();
  res.json({
    success: true,
    message: 'Cache cleared'
  });
});

/**
 * GET /api/map/visual
 * Obtener mapa visual SVG
 */
app.get('/api/map/visual', async (req, res) => {
  try {
    const KenshiVisualMap = (await import('./visual-map.js')).default;
    const visualMap = new KenshiVisualMap();

    const factionData = await liveMapAPI.getFactionsStatus();
    const svgMap = visualMap.generateSVGMap(factionData);

    res.setHeader('Content-Type', 'image/svg+xml');
    res.setHeader('Cache-Control', 'max-age=300'); // Cache 5 minutes
    res.send(svgMap);
  } catch (error) {
    res.status(500).json({
      success: false,
      error: error.message
    });
  }
});

/**
 * GET /api/map/ascii
 * Obtener mapa ASCII
 */
app.get('/api/map/ascii', async (req, res) => {
  try {
    const KenshiVisualMap = (await import('./visual-map.js')).default;
    const visualMap = new KenshiVisualMap();
    const asciiMap = visualMap.generateASCIIMap();

    res.setHeader('Content-Type', 'text/plain');
    res.send(asciiMap);
  } catch (error) {
    res.status(500).json({
      success: false,
      error: error.message
    });
  }
});

/**
 * GET /api/map/png
 */
let visualMap;
app.get('/api/map/png', async (req, res) => {
  try {
    visualMap ??= new (await import('./visual-map.js')).default();
    res.type('png').send(await visualMap.renderPng(await liveMapAPI.getFactionsStatus()));
  } catch (err) {
    console.error('map render failed:', err.message);
    res.status(500).json({ error: 'render failed' });
  }
});

export default app;
