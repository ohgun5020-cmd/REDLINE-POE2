import { readFileSync, writeFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';
import { resolve, dirname } from 'node:path';
const root = resolve(dirname(fileURLToPath(import.meta.url)), '..');
const read = file => readFileSync(resolve(root, file),'utf8');
const files = {STYLE:'style.css', DATA:'data.json', CORE:'core.js', APP:'app.js'};
const page = read('web/index.html').replace(/@@(STYLE|DATA|CORE|APP)@@/g, (_, key) => {
  const value=read('web/'+files[key]).trimEnd();
  if (/<\/script\s*>/i.test(value) || /<\/style\s*>/i.test(value)) throw new Error('Unexpected closing tag in '+key);
  return key==='DATA'?JSON.stringify(JSON.parse(value)).replaceAll('<','\\u003c'):value;
});
if (process.argv.includes('--check')) {
  if (page !== read('REDLINE-PC.html')) throw Error('Regenerate the standalone page with node tools/build.mjs');
} else writeFileSync(resolve(root,'REDLINE-PC.html'),page);
