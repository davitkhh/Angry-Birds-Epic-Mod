using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using ABH.GameDatas.Interfaces;
using ABH.Shared.Generic;
using UnityEngine;

namespace ABH.GameDatas.Battle.Skills
{
	// Popcorn (the corn Dynamite Rogue): a corn bomb lobbed at the enemy side hits every enemy for damage_in_percent.
	// When it lands right on an enemy (only one is left, so the side's centre is that enemy, as SpawnProjectile aims
	// it) that one takes direct_hit_damage_in_percent instead. Then it pops: popcorn_count popcorn
	// (ForgeProjectile_popcorn) fly from where it landed at random combatants on the board, birds and pigs alike, the
	// thrower too, each hit dealing popcorn_damage_in_percent. Every popcorn picks on its own, so one combatant can
	// take several. An enemy the bomb landed right on is never picked.
	// The bomb is the skill's Forge projectile (anim_projectile, ForgeProjectile_corn_bomb), which switches to the
	// near-popping corn 70% into its flight (the Forge's mid-flight switch).
	// Combatant Forge previews the popcorn from this line (gamedata.template_spawns); keep it in step with FirePopcorn.
	// forge:spawn {"projectile": "ForgeProjectile_popcorn", "on": "hit", "once": true, "count": 4, "countParam": "popcorn_count", "interval": 0.07, "from": "event", "aim": "random", "pool": ["enemies", "allies", "self"], "notDirect": true}
	public class PopcornAttack : AttackSkillTemplate
	{
		public const string PopcornProjectile = "ForgeProjectile_popcorn";

		// seconds between two popcorn leaving
		private const float PopcornInterval = 0.07f;

		private float m_DamagePercent;

		private float m_DirectPercent;

		private float m_PopcornPercent;

		private float m_PopcornCount;

		private float m_ChargeTurns;

		// the enemy the bomb lands right on this attack (null: it lands between them)
		private ICombatant m_DirectHit;

		public override void Init(SkillGameData model)
		{
			base.Init(model);
			// (read this way so the Combatant Forge's template_values can follow them for its tooltip values)
			if (!base.Model.SkillParameters.TryGetValue("damage_in_percent", out m_DamagePercent))
			{
				m_DamagePercent = 90f;
			}
			if (!base.Model.SkillParameters.TryGetValue("direct_hit_damage_in_percent", out m_DirectPercent))
			{
				m_DirectPercent = 110f;
			}
			if (!base.Model.SkillParameters.TryGetValue("popcorn_damage_in_percent", out m_PopcornPercent))
			{
				m_PopcornPercent = 15f;
			}
			if (!base.Model.SkillParameters.TryGetValue("popcorn_count", out m_PopcornCount))
			{
				m_PopcornCount = 4f;
			}
			base.Model.SkillParameters.TryGetValue("charge", out m_ChargeTurns);
			m_ForceRanged = true;
			ActionsOnStartSkill.Add(delegate(BattleGameData battle, ICombatant source, List<ICombatant> targets, ICombatant target)
			{
				// only the living count: the bomb flies at the one left, or at the side's centre
				targets.RemoveAll(t => t == null || !t.IsAlive);
				m_DirectHit = targets.Count == 1 ? targets[0] : null;
				return 0f;
			});
			ModificationsOnDamageDealtCalculation.Add(delegate(float modifier, BattleGameData battle, ICombatant source, ICombatant target)
			{
				return target != null && target == m_DirectHit && m_DamagePercent > 0f ? modifier * (m_DirectPercent / m_DamagePercent) : modifier;
			});
			ActionsToDelayEnd.Add(FirePopcorn);
		}

		// Where the bomb came down: on the enemy it landed right on, else the enemy side's centre (SpawnProjectile)
		private Vector3? LandingPoint(ICombatant source)
		{
			if (m_DirectHit != null && m_DirectHit.CombatantView != null && m_DirectHit.CombatantView.m_AssetController.BodyCenter)
			{
				return m_DirectHit.CombatantView.m_AssetController.BodyCenter.position;
			}
			var mgr = source.CombatantView != null ? source.CombatantView.m_BattleMgr : null;
			if (mgr == null)
			{
				return null;
			}
			var centre = source.CombatantFaction != 0 ? mgr.m_BirdCenterPosition : mgr.m_PigCenterPosition;
			return centre ? centre.position : (Vector3?)null;
		}

