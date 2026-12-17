"use strict";

const input = document.getElementById("q");
let timer = 0;

function dayLabel(d) {
  const today = new Date(); today.setHours(0, 0, 0, 0);
  const day = new Date(d); day.setHours(0, 0, 0, 0);
  const diff = Math.round((today - day) / 86400000);
  if (diff === 0) return "Aujourd'hui";
  if (diff === 1) return "Hier";
  return d.toLocaleDateString("fr-FR", { weekday: "long", day: "numeric", month: "long", year: day.getFullYear() === today.getFullYear() ? undefined : "numeric" });
}

async function load() {
  let state, entries;
  try { [state, entries] = await Promise.all([api.state(), api.history(input.value)]); } catch { return; }
  const s = state.settings;

  const info = document.getElementById("info");
  if (!s.keepHistory) {
    info.replaceChildren("L'historique est désactivé.", el("a", { href: "settings.html#donnees" }, "Modifier"));
  } else {
    info.replaceChildren(s.clearDataOnExit
      ? "L'historique est effacé à la fermeture de Rempart. Les onglets privés n'y figurent jamais."
      : "L'historique est conservé d'une session à l'autre. Les onglets privés n'y figurent jamais.",
      el("a", { href: "settings.html#donnees" }, "Réglages"));
  }

  const days = document.getElementById("days");
  if (entries.length === 0) {
    days.replaceChildren(el("p", { class: "empty" }, input.value ? "Aucun résultat." : "Aucune page dans l'historique."));
    return;
  }

  const groups = new Map();
  for (const h of entries) {
    const d = new Date(h.time);
    const label = dayLabel(d);
    if (!groups.has(label)) groups.set(label, []);
    groups.get(label).push({ ...h, date: d });
  }

  days.replaceChildren(...[...groups].flatMap(([label, list]) => [
    el("h2", {}, label),
    el("div", { class: "day" }, ...list.map(h => el("div", { class: "entry" },
      el("span", { class: "time" }, h.date.toLocaleTimeString("fr-FR", { hour: "2-digit", minute: "2-digit" })),
      el("a", { href: h.url, title: h.url },
        el("span", { class: "title" }, h.title || h.url),
        el("span", { class: "host" }, hostOf(h.url))),
      el("button", {
        class: "icon-btn", title: "Retirer de l'historique",
        onclick: async () => { await api.do("removeHistory", { url: h.url, time: h.time }); load(); },
      }, "✕")))),
  ]));
}

input.addEventListener("input", () => { clearTimeout(timer); timer = setTimeout(load, 200); });
document.getElementById("clear").addEventListener("click", async () => {
  if (!confirm("Effacer tout l'historique ?")) return;
  await api.do("clearHistory");
  load();
  toast("Historique effacé");
});

window.rempartRefresh = () => { reloadTheme(); load(); };
load();
