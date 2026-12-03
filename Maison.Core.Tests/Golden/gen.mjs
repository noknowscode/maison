// Dumps builder.js render output for the audit matrix, so the C# port can be compared path for path.
// Run: node gen.mjs /path/to/builder.js > cases.json
import { readFileSync } from "node:fs";
const HB = new Function(readFileSync(process.argv[2], "utf8") + "\nreturn HB;")();
const walls = ["siding", "brick", "boards", "smooth"];
const cases = [];
let i = 0;
const views = [[50, 30], [140, 30], [230, 30], [320, 50]];
for (const type of Object.keys(HB.TYPES)) for (const roof of HB.TYPES[type].roofs) for (const garage of HB.TYPES[type].house ? ["none", "single", "double"] : ["none"]) for (const porch of HB.TYPES[type].house ? ["none", "stoop", "porch"] : ["none"]) {
  i++;
  const p = { type, roof, garage, porch, wall: walls[i % 4], wallColor: Object.keys(HB.WALLS)[i % 7], roofColor: Object.keys(HB.ROOFS)[i % 4], door: Object.keys(HB.DOORS)[i % 6], chimney: i % 3 !== 0, solar: i % 2 === 0, fence: i % 3 === 1, hedge: i % 2 === 1, pool: i % 4 === 1, trees: 3, unit: i % 3, floor: 1 + (i % 3), floors: 10, side: i % 2 ? "left" : "right", planters: i % 5 !== 0 };
  const vs = i % 4 === 0 ? views : [views[i % 4]];
  for (const [az, el] of vs) {
    const r = HB.render(HB.build(p), [0, 0, 390, 400], { az, el });
    cases.push({ p, lod: null, az, el, paths: r.paths.map((o) => [o.c, o.d]), home: r.home, shadow: r.shadow, unit: r.unit });
  }
  if (i % 6 === 0) { const r = HB.render(HB.build(p, "thumb"), [4, 5, 70, 54]); cases.push({ p, lod: "thumb", az: 50, el: 30, paths: r.paths.map((o) => [o.c, o.d]), home: r.home, shadow: r.shadow, unit: r.unit }); }
}
process.stdout.write(JSON.stringify(cases));