		private static bool CanBeHit(ICombatant c)
		{
			return c != null && c.IsParticipating && c.CombatantView != null && c.CombatantView.m_AssetController != null && c.CombatantView.m_AssetController.BodyCenter;
		}

		// After the bomb's hits: the popcorn fly off and land one after another. Returns how long the skill waits.
		private float FirePopcorn(BattleGameData battle, ICombatant source, ICombatant target)
		{
			var direct = m_DirectHit;
			m_DirectHit = null;
			var count = Mathf.Max(0, Mathf.RoundToInt(m_PopcornCount));
			if (count <= 0 || source == null || source.CombatantView == null)
			{
				return 0f;
			}
			var from = LandingPoint(source);
			var mgr = source.CombatantView.m_BattleMgr;
			if (from == null || mgr == null)
			{
				return 0f;
			}
			var pool = battle.m_CombatantsByInitiative.Where(c => c != direct && CanBeHit(c)).ToList();
			if (pool.Count == 0)
			{
				return 0f;
			}
			var hasArt = ForgeProjectiles.Has(PopcornProjectile);
			var rig = source.CombatantView.m_AssetController;
			// what happens when, from now: each popcorn pops off (a sound), then lands (a sound and its hit)
			var events = new List<KeyValuePair<float, Action>>();
			var last = 0f;
			for (var i = 0; i < count; i++)
			{
				var victim = pool[UnityEngine.Random.Range(0, pool.Count)];
				var delay = i * PopcornInterval;
				var arrival = delay + 0.25f;
				if (hasArt)
				{
					var end = victim.CombatantView.m_AssetController.BodyCenter.position;
					arrival = ForgeProjectiles.Spawn(PopcornProjectile, mgr.m_BattleArea, from.Value, new List<Vector3> { end }, end, rig.transform.localScale, rig.gameObject.layer, false, null, delay);
				}
				arrival = Mathf.Clamp(arrival, delay, delay + 3f);
				last = Mathf.Max(last, arrival);
				events.Add(new KeyValuePair<float, Action>(delay, PopcornSound.Play));
				events.Add(new KeyValuePair<float, Action>(arrival, delegate
				{
					PopcornSound.Play();
					HitWithPopcorn(battle, source, victim);
				}));
			}
			events.Sort((a, b) => a.Key.CompareTo(b.Key));
			mgr.StartCoroutine(RunPopcorn(events));
			return last + 0.1f;
		}

		private IEnumerator RunPopcorn(List<KeyValuePair<float, Action>> events)
		{
			var start = Time.time;
			foreach (var e in events)
			{
				var wait = start + e.Key - Time.time;
				if (wait > 0f)
				{
					yield return new WaitForSeconds(wait);
				}
				e.Value();
			}
		}

		// One popcorn hit, like a collateral hit (AttackWithCollateralDamage): the source's and target's damage
		// modifiers apply, perks don't.
		private void HitWithPopcorn(BattleGameData battle, ICombatant source, ICombatant victim)
		{
			if (!CanBeHit(victim))
			{
				return;
			}
			var service = DIContainerLogic.GetBattleService();
			var damage = source.ModifiedAttack * (m_PopcornPercent / 100f);
			var before = source.CurrentSkillAttackValue;
			source.CurrentSkillAttackValue = damage;
			damage *= service.ApplyEffectsOnTriggerType(1f, EffectTriggerType.OnDealDamage, source, victim);
			// the shot flew into the victim: a shock shield answers it, thorns don't (RetaliationContact)
			var contactScope = RetaliationContact.Begin(HitContact.Projectile, source, victim);
			float received;
			try
			{
				received = service.ApplyEffectsOnTriggerType(1f, EffectTriggerType.OnReceiveDamage, victim, source);
			}
			finally
			{
				RetaliationContact.End(contactScope);
			}
			if (received > 0f)
			{
				victim.ReceiveDamage(damage * received * source.DamageModifier, source);
				service.DealDamageFromCurrentTurn(victim, battle, source);
				if (victim.IsAlive && victim.CombatantView != null)
				{
					victim.CombatantView.PlayHitAnimation();
				}
			}
			source.CurrentSkillAttackValue = before;
		}

