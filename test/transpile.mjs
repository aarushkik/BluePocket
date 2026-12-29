// Turns the plain-math part of BluePocket.fs into JavaScript, so tests run the shipped source.
// strict = true keeps FeatureScript's rule that arrays and maps are copied, never shared, and
// checks every array index; it is slow, and used to prove the fast version gives the same answers.
import fs from 'node:fs';

export const START = '// ==== BLUEPOCKET CORE';
export const END = '// ==== END OF BLUEPOCKET CORE ====';

export function coreSource(file) {
  const text = fs.readFileSync(file, 'utf8');
  const a = text.indexOf(START), b = text.indexOf(END);
  if (a < 0 || b < 0) throw new Error('core markers missing in ' + file);
  return text.slice(a, b);
}

const PRELUDE = `
const sqrt = Math.sqrt, abs = Math.abs, floor = Math.floor, ceil = Math.ceil, min = Math.min, max = Math.max;
const round = x => Math.floor(x + 0.5);
const size = a => a.length;
const subArray = (a, i, j) => a.slice(i, j);
const bpCos = Math.cos, bpSin = Math.sin, bpAtan2 = Math.atan2;
const COPY = v => Array.isArray(v) ? v.map(COPY) : (v !== null && typeof v === 'object') ? Object.fromEntries(Object.entries(v).map(([k, x]) => [k, COPY(x)])) : v;
`;

export function transpile(src, strict = false) {
  let js = src.replace(/\/\/[^\n]*/g, '');
  if (/\b(box|new|switch|export|import|predicate|operator|precondition|typecheck)\b/.test(js)) throw new Error('core uses a word FeatureScript reserves');
  if (/\^|\bmeter\b|\bradian\b|~/.test(js)) throw new Error('core uses something the transpiler does not support');
  js = js.replace(/^function (\w+)\(([^)]*)\) returns \w+/gm, (_, n, p) => `function ${n}(${p.replace(/ is \w+/g, '')})`);
  js = js.replace(/for \(var (\w+) in /g, strict ? 'for (let $1 of ' : 'for (let $1 of ');
  js = js.replace(/\bvar\b/g, 'let').replace(/([^=!<>])==([^=])/g, '$1===$2').replace(/!=/g, '!==');
  if (strict) {
    // Every write copies.
    js = js.replace(/^(\s*(?:let |const )?[\w.\[\]% +]+? (?:=) )(.*?);$/gm, (m, l, r) => /\n/.test(r) ? m : `${l}COPY(${r});`);
    js = `const append = (a, x) => [...COPY(a), COPY(x)];\n` + js;
  } else {
    js = js.replace(/([\w.\[\]]+) = append\(\1, /g, (_, v) => `PUSH(${v}, `);
    js = `const PUSH = (a, x) => { a.push(x); return a; };\nconst append = (a, x) => [...a, x];\n` + js;
    // A variable that starts as another array or map and is then changed needs its own copy.
    js = js.replace(/^function \w+[\s\S]*?^\}/gm, fn => fn.replace(/(\blet (\w+) = |^\s*(\w+) = )([\w.]+(?:\[[^\]]*\])?|\w+ \? [\w.]+ : [\w.]+);/gm, (m, head, v1, v2, rhs) => {
      const v = v1 || v2;
      if (/^[\d.]+$|^(true|false|undefined)$/.test(rhs)) return m;
      const changed = new RegExp(`PUSH\\(${v}\\b|\\b${v}[.\\[][^=;\\n]* = `).test(fn);
      return changed ? `${head}COPY(${rhs});` : m;
    }));
  }
  const names = [...js.matchAll(/^function (\w+)/gm)].map(m => m[1]);
  return `"use strict";\n${PRELUDE}\n${js}\nreturn { ${names.join(', ')}, BP_TAU, BP_MOD };`;
}

export function loadCore(file, strict = false) {
  return new Function(transpile(coreSource(file), strict))();
}
