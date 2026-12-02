// MiniPool online backend: Cloud Code script "community" (clients: Community.cs, CloudSync.cs, Profile.cs).
// Deploy: Window > Unity Gaming Services > Deployment > this file > Deploy (or paste it in the dashboard: Cloud Code > Scripts > "community").
// Community levels: one key each of the Cloud Save custom item "community" (author's player id + name: publishing again updates it).
// Player data (private: only the server reads it): "progress" (CloudSync: PlayerPrefs progress keys -> int), "profile" (name,
// visibility, friend code, friends, summary of the progress), "daily" (last day the daily challenge paid).
// Custom items: "friendcodes" (code -> player id), "daily" (UTC day -> the level picked that day), "online" (player id ->
// name + last ping: who is online, Social.cs), "invites" (player id -> the invite waiting for them).
const { DataApi } = require("@unity-services/cloud-save-1.4");

const ITEM = "community", CODES = "friendcodes", DAILY = "daily", ONLINE = "online", INVITES = "invites";
const ONLINE_FOR = 60 * 1000;  // a ping keeps a player online this long (Social.PingEvery is 20 s)
const INVITE_FOR = 120 * 1000; // an invite not picked up by then is dropped
const MAX_ONLINE = 50;
const MAX_TEXT = 20000; // same as Community.MaxText
const MAX_LIST = 60;
const MAX_PER_PLAYER = 30;
const REPORT_HIDE = 3;   // reports from different players that take a level off the lists
const DAILY_COINS = 50;  // daily challenge reward, once a UTC day (same as Profile.DailyCoins)
const MAX_FRIENDS = 100;
const MAX_KEYS = 3000;   // progress keys a player may store
const CODE_CHARS = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789"; // friend codes: 6 of these, no 0/O/1/I

// Latin letters, digits, space, _ and -: no other scripts, emoji or combining marks
const clean = (s, max = 24) => String(s ?? "").normalize("NFC").replace(/[^\p{Script=Latin}\p{N} _-]/gu, "").replace(/\s+/g, " ").trim().slice(0, max);
const keyOf = (playerId, name) => `${playerId}-${name.replace(/[^A-Za-z0-9]/g, "_")}`.slice(0, 200);

// ---------- moderation: offensive words (it / en) in names and level text ----------
const LEET = { 0: "o", 1: "i", 3: "e", 4: "a", 5: "s", 7: "t", "@": "a", $: "s" };
// lower case, no accents, leet spelled out, letter runs squeezed ("fuuuck" = "fuck"): the lists go through the same
const norm = s => String(s).toLowerCase().normalize("NFD").replace(/\p{M}/gu, "").replace(/[013457@$]/g, c => LEET[c]).replace(/(.)\1+/g, "$1");
// whole words only (they hide inside innocent ones)
const BAD_WORDS = ["cazzo", "cazzi", "merda", "stronzo", "stronza", "stronzi", "troia", "puttana", "puttane", "mignotta", "zoccola",
  "coglione", "coglioni", "minchia", "frocio", "froci", "ricchione", "culattone", "negro", "negri", "bastardo", "figa",
  "fuck", "fucker", "shit", "bitch", "cunt", "dick", "cock", "pussy", "asshole", "bastard", "whore", "slut", "fag", "faggot",
  "nigger", "nigga", "retard", "rape", "nazi", "hitler"].map(norm);
// anywhere, also with the letters spaced out ("f u c k")
const BAD_PARTS = ["fuck", "vaffancul", "fancul", "puttan", "porcodio", "dioporco", "porcamadonna", "diocane", "nigger", "nigga", "faggot", "stronz", "coglion"].map(norm);
const rude = (s, spaced = true) => {
  const n = norm(s), tokens = n.split(/[^a-z]+/);
  const joined = spaced ? n.replace(/[^a-z]/g, "") : "";
  return tokens.some(t => BAD_WORDS.includes(t) || BAD_PARTS.some(p => t.includes(p))) || BAD_PARTS.some(p => joined.includes(p));
};
const badText = t => /[^\x20-\x7E\r\n\t]/.test(t) || rude(t, false); // level text: plain ASCII (its grid would make "spaced" words)

const hidden = e => (e.reporters?.length ?? 0) >= REPORT_HIDE;
// what a player sees: who liked or reported it stays on the server
const view = (e, me) => ({ id: e.id, name: e.name, author: e.author, authorId: e.authorId, text: e.text, date: e.date, plays: e.plays,
  likes: e.likers.length, liked: e.likers.includes(me), mine: e.authorId === me, reported: (e.reporters ?? []).includes(me) });
const int = (v, max) => Number.isInteger(v) && v >= 0 && v <= max ? v : 0;
// what a profile shows of the progress (sent by the client with it, CloudSync.Summary)
const summaryOf = s => ({ worlds: Array.isArray(s?.worlds) ? s.worlds.slice(0, 20).map(v => int(v, 100)) : [], crowns: int(s?.crowns, 10000),
  hard: int(s?.hard, 10000), coins: int(s?.coins, 1e9), skin: int(s?.skin, 1000), cue: int(s?.cue, 1000), table: int(s?.table, 1000) });
