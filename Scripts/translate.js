// Rempart — aide à la traduction de page. Injecté seulement quand l'utilisateur traduit une page.
// Traduit paragraphe par paragraphe (les liens et le gras restent à leur place dans la phrase traduite).
// collect() rend des morceaux HTML simplifiés, apply() pose la traduction, restore() remet l'original.
(() => {
  if (window.__rempartTr) return;
  const SKIP = new Set(['SCRIPT', 'STYLE', 'NOSCRIPT', 'CODE', 'PRE', 'TEXTAREA', 'SVG', 'MATH', 'KBD',
    'SAMP', 'VAR', 'TEMPLATE', 'IFRAME', 'CANVAS', 'INPUT', 'SELECT', 'OPTION', 'HEAD', 'TITLE']);
  // Éléments « dans la phrase » : traduits avec le texte qui les entoure.
  const INLINE = new Set(['A', 'B', 'STRONG', 'EM', 'I', 'U', 'S', 'SPAN', 'SMALL', 'BIG', 'ABBR', 'MARK',
    'SUB', 'SUP', 'CITE', 'Q', 'TIME', 'LABEL', 'FONT', 'DFN', 'INS', 'DEL', 'BDI', 'BDO']);
  const ATTRS = ['placeholder', 'title', 'alt', 'aria-label'];
  const MAX_HTML = 4800;

  const items = [];              // id -> { block } ou { el, attr, original }
  const doneBlocks = new WeakMap(); // bloc -> textContent après notre traduction
  const originals = [];          // [élément, enfants d'origine] pour restore()
  const doneAttr = new WeakMap();
  const hasWords = (t) => /\p{L}{2}/u.test(t);
  const esc = (t) => t.replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;');

  // Élément en ligne dont le texte est traduit avec la phrase (les renvois « [1] », sans mots, restent tels quels).
  const translatable = (el) => INLINE.has(el.tagName) && hasWords(el.textContent) && !skipped(el);

  function skipped(el) {
    for (let e = el; e && e !== document.documentElement; e = e.parentElement) {
      if (SKIP.has(e.tagName)) return true;
      if (e.isContentEditable) return true;
      if (e.getAttribute('translate') === 'no' || e.classList.contains('notranslate')) return true;
    }
    return false;
  }

  // Bloc d'un texte : on remonte tant qu'on est dans un élément « en ligne ».
  function blockOf(textNode) {
    let e = textNode.parentElement;
    while (e && INLINE.has(e.tagName) && e.parentElement && e.parentElement !== document.body) e = e.parentElement;
    return e;
  }

  // Sérialise les enfants d'un élément : texte échappé, éléments en ligne en <b i=N>…</b> (imbricables), le reste opaque.
  function serialize(el, map) {
    let s = '';
    for (const c of el.childNodes) {
      if (c.nodeType === 3) s += esc(c.nodeValue);
      else if (c.nodeType === 1) {
        const n = map.length; map.push(c);
        const inner = translatable(c) ? serialize(c, map) : '';
        s += '<b i=' + n + '>' + inner + '</b>';
      }
    }
    return s;
  }

  // Reconstruit les enfants de `target` d'après le HTML traduit, en réutilisant les éléments d'origine.
  function rebuild(resParent, target, map, used) {
    originals.push([target, Array.from(target.childNodes)]);
    const kids = [];
    for (const r of resParent.childNodes) {
      if (r.nodeType === 3) { kids.push(document.createTextNode(r.nodeValue)); continue; }
      if (r.nodeType !== 1) continue;
      const n = r.tagName === 'B' ? parseInt(r.getAttribute('i'), 10) : NaN;
      const orig = Number.isInteger(n) ? map[n] : null;
      if (orig && !used.has(orig) && orig.parentNode === target) {
        used.add(orig);
        if (translatable(orig)) rebuild(r, orig, map, used);
        kids.push(orig);
      } else if (r.textContent) kids.push(document.createTextNode(r.textContent));
    }
    // Rien ne doit disparaître : un élément non traduit (image, bloc) perdu en route est remis à la fin.
    // Un élément de texte perdu ne l'est pas : son texte traduit est déjà présent, il ferait doublon.
    for (const c of target.childNodes)
      if (c.nodeType === 1 && !used.has(c) && (!INLINE.has(c.tagName) || !hasWords(c.textContent))) kids.push(c);
    target.replaceChildren(...kids);
  }

  window.__rempartTr = {
    collect(max) {
      const out = [];
      if (!document.body) return out;
      const blocks = new Set();
      const w = document.createTreeWalker(document.body, NodeFilter.SHOW_TEXT);
      let n;
      while ((n = w.nextNode()) && blocks.size < max) {
        if (!hasWords(n.nodeValue)) continue;
        const b = blockOf(n);
        if (!b || blocks.has(b)) continue;
        if (doneBlocks.has(b) && doneBlocks.get(b) === b.textContent) continue;
        if (skipped(b)) { doneBlocks.set(b, b.textContent); continue; }
        blocks.add(b);
      }
      for (const b of blocks) {
        const map = [];
        const html = serialize(b, map);
        doneBlocks.set(b, b.textContent);
        if (html.length > MAX_HTML || !hasWords(b.textContent)) continue;
        items.push({ block: b, map, html });
        out.push([items.length - 1, html]);
      }
      if (out.length < max) {
        const sel = ATTRS.map(a => '[' + a + ']').join(',');
        for (const el of document.body.querySelectorAll(sel)) {
          if (out.length >= max) break;
          if (skipped(el) && el.tagName !== 'INPUT' && el.tagName !== 'TEXTAREA') continue;
          let mine = doneAttr.get(el);
          if (!mine) doneAttr.set(el, mine = {});
          for (const a of ATTRS) {
            const v = el.getAttribute(a);
            if (!v || mine[a] === v || !hasWords(v)) continue;
            mine[a] = v;
            items.push({ el, attr: a, original: v });
            out.push([items.length - 1, esc(v.trim())]);
          }
        }
      }
      return out;
    },
    apply(pairs) {
      const tpl = document.createElement('template');
      for (let [id, html] of pairs) {
        const it = items[id];
        if (!it || typeof html !== 'string') continue;
        // Google ajoute parfois une espace entre un lien et la ponctuation qui le suit.
        html = html.replace(/<\/b>\s+(?=[,.)\]])/g, '</b>').replace(/([(\[])\s+(?=<b )/g, '$1');
        tpl.innerHTML = html; // gabarit inerte : rien n'est exécuté, seul le texte et nos repères sont utilisés
        if (it.block) {
          const b = it.block;
          if (!b.isConnected) continue;
          if (serialize(b, []) !== it.html) continue; // la page a changé ce paragraphe entre-temps
          rebuild(tpl.content, b, it.map, new Set());
          doneBlocks.set(b, b.textContent);
        } else {
          if (it.el.getAttribute(it.attr) !== it.original) continue;
          const text = tpl.content.textContent;
          it.translated = text;
          it.el.setAttribute(it.attr, text);
          doneAttr.get(it.el)[it.attr] = text;
        }
      }
      return true;
    },
    restore() {
      for (let k = originals.length - 1; k >= 0; k--) {
        const [el, kids] = originals[k];
        try { el.replaceChildren(...kids); } catch (e) { }
      }
      for (const it of items)
        if (it.el && it.translated !== undefined && it.el.getAttribute(it.attr) === it.translated)
          it.el.setAttribute(it.attr, it.original);
      delete window.__rempartTr;
      return true;
    },
  };
})();
