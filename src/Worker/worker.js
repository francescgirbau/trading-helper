// Sincronització de Trading Helper: guarda les idees d'una sola persona a D1.
// Qui té el secret SYNC_TOKEN hi pot llegir i escriure. Qui té READ_TOKEN només pot llegir el resum de GET /ideas.

const MAX_JSON = 1_000_000;
const MAX_CHART = 1_500_000; // una fila de D1 no pot passar de 2 MB
const CHART_NAME = /^[0-9a-f-]{36}-\d{1,15}\.(png|jpg)$/;

export default {
  async fetch(request, env) {
    const { pathname } = new URL(request.url);
    const summary = pathname === "/ideas" && request.method === "GET";
    if (!(await authorized(request, summary ? env.READ_TOKEN : env.SYNC_TOKEN))) return new Response("No autoritzat", { status: 401 });
    try {
      if (summary) return await ideas(env.DB);
      if (pathname === "/sync" && request.method === "POST") return await sync(request, env.DB);
      const chart = pathname.match(/^\/charts\/([^/]+)$/)?.[1];
      if (chart && CHART_NAME.test(chart)) {
        if (request.method === "GET") return await getChart(chart, env.DB);
        if (request.method === "PUT") return await putChart(chart, request, env.DB);
      }
      return new Response("No trobat", { status: 404 });
    } catch (e) {
      console.error(e);
      return new Response("Error intern", { status: 500 });
    }
  },
};

/** Rep els elements del dispositiu, es queda la versió més nova de cadascun i els retorna tots. */
async function sync(request, db) {
  const text = await request.text();
  if (text.length > MAX_JSON) return new Response("Massa gran", { status: 413 });
  let items;
  try { items = JSON.parse(text).items; } catch { return new Response("JSON incorrecte", { status: 400 }); }
  if (!Array.isArray(items) || !items.every(valid)) return new Response("Dades incorrectes", { status: 400 });

  const save = db.prepare(
    `INSERT INTO items (kind, id, updated, deleted, json) VALUES (?1, ?2, ?3, ?4, ?5)
     ON CONFLICT (kind, id) DO UPDATE SET updated = ?3, deleted = ?4, json = ?5 WHERE ?3 > items.updated`);
  for (let i = 0; i < items.length; i += 50)
    await db.batch(items.slice(i, i + 50).map((x) => save.bind(x.kind, x.id, x.updated, x.deleted ? 1 : 0, x.json)));

  const [all, charts] = await db.batch([
    db.prepare("SELECT kind, id, updated, deleted, json FROM items"),
    db.prepare("SELECT name FROM charts"),
  ]);
  return Response.json({
    items: all.results.map((r) => ({ ...r, deleted: r.deleted === 1 })),
    charts: charts.results.map((r) => r.name),
  });
}

/** Resum de les idees que encara se segueixen, per a l'anàlisi setmanal. No hi surten ni els textos, ni els autors, ni les gràfiques, ni les notes. */
async function ideas(db) {
  const { results } = await db.prepare("SELECT json FROM items WHERE kind = 'idea' AND deleted = 0").all();
  const followed = results.map((r) => JSON.parse(r.json)).filter((i) => !i.StoppedOn);
  return Response.json(followed.map(({ Symbol, Date, Direction, Entry, WatchBelow, Stop, Target }) =>
    ({ Symbol, Date, Direction, Entry, WatchBelow, Stop, Target })), { headers: { "cache-control": "no-store" } });
}

function valid(x) {
  return x && (x.kind === "idea" || x.kind === "investing") && typeof x.id === "string" && x.id.length > 0 && x.id.length <= 64
    && Number.isSafeInteger(x.updated) && x.updated >= 0 && typeof x.deleted === "boolean" && typeof x.json === "string";
}

async function getChart(name, db) {
  const row = await db.prepare("SELECT data FROM charts WHERE name = ?").bind(name).first();
  return row ? new Response(new Uint8Array(row.data), { headers: { "content-type": "application/octet-stream" } })
             : new Response("No trobat", { status: 404 });
}

async function putChart(name, request, db) {
  const data = await request.arrayBuffer();
  if (data.byteLength === 0 || data.byteLength > MAX_CHART) return new Response("Mida incorrecta", { status: 413 });
  await db.prepare("INSERT INTO charts (name, data) VALUES (?, ?) ON CONFLICT (name) DO NOTHING").bind(name, data).run();
  return new Response(null, { status: 204 });
}

/** Compara resums de la mateixa llargada perquè el temps de resposta no doni pistes del secret. */
async function authorized(request, secret) {
  if (!secret) return false;
  const given = request.headers.get("authorization")?.replace(/^Bearer /, "") ?? "";
  const digest = (s) => crypto.subtle.digest("SHA-256", new TextEncoder().encode(s));
  const [a, b] = await Promise.all([digest(given), digest(secret)]);
  return crypto.subtle.timingSafeEqual(a, b);
}
