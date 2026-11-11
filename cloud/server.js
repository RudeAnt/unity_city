// ПЗ 13–16: облачный сервер цифрового двойника.
// Без зависимостей — только стандартные модули Node.js (версия 18+).
//
//   POST /api/telemetry  — Unity присылает JSON с состоянием площадки
//   GET  /api/state      — последнее состояние (читает веб-дашборд — цифровой двойник)
//   GET  /api/history    — последние точки траекторий (для следов на карте)
//   GET  /api/health     — проверка, что сервер жив
//   GET  /               — веб-страница дашборда (public/index.html)
//
// Запуск:  node server.js        (порт 3000 или переменная окружения PORT)
// Защита:  если задана переменная API_KEY, POST принимается только с заголовком X-Api-Key.

const http = require('http');
const fs = require('fs');
const path = require('path');

const PORT = Number(process.env.PORT) || 3000;
const API_KEY = process.env.API_KEY || '';
const PUBLIC_DIR = path.join(__dirname, 'public');
const MAX_BODY_BYTES = 256 * 1024;
const HISTORY_LIMIT = 600;

let lastState = null;   // последний принятый пакет
const history = [];     // укороченные записи: время + координаты машин
let packetsReceived = 0;

const MIME = {
  '.html': 'text/html; charset=utf-8',
  '.js': 'text/javascript; charset=utf-8',
  '.css': 'text/css; charset=utf-8',
  '.json': 'application/json; charset=utf-8',
  '.svg': 'image/svg+xml',
  '.ico': 'image/x-icon',
};

function sendJson(res, status, data) {
  const body = JSON.stringify(data);
  res.writeHead(status, {
    'Content-Type': 'application/json; charset=utf-8',
    'Cache-Control': 'no-store',
    'Access-Control-Allow-Origin': '*',
    'Access-Control-Allow-Headers': 'Content-Type, X-Api-Key',
    'Access-Control-Allow-Methods': 'GET, POST, OPTIONS',
  });
  res.end(body);
}

function readBody(req) {
  return new Promise((resolve, reject) => {
    let size = 0;
    const chunks = [];
    req.on('data', (chunk) => {
      size += chunk.length;
      if (size > MAX_BODY_BYTES) {
        reject(new Error('too large'));
        req.destroy();
        return;
      }
      chunks.push(chunk);
    });
    req.on('end', () => resolve(Buffer.concat(chunks).toString('utf8')));
    req.on('error', reject);
  });
}

// Проверяем и «причёсываем» пакет: сервер хранит только ожидаемые поля.
function normalizePacket(raw) {
  if (!raw || typeof raw !== 'object' || !Array.isArray(raw.machines)) return null;
  const num = (v) => (Number.isFinite(Number(v)) ? Number(v) : 0);
  const str = (v, max) => String(v == null ? '' : v).slice(0, max);
  return {
    siteId: str(raw.siteId, 64),
    sequence: num(raw.sequence),
    timestampMs: num(raw.timestampMs),
    uptime: num(raw.uptime),
    looseTotal: num(raw.looseTotal),
    machines: raw.machines.slice(0, 32).map((m) => ({
      id: str(m && m.id, 64),
      type: str(m && m.type, 32),
      name: str(m && m.name, 64),
      x: num(m && m.x),
      y: num(m && m.y),
      z: num(m && m.z),
      heading: num(m && m.heading),
      speed: num(m && m.speed),
      tool: num(m && m.tool),
      toolLabel: str(m && m.toolLabel, 32),
      load: num(m && m.load),
      active: Boolean(m && m.active),
    })),
  };
}

async function handleTelemetry(req, res) {
  if (API_KEY && req.headers['x-api-key'] !== API_KEY) {
    sendJson(res, 401, { ok: false, error: 'wrong api key' });
    return;
  }
  let packet;
  try {
    packet = normalizePacket(JSON.parse(await readBody(req)));
  } catch (error) {
    sendJson(res, 400, { ok: false, error: 'bad json' });
    return;
  }
  if (!packet) {
    sendJson(res, 400, { ok: false, error: 'machines array expected' });
    return;
  }

  packet.receivedAt = Date.now();
  lastState = packet;
  packetsReceived += 1;

  history.push({
    t: packet.receivedAt,
    machines: packet.machines.map((m) => ({ id: m.id, x: m.x, z: m.z, speed: m.speed, load: m.load })),
  });
  if (history.length > HISTORY_LIMIT) history.splice(0, history.length - HISTORY_LIMIT);

  sendJson(res, 200, { ok: true, sequence: packet.sequence });
}

function serveStatic(req, res, pathname) {
  const relative = pathname === '/' ? 'index.html' : pathname.replace(/^\/+/, '');
  const filePath = path.normalize(path.join(PUBLIC_DIR, relative));
  if (!filePath.startsWith(PUBLIC_DIR + path.sep) && filePath !== PUBLIC_DIR) {
    res.writeHead(403);
    res.end('Forbidden');
    return;
  }
  fs.readFile(filePath, (error, data) => {
    if (error) {
      res.writeHead(404, { 'Content-Type': 'text/plain; charset=utf-8' });
      res.end('Not found');
      return;
    }
    res.writeHead(200, { 'Content-Type': MIME[path.extname(filePath)] || 'application/octet-stream' });
    res.end(data);
  });
}

const server = http.createServer((req, res) => {
  const url = new URL(req.url, 'http://localhost');
  const pathname = url.pathname;

  if (req.method === 'OPTIONS') {
    sendJson(res, 204, {});
    return;
  }
  if (req.method === 'POST' && pathname === '/api/telemetry') {
    handleTelemetry(req, res).catch(() => sendJson(res, 500, { ok: false }));
    return;
  }
  if (req.method === 'GET' && pathname === '/api/state') {
    // serverTime нужен дашборду, чтобы посчитать «возраст» данных без оглядки на часы браузера.
    sendJson(res, 200, lastState ? { ...lastState, serverTime: Date.now() } : { serverTime: Date.now() });
    return;
  }
  if (req.method === 'GET' && pathname === '/api/history') {
    const limit = Math.min(HISTORY_LIMIT, Math.max(1, Number(url.searchParams.get('limit')) || 200));
    sendJson(res, 200, history.slice(-limit));
    return;
  }
  if (req.method === 'GET' && pathname === '/api/health') {
    sendJson(res, 200, { ok: true, packetsReceived, hasState: Boolean(lastState) });
    return;
  }
  if (req.method === 'GET') {
    serveStatic(req, res, pathname);
    return;
  }
  res.writeHead(405);
  res.end();
});

server.listen(PORT, () => {
  console.log('Digital twin server: http://localhost:' + PORT);
  if (API_KEY) console.log('POST /api/telemetry требует заголовок X-Api-Key');
});
