// Stiffness (MPa), sideways squeeze, the stress where it bends for good or cracks (MPa), weight (g per cubic cm). Typical values.
export const MATERIALS = {
  'Aluminum 6061-T6': [68900, 0.33, 276, 2.70], 'Aluminum 5052-H32': [70300, 0.33, 193, 2.68], 'Aluminum 7075-T6': [71700, 0.33, 503, 2.81], 'Aluminum 6063-T5': [68900, 0.33, 145, 2.70], 'Aluminum 2024-T3': [73100, 0.33, 345, 2.78],
  'Steel, mild': [200000, 0.29, 250, 7.85], 'Steel 4130': [205000, 0.29, 435, 7.85], 'Stainless steel 304': [193000, 0.29, 215, 8.00], 'Titanium 6Al-4V': [113800, 0.34, 880, 4.43],
  'Polycarbonate': [2350, 0.37, 62, 1.20], 'Delrin (acetal)': [3100, 0.35, 65, 1.41], 'Acrylic': [3000, 0.37, 65, 1.19], 'HDPE': [1000, 0.42, 26, 0.95], 'Nylon': [2000, 0.39, 50, 1.14],
  'PLA, printed flat': [3000, 0.35, 45, 1.24], 'PETG, printed flat': [2000, 0.38, 42, 1.27], 'ABS, printed flat': [2000, 0.37, 33, 1.05],
  'Carbon fiber sheet, rough': [55000, 0.30, 400, 1.55], 'G10 / FR4, rough': [18600, 0.14, 260, 1.85], 'Birch plywood, rough': [8000, 0.20, 40, 0.68],
};
const names = Object.keys(MATERIALS);
export const GROUPS = { Metal: names.slice(0, 9), Plastic: names.slice(9, 14), Printed: names.slice(14, 17), 'Layered sheets': names.slice(17) };

// Which of these a material name from Onshape means, or null. The first match counts.
const MEANS = [
  [/7075/, 'Aluminum 7075-T6'], [/6063/, 'Aluminum 6063-T5'], [/5052/, 'Aluminum 5052-H32'], [/2024/, 'Aluminum 2024-T3'], [/6061/, 'Aluminum 6061-T6'],
  [/titanium|6al.?4v/, 'Titanium 6Al-4V'], [/4130|chrom(e|o).?mol/, 'Steel 4130'], [/stainless|\b(aisi|sae|ss|type)?.?(304|316)l?\b/, 'Stainless steel 304'],
  [/g-?10\b|fr-?4\b|garolite/, 'G10 / FR4, rough'], [/carbon.?fib|cfrp/, 'Carbon fiber sheet, rough'], [/plywood|birch/, 'Birch plywood, rough'],
  [/polycarb|lexan|makrolon|\bpc\b/, 'Polycarbonate'], [/delrin|acetal|\bpom\b/, 'Delrin (acetal)'], [/acrylic|pmma|plexi/, 'Acrylic'], [/hdpe|high.density poly/, 'HDPE'], [/petg/, 'PETG, printed flat'], [/\bpla\b|polylactic/, 'PLA, printed flat'], [/\babs\b/, 'ABS, printed flat'], [/nylon|polyamide/, 'Nylon'],
  [/carbon steel|mild steel|steel/, 'Steel, mild'], [/alumin/, 'Aluminum 6061-T6'],
];
export const materialFor = name => MEANS.find(([re]) => re.test(String(name).toLowerCase()))?.[1] ?? null;

// A typed length in mm: 3, 3.2, 1/8, 1 1/4, 1/8 in, 0.125". Null if it isn't one.
export function lengthOf(text, unit = 'mm') {
  const m = /^\s*(?:(\d+)\s+)?(\d*[.,]?\d+|\d+[.,])(?:\s*\/\s*(\d+))?\s*(mm|in|inch|inches|")?\s*$/i.exec(String(text)); if (!m) return null;
  const n = (+m[1] || 0) + parseFloat(m[2].replace(',', '.')) / (m[3] ? +m[3] : 1), u = (m[4] || unit).toLowerCase(), v = u === 'mm' ? n : n * 25.4;
  return Number.isFinite(v) && v > 0 && (!m[1] || m[3]) ? v : null;
}
