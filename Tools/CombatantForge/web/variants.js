/* Merged abilities: one move that is several abilities ("variants"), each with a condition. Every time the combatant
   uses the move, the game picks the variant whose condition holds once the target is chosen
   (ForgeVariantSkill.cs), and that variant runs exactly as it would on its own: its charge, clip, effects, slow
   motion and damage.

   Project data: the merged ability has `variants` (variant uids, in order); each variant keeps its full ability
   entry (so every editor works on it) plus `variantOf` (the merged ability's uid) and `when` (a rule id below).
   Upload (publish.build_skills): each variant is its own skill row, the merged one is a ForgeVariantSkill row with
   "variant:<NameId>" = order * 100 + rule code. Only the merged ability is in the combatant's skill list and plan.

   A new rule needs: an entry here (with its pick test), a code in publish.VARIANT_RULES and a case in
   ForgeVariantSkill.Holds. Loaded before app.js; everything here runs only once the page is up. */

const VARIANT_RULES = [
  { id: 'new', code: 1, label: 'New target', text: 'the target wasn\'t picked the last time this move was used (or this is its first use)',
    holds: (st, target) => !st.used || target !== st.last },
  { id: 'same', code: 2, label: 'Same target', text: 'the target is the one picked the last time this move was used',
    holds: (st, target) => st.used && target === st.last },
  { id: 'else', code: 0, label: 'Otherwise', text: 'no other variant\'s condition holds', holds: () => false },
];
const ruleOf = id => VARIANT_RULES.find(r => r.id === id) || VARIANT_RULES[VARIANT_RULES.length - 1];

const isMerged = a => !!(a && a.variants && a.variants.length);
const variantKids = p => (p.variants || []).map(u => S.project.abilities.find(a => a.uid === u)).filter(Boolean);
const variantParent = a => (a && a.variantOf && S.project.abilities.find(x => x.uid === a.variantOf)) || null;
// The abilities the combatant lists (tooltip, Turn Plan, card list): not the variants inside merged ones.
const topAbilities = () => ((S.project && S.project.abilities) || []).filter(a => !a.variantOf);
// The abilities that really play on the character: the variants instead of the merged ones.
const playableAbilities = () => ((S.project && S.project.abilities) || []).filter(a => !isMerged(a));
// The game skill whose place a merged ability took (for keeping the game's turn plan): its first variant's.
const planOrigin = a => isMerged(a) ? (variantKids(a).map(k => k.origin).find(Boolean) || a.origin) : a.origin;
const variantTitle = k => `${(variantParent(k) || {}).name || 'merged'}: ${ruleOf(k.when).text}`;
const chargeOf = a => Math.max(0, Math.round(num(paramsOf(a).charge)));

// Which variant a use on `target` gets (mirror of ForgeVariantSkill.PeekVariant).
function pickVariant(p, st, target) {
  const kids = variantKids(p);
  return kids.find(k => (k.when || 'else') !== 'else' && ruleOf(k.when).holds(st, target))
    || kids.find(k => (k.when || 'else') === 'else') || kids[kids.length - 1] || null;
}
// The variant ▶ plays for a merged ability: the one last chosen in its section, else its first.
function variantToPlay(p) {
  const kids = variantKids(p);
  S.variantPlay = S.variantPlay || {};
  return kids.find(k => k.uid === S.variantPlay[p.uid]) || kids[0] || null;
}
function playVariant(p, kid) {
  (S.variantPlay = S.variantPlay || {})[p.uid] = kid.uid;
  playAbility(kid);
}

// The merged ability is one card in the game, with one text for every case. Per variant N (ForgeVariantSkill.cs):
// {variant_N} its own text, {variant_N_charge} its charge turns, {variant_N_damage} one hit's damage, {variant_N_hits}
// its hits.
const variantDamage = k => Math.round(levelStats().attack * num(paramsOf(k).damage_in_percent) / 100);
const variantHits = k => Math.max(1, Math.round(num(paramsOf(k).attack_count, 1)));
function mergedDescText(p) {
  const kids = variantKids(p);
  return (p.desc || '').replace(/\{variant_(\d+)(_charge|_damage|_hits)?\}/g, (m, n, part) => {
    const k = kids[Number(n) - 1];
    if (!k) return m;
    if (part === '_charge') return String(chargeOf(k));
    if (part === '_damage') return String(variantDamage(k));
    if (part === '_hits') return String(variantHits(k));
    return resolveValues(k)(k.desc);
  });
}
// The text a merge starts with, in one go: "Charge: 2 turns. Deals 2x 17 damage. If the target is the same as the last
// time, deals 2x 4 damage with no charge instead." Attacks are written from their numbers, anything else from its text.
const RULE_PHRASES = { new: 'If the target wasn\'t picked the last time', same: 'If the target is the same as the last time', else: 'Otherwise' };
function defaultMergedDesc(kids) {
  const deals = (k, i) => 'damage_in_percent' in paramsOf(k)
    ? `deals [ff0000]${variantHits(k) > 1 ? `{variant_${i}_hits}x ` : ''}{variant_${i}_damage}[-] damage` : null;
  const [first, ...rest] = kids;
  const c0 = chargeOf(first);
  const d0 = deals(first, 1);
  let text = (c0 > 1 ? 'Charge: {variant_1_charge} turns. ' : '') + (d0 ? d0[0].toUpperCase() + d0.slice(1) + '.' : '{variant_1}');
  rest.forEach((k, j) => {
    const i = j + 2, c = chargeOf(k), d = deals(k, i);
    const charge = c > 1 ? (c === c0 ? '' : ` after charging {variant_${i}_charge} turns`) : c0 > 1 ? ' with no charge' : '';
    text += d ? ` ${RULE_PHRASES[k.when || 'else']}, ${d}${charge} instead.` : ` ${RULE_PHRASES[k.when || 'else']}: {variant_${i}}`;
  });
  return text;
}
function resetMergedDesc(p) {
  p.desc = defaultMergedDesc(variantKids(p));
  touch(); renderTooltip(); renderAbilities();
}

