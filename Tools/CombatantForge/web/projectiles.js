'use strict';
/* Combatant Forge, second section: projectiles (projectiles.py).

   A projectile is a list of components: the body that is fired, air trails, impact effects, marks left where it
   bounces... Each component is a stack of layers with the same asset system as a combatant's slots (library drag and
   drop, transforms, gizmo, undo): for that, the project keeps them in `slots` keyed by component uid, and the section
   gives the editor a stand-in rig with one bone per component, laid out side by side in the Visuals tab.

   The Physics tab sets how each component comes into being (fired from the launcher, trailing behind another, or
   spawned where another hits, bounces or ends) and how it moves. Firing is simulated from the time since the shot, so
   the preview is the same every time: fired components arc from the launcher to the targets, bounce on, fade out;
   trails and spawned parts live for a while, scale, fade, scatter, fall and squash. */
(() => {
  S.mode = 'combatant';
  const P = { projects: [], combatant: null, origin: { x: 0, y: 60 }, t0: performance.now(), seed: 0 };
  // Each shot re-rolls the ± variations.
  const refire = (now = performance.now()) => { P.t0 = now; P.seed = Math.floor(Math.random() * 100000); P.fired = true; setPaused(false); };
  // Firing mode: keep firing, fire again whenever something changes (or the tab opens), or only with the Fire button.
  const fireMode = () => $('fireMode').value;
  try { const m = localStorage.getItem('forge.fireMode2'); if (m) $('fireMode').value = m; } catch (e) { /* optional */ }
  $('fireMode').addEventListener('change', () => { try { localStorage.setItem('forge.fireMode2', fireMode()); } catch (e) { /* optional */ } });
  // A change, or opening the tab: the shot starts over, unless it only fires with the button.
  const autoFire = () => { if (fireMode() !== 'manual') { P.t0 = performance.now(); P.fired = true; } };
  const PAUSE_ICON = '<svg width="14" height="14" viewBox="0 0 14 14" aria-hidden="true"><rect x="2.5" y="2" width="3" height="10" rx="0.6" fill="currentColor"/><rect x="8.5" y="2" width="3" height="10" rx="0.6" fill="currentColor"/></svg>';
  const PLAY_ICON = '<svg width="14" height="14" viewBox="0 0 14 14" aria-hidden="true"><path d="M3.5 2.2 L12 7 L3.5 11.8 Z" fill="currentColor" stroke="currentColor" stroke-linejoin="round" stroke-width="0.8"/></svg>';
  // Paused: the shot's clock (and its slow motions) stand still until it carries on.
  function setPaused(on) {
    if (!!P.paused === on) return;
    const now = performance.now();
    if (on) P.pausedAt = now;
    else if (P.pausedAt) { const gap = now - P.pausedAt; for (const s of P.slows || []) s.start += gap; P.lastReal = now; P.pausedAt = 0; }
    P.paused = on;
    // the usual icons: two bars to pause, a triangle to carry on
    const b = $('firePause');
    b.innerHTML = on ? PLAY_ICON : PAUSE_ICON;
    b.title = on ? 'Carry on with the shot (Space)' : 'Pause the shot (Space)';
    b.setAttribute('aria-label', on ? 'Carry on with the shot' : 'Pause the shot');
    b.classList.toggle('on', on);
  }
  // In this section with a projectile open (while switching, the old combatant is briefly still loaded).
  const isProj = () => S.mode === 'projectile' && !!(S.project && S.project.components);
  const KINDS = { body: 'Body', fired: 'Fired effect', trail: 'Air trail', impact: 'Impact effect', bounce: 'Bounce mark', slowmo: 'Slow motion', shake: 'Screen shake', effect: 'Game effect' };
  const SPACING = 260;

  /* ---------------------------------------------------------------- the stand-in rig: one bone per component */

  function projectileRig(project) {
    const comps = project.components;
    const row = [0, '__none', 0, -40, 40, 40, -40];
    const slots = comps.map(c => ({ key: c.uid, kind: 'gear', bones: [c.uid], textures: [] }));
    return {
      id: '__projectile', side: 'pig', bodyCenter: [0, 45], textures: {}, variants: { pirate: {} }, base: {},
      paths: comps.map((c, i) => 'C' + i), parents: comps.map(() => -1),
      bones: comps.map((c, i) => ({ node: i, name: c.uid, slot: c.uid, bone: i, sprite: i })),
      clips: [{ name: 'Edit', fps: 24, wrap: 2, length: 1, steps: 1, tags: [], events: [],
        tracks: Object.fromEntries(comps.map((c, i) => [i, { p: [i * SPACING, 0] }])), tex: Object.fromEntries(comps.map((c, i) => [String(i), [row]])) }],
      slots, slotByKey: Object.fromEntries(slots.map(s => [s.key, s])), restClip: 0, anyRow: Object.fromEntries(comps.map((c, i) => [i, row])),
    };
  }
  function rebuild() {
    S.rig = projectileRig(S.project);
    if (!S.rig.slotByKey[S.selected]) S.selected = (S.project.components.find(c => c.type === 'body') || S.project.components[0] || {}).uid || null;
  }
  window.rebuildProjectile = rebuild;  // pasting a slot's contents (app.js pasteSlot)
  const comp = uid => S.project.components.find(c => c.uid === uid);

  /* ---------------------------------------------------------------- opening, saving, switching sections */

  async function refreshList() {
    try { P.projects = await api('/api/projectiles_list'); } catch (e) { P.projects = []; }
    renderProjectList();
  }
  async function openProjectile(project) {
    for (const c of project.components) if (!project.slots[c.uid]) project.slots[c.uid] = { layers: [], hidden: false };
    S.project = project;
    const saved = !!project.id && P.projects.some(p => p.id === project.id);
    S.savedId = saved ? project.id : null;
    // An unsaved copy (from the game, an import) takes its id from its name until saved, like a new combatant.
    S.idTouched = saved;
    S.selected = (project.components.find(c => c.type === 'body') || project.components[0] || {}).uid || null;
    S.clip = 0; S.time = 0; S.abilityClip = -1;
    $('nameInput').value = project.name || '';
    $('idInput').value = project.id || '';
    $('idInput').disabled = false;
    rebuild();
    resetHistory();
    renderSlots(); renderInspector(); renderPhysics(); renderProjectList();
    $('saveState').textContent = saved ? (project.publishedAt ? `Saved · uploaded ${project.publishedAt}` : 'Saved') : '';
    uploadLabel();
    renderUsedIn();
    P.fired = false;
    autoFire();
    fitView();
  }
  // Used in: the combatants that fire it in the game (its uploaded copy; one not uploaded yet: the game projectile it
  // started from), and the Forge's combatants that pick it. A pig opens in the Combatants section on a click.
  const usersCache = new Map();
  async function renderUsedIn(fresh) {
    const box = $('projUsedIn');
    const proj = S.project;
    const name = proj.published || proj.source || '';
    if (!name) { box.replaceChildren(h('span', { class: 'dim' }, 'Used in: nothing yet (upload it, then pick it for an attack or weapon)')); return; }
    if (fresh) usersCache.delete(name);
    let list = usersCache.get(name);
    if (!list) {
      box.replaceChildren(h('span', { class: 'dim' }, 'Used in: …'));
      try { list = await api('/api/projectile_users/' + encodeURIComponent(name)); usersCache.set(name, list); } catch (e) { list = []; }
      if (S.project !== proj) return;
    }
    const prefix = proj.published ? 'Used in:' : `Not uploaded. The game's ${name} is used in:`;
    if (!list.length) { box.replaceChildren(h('b', {}, prefix + ' '), h('span', { class: 'dim' }, 'no combatants')); return; }
    // the same name twice (a pig and its bird2 / bird3 copies): the end of its id tells them apart
    // (the shortest id is the original, shown by its name alone)
    const first = {};
    for (const u of list) if (!first[u.name] || u.id.length < first[u.name].length) first[u.name] = u.id;
    const label = u => first[u.name] !== u.id ? `${u.name} (${u.id.startsWith(first[u.name] + '_') ? u.id.slice(first[u.name].length + 1) : u.id})` : u.name;
    const chip = u => {
      const title = `${u.id}: ${u.how.join(', ')}${u.kind === 'project' ? ' (a Forge combatant)' : u.kind === 'bird' ? ' (a bird)' : ' — click to open it'}`;
      return u.kind === 'pig'
        ? h('button', { class: 'usedChip', title, onclick: async () => { await setMode('combatant'); if (typeof openExisting === 'function') await openExisting(u.id); } }, label(u))
        : h('span', { class: 'usedChip static', title }, label(u));
    };
    box.replaceChildren(h('b', {}, prefix + ' '), ...list.map(chip));
  }
  // Upload to game: the projectile goes to Resources/ForgeProjectiles (ForgeProjectiles.cs flies it), and combatant
  // attacks can pick it from View existing → Projectiles like the game's own.
  function uploadLabel() {
    const up = !!S.project.published;
    $('uploadBtn').disabled = false;
    $('uploadBtn').textContent = up ? 'Update in game' : 'Upload to game';
    $('uploadBtn').title = up ? `Rewrite ${S.project.published} in the game with these edits` : 'Put this projectile into the game so combatant attacks can fire it';
  }
  $('uploadBtn').addEventListener('click', async e => {
    if (!isProj()) return;
    e.stopImmediatePropagation();
    if (!S.project.id) { toast('Give the projectile a name first'); return; }
    if (!S.project.components.some(c => c.physics.spawn === 'fire' && (S.project.slots[c.uid] || { layers: [] }).layers.length)) { toast('Give a fired component some art first'); return; }
    $('uploadBtn').disabled = true;
    try {
      await leave();
      const result = await api('/api/projectile_publish', { id: S.project.id });
      S.project.published = result.project.published;
      S.project.publishedAt = result.project.publishedAt;
      P.uploaded = Date.now();
      if (typeof projectileInfo !== 'undefined') projectileInfo.delete(result.name);
      S.projectiles = await api('/api/projectiles');
      if (S.side === 'game' && S.gameFilter === 'projectiles') renderLibrary();
      $('saveState').textContent = `Saved · uploaded ${S.project.publishedAt}`;
      renderUsedIn(true);
      toast(`Uploaded as ${result.name}${result.variants && result.variants.length ? ` (and its variant${result.variants.length > 1 ? 's' : ''} ${result.variants.join(', ')})` : ''}: combatant attacks can now fire it (View existing → Projectiles). Unity picks it up when it next refreshes.`);
    } catch (err) { toast(err.message); }
    uploadLabel();
  }, true);
  async function leave() {
    clearTimeout(saveTimer);
    await saveNow();
  }
  async function setMode(mode) {
    if (mode === S.mode) return;
    await leave();
    document.querySelectorAll('#modeTabs button').forEach(b => b.classList.toggle('on', b.dataset.mode === mode));
    if (mode === 'projectile') {
      P.combatant = S.project;
      // the library shows View existing → Projectiles in this section; going back restores what it showed
      P.combatantLibrary = { side: S.side, gameFilter: S.gameFilter };
      S.side = 'game'; S.gameFilter = 'projectiles'; S.gameSearch = ''; $('searchInput').value = '';
      S.mode = 'projectile';
      document.body.classList.add('projMode');
      $('projectSelectLabel').textContent = 'Projectile';
      document.querySelector('#sideNav button[data-tab=slots]').textContent = 'Visuals';
      setTab('slots');
      await refreshList();
      const last = P.lastProjectile;
      await openProjectile(last ? (P.projects.some(p => p.id === last.id) ? await api('/api/projectile_project/' + last.id) : last) : await api('/api/projectile_new'));
    } else {
      P.lastProjectile = S.project;
      if (P.combatantLibrary && S.side === 'game' && S.gameFilter === 'projectiles') {
        S.side = P.combatantLibrary.side;
        S.gameFilter = P.combatantLibrary.gameFilter;
        $('searchInput').value = S.side === 'game' ? S.gameSearch || '' : S.search;
      }
      S.mode = 'combatant';
      document.body.classList.remove('projMode');
      $('projectSelectLabel').textContent = 'Combatant';
      document.querySelector('#sideNav button[data-tab=slots]').textContent = 'Slots';
      $('uploadBtn').disabled = false;
      setTab('slots');
      await openProject(P.combatant || blankProject('MinionPig'));
    }
    renderLibrary();  // the projectile cards have an Open button only in this section
  }
  document.querySelectorAll('#modeTabs button').forEach(b => b.addEventListener('click', () => setMode(b.dataset.mode)));

  // The shared editor calls these; in this section they work on projectiles.
  const wrap = (name, fn) => { const orig = window[name]; window[name] = function (...args) { return fn.call(this, orig, ...args); }; };
  for (const name of ['renderTooltip', 'renderAbilities', 'renderStats', 'renderBase']) wrap(name, (orig, ...args) => isProj() ? undefined : orig(...args));
  wrap('neededTargets', (orig, ...args) => isProj() ? 1 : orig(...args));
  wrap('saveNow', async (orig, ...args) => {
    await orig(...args);
    if (isProj() && S.project.id) await refreshList();
  });
  wrap('renderProjectList', (orig, ...args) => {
    if (!isProj()) return orig(...args);
    const saved = P.projects.some(p => p.id === S.project.id);
    // only projectiles you changed (a game projectile only opened, or a new one only named, stays out), and the open one
    const shown = P.projects.filter(p => p.edited !== false || p.id === S.project.id);
    $('projectSelect').replaceChildren(h('option', { value: '', selected: !saved }, saved ? '—' : 'Unsaved'),
      ...shown.map(p => h('option', { value: p.id, selected: p.id === S.project.id }, p.name || p.id)));
  });
  wrap('setTab', (orig, tab) => {
    if (!isProj()) { $('tab-pphysics').hidden = true; return orig(tab); }
    if (tab === 'abilities' || tab === 'stats') tab = 'slots';
    document.querySelectorAll('#sideNav button').forEach(b => b.classList.toggle('on', b.dataset.tab === tab));
    for (const t of ['slots', 'abilities', 'stats', 'pphysics']) $('tab-' + t).hidden = t !== tab;
    if (tab === 'pphysics') { renderPhysics(); autoFire(); if (!targetOnScreen()) fitView(); } else fitView();
  });
  wrap('stepHistory', async (orig, ...args) => {
    await orig(...args);
    if (isProj()) { rebuild(); renderSlots(); renderInspector(); renderPhysics(); }
  });
  // While firing (Physics tab) the side-by-side edit layout is replaced by the shot.
  wrap('collectDraw', (orig, ...args) => {
    // (add-ons are drawn on the shot's pieces then, not from the edit layout's lists)
    if (isProj() && !$('tab-pphysics').hidden) { S.anchors = []; S.beamDraw = []; S.bellDraw = []; S.sparkDraw = []; return []; }
    return orig(...args);
  });
  wrap('fitView', (orig, ...args) => {
    orig(...args);
    if (!isProj() || $('tab-pphysics').hidden) return;
    // keep the launcher in view with the targets
    const r = canvas.getBoundingClientRect();
    const [x, y] = apply(worldMatrix(), P.origin.x, P.origin.y);
    if (x < 30 || x > r.width - 30 || y < 30 || y > r.height - 30) { S.view.x += r.width * 0.65 - x; S.view.y += r.height * 0.55 - y; }
  });
  wrap('renderInspector', (orig, ...args) => {
    orig(...args);
    if (!isProj()) return;
    const c = comp(S.selected), head = document.querySelector('#inspector h3');
    if (c && head) head.textContent = c.name + (S.project.slots[c.uid] && S.project.slots[c.uid].hidden ? ' (hidden)' : '');
    // a game effect has no art of its own: which effect it plays, to change or see
    if (c && c.type === 'effect') {
      const p = c.physics;
      $('inspector').replaceChildren(h('h3', {}, c.name),
        h('div', { class: 'row fxPickRow' },
          p.effect ? h('img', { src: `/fxicon/${encodeURIComponent(p.effect)}`, alt: '', class: 'fxIcon' }) : null,
          h('span', { class: 'grow', title: p.effect || '' }, p.effect ? fxLabel(p.effect) : 'No effect picked yet'),
          p.effect ? h('button', { title: 'Play it once on the canvas', onclick: () => previewGameEffect(p.effect) }, 'Play') : null,
          h('button', { onclick: () => pickEffect(p.effect, name => { p.effect = name; loadFx(name); touch(); renderSlots(); renderInspector(); renderPhysics(); autoFire(); }, true) }, p.effect ? 'Change…' : 'Pick…')),
        h('p', { class: 'dim note' }, 'One of the game\'s effects, played where the shot fires, hits, bounces or stops, or along what it trails (Physics tab). Drag another one here from View existing → Effects to swap it.'));
    }
  });
  // Front/back pairs and weapon art belong to combatants: art dropped here is one layer.
  wrap('assign', (orig, item, part, slotKey, joined) => orig(item, part, slotKey, isProj() ? false : joined));

  /* ---------------------------------------------------------------- the components list (Visuals tab) */

  wrap('renderSlots', (orig, ...args) => {
    if (!isProj()) return orig(...args);
    const list = S.project.components;
    // a game effect is picked from the game's effects (or dragged in from View existing → Effects)
    const add = kind => kind === 'effect' ? pickEffect('', name => addComponent('effect', { effect: name }), true) : addComponent(kind);
    const row = (c, i) => {
      const slot = S.project.slots[c.uid] || { layers: [] };
      const shown = slot.layers.filter(l => !l.hidden).slice(-1)[0];
      const fx = c.type === 'effect';
      const thumb = fx ? (c.physics.effect ? `background-image:url("/fxicon/${encodeURIComponent(c.physics.effect)}")` : '') : shown ? `background-image:url("${spriteUrl(shown.src)}")` : '';
      return h('div', { class: 'compRow slotRow' + (S.selected === c.uid ? ' sel' : '') + (slot.hidden ? ' off' : ''), 'data-slot': c.uid, onclick: () => selectSlot(c.uid) },
        h('div', { class: 'slotThumb', style: thumb }),
        h('div', {}, h('input', { value: c.name, 'aria-label': 'Component name', onclick: ev => ev.stopPropagation(), oninput: ev => { c.name = ev.target.value; touch(); renderPhysics(); } }),
          h('div', { class: 'kind' }, fx ? `${KINDS.effect} · ${c.physics.effect ? fxLabel(c.physics.effect) : 'none picked: drop one from View existing → Effects'}`
            : `${KINDS[c.type] || c.type} · ${slot.layers.length ? slot.layers.length + ' layer' + (slot.layers.length > 1 ? 's' : '') : 'no art yet: drop some here'}`)),
        h('div', { class: 'slotActions' },
          ...slotClipButtons(c.uid, slot.layers),
          h('button', { title: 'Move up', disabled: i === 0, onclick: ev => { ev.stopPropagation(); list.splice(i - 1, 0, list.splice(i, 1)[0]); rebuild(); touch(); renderSlots(); renderPhysics(); } }, '↑'),
          h('button', { title: slot.hidden ? 'Show it' : 'Hide it (it isn\'t drawn or fired)', onclick: ev => { ev.stopPropagation(); slot.hidden = !slot.hidden; touch(); renderSlots(); renderInspector(); } }, slot.hidden ? 'Show' : 'Hide'),
          list.length > 1 ? h('button', { class: 'danger', title: 'Remove this component', onclick: ev => {
            ev.stopPropagation();
            list.splice(i, 1);
            delete S.project.slots[c.uid];
            for (const o of list) if (o.physics.of === c.uid) o.physics.of = '';
            rebuild(); touch(); renderSlots(); renderInspector(); renderPhysics();
          } }, '×') : null));
    };
    $('projComponents').replaceChildren(
      h('div', { class: 'row between' }, h('h3', {}, 'Components'), h('span', { class: 'dim' }, 'Drop art on a component, here or on the canvas')),
      ...list.map(row),
      h('div', { class: 'addRow' }, ...Object.entries(KINDS).map(([k, label]) => h('button', { onclick: () => add(k) }, '+ ' + label))));
    $('slotList').replaceChildren();
    $('emptyHint').textContent = list.some(c => (S.project.slots[c.uid] || { layers: [] }).layers.length || (c.type === 'effect' && c.physics.effect)) ? '' : 'Drag art from the library onto a component. The Physics tab sets how it flies and fires it.';
  });
  // A new component of a kind (extra: physics of its own, like a game effect's effect), spawned from the first fired one.
  function addComponent(kind, extra = {}, of = null) {
    const list = S.project.components;
    const fired = list.find(c => c.physics.spawn === 'fire');
    const base = { body: { spawn: 'fire' }, fired: { spawn: 'launch', life: 0.25, scaleStart: 0.8, scaleEnd: 1.3 }, trail: { spawn: 'trail', life: 0.3, scaleEnd: 0.4 }, impact: { spawn: 'hit', life: 0.4, scaleStart: 0.6, scaleEnd: 1.2 }, bounce: { spawn: 'bounce', life: 0.5, squash: 0.5 }, slowmo: { spawn: 'hit' }, shake: { spawn: 'hit' }, effect: { spawn: 'hit', rate: 8 } }[kind];
    const uid = newUid();
    const physics = { ...defaultPhysics(), ...base, ...extra, of: base.spawn === 'fire' ? '' : (of || (fired ? fired.uid : '')) };
    const name = kind === 'effect' && extra.effect ? fxLabel(extra.effect) : KINDS[kind] + ' ' + (list.filter(c => c.type === kind).length + 1);
    list.push({ uid, name, type: kind, physics });
    S.project.slots[uid] = { layers: [], hidden: false };
    S.selected = uid;
    if (kind === 'effect' && extra.effect) loadFx(extra.effect);
    rebuild(); touch(); renderSlots(); renderInspector(); renderPhysics(); fitView(); autoFire();
    return list[list.length - 1];
  }
  // View existing → Effects: an effect dropped on a game effect component swaps its effect; dropped on another component
  // (it plays where that one hits, or along it when that one isn't fired) or anywhere on the panel or canvas, it's a new one.
  function dropEffect(name, e) {
    document.querySelectorAll('.compRow.target').forEach(r => r.classList.remove('target'));
    if (!isProj()) { toast('Open the Projectiles section and drop it on a projectile\'s components'); return; }
    const el = document.elementFromPoint(e.clientX, e.clientY);
    const row = el && el.closest && el.closest('.compRow');
    const onto = row ? comp(row.dataset.slot) : null;
    if (onto && onto.type === 'effect') {
      // a name it was given from its old effect follows the new one
      if (/^(Game effect \d+|)$/.test(onto.name) || onto.name === fxLabel(onto.physics.effect)) onto.name = fxLabel(name);
      onto.physics.effect = name;
      loadFx(name);
      touch(); renderSlots(); renderInspector(); renderPhysics(); autoFire();
      toast(`${onto.name}: now ${fxLabel(name)}`);
      return;
    }
    if (!el || !(el === canvas || el.closest('#side'))) { toast('Drop it on the components (Slots tab) or on the canvas'); return; }
    // on a fired component: where it hits; on something else that moves (an impact spark, a trail of pieces): along it;
    // otherwise where the first fired component hits
    const fired = onto && onto.physics.spawn === 'fire';
    const along = onto && !fired && trailSources({ uid: '' }).includes(onto);
    const c = addComponent('effect', along ? { effect: name, spawn: 'trail' } : { effect: name }, fired || along ? onto.uid : null);
    const of = comp(c.physics.of);
    toast(`Added ${fxLabel(name)}: it plays ${c.physics.spawn === 'trail' ? 'along' : 'where'} ${of ? of.name : 'the shot'}${c.physics.spawn === 'trail' ? '' : ' hits'} (the Physics tab changes that)`);
  }
  const DEFAULT_PHYSICS = { spawn: 'fire', of: '', count: 1, interval: 0.08, spread: 0, flightTime: 0.25, timing: 'time', velocity: 1500, easing: 'even', arc: 0, arcScale: false, arcDistance: 600, hops: 0, hopHeight: 30,
    align: false, spin: 0, fadeFrom: 0, fadeTo: 0, bounces: 0, bounceArc: 60, bounceDistance: 140, bounceDecay: 0.6, afterSpeed: 1, afterDirection: 'onward', bounceLastOnly: false,
    afterAlign: false, afterSpin: 0, linger: 0, rate: 30, life: 0.4, scaleStart: 1, scaleEnd: 1, fade: true, squash: 0, scatter: 0, gravity: 0,
    trailAlign: false, randomTurn: false, turnMin: 0, turnMax: 360, accel: 0, afterAccel: 0, style: 'pieces', textureMode: 'stretch', alphaKeys: null,
    slowScale: 0.3, slowDuration: 0.5, slowEase: 0.1, slowEaseOut: 0.1, slowScope: 'game',
    shakeStrength: 10, shakeDuration: 0.45, shakeFreq: 6, shakeDir: 'diagonal', shakeFade: true,
    effect: '', fxScale: 1, fxFlip: true,
    stretch: 0, afterStretch: 0, hopSquash: 0, hitSquash: 0, bounceSquash: 0, squashTime: 0.3, stretchEnd: 0 };
  function defaultPhysics() { return { ...DEFAULT_PHYSICS }; }

  /* ---------------------------------------------------------------- the Physics tab */

  const SPAWNS = [['fire', 'Fired from the launcher'], ['launch', 'Where it is fired from:'], ['trail', 'Trails behind'], ['hit', 'Where it hits its target:'], ['bounce', 'Where it bounces:'], ['end', 'Where it stops:']];
  // A fired component's settings come in groups: how it's fired, its flight up to the target, and after the impact.
  // how long a fired shot's flight takes: a set time, or a set velocity (a farther target then takes longer)
  const TIMINGS = [['time', 'Flight time', 'Every shot takes this long, however far its target is.'],
    ['speed', 'Velocity', 'Flies at this speed: a farther target takes longer to reach.']];
  const EASES = [['even', 'Even'], ['accel', 'Speeds up'], ['decel', 'Slows down'], ['ease', 'Eases in and out']];
  const DIRS = [['onward', 'Carries on past it'], ['back', 'Rebounds toward the launcher']];
  const STYLES = [['pieces', 'Separate pieces'], ['ribbon', 'Ribbon (like the game\'s trails)']];
  const TEXMODES = [['stretch', 'Stretched along it'], ['tile', 'Repeats along it']];
  const SCOPES = [['game', 'The whole battle'], ['projectile', 'Only this projectile']];
  const SHAKE_DIRS = [['diagonal', 'Diagonal (like the game\'s shakes)'], ['horizontal', 'Side to side'], ['vertical', 'Up and down'], ['random', 'Every which way']];
  // Each component's settings, in small named sections. A field: [key, label, step | options | 'check', extra], where
  // extra can give a unit (shown after the label), a hint (hover) and `when`: the field only shows when it would do
  // something (a variant's own changes always show, so they can be reset).
  const F = (k, l, s, x = {}) => [k, l, s, x];
  const hops = p => (p.hops || 0) > 0 || !!(p.vary || {}).hops;
  const bounces = p => (p.bounces || 0) > 0 || !!(p.vary || {}).bounces;
  const SIZE_FADE = (start, end) => ({ title: 'Size and fade', fields: [F('scaleStart', start, 0.05, { unit: '×' }), F('scaleEnd', end, 0.05, { unit: '×' }), F('fade', 'Fades out', 'check')] });
  const ROTATION = extra => ({ title: 'Rotation', fields: [...extra, F('randomTurn', 'Random rotation', 'check'),
    F('turnMin', 'From', 5, { unit: '°', when: p => p.randomTurn }), F('turnMax', 'To', 5, { unit: '°', when: p => p.randomTurn }), F('spin', 'Spin', 10, { unit: '°/s' })] });
  const MOTION = { title: 'Motion', fields: [F('scatter', 'Scatter', 1, { hint: 'How far the pieces fly apart, per second' }), F('gravity', 'Gravity', 10, { hint: 'Pulls the pieces down' })] };
  const FIELDS = {
    // nothing drawn: time slows when its shot fires, hits, bounces or stops (ForgeSlowMotion / the runner's own clock)
    slowmo: [{ title: 'Slow motion', fields: [F('slowScope', 'Slows', SCOPES, { wide: true }), F('slowScale', 'Time scale', 0.05, { hint: '1 = normal speed' }),
      F('slowDuration', 'Lasts', 0.05, { unit: 's' }), F('slowEase', 'Ease in', 0.05, { unit: 's' }), F('slowEaseOut', 'Ease out', 0.05, { unit: 's' })] }],
    // nothing drawn: the camera shakes when its shot fires, hits, bounces or stops, or the whole time what it trails is moving (ForgeCameraShake)
    shake: [{ title: 'Camera shake', fields: [F('shakeDir', 'Direction', SHAKE_DIRS, { wide: true }), F('shakeStrength', 'Strength', 1, { hint: 'The game\'s Medium shake = 10' }),
      F('shakeDuration', 'Dies away over', 0.05, { unit: 's' }), F('shakeFreq', 'Swings', 0.5, { unit: '/s' }), F('shakeFade', 'Fades out', 'check')] }],
    // nothing of its own drawn: one of the game's effect prefabs plays where its shot fires, hits, bounces or stops, or
    // every 1/rate s along what it trails (ForgeProjectileRunner.PlayEffects)
    effect: [{ title: 'Game effect', fields: [F('rate', 'Per second', 0.5, { hint: 'How often it plays along what it trails', when: p => p.spawn === 'trail' }),
      F('fxScale', 'Size', 0.05, { unit: '×' }), F('fxFlip', 'Flips when the shot flies left', 'check', { hint: 'As the game mirrors the pigs\' effects' })] }],
    fire: [
      { title: 'Firing', fields: [F('count', 'How many', 1, { hint: 'Above 1, the shots aim at the targets in turn' }), F('interval', 'Gap between', 0.01, { unit: 's' }),
        F('spread', 'Spread', 1, { unit: '°', hint: 'Fans the shots out around the line to their target' })] },
      // timing draws the Flight time / Velocity choice with the chosen value in one box (inTiming: drawn there, not on their own)
      { title: 'Flight', fields: [F('timing', 'Flight duration', 'timing', { wide: true }),
        F('flightTime', 'Flight time', 0.01, { unit: 's', inTiming: true, when: p => p.timing !== 'speed' }),
        F('velocity', 'Velocity', 10, { unit: 'units/s', inTiming: true, when: p => p.timing === 'speed' }),
        F('easing', 'Speed curve', EASES, { wide: true }), F('accel', 'Acceleration', 50, { unit: '/s²' }),
        F('arc', 'Arc height', 1), F('arcScale', 'Arc grows with distance', 'check', { hint: 'A farther target gets a higher arc (same shape), a nearer one a lower arc' }),
        F('arcDistance', 'Arc height is for a shot', 10, { unit: 'units far', when: p => p.arcScale, hint: 'At this distance the arc is exactly the height above; twice as far, twice as high' }),
        F('spin', 'Spin', 10, { unit: '°/s' }), F('align', 'Turns along its path', 'check')] },
      { title: 'Bounces in flight', fields: [F('hops', 'Bounces', 1, { hint: 'Skips along the way to the target' }), F('hopHeight', 'Height', 1, { when: hops })] },
      { title: 'Fading out', fields: [F('fadeFrom', 'Starts at', 0.05, { unit: 'of flight', hint: '0-1 of the flight' }),
        F('fadeTo', 'Gone at', 0.05, { unit: 'of flight', hint: '0-1 of the flight; 0 = it reaches the target' })] },
      { title: 'After impact', note: p => p.fadeTo > 0 ? 'It fades out before reaching the target, so nothing here happens.' : null,
        fields: [F('bounces', 'Bounces', 1), F('afterDirection', 'Direction', DIRS, { wide: true, when: bounces }), F('bounceArc', 'Height', 1, { when: bounces }),
          F('bounceDistance', 'Distance', 1, { when: bounces }), F('bounceDecay', 'Each bounce', 0.05, { unit: '×', when: bounces, hint: 'Each bounce is this much the height and distance of the one before' }),
          F('afterSpeed', 'Speed', 0.05, { unit: '× flight', when: bounces }), F('afterAccel', 'Acceleration', 50, { unit: '/s²', when: bounces }),
          F('afterSpin', 'Spin', 10, { unit: '°/s', when: bounces }), F('afterAlign', 'Turns along its bounces', 'check', { when: bounces }),
          F('bounceLastOnly', 'Bounces only after a ricochet\'s last target', 'check', { when: bounces,
            hint: 'When the attack ricochets, the shot flies on from each target it hits and bounces only after the last one. Off: it bounces after every target' }),
          F('linger', 'Stays for', 0.05, { unit: 's', hint: 'How long it stays where it stops' })] },
      // longer and thinner along its path the faster it goes; flattened where it touches down, springing back with a wobble
      { title: 'Squash and stretch', fields: [F('stretch', 'Stretch in flight', 0.05, { unit: '× speed' }), F('afterStretch', 'Stretch bouncing', 0.05, { unit: '× speed', when: bounces }),
        F('hitSquash', 'Squash on impact', 0.05, { hint: '0-1' }), F('hopSquash', 'Squash in-flight bounces', 0.05, { hint: '0-1', when: hops }),
        F('bounceSquash', 'Squash on bounces', 0.05, { hint: '0-1', when: bounces }), F('squashTime', 'Springs back over', 0.05, { unit: 's' })] }],
    ribbon: [{ title: 'Look', fields: [F('style', 'Look', STYLES, { wide: true }), F('textureMode', 'Texture', TEXMODES, { wide: true })] },
      { title: 'Shape', fields: [F('life', 'Lasts', 0.05, { unit: 's' }), F('scaleStart', 'Width at the shot', 0.05, { unit: '×' }),
        F('scaleEnd', 'Width at the tail', 0.05, { unit: '×' }), F('fade', 'Fades out', 'check')] }],
    trail: [{ title: 'Pieces', fields: [F('style', 'Look', STYLES, { wide: true }), F('rate', 'Per second', 1), F('life', 'Each lasts', 0.05, { unit: 's' })] },
      SIZE_FADE('Start size', 'End size'), ROTATION([F('trailAlign', 'Turns along the path', 'check')]), MOTION,
      // stretched the way what it follows was going, by how fast (× its speed / its average speed), easing from the start
      // amount to the end amount over the piece's life; squash: flattened as it appears, springing back with a wobble
      { title: 'Squash and stretch', fields: [F('stretch', 'Stretch at start', 0.05, { unit: '× speed', hint: 'Along the path of what it trails' }),
        F('stretchEnd', 'Stretch at end', 0.05, { unit: '× speed' }), F('squash', 'Squash', 0.05, { hint: '0-1: flattened as it appears, springing back' })] }],
    spawned: [{ title: 'Pieces', fields: [F('count', 'How many', 1), F('life', 'Each lasts', 0.05, { unit: 's' })] },
      SIZE_FADE('Start size', 'End size'), ROTATION([]), MOTION,
      { title: 'Squash', fields: [F('squash', 'Squash', 0.05, { hint: '0-1: flattened as it appears, springing back' })] }],
  };
  // Changing these shows or hides other fields.
  const SHAPES_FORM = new Set(['timing', 'arcScale', 'hops', 'bounces', 'fadeTo', 'randomTurn', 'style']);
  // Values that can vary between shots (and between bounces / particles): a ± range beside the value.
  const VARY = new Set(['flightTime', 'velocity', 'arc', 'hops', 'hopHeight', 'spin', 'spread', 'bounces', 'bounceArc', 'bounceDistance', 'bounceDecay',
    'afterSpeed', 'afterSpin', 'linger', 'accel', 'afterAccel', 'life', 'scaleStart', 'scaleEnd', 'scatter', 'gravity', 'count', 'fxScale']);
  // What an air trail can follow: any component with something moving (not a slow motion or a ribbon trail), except
  // itself and components that already follow it (which would loop).
  function trailSources(c) {
    const list = S.project.components, byUid = Object.fromEntries(list.map(o => [o.uid, o]));
    const follows = (o, uid) => { for (let n = 0, x = o; x && n < 50; n++, x = byUid[x.physics.of]) if (x.uid === uid) return true; return false; };
    return list.filter(o => o.uid !== c.uid && o.type !== 'slowmo' && o.type !== 'shake' && o.type !== 'effect' && !(o.physics.spawn === 'trail' && o.physics.style === 'ribbon') && !follows(o, c.uid));
  }
  // Folded cards and sections, for as long as the Forge is open (keyed by component uid, and uid + section title).
  // A section nobody opened or folded starts folded when nothing in it is changed from the defaults (Squash and stretch...).
  const folded = new Map();
  // One line under a card's name: where it comes from and the gist of how it moves.
  function physSummary(c, byUid) {
    const p = c.physics, of = byUid[p.of] ? byUid[p.of].name : '?';
    const where = { fire: 'Fired', launch: 'Where ' + of + ' is fired', trail: 'Trails ' + of, hit: 'Where ' + of + ' hits', bounce: 'Where ' + of + ' bounces', end: 'Where ' + of + ' stops' }[p.spawn] || p.spawn;
    const bits = [where];
    if (c.type === 'slowmo') bits.push('×' + (p.slowScale ?? DEFAULT_PHYSICS.slowScale) + ' for ' + (p.slowDuration ?? DEFAULT_PHYSICS.slowDuration) + 's');
    else if (c.type === 'shake') bits.push('strength ' + (p.shakeStrength ?? DEFAULT_PHYSICS.shakeStrength));
    else if (c.type === 'effect') { bits.push(p.effect ? fxLabel(p.effect) : 'no effect picked'); if (p.spawn === 'trail') bits.push((p.rate ?? 8) + '/s'); }
    else if (p.spawn === 'fire') {
      if ((p.count || 1) > 1) bits[0] += ' ×' + p.count;
      bits.push(p.timing === 'speed' ? (p.velocity ?? DEFAULT_PHYSICS.velocity) + '/s' : (p.flightTime ?? DEFAULT_PHYSICS.flightTime) + 's flight');
      if (p.arc) bits.push('arc ' + p.arc + (p.arcScale ? ' per ' + (p.arcDistance || DEFAULT_PHYSICS.arcDistance) : ''));
      if (p.bounces) bits.push(Math.round(p.bounces) + ' bounce' + (Math.round(p.bounces) === 1 ? '' : 's'));
    } else if (p.spawn === 'trail') bits.push(p.style === 'ribbon' ? 'ribbon' : (p.rate ?? DEFAULT_PHYSICS.rate) + '/s');
    else if ((p.count || 1) > 1) bits.push('×' + p.count);
    return bits.join(' · ');
  }
  // Switching between a set flight time and a set velocity keeps the shot at the first target as it is: the new value
  // comes from the old one over the launcher-to-target distance (and the same for its ± range).
  function switchTiming(p, to) {
    if ((p.timing || 'time') === to) return;
    const t = targets()[0], dist = t ? Math.max(1, Math.hypot(t.x - P.origin.x, t.y - P.origin.y)) : 600;
    const ft = Math.max(0.02, p.flightTime ?? DEFAULT_PHYSICS.flightTime), vel = Math.max(1, p.velocity ?? DEFAULT_PHYSICS.velocity);
    const vary = { ...(p.vary || {}) };
    if (to === 'speed') {
      p.velocity = Math.round(dist / ft);
      if (vary.flightTime) vary.velocity = Math.round(p.velocity * Math.min(0.9, vary.flightTime / ft));
    } else {
      p.flightTime = Math.round(dist / vel * 100) / 100 || 0.02;
      if (vary.velocity) vary.flightTime = Math.round(p.flightTime * Math.min(0.9, vary.velocity / vel) * 100) / 100;
    }
    p.vary = vary;
  }
  function renderPhysics() {
    if (!isProj()) return;
    const list = S.project.components;
    const fired = list.filter(c => c.physics.spawn === 'fire');
    const byUid = Object.fromEntries(list.map(o => [o.uid, o]));
    // a variant: what its parent has, to mark (and reset) the settings it changes
    const vp = S.project.variantParent;
    const same = (a, b) => JSON.stringify(a ?? null) === JSON.stringify(b ?? null) || (typeof a === 'number' && typeof b === 'number' && Math.abs(a - b) < 1e-6);
    const multi = list.length > 1;
    $('physicsForm').replaceChildren(
      variantRow(),
      h('p', { class: 'dim note' }, 'Press Fire (above the canvas). Drag the launcher and the targets to aim; the Targets buttons set how many there are.'),
      multi ? h('div', { class: 'physFoldAll' },
        h('button', { onclick: () => { list.forEach(c => folded.set(c.uid, false)); renderPhysics(); } }, 'Expand all'),
        h('button', { onclick: () => { list.forEach(c => folded.set(c.uid, true)); renderPhysics(); } }, 'Collapse all')) : null,
      ...list.map(c => {
        const p = c.physics;
        const theirs = vp && vp.components[c.uid] ? vp.components[c.uid].physics : null;
        // the parent's value, and whether this variant changes it
        const parentVal = key => theirs ? theirs[key] ?? DEFAULT_PHYSICS[key] : undefined;
        const own = key => !!theirs && !same(p[key] ?? DEFAULT_PHYSICS[key], parentVal(key));
        const ownVary = key => !!theirs && !same((p.vary || {})[key] || 0, (theirs.vary || {})[key] || 0);
        const isOwn = key => own(key) || (VARY.has(key) && ownVary(key));
        const resetBtn = (key, vary) => h('button', { class: 'iconBtn resetOwn', title: `Back to ${vp.name}'s ${vary ? '± range' : 'value'}`, 'aria-label': 'Back to the parent\'s setting',
          onclick: ev => { ev.preventDefault(); if (vary) { p.vary = { ...(p.vary || {}) }; const v = (theirs.vary || {})[key]; if (v) p.vary[key] = v; else delete p.vary[key]; } else p[key] = JSON.parse(JSON.stringify(parentVal(key))); changed(); renderPhysics(); } }, '↺');
        const mark = (el, key) => { if (!isOwn(key)) return el; el.classList.add('ownSetting'); el.title = `This variant's own setting (${vp.name} has ${JSON.stringify(parentVal(key))}${VARY.has(key) && ownVary(key) ? ', ± ' + ((theirs.vary || {})[key] || 0) : ''})`; el.append(resetBtn(key, !own(key))); return el; };
        const changed = () => { touch(); autoFire(); };
        const spawnSel = h('select', { 'aria-label': 'Where it comes from', onchange: ev => {
          p.spawn = ev.target.value;
          // only an air trail can follow a component that isn't fired
          if (p.spawn !== 'fire' && p.spawn !== 'trail' && p.of && !fired.some(f => f.uid === p.of)) p.of = '';
          if (p.spawn !== 'fire' && !p.of && fired[0]) p.of = fired[0].uid;
          changed(); renderPhysics();
        } },
          ...SPAWNS.filter(([k]) => (c.type !== 'slowmo' || (k !== 'fire' && k !== 'trail')) && ((c.type !== 'shake' && c.type !== 'effect') || k !== 'fire')).map(([k, label]) => h('option', { value: k, selected: p.spawn === k }, label)));
        const sources = p.spawn === 'trail' ? trailSources(c) : fired.filter(f => f.uid !== c.uid);
        const ofSel = p.spawn === 'fire' ? null : h('select', { 'aria-label': 'Of which component', onchange: ev => { p.of = ev.target.value; changed(); renderPhysics(); } },
          h('option', { value: '' }, p.spawn === 'trail' ? '— pick a component —' : '— pick a fired component —'),
          ...sources.map(f => h('option', { value: f.uid, selected: p.of === f.uid }, f.name + (p.spawn === 'trail' && f.physics.spawn !== 'fire' ? ' (each piece)' : ''))));
        // a re-render keeps the form in step when a change shows or hides fields, or (in a variant) marks it
        const after = key => { if (vp || SHAPES_FORM.has(key)) renderPhysics(); };
        const name = (label, unit) => h('span', { class: 'propLabel' }, label, unit ? h('small', {}, ' ' + unit) : null);
        const rawField = ([key, label, step, x]) => {
          if (step === 'timing') return timingBox(label);
          if (step === 'check') return h('label', { class: 'prop check', title: x.hint || null }, name(label),
            h('input', { type: 'checkbox', checked: !!p[key], onchange: ev => { p[key] = ev.target.checked; changed(); after(key); } }));
          if (Array.isArray(step)) return h('label', { class: 'prop' + (x.wide ? ' wide' : ''), title: x.hint || null }, name(label, x.unit),
            h('select', { onchange: ev => { p[key] = ev.target.value; changed(); after(key); } }, ...step.map(([v, l]) => h('option', { value: v, selected: (p[key] || step[0][0]) === v }, l))));
          return h('label', { class: 'prop', title: x.hint || null }, name(label, x.unit), h('span', { class: 'varyRow' + (VARY.has(key) ? '' : ' single') },
            h('input', { type: 'number', step, value: p[key] ?? DEFAULT_PHYSICS[key] ?? 0, 'aria-label': label, oninput: ev => { p[key] = num(ev.target.value, p[key]); changed(); }, onchange: () => after(key) }),
            VARY.has(key) ? h('span', { class: 'pm' }, '±') : null, VARY.has(key) ? h('input', { type: 'number', class: 'vary', step, min: 0, value: (p.vary || {})[key] || 0, title: '± random range: each shot (and each bounce) picks a value this far either side',
              'aria-label': label + ' ± range', oninput: ev => { p.vary = { ...(p.vary || {}) }; const v = Math.abs(num(ev.target.value, 0)); if (v) p.vary[key] = v; else delete p.vary[key]; changed(); }, onchange: () => after(key) }) : null));
        };
        const field = spec => mark(rawField(spec), spec[0]);
        const shows = ([key, , , x]) => !x.when || x.when(p) || isOwn(key);
        // Flight duration: a two-way switch, the chosen mode's value under it, and what that mode means.
        const timingBox = title => {
          const mode = p.timing === 'speed' ? 'speed' : 'time';
          const seg = h('span', { class: 'seg', role: 'radiogroup', 'aria-label': title }, ...TIMINGS.map(([v, l]) => h('button', {
            type: 'button', role: 'radio', 'aria-checked': String(v === mode), class: v === mode ? 'on' : '',
            onclick: ev => { ev.preventDefault(); if (v === mode) return; switchTiming(p, v); p.timing = v; changed(); renderPhysics(); } }, l)));
          const valueSpec = sections.flatMap(s => s.fields).find(f => f[3].inTiming && f[3].when(p));
          return h('div', { class: 'timingBox' },
            mark(h('div', { class: 'prop' }, h('span', { class: 'propLabel' }, title), seg), 'timing'),
            valueSpec ? field(valueSpec) : null,
            h('p', { class: 'timingNote' }, TIMINGS.find(t => t[0] === mode)[2]));
        };
        const changedFromDefault = ([key]) => !same(p[key] ?? DEFAULT_PHYSICS[key], DEFAULT_PHYSICS[key]) || !!(p.vary || {})[key];
        const sections = FIELDS[c.type === 'slowmo' || c.type === 'shake' || c.type === 'effect' ? c.type : p.spawn === 'fire' ? 'fire' : p.spawn === 'trail' ? (p.style === 'ribbon' ? 'ribbon' : 'trail') : 'spawned'];
        const section = sec => {
          const fields = sec.fields.filter(shows), id = c.uid + '|' + sec.title;
          const n = sec.fields.filter(f => f[3].when ? shows(f) : true).filter(changedFromDefault).length;
          const open = folded.has(id) ? !folded.get(id) : (n > 0 || sec.title !== 'Squash and stretch');
          const note = sec.note && sec.note(p);
          return h('details', { class: 'physSection', open, ontoggle: ev => folded.set(id, !ev.target.open) },
            h('summary', {}, sec.title, n ? h('span', { class: 'physCount', title: n + ' changed from the defaults' }, n) : null),
            note ? h('p', { class: 'warnNote' }, note) : null,
            h('div', { class: 'props' }, ...fields.filter(f => !f[3].inTiming).map(field)));
        };
        const missing = p.spawn !== 'fire' && !p.of;
        return h('details', { class: 'physCard', open: !folded.get(c.uid), ontoggle: ev => folded.set(c.uid, !ev.target.open) },
          h('summary', {},
            h('span', { class: 'physTitle' }, h('b', {}, c.name), h('span', { class: 'pill' }, KINDS[c.type] || c.type), vp && !theirs ? h('span', { class: 'ownTag' }, 'only in this variant') : null),
            h('span', { class: 'physSummary' + (missing ? ' warnNote' : '') }, missing ? 'Not linked to a component yet' : physSummary(c, byUid))),
          c.type === 'effect' ? h('div', { class: 'physSpawn fxPickRow' }, h('span', { class: 'propLabel' }, 'Effect'),
            p.effect ? h('img', { src: `/fxicon/${encodeURIComponent(p.effect)}`, alt: '', class: 'fxIcon' }) : null,
            h('span', { class: 'grow', title: p.effect || '' }, p.effect ? fxLabel(p.effect) : 'none picked'),
            h('button', { onclick: ev => { ev.preventDefault(); pickEffect(p.effect, name => { p.effect = name; loadFx(name); changed(); renderSlots(); renderPhysics(); }, true); } }, p.effect ? 'Change…' : 'Pick…'),
            vp && theirs && theirs.effect !== p.effect ? h('button', { class: 'iconBtn resetOwn', title: `Back to ${vp.name}'s effect`, onclick: ev => { ev.preventDefault(); p.effect = theirs.effect; changed(); renderSlots(); renderPhysics(); } }, '↺') : null) : null,
          h('div', { class: 'physSpawn' }, h('span', { class: 'propLabel' }, 'Comes from'), spawnSel, ofSel),
          missing ? h('span', { class: 'warnNote' }, p.spawn === 'trail' ? 'Pick which component it trails behind.' : 'Pick which fired component it comes from.') : null,
          ...sections.map(section));
      }));
  }

  // Variant of: links this projectile to another one. It then follows that one, keeping only the settings it changes
  // (what it doesn't have, like settings added to the Forge later, comes from there too); none makes it its own again.
  function variantRow() {
    const me = S.project.id;
    const byId = Object.fromEntries(P.projects.map(x => [x.id, x]));
    // not itself, nor one of its own variants (that would go round in a loop)
    const below = id => { for (let n = 0, x = byId[id]; x && n < 50; n++, x = byId[x.variantOf]) if (x.id === me) return true; return false; };
    const choices = P.projects.filter(x => x.id !== me && !below(x.id));
    const vp = S.project.variantParent;
    const sel = h('select', { 'aria-label': 'Variant of', onchange: async ev => {
      const id = ev.target.value;
      if (!me) { toast('Give the projectile a name first'); ev.target.value = S.project.variantOf || ''; return; }
      if (id && !confirm(`Make this a variant of ${(byId[id] || {}).name || id}?\n\nIt keeps the settings where it differs from it now, and follows it in everything else, including settings it doesn't have yet (like the squash and stretch ones).`)) { ev.target.value = S.project.variantOf || ''; return; }
      if (id) S.project.variantOf = id; else { delete S.project.variantOf; delete S.project.overrides; delete S.project.variantParent; }
      await leave();
      await refreshList();
      await openProjectile(await api('/api/projectile_project/' + me));
      toast(id ? `Now a variant of ${(byId[id] || {}).name || id}` : 'Now a projectile of its own');
    } }, h('option', { value: '' }, '— none (its own) —'), ...choices.map(x => h('option', { value: x.id, selected: x.id === S.project.variantOf }, x.name || x.id)));
    return h('div', { class: 'variantRow' }, h('label', {}, 'Variant of ', sel),
      vp ? h('span', { class: 'dim note' }, `Follows ${vp.name}; the settings it changes are marked (↺ takes ${vp.name}'s back).`) : null);
  }

  /* ---------------------------------------------------------------- the simulation */

  // A tiny repeatable random number per (component, shot, particle), so scatter looks the same every time.
  const rand = (a, b, c) => { const x = Math.sin(a * 127.1 + b * 311.7 + c * 74.7) * 43758.5453; return x - Math.floor(x); };
  const lerp = (a, b, t) => a + (b - a) * t;
  // A physics value with its ± variation picked for one shot (k) and sub-part (i, e.g. the bounce), repeatable per Fire.
  const KEYSEED = {};
  const keySeed = key => KEYSEED[key] ??= [...key].reduce((a, ch) => (a * 31 + ch.charCodeAt(0)) % 9973, 7);
  function pv(p, key, ci, k, i = 0) {
    const base = p[key] ?? DEFAULT_PHYSICS[key] ?? 0, r = (p.vary || {})[key] || 0;
    return r ? base + (rand(ci * 13.1 + P.seed * 0.0137, k * 7.3 + i * 1.91, keySeed(key)) * 2 - 1) * r : base;
  }
  // Every fired shot of a component: its path through time, and its hit, bounce and end events.
  const EASE = {
    even: u => u, accel: u => u * u, decel: u => 1 - (1 - u) * (1 - u), ease: u => u * u * (3 - 2 * u),
  };
  const ease = (p, u) => (EASE[p.easing] || EASE.even)(Math.max(0, Math.min(1, u)));
  // The time (0-1 of the flight) at which the eased flight reaches a point (0-1 of the path).
  // Constant acceleration over a fixed flight time: the shot starts slower and ends faster (or the reverse), k = aT²/2D.
  const accelMap = (f, s) => f.accelK ? (1 - f.accelK) * s + f.accelK * s * s : s;
  const progress = (f, u) => accelMap(f, ease(f.c.physics, u));
  const uneased = (f, s) => { let lo = 0, hi = 1; for (let i = 0; i < 30; i++) { const m = (lo + hi) / 2; if (progress(f, m) < s) lo = m; else hi = m; } return (lo + hi) / 2; };
  // A point s (0-1) along the flight: the straight line, the arc, and the in-flight bounces (it touches down between hops).
  function flightPoint(f, s) {
    const hops = f.hopsN;
    const hop = hops > 0 ? f.hopHeight * Math.abs(Math.sin(Math.PI * hops * s)) : 0;
    return { x: lerp(f.origin.x, f.end.x, s), y: lerp(f.origin.y, f.end.y, s) + f.arc * 4 * s * (1 - s) + hop };
  }
  // Every fired shot of a component: its flight, its bounces after the impact, and its events (launch, in-flight bounces,
  // hit, bounces after, end).
  let noLaunch = false;  // set by simulateWith for ricochet hops
  let flyOn = false;  // set by simulateWith for a shot a ricochet hop leaves from (not the chain's last)
  function flights(c, ci, list, origin) {
    const p = c.physics, out = [];
    const n = Math.max(1, Math.round(pv(p, 'count', ci, 0)));
    for (let k = 0; k < n; k++) {
      const v = (key, i) => pv(p, key, ci, k, i);
      const tgt = list[k % list.length];
      // spread fans the shots out around the line to their target; its ± range aims each shot off by up to that many degrees
      const jitter = (p.vary || {}).spread ? v('spread') - (p.spread || 0) : 0;
      const ang = ((k - (n - 1) / 2) * (p.spread || 0) + jitter) * Math.PI / 180;
      const dx = tgt.x - origin.x, dy = tgt.y - origin.y;
      const end = { x: origin.x + dx * Math.cos(ang) - dy * Math.sin(ang), y: origin.y + dx * Math.sin(ang) + dy * Math.cos(ang) };
      // a set flight time, or a set velocity: then a farther target takes longer
      const reach = Math.max(1, Math.hypot(end.x - origin.x, end.y - origin.y));
      const t0 = k * (p.interval || 0), T = Math.max(0.02, p.timing === 'speed' ? reach / Math.max(1, v('velocity') || DEFAULT_PHYSICS.velocity) : v('flightTime') || 0.25);
      const dir = Math.sign(end.x - origin.x) || -1;
      const speed = Math.hypot(end.x - origin.x, end.y - origin.y) / T;
      const gone = p.fadeTo > 0 ? Math.min(1, p.fadeTo) : 0;
      // the arc height, or (grows with distance) the height for a shot arcDistance far, scaled by how far this one flies
      const arc = p.arcScale ? v('arc') * reach / Math.max(1, p.arcDistance || DEFAULT_PHYSICS.arcDistance) : v('arc');
      const f = { c, ci, k, origin, end, t0, T, dir, gone, hops: [], arc, hopHeight: v('hopHeight'), hopsN: Math.max(0, Math.round(v('hops'))),
        spin: v('spin'), afterSpin: v('afterSpin') };
      const dist = Math.max(1, Math.hypot(end.x - origin.x, end.y - origin.y));
      f.accelK = Math.max(-1, Math.min(1, v('accel') * T * T / (2 * dist)));
      // after the impact: on past the target, or back toward the launcher, at its own speed
      const away = p.afterDirection === 'back' ? -dir : dir;
      f.away = away;
      const after = Math.max(0.05, v('afterSpeed')) * speed;
      let at = { ...end }, t = t0 + T, decay = 1;
      const afterAccel = v('afterAccel');
      // a shot that ricochets on from its target doesn't bounce off it when its bounces are for the last target only
      if (!gone && !(flyOn && p.bounceLastOnly)) {
        for (let i = 0, nb = Math.max(0, Math.round(v('bounces'))); i < nb; i++) {
          // each bounce picks its own distance and height within their ranges
          const d = Math.max(0, v('bounceDistance', i + 1)) * decay, hgt = Math.max(0, v('bounceArc', i + 1)) * decay;
          decay *= Math.max(0, v('bounceDecay', i + 1));
          // speeding up or slowing down after the hit (never below a twentieth of its speed)
          const sp = Math.max(after * 0.05, after + afterAccel * (t - t0 - T));
          const dur = Math.max(0.06, d / sp * 1.6);
          f.hops.push({ from: { ...at }, to: { x: at.x + away * d, y: at.y }, h: hgt, t, dur });
          at = { x: at.x + away * d, y: at.y };
          t += dur;
        }
      }
      // the fired effect faces the shot, like the body art (drawn for flying toward the enemy side)
      // a ricochet hop (Ricochet.Launch) is the same shot flying on, so it has no fired (launch) pieces
      f.events = noLaunch ? [] : [{ kind: 'launch', x: origin.x, y: origin.y, t: t0, rot: Math.atan2(end.y - origin.y, end.x - origin.x) - Math.atan2(0, dir) }];
      const hopsInFlight = f.hopsN;
      for (let j = 1; j < hopsInFlight; j++) {
        const sj = j / hopsInFlight;
        if (gone && sj >= gone) break;
        const q = flightPoint(f, sj);
        f.events.push({ kind: 'bounce', x: q.x, y: q.y, t: t0 + uneased(f, sj) * T });
      }
      if (!gone) f.events.push({ kind: 'hit', x: end.x, y: end.y, t: t0 + T });
      f.hops.forEach(hp => f.events.push({ kind: 'bounce', x: hp.to.x, y: hp.to.y, t: hp.t + hp.dur }));
      f.stopT = gone ? t0 + uneased(f, gone) * T : t;
      const stopAt = gone ? flightPoint(f, gone) : at;
      f.events.push({ kind: 'end', x: stopAt.x, y: stopAt.y, t: f.stopT });
      f.stopAt = stopAt;
      // it stays where it stopped for a while (not when it faded out in flight)
      f.lingerT = gone ? 0 : Math.max(0, v('linger'));
      // where it touches down, for its squash: in-flight bounces and bounces after (the ground: squashed from above),
      // and the impact (squashed along the way it was going)
      f.speed = speed;
      f.squashes = [];
      const sq = (key, t, axis) => { const amt = p[key] || 0; if (amt) f.squashes.push({ t, amt, axis }); };
      for (const ev of f.events) {
        if (ev.kind === 'bounce') sq(ev.t <= t0 + T + 1e-6 ? 'hopSquash' : 'bounceSquash', ev.t, Math.PI / 2);
        else if (ev.kind === 'hit') { const hv = flightAt(f, t0 + T - 0.002).vel; sq('hitSquash', ev.t, Math.atan2(hv[1], hv[0])); }
      }
      f.squashes.sort((a, b) => a.t - b.t);
      out.push(f);
    }
    return out;
  }
  // Spin is set for art flying left (the way projectile art is drawn); flying right the art is mirrored, so it spins the
  // other way too (ForgeProjectiles.SpinSign).
  const spinSign = dir => dir > 0 ? -1 : 1;
  // Its rotation in flight: along its path and/or spinning.
  function flightRot(f, t, vel) {
    const p = f.c.physics;
    let rot = f.spin * spinSign(f.dir) * (t - f.t0) * Math.PI / 180;
    if (p.align) rot += Math.atan2(vel[1], vel[0]) - Math.atan2(0, f.dir);
    return rot;
  }
  function flightAt(f, t) {
    const p = f.c.physics;
    const u = Math.min(1, Math.max(0, (t - f.t0) / f.T)), s = progress(f, u), s2 = progress(f, Math.min(1, u + 0.01));
    const pos = flightPoint(f, s), nx = flightPoint(f, Math.max(s2, s + 1e-4));
    return { pos, vel: [nx.x - pos.x || (f.end.x - f.origin.x), nx.y - pos.y], u };
  }
  // Squash and stretch: a 2×2 matrix [a, b, c, d] (x' = a x + c y, y' = b x + d y) applied in the world after its turn.
  // k1 along the axis at ang, k2 across it.
  const axisDef = (ang, k1, k2) => { const c = Math.cos(ang), s = Math.sin(ang), o = (k1 - k2) * c * s; return [k1 * c * c + k2 * s * s, o, o, k1 * s * s + k2 * c * c]; };
  const mul2 = (A, B) => [A[0] * B[0] + A[2] * B[1], A[1] * B[0] + A[3] * B[1], A[0] * B[2] + A[2] * B[3], A[1] * B[2] + A[3] * B[3]];
  // ForgeProjectiles.Deform does the same: stretched along vel by amount × (speed / its flight speed), keeping its area;
  // then the latest touchdown's squash, wobbling back over squashTime, always onto where it touched down: a ground
  // bounce flattens it straight down, the impact along the way it came into the target.
  function deform(f, t, vel, speed, amount) {
    let D = null;
    if (amount > 0 && speed > 0 && f.speed > 0) { const e = Math.min(3, amount * speed / f.speed); D = axisDef(Math.atan2(vel[1], vel[0]), 1 + e, 1 / (1 + e)); }
    const span = Math.max(0.02, f.c.physics.squashTime ?? 0.3);
    let last = null;
    for (const q of f.squashes || []) if (q.t <= t && t - q.t <= span) last = q;
    if (last) {
      const x = (t - last.t) / span, k = Math.max(0.1, 1 - last.amt * Math.exp(-5 * x) * Math.cos(14 * x));
      const S2 = axisDef(last.axis, k, 1 / k);
      D = D ? mul2(S2, D) : S2;
    }
    return D;
  }
  // Where a shot is at time t, its rotation and opacity; null when it isn't there.
  function shotAt(f, t) {
    const p = f.c.physics;
    if (t < f.t0 || t > f.stopT + f.lingerT) return null;
    const hitT = f.t0 + f.T;
    if (t <= hitT || f.gone) {
      const tt = Math.min(t, f.stopT);
      const { pos, vel, u } = flightAt(f, tt);
      let alpha = 1;
      if (p.fadeTo > 0 && u > (p.fadeFrom || 0)) alpha = Math.max(0, 1 - (u - (p.fadeFrom || 0)) / Math.max(0.001, p.fadeTo - (p.fadeFrom || 0)));
      // its speed now (per second), from where it is a moment later (or earlier, at the end)
      const h = 0.004, ta = Math.max(f.t0, Math.min(tt, f.stopT - h)), a1 = flightAt(f, ta).pos, a2 = flightAt(f, ta + h).pos;
      const speed = t <= f.stopT ? Math.hypot(a2.x - a1.x, a2.y - a1.y) / h : 0;
      return { x: pos.x, y: pos.y, rot: flightRot(f, tt, vel), sx: 1, sy: 1, alpha, def: deform(f, t, vel, speed, p.stretch || 0) };
    }
    // after the impact: its rotation carries on from the moment of the hit
    const atHit = flightAt(f, hitT);
    const rot0 = flightRot(f, hitT, atHit.vel);
    let pos, vel = [f.dir, 0], alpha = 1, speed = 0;
    if (t <= f.stopT && f.hops.length) {
      const hp = f.hops.find(x => t <= x.t + x.dur) || f.hops[f.hops.length - 1];
      const v = Math.min(1, (t - hp.t) / hp.dur);
      pos = { x: lerp(hp.from.x, hp.to.x, v), y: lerp(hp.from.y, hp.to.y, v) + hp.h * 4 * v * (1 - v) };
      vel = [hp.to.x - hp.from.x, hp.h * 4 * (1 - 2 * v)];
      speed = Math.hypot(vel[0], vel[1]) / hp.dur;
    } else {
      pos = f.stopAt;
      // stopped: the way it was going as it came to rest (for its squash)
      const lastHop = f.hops[f.hops.length - 1];
      vel = lastHop ? [lastHop.to.x - lastHop.from.x, -lastHop.h * 4] : atHit.vel;
      if (f.lingerT > 0) alpha = Math.min(1, 2.5 * (1 - (t - f.stopT) / f.lingerT));  // fades over the last part of its stay
    }
    const spun = f.afterSpin * spinSign(f.away) * (Math.min(t, f.stopT) - hitT) * Math.PI / 180;
    const rot = p.afterAlign && t <= f.stopT ? Math.atan2(vel[1], vel[0]) - Math.atan2(0, f.dir) + spun : rot0 + spun;
    return { x: pos.x, y: pos.y, rot, sx: 1, sy: 1, alpha, def: deform(f, t, vel, speed, p.afterStretch || 0) };
  }
  // A trail or effect piece's own value within its ± range.
  function pickOf(p, key, seed, k, salt) {
    const vr = p.vary || {};
    return (p[key] ?? DEFAULT_PHYSICS[key] ?? 0) + (vr[key] ? (rand(seed + P.seed * 0.0137, k, salt) * 2 - 1) * vr[key] : 0);
  }
  // Where a piece left at (x, y) is when it is `age` seconds old, and how it looks; null once it is gone.
  // motion: for a trail piece, the way what it follows was going when it was left ({ ang, ratio: speed / average speed })
  function pieceAt(p, x, y, age, seed, k, turn = 0, motion = null) {
    const own = Math.max(0.02, pickOf(p, 'life', seed, k, 5));
    if (age > own || age < 0) return null;
    const a = Math.min(1, age / own);
    const ang = rand(seed, k, 1) * Math.PI * 2, sp = Math.max(0, pickOf(p, 'scatter', seed, k, 6)) * ((p.vary || {}).scatter ? 1 : 0.5 + rand(seed, k, 2));
    const px = x + Math.cos(ang) * sp * age, py = y + Math.sin(ang) * sp * age - 0.5 * pickOf(p, 'gravity', seed, k, 7) * age * age;
    const sc = lerp(pickOf(p, 'scaleStart', seed, k, 8), pickOf(p, 'scaleEnd', seed, k, 9), a);
    // squash: flattened as it appears, then springing back with a wobble; along the way it moves (its own scatter and
    // fall, else for a trail piece the way what it follows was going), or across its art when it doesn't move
    const q = (p.squash || 0) * Math.exp(-5 * a) * Math.cos(14 * a);
    // a random turn between turnMin and turnMax (degrees; 0-360 by default)
    const randomTurn = p.randomTurn ? ((p.turnMin ?? 0) + rand(seed, k, 3) * ((p.turnMax ?? 360) - (p.turnMin ?? 0))) * Math.PI / 180 : 0;
    const vx = Math.cos(ang) * sp, vy = Math.sin(ang) * sp - pickOf(p, 'gravity', seed, k, 7) * age;
    const moveAng = Math.hypot(vx, vy) > 1e-3 ? Math.atan2(vy, vx) : motion ? motion.ang : null;
    let def = null;
    if (motion && motion.ratio > 0 && (p.stretch || p.stretchEnd)) {
      const e = Math.max(0, Math.min(3, lerp(p.stretch || 0, p.stretchEnd || 0, a) * motion.ratio));
      if (e > 0) def = axisDef(motion.ang, 1 + e, 1 / (1 + e));
    }
    let sx = sc * (1 + q), sy = sc * (1 - q);
    if (q && moveAng !== null) {
      const kq = Math.max(0.1, 1 - q), S2 = axisDef(moveAng, kq, 1 / kq);
      def = def ? mul2(S2, def) : S2;
      sx = sy = sc;
    }
    return { x: px, y: py, rot: turn + randomTurn + pickOf(p, 'spin', seed, k, 10) * age * Math.PI / 180, sx, sy, alpha: p.fade ? 1 - a : 1, def, prog: a, span: own };
  }
  // The pieces an air trail leaves behind what it follows between two times: each one's place, index and turn.
  // How fast a track goes on average (a fired shot: its flight speed; a piece: from where it starts to where it ends).
  function trackSpeed(f) {
    if (f.avg !== undefined) return f.avg;
    if (f.f) return f.avg = f.f.speed || 0;
    const a = f.at(f.t0), b = f.at(Math.max(f.t0, f.stopT - 0.001)), dur = f.stopT - f.t0;
    return f.avg = a && b && dur > 0 ? Math.hypot(b.x - a.x, b.y - a.y) / dur : 0;
  }
  function eachTrailPiece(p, f, rate, from, to, fn) {
    const first = Math.ceil(from * rate), last = Math.floor(to * rate);
    // stretch or squash: they go the way what it follows was going
    const stretches = !!(p.stretch || p.stretchEnd || p.squash);
    for (let j = first; j <= last; j++) {
      const s = f.at(j / rate);
      if (!s) continue;
      let turn = 0, motion = null;
      if (p.trailAlign || stretches) {
        // the direction it was travelling when this piece was left (and how fast, for its stretch)
        const s2 = f.at(j / rate + 0.004) || s;
        if (p.trailAlign) turn = Math.atan2(s2.y - s.y, s2.x - s.x || f.dir) - Math.atan2(0, f.dir);
        if (stretches) {
          const avg = trackSpeed(f), speed = Math.hypot(s2.x - s.x, s2.y - s.y) / 0.004;
          motion = { ang: Math.atan2(s2.y - s.y, s2.x - s.x || f.dir), ratio: avg > 0 ? speed / avg : 0 };
        }
      }
      fn(s, j, turn, motion);
    }
  }
  // Everything to draw at time t (seconds since the shot), and when the whole shot is over.
  function simulate(t) {
    return simulateWith(S.project, P.origin, targets(), null, t, P.seed);
  }
  // The same for any projectile, launcher and targets (the combatant preview fires uploaded projectiles with it). With a
  // centre, a fired component that fires once at several targets flies at their centre, as ForgeProjectiles.cs does.
  function simulateWith(project, origin, list, centre, t, seed, ricochet, ricochetsOn) {
    const saved = P.seed, savedNoLaunch = noLaunch, savedFlyOn = flyOn;
    P.seed = seed;
    noLaunch = !!ricochet;
    flyOn = !!ricochetsOn;
    try { return simulateBody(project, origin, list, centre, t); } finally { P.seed = saved; noLaunch = savedNoLaunch; flyOn = savedFlyOn; }
  }
  function simulateBody(project, origin, list, centre, t) {
    const draws = [], slows = [], events = [], shakes = [], effects = [];
    const comps = project.components.filter(c => !(project.slots[c.uid] || {}).hidden);
    const shots = {};
    let over = 0;
    comps.forEach((c, ci) => {
      if (c.physics.spawn !== 'fire') return;
      const n = Math.max(1, Math.round(pv(c.physics, 'count', ci, 0)));
      shots[c.uid] = flights(c, ci, centre && n === 1 && list.length > 1 ? [centre] : list, origin);
    });
    // Anything that moves over time and can leave an air trail: a fired shot, or one piece of another component (an impact
    // spark flying off, a piece of another trail...). Each has where it is at a time, when it starts and stops, and a seed.
    const byUid = Object.fromEntries(comps.map((c, ci) => [c.uid, [c, ci]]));
    const tracksMemo = {}, building = new Set();
    const flightTrack = f => ({ t0: f.t0, stopT: f.stopT, endT: f.stopT + f.lingerT, dir: f.dir, seed: f.ci * 31 + f.k, at: tt => shotAt(f, tt), f });
    function tracksOf(uid) {
      if (tracksMemo[uid]) return tracksMemo[uid];
      const [c, ci] = byUid[uid] || [];
      if (!c || building.has(uid) || c.type === 'slowmo' || c.type === 'shake' || c.type === 'effect') return [];
      if (c.physics.spawn === 'fire') return tracksMemo[uid] = (shots[uid] || []).map(flightTrack);
      if (c.physics.spawn === 'trail' && c.physics.style === 'ribbon') return tracksMemo[uid] = [];
      building.add(uid);
      try {
        const p = c.physics, out = [];
        const add = (x, y, ts, seed, k, turn, dir, motion) => {
          const own = Math.max(0.02, pickOf(p, 'life', seed, k, 5));
          const tseed = seed * 1.37 + k * 0.731 + ci * 17.3;
          out.push({ t0: ts, stopT: ts + own, endT: ts + own, dir, seed: tseed, at: tt => pieceAt(p, x, y, tt - ts, seed, k, turn, motion) });
        };
        if (p.spawn === 'trail') {
          const rate = Math.max(1, p.rate || 30);
          for (const f of tracksOf(p.of)) eachTrailPiece(p, f, rate, f.t0, f.stopT, (s, j, turn, motion) => add(s.x, s.y, j / rate, f.seed, j, turn, f.dir, motion));
        } else {
          for (const f of shots[p.of] || []) for (const ev of f.events) {
            if (ev.kind !== p.spawn) continue;
            const seed = f.ci * 31 + f.k + ev.t * 7;
            const many = Math.max(1, Math.round(pickOf(p, 'count', seed, 0, 11)));
            for (let k = 0; k < many; k++) add(ev.x, ev.y, ev.t, seed, k, ev.rot || 0, f.dir);
          }
        }
        return tracksMemo[uid] = out;
      } finally { building.delete(uid); }
    }
    for (const c of comps) {
      const p = c.physics;
      if (p.spawn === 'fire') {
        for (const f of shots[c.uid]) {
          over = Math.max(over, f.stopT + f.lingerT);
          const s = shotAt(f, t);
          // age and its hits / bounces so far: what its eye beams flash on
          // prog: how much of its flight has passed, span: its flight time (sprite changes, slot.changes)
          if (s) draws.push({ c, ...s, dir: f.dir, pid: `${c.uid}:${f.k}`, age: t - f.t0, prog: Math.min(1, Math.max(0, (t - f.t0) / f.T)), span: f.T, moments: f.events.filter(ev => ev.t <= t).map(ev => ({ kind: ev.kind, ago: t - ev.t })) });
        }
        continue;
      }
      const parents = shots[p.of] || [];
      if (c.type === 'shake') {
        // a one-off shake per event, or (trailing) held while what it follows is moving
        const prm = { strength: Math.max(0, p.shakeStrength ?? 10), duration: Math.max(0.01, p.shakeDuration ?? 0.45), freq: Math.max(0.1, p.shakeFreq ?? 6), dir: p.shakeDir || 'diagonal', fade: p.shakeFade !== false };
        if (p.spawn === 'trail') tracksOf(p.of).forEach((f, i) => { over = Math.max(over, f.stopT); shakes.push({ key: `${c.uid}:${i}`, t: f.t0, stopT: f.stopT, ...prm }); });
        else for (const f of parents) f.events.forEach((ev, idx) => { if (ev.kind !== p.spawn) return; over = Math.max(over, ev.t); shakes.push({ key: `${c.uid}:${f.k}:${idx}`, t: ev.t, ...prm }); });
        continue;
      }
      if (c.type === 'effect') {
        // a game effect per event, or (trailing) every 1/rate s along what it follows; played once each (runEffects)
        if (!p.effect) continue;
        const at = (key, ts, x, y, dir, seed) => effects.push({ key, t: ts, x, y, dir, name: p.effect, flip: p.fxFlip !== false, scale: Math.max(0.01, pickOf(p, 'fxScale', seed, 0, 13)) });
        if (p.spawn === 'trail') {
          const rate = Math.max(0.5, p.rate || 8);
          tracksOf(p.of).forEach((f, i) => {
            over = Math.max(over, f.stopT);
            for (let j = Math.ceil(f.t0 * rate), last = Math.floor(Math.min(f.stopT, t) * rate); j <= last; j++) {
              const s = f.at(j / rate);
              if (s) at(`${c.uid}:${i}:${j}`, j / rate, s.x, s.y, f.dir, f.seed + j * 0.37);
            }
          });
        } else for (const f of parents) f.events.forEach((ev, idx) => { if (ev.kind !== p.spawn) return; over = Math.max(over, ev.t); at(`${c.uid}:${f.k}:${idx}`, ev.t, ev.x, ev.y, f.dir, f.ci * 31 + f.k + ev.t * 7); });
        continue;
      }
      if (c.type === 'slowmo') {
        for (const f of parents) f.events.forEach((ev, idx) => {
          if (ev.kind !== p.spawn) return;
          over = Math.max(over, ev.t);
          slows.push({ key: `${c.uid}:${f.k}:${idx}`, t: ev.t, x: ev.x, y: ev.y, scale: Math.max(0.01, p.slowScale ?? 0.3), duration: p.slowDuration ?? 0.5, ease: p.slowEase ?? 0.1, easeOut: p.slowEaseOut ?? p.slowEase ?? 0.1, scope: p.slowScope || 'game' });
        });
        continue;
      }
      const vr = p.vary || {};
      const life = Math.max(0.02, (p.life || 0.4) + (vr.life || 0));  // the longest a piece can last
      // dir: which way the shot (or the shot/piece it trails) flies, for its facing (drawPiece)
      const piece = (x, y, age, seed, k, turn = 0, motion = null, dir = -1) => {
        const s = pieceAt(p, x, y, age, seed, k, turn, motion);
        if (s) draws.push({ c, ...s, dir, age, pid: `${c.uid}:${Math.round(seed * 1000)}:${k}` });
      };
      // an air trail follows any component: a fired shot, or each piece of another component
      const followed = p.spawn === 'trail' ? tracksOf(p.of) : [];
      if (p.spawn === 'trail' && p.style === 'ribbon') {
        // one continuous strip through where the shot was over the last `life` seconds, like Unity's TrailRenderer
        const span = Math.max(0.02, p.life || 0.5);
        for (const f of followed) {
          over = Math.max(over, f.stopT + span);
          const from = Math.max(f.t0, t - span), to = Math.min(f.stopT, t);
          if (to <= from) continue;
          const pts = [], step = 1 / 90;
          for (let ts = to; ts > from - 1e-6; ts -= step) {
            const sh = f.at(Math.max(from, ts));
            if (sh) pts.push({ x: sh.x, y: sh.y, age: t - Math.max(from, ts) });
            if (ts - step < from && ts > from) { const e = f.at(from); if (e) pts.push({ x: e.x, y: e.y, age: t - from }); break; }
          }
          if (pts.length > 1) draws.push({ c, ribbon: pts, span, x: 0, y: 0, rot: 0, sx: 1, sy: 1, alpha: 1 });
        }
        continue;
      }
      if (p.spawn === 'trail') {
        const rate = Math.max(1, p.rate || 30);
        for (const f of followed) {
          over = Math.max(over, f.stopT + life);
          eachTrailPiece(p, f, rate, Math.max(f.t0, t - life), Math.min(f.stopT, t), (s, j, turn, motion) => piece(s.x, s.y, t - j / rate, f.seed, j, turn, motion, f.dir));
        }
        continue;
      }
      for (const f of parents) {
        for (const ev of f.events) {
          if (ev.kind !== p.spawn) continue;
          over = Math.max(over, ev.t + life);
          const age = t - ev.t;
          if (age < 0 || age > life) continue;
          const many = Math.max(1, Math.round(pickOf(p, 'count', f.ci * 31 + f.k + ev.t * 7, 0, 11)));
          for (let k = 0; k < many; k++) piece(ev.x, ev.y, age, f.ci * 31 + f.k + ev.t * 7, k, ev.rot || 0, null, f.dir);
        }
      }
    }
    for (const c of comps) for (const f of shots[c.uid] || []) f.events.forEach((ev, idx) => events.push({ key: `${c.uid}:${f.k}:${idx}`, kind: ev.kind, t: ev.t, x: ev.x, y: ev.y }));
    return { draws, over, slows, events, shakes, effects };
  }
  // Game effects whose moment has come play once each (app.js drawSkillFx draws them), mirrored when their shot flies left.
  function runEffects(list, t, done, speed) {
    for (const e of list) {
      if (t < e.t || done.has(e.key)) continue;
      done.add(e.key);
      loadFx(e.name);
      S.fxPlaying.push({ name: e.name, t0: vnow(), at: [e.x, e.y], mirror: e.flip && e.dir < 0, speed, scale: e.scale });
    }
  }
  // Screen shakes going on (ForgeCameraShake's preview): a wave along its direction, held while a trailing shake's
  // source moves, then dying away. Offset in battle units; the views turn it into pixels.
  const SHAKES = new Map();
  function runShakes(list, t, real, speed, prefix) {
    for (const s of list) {
      const key = prefix + s.key;
      if (s.stopT != null) {
        if (t < s.t || t > s.stopT) continue;
        const cur = SHAKES.get(key);
        if (cur && cur.held != null) { cur.held = real; continue; }
        SHAKES.set(key, { ...s, start: real, held: real, speed });
      } else if (t >= s.t && !SHAKES.has(key)) SHAKES.set(key, { ...s, start: real, speed, seed: Math.random() * 1000 });
    }
  }
  // an ability's camera shake effect (app.js): one shake from real time start, its settings as a component's
  function addShake(st, start, speed) { SHAKES.set('fx:' + Math.random(), { strength: st.strength, duration: Math.max(0.01, st.duration), freq: Math.max(0.1, st.freq), dir: st.dir, fade: st.fade !== false, start, speed, seed: Math.random() * 1000 }); }
  function shakeOffset(real) {
    let x = 0, y = 0;
    for (const [key, s] of SHAKES) {
      if (real < s.start) continue;
      const age = (real - s.start) / 1000 * s.speed, after = s.held != null ? (real - s.held) / 1000 * s.speed : age;
      const env = after <= 0.05 && s.held != null ? 1 : after >= s.duration ? 0 : s.fade ? 1 - after / s.duration : 1;
      if (env <= 0) { if (s.held == null || after > 0.1) SHAKES.delete(key); continue; }
      const w = -Math.sin(2 * Math.PI * s.freq * age) * s.strength * env;
      let ax = 1, ay = -1;
      if (s.dir === 'horizontal') { ax = 1; ay = 0; } else if (s.dir === 'vertical') { ax = 0; ay = 1; }
      else if (s.dir === 'random') { const n = Math.floor(2 * s.freq * age), a = rand(s.seed || 1, n, 3) * 2 * Math.PI; ax = Math.cos(a); ay = Math.sin(a); }
      x += ax * w; y += ay * w;
    }
    return [x, y];
  }
  // How fast time runs under the slow-downs going on (each eases in, holds, eases out; the slowest wins).
  function slowFactor(list, real) {
    let k = 1;
    for (let i = list.length - 1; i >= 0; i--) {
      const s = list[i], e = (real - s.start) / 1000, ease = Math.max(1e-4, s.ease), out = s.easeOut ?? s.ease, easeOut = Math.max(1e-4, out);
      let v;
      if (e < 0) v = 1;
      else if (e < s.ease) v = 1 + (s.scale - 1) * (e / ease);
      else if (e < s.ease + s.duration) v = s.scale;
      else if (e < s.ease + s.duration + out) v = s.scale + (1 - s.scale) * ((e - s.ease - s.duration) / easeOut);
      else { list.splice(i, 1); continue; }
      k = Math.min(k, v);
    }
    return k;
  }

  /* ---------------------------------------------------------------- drawing the shot, the launcher, the edit labels */

  // The trail's alpha along it (0 = at the shot, 1 = the tail end): the game's gradient keys, or a plain fade.
  function ribbonAlpha(p, a) {
    const keys = p.alphaKeys && p.alphaKeys.length ? p.alphaKeys : p.fade ? [[0, 1], [1, 0]] : [[0, 1], [1, 1]];
    if (a <= keys[0][0]) return keys[0][1];
    for (let i = 1; i < keys.length; i++) if (a <= keys[i][0]) return lerp(keys[i - 1][1], keys[i][1], (a - keys[i - 1][0]) / Math.max(1e-6, keys[i][0] - keys[i - 1][0]));
    return keys[keys.length - 1][1];
  }
  // Trails are a textured triangle strip (as the game's TrailRenderer builds them), rasterised here in plain JS: a 2D
  // canvas can't draw one without seams, and WebGL made the desktop app's window (WebKitGTK) flash black when it
  // switched compositing modes. Each pixel belongs to exactly one triangle, so there are no seams or doubled edges.
  const texCache = new Map();
  function texData(image) {
    let t = texCache.get(image);
    if (!t) {
      const c = document.createElement('canvas');
      c.width = image.naturalWidth; c.height = image.naturalHeight;
      const x = c.getContext('2d', { willReadFrequently: true });
      x.drawImage(image, 0, 0);
      t = { w: c.width, h: c.height, d: x.getImageData(0, 0, c.width, c.height).data };
      texCache.set(image, t);
    }
    return t;
  }
  const stripCanvas = document.createElement('canvas');
  // verts: [x, y, u, v, alpha] per vertex in canvas pixels, a triangle strip. Draws it onto ctx (identity transform).
  function drawStrip(image, verts, tile) {
    const n = verts.length / 5;
    if (n < 3) return;
    const tex = texData(image);
    let x0 = Infinity, y0 = Infinity, x1 = -Infinity, y1 = -Infinity;
    for (let i = 0; i < n; i++) { const x = verts[i * 5], y = verts[i * 5 + 1]; x0 = Math.min(x0, x); y0 = Math.min(y0, y); x1 = Math.max(x1, x); y1 = Math.max(y1, y); }
    x0 = Math.max(0, Math.floor(x0)); y0 = Math.max(0, Math.floor(y0));
    x1 = Math.min(ctx.canvas.width, Math.ceil(x1)); y1 = Math.min(ctx.canvas.height, Math.ceil(y1));
    const bw = x1 - x0, bh = y1 - y0;
    if (bw <= 0 || bh <= 0 || bw * bh > 4e6) return;
    const out = new Float32Array(bw * bh * 4);  // premultiplied rgba
    const td = tex.d, tw = tex.w, th = tex.h;
    const sample = (u, v, o) => {
      u = tile ? u - Math.floor(u) : Math.min(1, Math.max(0, u));
      v = Math.min(1, Math.max(0, v));
      const fx = u * (tw - 1), fy = v * (th - 1);
      const ix = Math.floor(fx), iy = Math.floor(fy), ax = fx - ix, ay = fy - iy;
      const ix1 = Math.min(tw - 1, ix + 1), iy1 = Math.min(th - 1, iy + 1);
      for (let k = 0; k < 4; k++) {
        const a = td[(iy * tw + ix) * 4 + k], b = td[(iy * tw + ix1) * 4 + k], c = td[(iy1 * tw + ix) * 4 + k], d = td[(iy1 * tw + ix1) * 4 + k];
        o[k] = (a * (1 - ax) + b * ax) * (1 - ay) + (c * (1 - ax) + d * ax) * ay;
      }
    };
    const px = [0, 0, 0, 0];
    for (let t = 0; t + 2 < n; t++) {
      const A = t * 5, B = (t + 1) * 5, C = (t + 2) * 5;
      const ax = verts[A], ay = verts[A + 1], bx = verts[B], by = verts[B + 1], cx = verts[C], cy = verts[C + 1];
      const area = (bx - ax) * (cy - ay) - (by - ay) * (cx - ax);
      if (Math.abs(area) < 1e-6) continue;
      const tx0 = Math.max(x0, Math.floor(Math.min(ax, bx, cx))), tx1 = Math.min(x1 - 1, Math.ceil(Math.max(ax, bx, cx)));
      const ty0 = Math.max(y0, Math.floor(Math.min(ay, by, cy))), ty1 = Math.min(y1 - 1, Math.ceil(Math.max(ay, by, cy)));
      for (let y = ty0; y <= ty1; y++) {
        const sy = y + 0.5;
        for (let x = tx0; x <= tx1; x++) {
          const sx = x + 0.5;
          // barycentric weights; a pixel centre on a shared edge goes to one side only (half-open test)
          let w0 = ((bx - sx) * (cy - sy) - (by - sy) * (cx - sx)) / area;
          let w1 = ((cx - sx) * (ay - sy) - (cy - sy) * (ax - sx)) / area;
          const w2 = 1 - w0 - w1;
          if (w0 < 0 || w1 < 0 || w2 <= 0) continue;
          sample(w0 * verts[A + 2] + w1 * verts[B + 2] + w2 * verts[C + 2], w0 * verts[A + 3] + w1 * verts[B + 3] + w2 * verts[C + 3], px);
          const alpha = (w0 * verts[A + 4] + w1 * verts[B + 4] + w2 * verts[C + 4]) * px[3] / 255;
          if (alpha <= 0) continue;
          const o = ((y - y0) * bw + (x - x0)) * 4, keep = 1 - alpha;
          out[o] = px[0] * alpha + out[o] * keep; out[o + 1] = px[1] * alpha + out[o + 1] * keep;
          out[o + 2] = px[2] * alpha + out[o + 2] * keep; out[o + 3] = alpha + out[o + 3] * keep;
        }
      }
    }
    const img = new ImageData(bw, bh), d = img.data;
    for (let i = 0; i < bw * bh; i++) {
      const a = out[i * 4 + 3];
      if (a <= 0) continue;
      d[i * 4] = out[i * 4] / a; d[i * 4 + 1] = out[i * 4 + 1] / a; d[i * 4 + 2] = out[i * 4 + 2] / a; d[i * 4 + 3] = a * 255;
    }
    stripCanvas.width = bw; stripCanvas.height = bh;
    stripCanvas.getContext('2d').putImageData(img, 0, 0);
    ctx.save();
    ctx.setTransform(1, 0, 0, 1, 0, 0);
    ctx.drawImage(stripCanvas, x0, y0);
    ctx.restore();
  }
  function drawRibbon(d, base, W) {
    const slot = (d.slots || S.project.slots)[d.c.uid], p = d.c.physics;
    const layer = slot.layers.find(l => !l.hidden);
    if (!layer) return;
    const image = img(layer.src);
    if (!image.complete || !image.naturalWidth) return;
    const pts = d.ribbon, iw = image.naturalWidth, ih = image.naturalHeight;
    const lens = [0];
    for (let i = 1; i < pts.length; i++) lens.push(lens[i - 1] + Math.hypot(pts[i].x - pts[i - 1].x, pts[i].y - pts[i - 1].y));
    const total = Math.max(1e-3, lens[lens.length - 1]);
    const width = layer.h * (layer.sy ?? 1) * (hasSlotXf(slot) ? num(slot.xf.sy, 1) : 1);  // the component's own Y scale too
    // each point's half width and the normal there (averaged between its segments, mitred), as the game builds its trail mesh
    const half = pts.map(q => width / 2 * lerp(p.scaleStart ?? 1, p.scaleEnd ?? 1, Math.min(1, q.age / d.span)));
    const dirs = [];
    for (let i = 0; i < pts.length - 1; i++) { const dx = pts[i + 1].x - pts[i].x, dy = pts[i + 1].y - pts[i].y, l = Math.hypot(dx, dy) || 1; dirs.push([dx / l, dy / l]); }
    const M = mul(base, W), verts = [];
    pts.forEach((q, i) => {
      const d0 = dirs[Math.max(0, i - 1)], d1 = dirs[Math.min(dirs.length - 1, i)];
      let nx = -(d0[1] + d1[1]), ny = d0[0] + d1[0];
      const l = Math.hypot(nx, ny) || 1; nx /= l; ny /= l;
      const miter = Math.min(2, 1 / Math.max(0.5, nx * -d1[1] + ny * d1[0])), w = half[i] * miter;
      const u = p.textureMode === 'tile' ? lens[i] / Math.max(1, layer.w || iw) : lens[i] / total;
      const alpha = Math.max(0, Math.min(1, ribbonAlpha(p, Math.min(1, q.age / d.span))));
      const [x0, y0] = apply(M, q.x + nx * w, q.y + ny * w), [x1, y1] = apply(M, q.x - nx * w, q.y - ny * w);
      verts.push(x0, y0, u, 0, alpha, x1, y1, u, 1, alpha);
    });
    drawStrip(image, verts, p.textureMode === 'tile');
    ctx.globalAlpha = 1;
  }
  function drawPiece(d, base, W) {
    const slot = (d.slots || S.project.slots)[d.c.uid];
    if (!slot || slot.hidden) return;
    if (d.ribbon) return drawRibbon(d, base, W);
    const c = Math.cos(d.rot), s = Math.sin(d.rot);
    let m = mul(W, [1, 0, 0, 1, d.x, d.y]);
    if (d.def) m = mul(m, [...d.def, 0, 0]);  // squash and stretch, in the world (not turned with it)
    m = mul(m, [c * d.sx, s * d.sx, -s * d.sy, c * d.sy, 0, 0]);
    // projectile art points left (the way a pig fires): a piece flying right is mirrored, whoever fired it, since its
    // turn is measured from its flight direction (ForgeProjectileRunner m_PieceDir); d.mirror only without a dir
    if (d.dir != null ? d.dir > 0 : d.mirror) m = mul(m, [-1, 0, 0, 1, 0, 0]);
    if (hasSlotXf(slot)) m = mul(m, slotXf(slot));  // the component's own transform, over all its layers
    const alpha = Math.max(0, Math.min(1, d.alpha));
    ctx.globalAlpha = alpha;
    const art = slot.random ? slot.layers.filter(l => !l.hidden && !isOverlay(l)) : [];
    // a random component: each piece shows one of its art layers, steady through its life and new each firing
    // sprite changes (slot.changes, ForgeProjectiles.Comp.changes): its first art layer, or the one the latest running
    // change shows (a piece: no hits or bounces, its life is its flight)
    const swap = hasChanges(slot) ? slot.layers.filter(l => !l.hidden && !isOverlay(l)) : [];
    const changed = swap.length > 1 ? changedArt(slot, d.age ?? 0, d.span ?? ((d.age ?? 0) / Math.max(1e-6, d.prog ?? 1))) : null;
    const shown = art.length > 1 ? pickedLayers(slot.layers.filter(l => !l.hidden), art[Math.floor(roll01(`${d.pid}:${P.t0 || 0}`) * art.length)])
      : swap.length > 1 ? pickedLayers(slot.layers.filter(l => !l.hidden), swap.find(l => l.uid === changed) || swap[0]) : slot.layers;
    for (const layer of shown) {
      if (layer.hidden || isOverlay(layer)) continue;
      const image = img(layer.src);
      if (!image.complete || !image.naturalWidth) continue;
      ctx.setTransform(...mul(base, mul(mul(m, slotMatrix(layer)), [1, 0, 0, -1, 0, 0])));
      ctx.drawImage(image, -layer.w / 2, -layer.h / 2, layer.w, layer.h);
    }
    drawPieceAddons(d, shown === slot.layers ? slot : { ...slot, layers: shown }, m, base, alpha);
    ctx.globalAlpha = 1;
  }
  // 0-1 from a string, the same every time
  function roll01(text) {
    let h = 2166136261;
    for (let i = 0; i < text.length; i++) { h ^= text.charCodeAt(i); h = Math.imul(h, 16777619); }
    return ((h >>> 0) % 100000) / 100000;
  }
  // A piece's spark and eye beams (as ForgeProjectileAddons.cs draws them): over its art, with its art layers above each
  // one drawn back over it. m is the piece's matrix on screen, so they're drawn with an identity view.
  const ID = [1, 0, 0, 1, 0, 0];
  function drawPieceAddons(d, slot, m, base, alpha) {
    const layers = slot.layers.filter(l => !l.hidden);
    if (!layers.some(isOverlay)) return;
    const above = i => layers.slice(i + 1).filter(l => !isOverlay(l)).map(l => ({ image: img(l.src), M: m, local: slotMatrix(l), w: l.w, h: l.h }));
    const now = vnow();
    layers.forEach((L, i) => {
      if (isSpark(L)) {
        ctx.save(); ctx.globalAlpha = alpha;
        drawSparkOne({ layer: L, slot, M: m, above: above(i), key: `${d.c.uid}#${L.uid}` }, ID, base, now);
        ctx.restore();
      } else if (isBeams(L)) {
        const level = projBeamLevel(L, d) * alpha;
        if (level > 0.003) drawBeamOne({ layer: L, slot, M: m, above: above(i) }, ID, base, level);
      } else if (isBells(L)) {
        const key = `${L.uid}#${d.pid || ''}`;
        joltPieceBells(L, d, key);
        drawBellOne({ layer: L, slot, M: m, above: above(i), alpha }, ID, base, now, key);
      }
    });
  }
  // A piece's bells get a jolt (and ring out a while) as it appears / its shot hits or bounces, once each.
  function joltPieceBells(L, d, key) {
    const cfg = bellCfg();
    if (!cfg) return;
    const sim = bellSim(L, cfg, key);
    if (d.age != null && sim.lastAge != null && d.age < sim.lastAge) { sim.jolts = null; sim.settled = false; }  // a new shot
    sim.lastAge = d.age;
    if (!sim.settled) return;  // drawBellOne puts them at rest first (that would undo a jolt): next frame
    const shakes = (L.on && L.on.proj) || [], seen = sim.jolts || (sim.jolts = new Set());
    const fresh = [];
    if (shakes.includes('spawn')) fresh.push('spawn');
    for (const mo of d.moments || []) if (shakes.includes(mo.kind)) fresh.push(mo.kind + '@' + (d.age - mo.ago).toFixed(3));
    for (const k of fresh) {
      if (seen.has(k)) continue;
      seen.add(k);
      sim.armedUntil = vnow() + BELL.armed * 1000 / (S.speed || 1);
      let dir = Math.random() < 0.5 ? -1 : 1;
      for (const b of sim.bells) { b.w += dir * BELL.shake * (0.8 + Math.random() * 0.4); dir = -dir; }
    }
  }
  // How bright a piece's eye beams are: steady "all the time", or a flash as it appears / its shot hits or bounces.
  function projBeamLevel(L, d) {
    const on = (L.on && L.on.proj) || ['always'];
    const duration = Math.max(0.05, num(L.duration, 0.75)), delay = num(L.delay, 0.1);
    const flash = t => t < 0 || t > duration ? 0 : beamBrightness(t, duration, 3.1);
    let level = 0;
    if (on.includes('always')) level = 0.94;
    if (on.includes('spawn') && d.age != null) level = Math.max(level, flash(d.age - delay));
    for (const mo of d.moments || []) if ((mo.kind === 'hit' || mo.kind === 'bounce') && on.includes(mo.kind)) level = Math.max(level, flash(mo.ago - delay));
    return level * num(L.intensity, 1);
  }
  function drawLauncher(base) {
    const [x, y] = apply(worldMatrix(), P.origin.x, P.origin.y);
    const t = targets()[0];
    const [tx, ty] = t ? apply(worldMatrix(), t.x, t.y) : [x - 1, y];
    const a = Math.atan2(ty - y, tx - x);
    ctx.save();
    ctx.setTransform(...base);
    ctx.strokeStyle = ctx.fillStyle = '#f0b23c';
    ctx.lineWidth = 2;
    ctx.globalAlpha = 0.25; ctx.beginPath(); ctx.arc(x, y, 16, 0, Math.PI * 2); ctx.fill();
    ctx.globalAlpha = 1; ctx.beginPath(); ctx.arc(x, y, 16, 0, Math.PI * 2); ctx.stroke();
    ctx.beginPath(); ctx.moveTo(x + Math.cos(a) * 26, y + Math.sin(a) * 26);
    ctx.lineTo(x + Math.cos(a + 2.5) * 10, y + Math.sin(a + 2.5) * 10); ctx.lineTo(x + Math.cos(a - 2.5) * 10, y + Math.sin(a - 2.5) * 10); ctx.closePath(); ctx.fill();
    ctx.font = '11px system-ui, sans-serif'; ctx.textAlign = 'center'; ctx.fillText('Launcher', x, y + 32);
    ctx.restore();
  }
  // With Projectile paths on: each fired component's path, its bounces, and where it fades out.
  function drawShotPaths(base) {
    const list = targets(), W = worldMatrix();
    ctx.save();
    ctx.setTransform(...base);
    ctx.lineWidth = 2;
    S.project.components.forEach((c, ci) => {
      if (c.physics.spawn !== 'fire' || (S.project.slots[c.uid] || {}).hidden) return;
      for (const f of flights(c, ci, list, P.origin)) {
        ctx.strokeStyle = targetColor(f.k % list.length);
        ctx.beginPath();
        const steps = 60, stop = f.gone || 1;
        for (let i = 0; i <= steps; i++) { const q = flightPoint(f, i / steps * stop), [sx, sy] = apply(W, q.x, q.y); if (i) ctx.lineTo(sx, sy); else ctx.moveTo(sx, sy); }
        for (const hp of f.hops) for (let i = 1; i <= 12; i++) { const v = i / 12, [sx, sy] = apply(W, lerp(hp.from.x, hp.to.x, v), lerp(hp.from.y, hp.to.y, v) + hp.h * 4 * v * (1 - v)); ctx.lineTo(sx, sy); }
        ctx.stroke();
      }
    });
    ctx.restore();
  }
  wrap('drawGizmo', (orig, ...args) => {
    if (!isProj()) return orig(...args);
    const dpr = window.devicePixelRatio || 1, base = [dpr, 0, 0, dpr, 0, 0];
    if (!$('tab-pphysics').hidden) {
      // the shot's own clock: restarted by Fire, slowed by its slow motion components
      const now = performance.now();
      if (P.seenT0 !== P.t0) { P.seenT0 = P.t0; P.vt = Math.max(0, (now - P.t0) / 1000 * S.speed); P.slows = []; P.slowDone = new Set(); P.fxDone = new Set(); P.lastReal = now; }
      if (!P.paused) P.vt += Math.max(0, now - P.lastReal) / 1000 * S.speed * slowFactor(P.slows, now);
      P.lastReal = now;
      // nothing in the air until the first Fire when it only fires with the button
      const t = P.fired ? P.vt : -1;
      const { draws, over, slows, shakes, effects } = simulate(t);
      if (!P.paused) { runShakes(shakes, t, now, S.speed, 'p:' + P.t0 + ':'); runEffects(effects, t, P.fxDone, S.speed); }
      const [shx, shy] = shakeOffset(now);
      base[4] += shx * S.view.zoom * dpr; base[5] -= shy * S.view.zoom * dpr;
      for (const s of slows) if (t >= s.t && !P.slowDone.has(s.key)) { P.slowDone.add(s.key); P.slows.push({ start: now, scale: s.scale, duration: s.duration / S.speed, ease: s.ease / S.speed, easeOut: s.easeOut / S.speed }); }
      if (!P.paused && P.fired && t > over + 0.6 && fireMode() === 'loop') refire(now);
      if ($('showPaths').checked) drawShotPaths(base);
      const W = worldMatrix();
      for (const d of draws) drawPiece(d, base, W);
      ctx.setTransform(...base);
      drawLauncher(base);
      return;
    }
    orig(...args);
    // the edit layout: each component's name under its column
    const V = viewMatrix();
    ctx.save();
    ctx.setTransform(...base);
    ctx.fillStyle = '#9aa0ab'; ctx.font = '12px system-ui, sans-serif'; ctx.textAlign = 'center';
    S.project.components.forEach((c, i) => { const [x, y] = apply(V, i * SPACING, -70); ctx.fillStyle = c.uid === S.selected ? '#f0b23c' : '#9aa0ab'; ctx.fillText(c.name, x, y); });
    ctx.restore();
  });
  $('fireBtn').addEventListener('click', () => { if (!isProj()) return; if ($('tab-pphysics').hidden) setTab('pphysics'); refire(); });
  $('firePause').addEventListener('click', () => { if (!isProj()) return; setPaused(!P.paused); });

  // Dragging the launcher (the targets drag as in the combatant section).
  canvas.addEventListener('pointerdown', e => {
    if (!isProj() || $('tab-pphysics').hidden || e.button !== 0) return;
    const p = pointerPos(e), [x, y] = apply(worldMatrix(), P.origin.x, P.origin.y);
    if (Math.hypot(p[0] - x, p[1] - y) > 22) return;
    e.stopImmediatePropagation();
    canvas.setPointerCapture(e.pointerId);
    S.gesture = { type: 'launcher', p, x: P.origin.x, y: P.origin.y };
  }, true);
  canvas.addEventListener('pointermove', e => {
    if (!S.gesture || S.gesture.type !== 'launcher') return;
    e.stopImmediatePropagation();
    const p = pointerPos(e), g = S.gesture;
    P.origin = { x: g.x + (p[0] - g.p[0]) / S.view.zoom, y: g.y - (p[1] - g.p[1]) / S.view.zoom };
  }, true);

  /* ---------------------------------------------------------------- library: game projectiles open or drop in */

  wrap('projectileCard', (orig, name) => {
    const el = orig(name);
    if (name.startsWith('ForgeProjectile_')) {
      // uploaded from this section: its name, and a fresh picture after each upload
      el.querySelector('.cName').textContent = name.slice('ForgeProjectile_'.length) + ' ★';
      el.querySelector('img').src = `/projectileicon/${encodeURIComponent(name)}?v=${P.uploaded || 0}`;
      el.title = `${name}: made in the Projectiles section. ` + el.title.split('. ').slice(1).join('. ');
    }
    if (isProj()) {
      el.append(h('button', { class: 'openBtn', title: 'Open a copy of this game projectile to edit', onpointerdown: ev => ev.stopPropagation(),
        onclick: async ev => {
          ev.stopPropagation(); await leave();
          try {
            if (name.startsWith('ForgeProjectile_')) {
              // one made here: its project (rebuilt from the upload if its file is gone)
              const project = await api('/api/projectile_uploaded/' + encodeURIComponent(name));
              await refreshList();
              await openProjectile(project);
              toast(project.recovered ? `Rebuilt ${project.name || project.id} from what was uploaded and saved it as a project` : `Opened ${project.name || project.id}`);
            } else {
              await openProjectile(await api('/api/projectile_from_game/' + encodeURIComponent(name)));
              toast('Opened a copy: save it with a name to keep it');
            }
          } catch (err) { toast(err.message); }
        } }, 'Open'));
      el.title = `${projectileLabel(name)}. Drag it onto a component to use its art, or Open a copy to edit.`;
    }
    return el;
  });
  // A game projectile dragged onto a component adds its art as layers.
  wrap('abilityUnderPointer', (orig, e) => {
    if (!isProj()) return orig(e);
    const el = document.elementFromPoint(e.clientX, e.clientY);
    const row = el && el.closest('.compRow');
    document.querySelectorAll('.compRow').forEach(r => r.classList.toggle('target', r === row));
    return row ? { projSlot: row.dataset.slot, uid: row.dataset.slot } : null;
  });
  wrap('setAbilityProjectile', async (orig, target, name) => {
    if (!isProj() || !target.projSlot) return orig(target, name);
    document.querySelectorAll('.compRow.target').forEach(r => r.classList.remove('target'));
    try {
      const layers = await api('/api/projectile_layers/' + encodeURIComponent(name));
      const slot = S.project.slots[target.projSlot];
      slot.layers.push(...layers);
      if (layers.length) slot.active = layers[layers.length - 1].uid;
      S.selected = target.projSlot;
      touch(); renderSlots(); renderInspector();
      toast(`Added ${projectileLabel(name)}'s art to ${comp(target.projSlot).name}`);
    } catch (err) { toast(err.message); }
  });

  /* ---------------------------------------------------------------- the File menu in this section */

  const intercept = (id, fn) => $(id).addEventListener('click', e => { if (!isProj()) return; e.stopImmediatePropagation(); closeFileMenu(); fn(e); }, true);
  intercept('newBtn', async () => { await leave(); await openProjectile(await api('/api/projectile_new')); });
  intercept('existingBtn', () => {
    // the projectiles attacks can fire, under View existing → Projectiles: Open a copy, or drag one onto a component
    if (S.side === 'game' && S.gameFilter === 'projectiles') { setSide(S.spriteSide || 'pig'); return; }  // pressed again: the sprites
    if (S.side !== 'game') S.spriteSide = S.side;
    S.side = 'game'; S.gameFilter = 'projectiles'; S.gameSearch = ''; $('searchInput').value = '';
    renderLibrary();
  });
  intercept('exportBtn', async () => {
    if (!S.project.id) { toast('Give the projectile a name first'); return; }
    await leave();
    window.location.href = '/api/projectile_export/' + S.project.id;
  });
  intercept('importBtn', () => $('projImportInput').click());
  $('projImportInput').addEventListener('change', async e => {
    const file = e.target.files[0];
    e.target.value = '';
    if (!file) return;
    const data = await new Promise((res, rej) => { const r = new FileReader(); r.onload = () => res(r.result); r.onerror = rej; r.readAsDataURL(file); });
    try {
      await leave();
      const result = await api('/api/projectile_import', { data });
      S.lib = result.library;
      await refreshList();
      await openProjectile(result.project);
      toast(`Imported ${result.project.name || result.project.id}`);
    } catch (err) { toast(err.message); }
  });
  $('projVariantBtn').addEventListener('click', async () => {
    if (!isProj()) return;
    closeFileMenu();
    if (!S.project.id) { toast('Give the projectile a name first'); return; }
    await leave();
    const v = await api('/api/projectile_variant', { id: S.project.id });
    await refreshList();
    await openProjectile(v);
    toast(`Made ${v.name}: it follows ${v.variantParent ? v.variantParent.name : 'this projectile'} except what you change in it`);
  });
  intercept('duplicateBtn', async () => {
    await leave();
    const copy = await api('/api/projectile_duplicate', S.project);
    await refreshList();
    await openProjectile(copy);
    toast(`Duplicated as ${copy.name}`);
  });
  intercept('deleteBtn', async () => {
    const saved = S.project.id && P.projects.some(p => p.id === S.project.id);
    if (!confirm(saved ? `Delete ${S.project.name || S.project.id}? Its file moves to projects/projectiles/.trash.` : 'Discard this unsaved projectile?')) return;
    clearTimeout(saveTimer);
    S.deleting = true;
    try {
      if (saved) await api('/api/projectile_delete', { id: S.project.id });
      await refreshList();
      await openProjectile(await api('/api/projectile_new'));
    } finally { S.deleting = false; }
  });
  $('projectSelect').addEventListener('change', async e => {
    if (!isProj()) return;
    e.stopImmediatePropagation();
    const id = e.target.value;
    if (!id) return;
    closeFileMenu();
    await leave();
    await openProjectile(await api('/api/projectile_project/' + id));
  }, true);
  // Duplicate is offered for every projectile; Add variant is for game combatants only.
  wrap('syncExistingMode', (orig, ...args) => {
    orig(...args);
    if (isProj()) { $('duplicateBtn').hidden = false; $('variantBtn').hidden = true; $('exportBtn').disabled = false; $('deleteBtn').disabled = false; }
  });
  $('fileBtn').addEventListener('click', () => { if (isProj()) { $('duplicateBtn').hidden = false; $('variantBtn').hidden = true; $('exportBtn').disabled = false; $('deleteBtn').disabled = false; } });

  // One fired uploaded projectile in the combatant preview: f = { start: [x, y], list: [[x, y]...], centre, seed, mirror }.
  // Returns false once it's over.
  function drawShot(project, f, elapsed, base, W) {
    const pt = q => ({ x: q[0], y: q[1] });
    // game-wide slow motion slows the whole preview (S.slowmo, app.js); projectile-wide only this shot's own clock
    const real = performance.now();
    f.localSlows = f.localSlows || []; f.slowDone = f.slowDone || new Set();
    f.simT = (f.simT ?? 0) + Math.max(0, elapsed - (f.lastElapsed ?? 0)) * slowFactor(f.localSlows, real);
    f.lastElapsed = elapsed;
    elapsed = f.simT;
    const { draws, over, slows, events, shakes, effects } = simulateWith(project, pt(f.start), f.list.map(pt), f.centre ? pt(f.centre) : null, elapsed, f.seed, f.ricochet, f.flyOn);
    // its events reach the ability's effects (fired / hits / bounces / stops, and slow motion)
    f.eventsDone = f.eventsDone || new Set();
    if (f.onEvent) for (const ev of events) if (elapsed >= ev.t && !f.eventsDone.has(ev.key)) { f.eventsDone.add(ev.key); f.onEvent(ev.kind, ev.x, ev.y); }
    for (const s of slows) {
      if (elapsed < s.t || f.slowDone.has(s.key)) continue;
      f.slowDone.add(s.key);
      if (f.onEvent) f.onEvent('slowmo', s.x, s.y);
      const sp = f.speed || 1, slow = { start: real, scale: s.scale, duration: s.duration / sp, ease: s.ease / sp, easeOut: s.easeOut / sp };
      // its "slow motion ends" event, even after the shot itself is over (app.js updateSkillFx)
      if (f.onEvent) (S.slowEnds = S.slowEnds || []).push({ at: real + (slow.ease + slow.duration + (slow.easeOut ?? slow.ease)) * 1000, fire: () => f.onEvent('slowmoEnd', s.x, s.y) });
      if (s.scope === 'projectile') f.localSlows.push(slow); else S.slowmo = slow;
    }
    f.shakeId = f.shakeId || 's' + Math.random();
    runShakes(shakes, elapsed, real, f.speed || 1, f.shakeId + ':');
    runEffects(effects, elapsed, f.fxDone = f.fxDone || new Set(), f.speed || 1);
    for (const d of draws) { d.slots = project.slots; d.mirror = f.mirror; drawPiece(d, base, W); }
    return elapsed <= over + 0.1;
  }
  // Seconds from launch until a fired shot first hits (the combatant preview's "projectile hit counts as Impact").
  function firstHit(project, f) {
    const pt = q => ({ x: q[0], y: q[1] });
    const saved = P.seed;
    P.seed = f.seed;
    try {
      let best = Infinity;
      const list = f.list.map(pt), centre = f.centre ? pt(f.centre) : null;
      project.components.filter(c => !(project.slots[c.uid] || {}).hidden).forEach((c, ci) => {
        if (c.physics.spawn !== 'fire') return;
        const n = Math.max(1, Math.round(pv(c.physics, 'count', ci, 0)));
        for (const fl of flights(c, ci, centre && n === 1 && list.length > 1 ? [centre] : list, pt(f.start))) if (!fl.gone) best = Math.min(best, fl.t0 + fl.T);
      });
      return best === Infinity ? 0 : best;
    } finally { P.seed = saved; }
  }
  window.forgeProjectiles = { shakeOffset, addShake, P, setMode, openProjectile, simulate, simulateWith, drawShot, firstHit, renderPhysics, dropEffect };
})();
