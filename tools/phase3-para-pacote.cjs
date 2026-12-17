// Converte os recursos do visualizador da Phase3 para o formato de pacote da T3, só para testes locais.
// Uso: node phase3-para-pacote.cjs <SKIMPY> <saída>
// Limites: alfa vem da textura reduzida a 1024, sem ossos nem materiais completos. A T3 substitui este conversor.
const fs = require('fs'), p = require('path'), z = require('zlib')
const [root, out] = process.argv.slice(2).map(x => p.resolve(x)), P3 = p.join(root, 'Phase3'), json = f => JSON.parse(fs.readFileSync(p.join(P3, f), 'utf8'))
let asset; const window = { loadReviewAsset: (id, meta, data) => asset = { meta, data: z.gunzipSync(Buffer.from(data, 'base64')) } }
const read = id => { new Function('window', fs.readFileSync(p.join(P3, 'review-assets', id + '.js'), 'utf8'))(window); return asset }
function crc(type, data) { const b = Buffer.concat([Buffer.from(type), data]), o = Buffer.alloc(8 + data.length + 4); o.writeUInt32BE(data.length); b.copy(o, 4); o.writeUInt32BE(z.crc32(b), 8 + data.length); return o }
function png(file, w, h, gray) {
  const raw = Buffer.alloc(h * (w + 1)), head = Buffer.alloc(13); for (let y = 0; y < h; y++) gray.copy(raw, y * (w + 1) + 1, y * w, (y + 1) * w)
  head.writeUInt32BE(w); head.writeUInt32BE(h, 4); head[8] = 8
  fs.writeFileSync(file, Buffer.concat([Buffer.from('89504e470d0a1a0a', 'hex'), crc('IHDR', head), crc('IDAT', z.deflateSync(raw, { level: 1 })), crc('IEND', Buffer.alloc(0))]))
}
function shapes(dir, a, info) {
  fs.mkdirSync(dir, { recursive: true }); let o = 0
  return a.meta.parts.map((s, i) => {
    const src = a.data.subarray(o, o + s.n * 32), tri = a.data.subarray(o + s.n * 32, o + s.n * 32 + s.count * 2); o += s.n * 32 + s.count * 2 + (s.count * 2) % 4
    const P = Buffer.alloc(s.n * 12), N = Buffer.alloc(s.n * 12), U = Buffer.alloc(s.n * 8), T = Buffer.alloc(s.count * 4)
    for (let j = 0; j < s.n; j++) { src.copy(P, j * 12, j * 32, j * 32 + 12); src.copy(N, j * 12, j * 32 + 12, j * 32 + 24); src.copy(U, j * 8, j * 32 + 24, j * 32 + 32) }
    for (let j = 0; j < s.count; j++) T.writeUInt32LE(tri.readUInt16LE(j * 2), j * 4)
    fs.writeFileSync(p.join(dir, `shape_${i}.bin`), Buffer.concat([P, N, U, Buffer.alloc(s.n * 24), T]))
    const m = info?.[i], alpha = s.cut >= 0 || s.blend
    let map = null
    if (alpha && s.tex) { const t = read(s.tex), w = t.meta.width, h = t.meta.height, g = Buffer.alloc(w * h); for (let k = 0; k < g.length; k++) g[k] = t.data[4 * k + 3]; png(p.join(dir, `alpha_${i}.png`), w, h, g); map = true }
    return { index: i, name: m?.name ?? 'shape' + i, vertexCount: s.n, triangleCount: s.count / 3, bones: [], bindOffset: [0, 0, 0], material: m?.material ?? null, alphaTest: s.cut >= 0, alphaBlend: s.blend, alphaThreshold: s.cut >= 0 ? Math.round(s.cut * 255) : null, materialAlpha: s.alpha, uvOffset: s.uv.slice(0, 2), uvScale: s.uv.slice(2), twoSided: null, textureFound: alpha ? !!map : null, materialError: m?.info?.error ?? null, role: /metal|ornamento/.test(m?.tag.kind ?? '') ? 'Accessory' : 'Fabric' }
  })
}
const surface = json('core/surface.json'), results = json('core/results.json'), dataset = json('dataset.json')
const body = p.join(out, 'corpos', 'CBBEBody'), base = read('base'); base.meta = { parts: [base.meta.parts[0]] }
const bodyShapes = shapes(body, base)
// Regiões: as amostras da Phase3 rotulam 43% dos vértices. O resto recebe o rótulo do vizinho mais próximo na malha.
const n = bodyShapes[0].vertexCount, bin = fs.readFileSync(p.join(body, 'shape_0.bin')), labels = Array(n).fill(null), near = Array.from({ length: n }, () => [])
for (const s of surface) labels[s.f[s.weights.indexOf(Math.max(...s.weights))]] = s.region
const known = labels.filter(Boolean).length
for (let i = n * 56; i < bin.length; i += 12) { const [a, b, c] = [0, 4, 8].map(k => bin.readUInt32LE(i + k)); near[a].push(b, c); near[b].push(a, c); near[c].push(a, b) }
// Vértices duplicados nas costuras de UV ocupam a mesma posição e precisam da mesma vizinhança.
const twins = new Map(); for (let i = 0; i < n; i++) { const k = bin.toString('hex', i * 12, i * 12 + 12); twins.has(k) ? (near[i].push(twins.get(k)), near[twins.get(k)].push(i)) : twins.set(k, i) }
let front = labels.flatMap((l, i) => l ? [i] : [])
while (front.length) { const next = []; for (const i of front) for (const j of near[i]) if (!labels[j]) { labels[j] = labels[i]; next.push(j) } front = next }
fs.writeFileSync(p.join(body, 'meta.json'), JSON.stringify({ key: 'CBBEBody', shapes: bodyShapes, regions: labels.map(l => l ?? 'desconhecida') }))
// Referência ponto a ponto da Phase3: posição, normal, região e as sete medidas.
fs.mkdirSync(p.join(out, 'referencia'), { recursive: true })
const S = Buffer.alloc(surface.length * 48); surface.forEach((s, i) => [...s.p, ...s.n].forEach((v, k) => S.writeDoubleLE(v, i * 48 + k * 8)))
fs.writeFileSync(p.join(out, 'referencia', 'amostras.bin'), S); fs.writeFileSync(p.join(out, 'referencia', 'regioes.json'), JSON.stringify(surface.map(s => s.region)))
for (const d of dataset) {
  const a = read(d.key), info = results.find(r => r.key === d.key).meta.filter(m => m.tag.kind !== 'pele')
  fs.writeFileSync(p.join(out, 'x'), ''); const list = shapes(p.join(out, d.key), a, info)
  fs.writeFileSync(p.join(out, d.key, 'meta.json'), JSON.stringify({ key: d.key, plugin: d.plugin, local: d.local, split: d.split, family: d.family, shapes: list }))
  fs.writeFileSync(p.join(out, 'referencia', d.key + '.json'), z.gunzipSync(fs.readFileSync(p.join(P3, 'core/points', d.key + '.gz'))))
}
fs.rmSync(p.join(out, 'x')); console.log(dataset.length, 'peças,', known, 'de', n, 'vértices com rótulo direto')