/* ---------------------------------------------------------------- merging and splitting */

// Steps of the Turn Plan that used a variant now use the merged ability (and back).
function remapPlanRefs(from, to) {
  if (!S.project.decisionOrder || !from.length) return;
  let text = JSON.stringify(S.project.decisionOrder);
  for (const u of from) text = text.split(`"ref":"${u}"`).join(`"ref":"${to}"`);
  S.project.decisionOrder = JSON.parse(text);
}
function mergeAbilities(a, b, whenA, whenB) {
  const list = S.project.abilities;
  if (isMerged(b)) {
    // into an existing merged ability
    a.variantOf = b.uid; a.when = whenA; b.variants.push(a.uid);
    remapPlanRefs([a.uid], b.uid);
  } else if (isMerged(a)) {
    b.variantOf = a.uid; b.when = whenB; a.variants.push(b.uid);
    remapPlanRefs([b.uid], a.uid);
  } else {
    const p = { uid: newUid(), type: a.type, name: `${a.name || 'Unnamed'} / ${b.name || 'Unnamed'}`.slice(0, 40), color: a.color, atlas: a.atlas, icon: a.icon, design: '', variants: [a.uid, b.uid] };
    a.variantOf = b.variantOf = p.uid;
    a.when = whenA; b.when = whenB;
    p.desc = defaultMergedDesc([a, b]);
    list.splice(list.indexOf(a), 0, p);
    remapPlanRefs([a.uid, b.uid], p.uid);
  }
  touch(); renderAbilities(); renderTooltip(); renderStats();
}
// A variant becomes its own ability again; a merged ability left with one variant is dissolved.
function splitVariant(p, kid) {
  p.variants = p.variants.filter(u => u !== kid.uid);
  delete kid.variantOf; delete kid.when;
  const list = S.project.abilities;
  list.splice(list.indexOf(kid), 1);
  list.splice(list.indexOf(p) + 1, 0, kid);
  if (p.variants.length < 2) {
    const last = variantKids(p)[0];
    if (last) { delete last.variantOf; delete last.when; list.splice(list.indexOf(last), 1); list.splice(list.indexOf(p), 0, last); remapPlanRefs([p.uid], last.uid); }
    list.splice(list.indexOf(p), 1);
  }
  touch(); renderAbilities(); renderTooltip(); renderStats();
}
function openMerge(a) {
  const modal = $('modal');
  modal.className = '';
  const others = topAbilities().filter(x => x !== a && x.type === a.type && !(isMerged(a) && isMerged(x)));
  let pick = others[0] || null;
  const whenSel = (value, label) => h('select', { 'aria-label': label }, VARIANT_RULES.map(r => h('option', { value: r.id, selected: r.id === value, title: r.text }, r.label)));
  const selA = whenSel('new', 'Condition for ' + a.name), selB = whenSel('same', 'Condition for the other');
  const listBox = h('div', { class: 'list' });
  const go = h('button', { class: 'primary', disabled: !pick, onclick: () => { modal.close(); mergeAbilities(a, pick, selA.value, selB.value); } }, 'Merge');
  const render = () => {
    listBox.replaceChildren(...others.map(x => h('button', { class: 'pick' + (x === pick ? ' on' : ''), onclick: () => { pick = x; go.disabled = false; render(); } },
      x.atlas && x.icon ? h('img', { src: iconUrl(x.atlas, x.icon), alt: '', loading: 'lazy' }) : h('span'),
      h('span', {}, h('strong', {}, x.name || 'Unnamed'), ' ', h('span', { class: 'dim' }, isMerged(x) ? `merged · ${x.variants.length} variants` : x.type), h('small', {}, variantSummary(x))))));
    if (!others.length) listBox.append(h('p', { class: 'dim' }, `No other ${a.type.toLowerCase()} to merge with.`));
  };
  render();
  modal.replaceChildren(h('div', { class: 'row between' }, h('h3', {}, isMerged(a) ? `Add a variant to ${a.name}` : `Merge ${a.name} with…`), h('button', { onclick: () => modal.close() }, 'Cancel')),
    h('p', { class: 'dim note' }, 'The two become one move. Each time it is used, once its target is picked, the game uses the variant whose condition holds. Each variant keeps its own charge, animation, effects and damage.'),
    listBox,
    h('div', { class: 'row', style: 'margin-top:8px;flex-wrap:wrap' },
      isMerged(a) ? null : h('label', { class: 'row' }, h('span', {}, `${a.name || 'This'} when`), selA),
      h('label', { class: 'row' }, h('span', {}, isMerged(a) ? 'The new variant when' : 'the other when'), selB),
      h('span', { class: 'grow' }), go));
  // adding to a merged ability: only the incoming variant's condition is asked
  if (isMerged(a)) selB.value = 'else';
  modal.showModal();
}

