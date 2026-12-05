'use strict';
// Minimal static server for the Island Royale store pages (privacy policy + landing).
// Google Play requires a publicly reachable privacy policy URL for the listing.
const http = require('node:http');
const fs = require('node:fs');
const path = require('node:path');

const PORT = Number(process.env.PORT || 3000);
const HOST = '0.0.0.0';
const ROOT = path.join(__dirname, 'public');
const CONTACT_EMAIL = process.env.CONTACT_EMAIL || 'support@islandroyale.example';

const TYPES = {
  '.html': 'text/html; charset=utf-8',
  '.css': 'text/css; charset=utf-8',
  '.txt': 'text/plain; charset=utf-8',
  '.png': 'image/png',
  '.svg': 'image/svg+xml',
};

const ROUTES = { '/': 'index.html', '/privacy': 'privacy.html', '/privacy.html': 'privacy.html' };

function render(body) {
  return body.replace(/\{\{CONTACT_EMAIL\}\}/g, CONTACT_EMAIL);
}

const server = http.createServer((req, res) => {
  const url = new URL(req.url, `http://${req.headers.host || 'localhost'}`);
  if (url.pathname === '/health') {
    res.writeHead(200, { 'content-type': 'application/json' });
    res.end(JSON.stringify({ status: 'ok', contact: CONTACT_EMAIL }));
    return;
  }
  const file = ROUTES[url.pathname] || url.pathname.replace(/^\/+/, '');
  const target = path.join(ROOT, path.normalize(file));
  if (!target.startsWith(ROOT)) {
    res.writeHead(403, { 'content-type': 'text/plain' });
    res.end('Forbidden');
    return;
  }
  fs.readFile(target, (err, data) => {
    if (err) {
      fs.readFile(path.join(ROOT, 'index.html'), (e2, fallback) => {
        res.writeHead(404, { 'content-type': 'text/html; charset=utf-8' });
        res.end(e2 ? 'Not found' : render(fallback.toString('utf8')));
      });
      return;
    }
    res.writeHead(200, {
      'content-type': TYPES[path.extname(target)] || 'application/octet-stream',
      'cache-control': 'public, max-age=300',
    });
    res.end(path.extname(target) === '.html' ? render(data.toString('utf8')) : data);
  });
});

server.listen(PORT, HOST, () => {
  console.log(`island-royale site listening on http://${HOST}:${PORT}`);
});