		// Health bar preview: the bomb's hits, then each combatant's popcorn: one popcorn hits a given one of the N it
		// can pick with chance 1/N, so its nth popcorn hit shows at P(at least n of the popcorn pick it).
		public override void PreviewHealthChanges(HealthPreviewContext ctx)
		{
			if (ctx.Target.CombatantFaction == ctx.Source.CombatantFaction || PreviewStartsCharge(ctx.Source))
			{
				return;
			}
			var targets = ctx.FactionOf(ctx.Target).Where(t => t != null && t.IsAlive).ToList();
			var direct = targets.Count == 1 ? targets[0] : null;
			foreach (var t in targets)
			{
				var percent = t == direct ? m_DirectPercent : m_DamagePercent;
				ctx.AddHit(t, ctx.Source.ModifiedAttack * (percent / 100f), 1, m_ApplyPerks);
			}
			var count = Mathf.Max(0, Mathf.RoundToInt(m_PopcornCount));
			if (count <= 0)
			{
				return;
			}
			// combatants the bomb surely knocks out are gone before the popcorn pick
			var pool = ctx.Battle.m_CombatantsByInitiative.Where(c => c != null && c.IsParticipating && c != direct).Where(c =>
			{
				HealthForecast forecast;
				return !ctx.Forecasts.TryGetValue(c, out forecast) || !forecast.IsLethal;
			}).ToList();
			if (pool.Count == 0)
			{
				return;
			}
			var p = 1f / pool.Count;
			var popcorn = ctx.Source.ModifiedAttack * (m_PopcornPercent / 100f);
			foreach (var c in pool)
			{
				for (var n = 1; n <= count; n++)
				{
					var chance = AtLeast(n, count, p);
					if (chance > 0.001f)
					{
						ctx.AddHit(c, popcorn, 1, false, chance);
					}
				}
			}
		}

		// P(X >= n) for X ~ Binomial(count, p)
		private static float AtLeast(int n, int count, float p)
		{
			var below = 0.0;
			for (var i = 0; i < n; i++)
			{
				below += Choose(count, i) * Math.Pow(p, i) * Math.Pow(1.0 - p, count - i);
			}
			return Mathf.Clamp01((float)(1.0 - below));
		}

		private static double Choose(int n, int k)
		{
			var r = 1.0;
			for (var i = 1; i <= k; i++)
			{
				r = r * (n - k + i) / i;
			}
			return r;
		}

		public override string GetLocalizedDescription(ICombatant invoker)
		{
			var dictionary = new Dictionary<string, string>();
			dictionary.Add("{value_1}", string.Empty + Convert.ToInt32(invoker.ModifiedAttack * (m_DamagePercent / 100f)));
			dictionary.Add("{value_2}", string.Empty + m_ChargeTurns);
			dictionary.Add("{value_3}", string.Empty + Convert.ToInt32(invoker.ModifiedAttack * (m_DirectPercent / 100f)));
			dictionary.Add("{value_4}", string.Empty + m_PopcornCount);
			dictionary.Add("{value_5}", string.Empty + Convert.ToInt32(invoker.ModifiedAttack * (m_PopcornPercent / 100f)));
			return DIContainerInfrastructure.GetLocaService().GetSkillDescriptions(base.Model.SkillDescription, dictionary);
		}

		public override string GetLocalizedName()
		{
			var dictionary = new Dictionary<string, string>();
			dictionary.Add("{value_2}", string.Empty + m_ChargeTurns);
			return DIContainerInfrastructure.GetLocaService().GetSkillName(base.Model.SkillDescription, dictionary);
		}
	}
}
