// Pont vers l'application Rempart : ces adresses ne répondent qu'aux pages internes de Rempart.
"use strict";

const api = {
  async state() {
    return (await fetch("/api/state", { cache: "no-store" })).json();
  },
  async history(q) {
    return (await fetch("/api/history?q=" + encodeURIComponent(q || ""), { cache: "no-store" })).json();
  },
  async do(cmd, params = {}) {
    const query = new URLSearchParams({ cmd, ...params });
    const r = await (await fetch("/api/do?" + query, { cache: "no-store" })).json();
    if (!r.ok) throw new Error(r.error || "Erreur");
    return r;
  },
  set(key, value) {
    return api.do("set", { key, value: String(value) });
  },
};

/** Recharge la feuille de style du thème (après un changement de thème ou de couleur). */
function reloadTheme() {
  const link = document.getElementById("theme");
  if (link) link.href = "/api/theme.css?" + Date.now();
}

/** Raccourci pour créer un élément : el("div", { class: "x", onclick: f }, "texte", enfant…) */
function el(tag, attrs = {}, ...children) {
  const e = document.createElement(tag);
  for (const [k, v] of Object.entries(attrs)) {
    if (v === undefined || v === null || v === false) continue;
    if (k.startsWith("on")) e.addEventListener(k.slice(2), v);
    else if (k === "class") e.className = v;
    else if (v === true) e.setAttribute(k, "");
    else e.setAttribute(k, v);
  }
  for (const c of children.flat()) {
    if (c === null || c === undefined || c === false) continue;
    e.append(c instanceof Node ? c : document.createTextNode(String(c)));
  }
  return e;
}

/** Icône d'un site : son image si on la connaît, sinon sa première lettre sur une pastille. */
function siteIcon(item, size = 20) {
  if (item.icon) return el("img", { class: "site-icon", src: "data:image/png;base64," + item.icon, width: size, height: size, alt: "" });
  let host = "";
  try { host = new URL(item.url).hostname.replace(/^www\./, ""); } catch { }
  const letter = (item.title || host || "?").trim().charAt(0).toUpperCase();
  let hue = 0;
  for (const ch of host) hue = (hue * 31 + ch.charCodeAt(0)) % 360;
  const badge = el("span", { class: "site-letter" }, letter);
  badge.style.background = `hsl(${hue} 45% 42%)`;
  badge.style.width = badge.style.height = size + "px";
  badge.style.fontSize = Math.round(size * 0.55) + "px";
  return badge;
}

function hostOf(url) {
  try { return new URL(url).hostname.replace(/^www\./, ""); } catch { return url; }
}

/** Petit message temporaire en bas de la page. */
function toast(text, isError = false) {
  let t = document.getElementById("toast");
  if (!t) { t = el("div", { id: "toast" }); document.body.append(t); }
  t.textContent = text;
  t.classList.toggle("error", isError);
  t.classList.add("show");
  clearTimeout(toast.timer);
  toast.timer = setTimeout(() => t.classList.remove("show"), 2600);
}
