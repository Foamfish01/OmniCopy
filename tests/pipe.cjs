// An invalid packet exercises the executable's stdio handles without touching the clipboard.
const { spawn } = require('node:child_process');
const assert = require('node:assert/strict');
const proc = spawn(
  require('node:path').resolve('dist/OmniCopy.exe'),
  ['chrome-extension://hhjeheiehpnodliafmmfbofncibgbmgc/', '--parent-window=0'],
  { windowsHide: true }
);
const buf = Buffer.from(JSON.stringify({ id: 77, images: [], rows: [], shot: 'invalid' }));
const length = Buffer.alloc(4);
length.writeUInt32LE(buf.length);
const chunks = [];
proc.stdout.on('data', (chunk) => chunks.push(chunk));
proc.stderr.pipe(process.stderr);
const timer = setTimeout(() => {
  proc.kill();
  throw Error('No native response');
}, 10000);
proc.on('close', (code) => {
  clearTimeout(timer);
  const result = Buffer.concat(chunks);
  assert.equal(code, 0);
  assert.equal(result.readUInt32LE(), result.length - 4);
  const reply = JSON.parse(result.subarray(4));
  assert.equal(reply.id, 77);
  assert.equal(reply.ok, false);
  console.log('Native process framing and rejection OK');
});
proc.stdin.end(Buffer.concat([length, buf]));
