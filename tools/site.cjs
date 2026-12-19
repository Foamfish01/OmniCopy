// Build the same static directory for local previews, browser tests and GitHub Pages.
const fs = require('node:fs');
const path = require('node:path');
const root = path.resolve(__dirname, '..');
const out = path.join(root, '.temp', 'site');
fs.cpSync(path.join(root, 'docs'), out, { recursive: true });
for (const [name, target] of [
  ['zip.js', 'zip.js'],
  ['icons/128.png', 'art/icon.png'],
]) {
  fs.copyFileSync(path.join(root, 'extension', name), path.join(out, target));
}
fs.copyFileSync(path.join(root, '.temp/fonts/MiSans-Medium.woff2'), path.join(out, 'MiSans-Medium.woff2'));
module.exports = out;
