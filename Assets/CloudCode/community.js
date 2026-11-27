// MiniPool community levels: Cloud Code script "community" (client: Assets/Scripts/Community.cs).
// Deploy: Window > Unity Gaming Services > Deployment > this file > Deploy (or paste it in the dashboard: Cloud Code > Scripts > "community").
// Every level is one key of the Cloud Save custom item "community": author's player id + name, so publishing again updates it.
const { DataApi } = require("@unity-services/cloud-save-1.4");

const ITEM = "community";
const MAX_TEXT = 20000; // same as Community.MaxText
const MAX_LIST = 60;
const MAX_PER_PLAYER = 30;

const clean = s => String(s ?? "").replace(/[^\p{L}\p{N} _-]/gu, "").trim().slice(0, 24);
const keyOf = (playerId, name) => `${playerId}-${name.replace(/[^A-Za-z0-9]/g, "_")}`.slice(0, 200);
// what a player sees: who liked it stays on the server
const view = (e, me) => ({ id: e.id, name: e.name, author: e.author, text: e.text, date: e.date, plays: e.plays, likes: e.likers.length,
  liked: e.likers.includes(me), mine: e.authorId === me });

module.exports = async ({ params, context }) => {
  const api = new DataApi(context);
  const { projectId, playerId } = context;

  // shortcut: list reads every level each time, fine for a few hundred; use a Cloud Save query index when there are more
  const all = async () => {
    const out = [];
    let after;
    do {
      let page;
      try { page = (await api.getCustomItems(projectId, ITEM, undefined, after)).data; }
      catch (err) { if (err.response?.status === 404) return out; throw err; } // nothing published yet
      out.push(...page.results.map(r => r.value));
      after = page.links?.next && page.results.length ? page.results[page.results.length - 1].key : undefined;
    } while (after);
    return out;
  };
  const one = async key => {
    if (typeof key !== "string" || !/^[A-Za-z0-9_-]{1,255}$/.test(key)) throw new Error("bad id");
    try { return (await api.getCustomItems(projectId, ITEM, [key])).data.results[0]?.value; }
    catch (err) { if (err.response?.status === 404) return undefined; throw err; }
  };
  const put = e => api.setCustomItem(projectId, ITEM, { key: e.id, value: e });
  const found = async key => { const e = await one(key); if (!e) throw new Error("level not found"); return e; };

  switch (params.action) {
    case "publish": {
      const name = clean(params.name), text = String(params.text ?? "");
      if (!name || !text.trim() || text.length > MAX_TEXT) throw new Error("bad level");
      const key = keyOf(playerId, name);
      const old = await one(key);
      if (!old && (await all()).filter(e => e.authorId === playerId).length >= MAX_PER_PLAYER) throw new Error("too many levels");
      const e = { id: key, name, author: clean(params.author) || "Anonimo", authorId: playerId, text, date: Date.now(),
        plays: old?.plays ?? 0, likers: old?.likers ?? [] };
      await put(e);
      return view(e, playerId);
    }
    case "list": {
      const by = { likes: e => e.likers.length, plays: e => e.plays }[params.sort] ?? (e => e.date);
      return (await all()).sort((a, b) => by(b) - by(a) || b.date - a.date).slice(0, MAX_LIST).map(e => view(e, playerId));
    }
    case "like": {
      // shortcut: read-modify-write, two likes in the same instant can lose one; use writeLock if it ever matters
      const e = await found(params.id);
      e.likers = e.likers.includes(playerId) ? e.likers.filter(p => p !== playerId) : [...e.likers, playerId];
      await put(e);
      return view(e, playerId);
    }
    case "play": {
      const e = await found(params.id);
      e.plays++;
      await put(e);
      return view(e, playerId);
    }
    case "unpublish": {
      const e = await found(params.id);
      if (e.authorId !== playerId) throw new Error("not yours");
      await api.deleteCustomItem(e.id, projectId, ITEM);
      return view(e, playerId);
    }
    default:
      throw new Error("unknown action");
  }
};

module.exports.params = {
  action: { type: "String", required: true },
  name: { type: "String", required: false },
  text: { type: "String", required: false },
  author: { type: "String", required: false },
  id: { type: "String", required: false },
  sort: { type: "String", required: false },
};