const today = () => new Date().toISOString().slice(0, 10); // UTC
const seedOf = s => [...s].reduce((h, c) => Math.imul(h ^ c.charCodeAt(0), 16777619) >>> 0, 2166136261); // FNV-1a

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

  // player data: { key, value, writeLock } or undefined
  const item = async (key, id = playerId) => {
    try { return (await api.getItems(projectId, id, [key])).data.results[0]; }
    catch (err) { if (err.response?.status === 404) return undefined; throw err; }
  };
  const save = (key, value, writeLock) => api.setItem(projectId, playerId, { key, value, ...(writeLock ? { writeLock } : {}) });
  const custom = async (id, key) => {
    try { return (await api.getCustomItems(projectId, id, [key])).data.results[0]?.value; }
    catch (err) { if (err.response?.status === 404) return undefined; throw err; }
  };
  const profileOf = async id => (await item("profile", id))?.value;
  // this player's profile, made the first time (with a free friend code)
  const mine = async () => {
    let p = await profileOf(playerId);
    if (p?.code) return p;
    p = { name: "", visibility: "public", friends: [], summary: summaryOf({}), ...p };
    for (let i = 0; i < 20 && !p.code; i++) {
      const c = Array.from({ length: 6 }, () => CODE_CHARS[Math.floor(Math.random() * CODE_CHARS.length)]).join("");
      if (!(await custom(CODES, c))) { await api.setCustomItem(projectId, CODES, { key: c, value: { id: playerId } }); p.code = c; }
    }
    if (!p.code) throw new Error("no friend code");
    await save("profile", p);
    return p;
  };
  const goodId = id => { if (typeof id !== "string" || !/^[A-Za-z0-9_-]{1,64}$/.test(id)) throw new Error("bad id"); return id; };
  // a profile as `me` may see it: everything for its owner; others see it if it's public, or "friends" and its owner has them as a friend
  const profileView = async (id, me) => {
    const p = id === playerId ? me : await profileOf(id);
    if (!p) return { id, name: "?", hidden: true, missing: true, isFriend: me.friends.includes(id) };
    const own = id === playerId, isFriend = me.friends.includes(id);
    if (!own && !(p.visibility === "public" || p.visibility === "friends" && (p.friends ?? []).includes(playerId)))
      return { id, name: p.name || "?", hidden: true, isFriend };
    const levels = (await all()).filter(e => e.authorId === id && !hidden(e)).sort((a, b) => b.date - a.date)
      .map(e => ({ id: e.id, name: e.name, plays: e.plays, likes: e.likers.length }));
    const friends = own ? await Promise.all(p.friends.map(async f => ({ id: f, name: (await profileOf(f))?.name || "?" }))) : [];
    return { id, name: p.name || "", hidden: false, isFriend, code: own ? p.code : "", visibility: own ? p.visibility : "",
      summary: summaryOf(p.summary), levels, friends };
  };

  switch (params.action) {
    case "publish": {
      const name = clean(params.name), text = String(params.text ?? "");
      if (!name || !text.trim() || text.length > MAX_TEXT) throw new Error("bad level");
      const me = await profileOf(playerId);
      const author = clean(me?.name || params.author, 20) || "Anonimo";
      if (rude(name) || rude(author) || badText(text)) throw new Error("contenuto non permesso");
      const key = keyOf(playerId, name);
      const old = await one(key);
      if (!old && (await all()).filter(e => e.authorId === playerId).length >= MAX_PER_PLAYER) throw new Error("too many levels");
      const e = { id: key, name, author, authorId: playerId, text, date: Date.now(),
        plays: old?.plays ?? 0, likers: old?.likers ?? [], reporters: old?.reporters ?? [] }; // publishing again doesn't clear reports
      await put(e);
      return view(e, playerId);
    }
    case "list": {
      const by = { likes: e => e.likers.length, plays: e => e.plays }[params.sort] ?? (e => e.date);
      return (await all()).filter(e => !hidden(e) || e.authorId === playerId)
        .sort((a, b) => by(b) - by(a) || b.date - a.date).slice(0, MAX_LIST).map(e => view(e, playerId));
    }
    case "report": {
      const e = await found(params.id);
      if (e.authorId === playerId) throw new Error("your own level");
      e.reporters = e.reporters ?? [];
      if (!e.reporters.includes(playerId)) { e.reporters.push(playerId); await put(e); }
      return view(e, playerId);
    }
    case "daily": {
      // the same level for everyone all day: picked once (seed = the date) among the listed ones, kept in the custom item "daily"
      const day = today();
      let e = (await custom(DAILY, day))?.id;
      e = e && await one(e);
      if (!e || hidden(e)) {
        const pool = (await all()).filter(x => !hidden(x)).sort((a, b) => a.id < b.id ? -1 : 1);
        if (!pool.length) return { day, entry: null, claimed: false, coins: DAILY_COINS };
        e = pool[seedOf(day) % pool.length];
        await api.setCustomItem(projectId, DAILY, { key: day, value: { id: e.id } });
      }
      return { day, entry: view(e, playerId), claimed: (await item("daily"))?.value?.day === day, coins: DAILY_COINS };
    }
    case "dailyDone": {
      // shortcut: the win is the client's word (the server doesn't replay levels), fine for a coin reward
      const day = today();
      if ((await item("daily"))?.value?.day === day) return { day, coins: 0 };
      await save("daily", { day });
      return { day, coins: DAILY_COINS };
    }
    case "pull": {
      const it = await item("progress");
      return { data: it?.value ?? {}, lock: it?.writeLock ?? "" };
    }
    case "push": {
      // the client merged the cloud copy into its own (CloudSync.Merge); the write lock refuses it if someone wrote in between
      const data = params.data;
      if (!data || typeof data !== "object" || Array.isArray(data)) throw new Error("bad data");
      const keys = Object.keys(data);
      if (keys.length > MAX_KEYS || keys.some(k => !/^MiniPool\.[A-Za-z0-9._-]{1,80}$/.test(k) || !Number.isInteger(data[k]) || Math.abs(data[k]) > 1e9))
        throw new Error("bad data");
      const res = await save("progress", data, params.lock || undefined);
      const p = await mine();
      let summary = {}; // JSON text in "text": Cloud Code takes at most 10 parameters
      try { summary = JSON.parse(String(params.text ?? "").slice(0, 4000) || "{}"); } catch { }
      p.summary = summaryOf(summary);
      await save("profile", p);
      return { lock: res.data?.writeLock ?? "" };
    }
    case "profile": {
      const me = await mine();
      return profileView(params.id ? goodId(params.id) : playerId, me);
    }
    case "setProfile": {
      const p = await mine();
      if (params.name !== undefined) {
        const name = clean(params.name, 20);
        if (!name || rude(name)) throw new Error("nome non permesso");
        p.name = name;
      }
      if (params.visibility !== undefined) {
        if (!["public", "friends", "private"].includes(params.visibility)) throw new Error("bad visibility");
        p.visibility = params.visibility;
      }
      await save("profile", p);
      return profileView(playerId, p);
    }
    case "addFriend": { // by friend code, or by id (the online list)
      let id;
      if (params.id) {
        id = goodId(params.id);
        if (!(await profileOf(id))) throw new Error("giocatore non trovato");
      } else {
        const code = String(params.code ?? "").toUpperCase();
        if (!/^[A-Z0-9]{6}$/.test(code)) throw new Error("codice non valido");
        id = (await custom(CODES, code))?.id;
        if (!id) throw new Error("codice non trovato");
      }
      const p = await mine();
      if (id === playerId) throw new Error("è il tuo codice");
      if (!p.friends.includes(id)) {
        if (p.friends.length >= MAX_FRIENDS) throw new Error("troppi amici");
        p.friends.push(id);
        await save("profile", p);
      }
      return profileView(id, p);
    }
    case "removeFriend": {
      const p = await mine(), id = goodId(params.id);
      p.friends = p.friends.filter(f => f !== id);
      await save("profile", p);
      return profileView(playerId, p);
    }
    case "ping": { // online now; hands over the invite waiting for this player, if any
      const p = await mine();
      await api.setCustomItem(projectId, ONLINE, { key: playerId, value: { name: p.name || "", t: Date.now() } });
      const inv = await custom(INVITES, playerId);
      if (!inv) return { invite: null };
      await api.deleteCustomItem(playerId, projectId, INVITES);
      return { invite: Date.now() - inv.t < INVITE_FOR ? { fromId: inv.fromId, from: inv.from, code: inv.code } : null };
    }
    case "online": {
      // shortcut: reads the whole "online" item each time, fine for a few hundred players; index by time when there are more
      const me = await mine(), search = clean(params.name, 20).toLowerCase(), now = Date.now(), out = [];
      let after;
      do {
        let page;
        try { page = (await api.getCustomItems(projectId, ONLINE, undefined, after)).data; }
        catch (err) { if (err.response?.status === 404) break; throw err; }
        for (const r of page.results)
          if (r.key !== playerId && now - r.value.t < ONLINE_FOR && r.value.name && r.value.name.toLowerCase().includes(search))
            out.push({ id: r.key, name: r.value.name, isFriend: me.friends.includes(r.key) });
        after = page.links?.next && page.results.length ? page.results[page.results.length - 1].key : undefined;
      } while (after && out.length < MAX_ONLINE);
      return out.slice(0, MAX_ONLINE);
    }
    case "invite": {
      const id = goodId(params.id), code = String(params.code ?? "").toUpperCase();
      if (!/^[A-Z0-9]{4,12}$/.test(code)) throw new Error("bad code");
      if (id === playerId) throw new Error("sei tu");
      const p = await mine();
      await api.setCustomItem(projectId, INVITES, { key: id, value: { fromId: playerId, from: p.name || "?", code, t: Date.now() } });
      return true;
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
  code: { type: "String", required: false },
  visibility: { type: "String", required: false },
  lock: { type: "String", required: false },
  data: { type: "JSON", required: false },
}; // at most 10 (Cloud Code limit)
