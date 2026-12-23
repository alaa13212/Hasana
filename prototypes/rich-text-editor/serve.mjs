// Serves only this page's four files, and writes down what the page reports. HOST decides who can reach it: this computer unless said otherwise.
import { createServer } from 'node:http'
import { readFile, appendFile } from 'node:fs/promises'
const hosts = (process.env.HOST ?? '127.0.0.1').split(','), port = Number(process.env.PORT ?? 4403)
const FILES = { '/': ['index.html', 'text/html; charset=utf-8'], '/style.css': ['style.css', 'text/css'], '/dist/app.js': ['dist/app.js', 'text/javascript'] }
const answer = async (req, res) => {
  const path = new URL(req.url, 'http://x').pathname
  if (req.method === 'POST' && path === '/log') { let body = ''; for await (const c of req) if ((body += c).length > 500_000) return req.destroy(); await appendFile(new URL('session-log.jsonl', import.meta.url), body.replace(/\n/g, ' ') + '\n'); return res.writeHead(204).end() }
  const file = FILES[path]; if (!file || req.method !== 'GET') return res.writeHead(404).end()
  res.writeHead(200, { 'content-type': file[1], 'cache-control': 'no-store', 'x-content-type-options': 'nosniff' }).end(await readFile(new URL(file[0], import.meta.url)))
}
for (const host of hosts) createServer(answer).listen(port, host, () => console.log(`http://${host}:${port}/`))