/* ---------------------------------------------------------------- the section in the merged ability's card */

// "Charges 2 turns · 2× 17 damage" from what the variant's values say.
function variantSummary(k) {
  if (isMerged(k)) return variantKids(k).map(x => `${ruleOf(x.when).label}: ${x.name}`).join(' · ');
  const p = paramsOf(k), bits = [];
  const c = chargeOf(k);
  if (c > 1) bits.push(`charges ${c} turns`);
  if (p.damage_in_percent != null) {
    const dmg = Math.round(levelStats().attack * num(p.damage_in_percent) / 100);
    const n = Math.max(1, Math.round(num(p.attack_count, 1)));
    bits.push(`${n > 1 ? n + '× ' : ''}${dmg} damage`);
  }
  const slow = ((k.effects || []).filter(e => e.target === 'SlowMotion')).length;
  if (slow) bits.push(`${slow} slow-motion`);
  return bits.join(' · ') || k.type;
}
function variantCardHead(p, k) {
  const kids = variantKids(p), i = kids.indexOf(k);
  const move = d => { const v = p.variants, j = v.indexOf(k.uid); [v[j], v[j + d]] = [v[j + d], v[j]]; touch(); renderAbilities(); renderTooltip(); };
  return h('div', { class: 'row' },
    h('button', { class: 'iconBtn', title: 'Earlier (checked first; {variant_N} in the text follows this order)', 'aria-label': 'Earlier', disabled: i === 0, onclick: () => move(-1) }, '↑'),
    h('button', { class: 'iconBtn', title: 'Later', 'aria-label': 'Later', disabled: i === kids.length - 1, onclick: () => move(1) }, '↓'),
    h('input', { class: 'title', 'aria-label': 'Variant name', value: k.name || '', placeholder: 'Unnamed', maxlength: 40,
      oninput: ev => { k.name = ev.target.value; touch(); renderTooltip(); renderAbilityPlays(); } }),
    h('button', { title: 'Make it its own ability again', onclick: () => splitVariant(p, k) }, 'Split out'));
}
function variantSection(p) {
  S.variantSim = S.variantSim || {};
  S.variantOpen = S.variantOpen || new Set();
  const kids = variantKids(p);
  const box = h('div', { class: 'variants' });

  // 1. the decision: what the game checks, and where each answer goes
  const diagram = h('div', { class: 'varTree' },
    h('div', { class: 'varAsk' }, h('strong', {}, 'Target picked'), h('span', { class: 'dim' }, ' → which variant runs?')),
    h('div', { class: 'varBranches', style: `--n:${kids.length}` }, ...kids.map((k, i) => {
      const sel = h('select', { 'aria-label': `When ${k.name} is used`, title: ruleOf(k.when).text,
        onchange: ev => { k.when = ev.target.value; touch(); renderAbilities(); renderTooltip(); } }, VARIANT_RULES.map(r => h('option', { value: r.id, selected: r.id === (k.when || 'else'), title: r.text }, r.label)));
      const open = S.variantOpen.has(k.uid);
      return h('div', { class: 'varBranch', style: `--strip:#${k.color || p.color}` },
        h('div', { class: 'varEdge' }),
        sel,
        h('div', { class: 'varCard' + (variantToPlay(p) === k ? ' on' : '') },
          k.atlas && k.icon ? h('img', { src: iconUrl(k.atlas, k.icon), alt: '' }) : null,
          h('div', {}, h('strong', {}, `${i + 1}. ${k.name || 'Unnamed'}`), h('small', { class: 'dim' }, variantSummary(k))),
          h('div', { class: 'row' },
            h('button', { class: 'iconBtn', title: `Play ${k.name} on the character`, 'aria-label': 'Play', onclick: () => { playVariant(p, k); renderAbilities(); } }, '▶'),
            h('button', { class: 'iconBtn' + (open ? ' on' : ''), title: open ? 'Hide its settings' : 'Edit its values, animation and effects', 'aria-label': 'Edit',
              onclick: () => { if (open) S.variantOpen.delete(k.uid); else S.variantOpen.add(k.uid); renderAbilities(); } }, '✎'))));
    })));
  box.append(diagram);
  const problems = [];
  if (!kids.some(k => (k.when || 'else') === 'else') && !(['new', 'same'].every(r => kids.some(k => k.when === r))))
    problems.push('No variant covers every case: the last one is used when none of the conditions holds.');
  for (const r of VARIANT_RULES.filter(r => r.id !== 'else')) if (kids.filter(k => k.when === r.id).length > 1) problems.push(`Two variants share "${r.label}": only the first is ever used.`);
  for (const t of problems) box.append(h('span', { class: 'warnNote' }, t));

  // 2. try it: a run of uses on targets A/B/C, turn by turn, with the charges
  const sim = S.variantSim[p.uid] || (S.variantSim[p.uid] = ['A', 'A', 'B', 'B', 'B', 'A']);
  const strip = h('div', { class: 'varTurns' });
  const st = { used: false, last: null };
  let turn = 1;
  sim.forEach((target, n) => {
    const k = pickVariant(p, st, target);
    if (!k) return;
    const why = ruleOf(k.when).label;
    st.used = true; st.last = target;
    const c = Math.max(1, chargeOf(k));
    const cells = [];
    for (let j = 1; j < c; j++) cells.push(h('div', { class: 'varTurn charging', title: `Turn ${turn}: picks ${k.name} on ${target} (${why}) and charges` },
      h('small', { class: 'dim' }, `Turn ${turn++}`), h('b', {}, target), h('span', {}, k.name), h('small', {}, `charging · ${c - j} to go`)));
    cells.push(h('div', { class: 'varTurn hit', title: `Turn ${turn}: ${k.name} hits ${target}${c > 1 ? ' after its charge' : ''} (${why})` },
      h('small', { class: 'dim' }, `Turn ${turn++}`), h('b', {}, target), h('span', {}, k.name), h('small', {}, variantSummary(k).replace(/charges \d+ turns · /, ''))));
    strip.append(h('div', { class: 'varUse', style: `--strip:#${k.color || p.color}`, title: 'Click to play this variant on the character', onclick: () => { playVariant(p, k); renderAbilities(); } },
      h('div', { class: 'varUseHead' }, h('span', {}, `Use ${n + 1}`), h('small', { class: 'dim' }, why),
        h('button', { class: 'iconBtn', title: 'Take this use out', 'aria-label': 'Remove use', onclick: ev => { ev.stopPropagation(); sim.splice(n, 1); renderAbilities(); } }, '×')),
      h('div', { class: 'row' }, ...cells)));
  });
  const add = t => h('button', { title: `${p.name} is used on target ${t} next`, onclick: () => { sim.push(t); renderAbilities(); } }, `+ on ${t}`);
  const details = h('details', { class: 'motion', open: S.variantOpen.has(p.uid + ':sim'), 'data-tongue': 'Try it' },
    h('summary', {}, h('span', {}, 'Try it'), h('span', { class: 'sumText dim' }, `${sim.length} uses · ${turn - 1} turns`)),
    h('div', {},
      h('p', { class: 'dim note' }, 'Each use is the combatant picking this move on a target. The game checks the conditions once the target is picked and remembers it for next time; a variant still charging keeps charging (turns between uses are left out). Click a use to play its variant.'),
      h('div', { class: 'row', style: 'flex-wrap:wrap' }, add('A'), add('B'), add('C'), h('button', { onclick: () => { sim.length = 0; renderAbilities(); } }, 'Clear')),
      strip));
  details.addEventListener('toggle', () => { if (details.open) S.variantOpen.add(p.uid + ':sim'); else S.variantOpen.delete(p.uid + ':sim'); });
  box.append(details);

  // 3. the variants' own settings, for the ones opened with ✎
  for (const k of kids) if (S.variantOpen.has(k.uid)) box.append(abilityCard(k, kids.indexOf(k), kids, p));
  box.append(h('div', { class: 'row' },
    h('p', { class: 'dim note grow' }, 'In the game this is one ability card with one text for every case (click it in the tooltip to edit). Per variant N: {variant_N_damage} one hit\'s damage, {variant_N_hits} its hits, {variant_N_charge} its charge turns, {variant_N} its own text.'),
    h('button', { title: 'Write the text again from the variants and their conditions', onclick: () => resetMergedDesc(p) }, 'Rewrite text')));
  return box;
}
