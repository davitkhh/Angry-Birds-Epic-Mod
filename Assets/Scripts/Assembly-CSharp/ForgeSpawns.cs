using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using ABH.GameDatas;
using ABH.GameDatas.Battle;
using ABH.GameDatas.Interfaces;
using ABH.Shared.Generic;
using UnityEngine;

// One entry of an ability's Spawned projectiles (Combatant Forge, Abilities tab). JsonUtility shape of
// Resources/ForgeSpawns/<skill NameId>.json, written by publish.write_skill_spawns.
[Serializable]
public class ForgeSpawnRule
{
	public string uid = string.Empty;

	public string projectile = string.Empty;

	// "carry": flies the attack's extra hits (collateral, chain: whatever its template hands to Ricochet.Hit) instead
	// of landing them at once or ricocheting; "own": fires shots of its own at combatants from the pool
	public string mode = "own";

	// "main" (the attack itself) or another entry's uid (each of its projectiles)
	public string of = "main";

	// impact (each target the attack hits) | launch | hit | bounce | end (of the attack's projectile, or of the entry's)
	public string on = "hit";

	public bool once;

	public float count = 1f;

	public string countParam = string.Empty;

	public float interval;

	public float delay;

	// event (where it happened; carried hits: the enemy the hit comes from) | hand (the user's main hand) | self
	public string from = "event";

	// random (repeats) | distinct (no repeats) | each (the pool in turn)
	public string aim = "random";

	public string[] pool = new string[0];

	public bool notDirect;

	// each landing plays the attack's Impact effects on whoever it lands on
	public bool impact;

	// own shots: damage on landing, % of the user's attack (damageParam: the skill parameter holding it, when set)
	public float damage;

	public string damageParam = string.Empty;
}

[Serializable]
public class ForgeSpawnList
{
	public ForgeSpawnRule[] rules = new ForgeSpawnRule[0];
}

// Runs an attack's spawned projectiles (ForgeSpawnRule) in battle. Hooks: AttackSkillTemplate (impact events, the carry
// scope around its damage delegates, waiting for landings before the attack ends), SkillBattleDataBase.ForgeEvent (its
// projectile's launch/hit/bounce/end) and Ricochet.Hit (carried hits). Combatant Forge's preview copies this
// (app.js spawnsOn / fireSpawn / carry).
public static class ForgeSpawns
{
	public const float MaxFlightSeconds = 3f;

	// longest an attack waits for its spawned projectiles to land
	public const float MaxWaitSeconds = 8f;

	private const int MaxDepth = 4;

	private const int MaxCount = 60;

	private static readonly Dictionary<string, ForgeSpawnRule[]> s_Cache = new Dictionary<string, ForgeSpawnRule[]>();

	// one attack's spawns: the "only the first" entries already used, and how many shots are still in the air
	private class Run
	{
		public readonly HashSet<string> Done = new HashSet<string>();

		public int Pending;
	}

	private static readonly Dictionary<SkillBattleDataBase, Run> s_Runs = new Dictionary<SkillBattleDataBase, Run>();

	// the attack whose damage delegates run now (AttackSkillTemplate): Ricochet.Hit hands its extra hits to its carrier
	private static SkillBattleDataBase s_Carrying;

	public static ForgeSpawnRule[] For(SkillBattleDataBase skill)
	{
		var id = skill != null && skill.Model != null && skill.Model.Balancing != null ? skill.Model.Balancing.NameId : null;
		if (string.IsNullOrEmpty(id))
		{
			return null;
		}
		ForgeSpawnRule[] rules;
		if (!s_Cache.TryGetValue(id, out rules))
		{
			var text = Resources.Load<TextAsset>("ForgeSpawns/" + id);
			if (text != null)
			{
				try
				{
					var list = JsonUtility.FromJson<ForgeSpawnList>(text.text);
					rules = list != null && list.rules != null && list.rules.Length > 0 ? list.rules : null;
				}
				catch (Exception ex)
				{
					DebugLog.Error("Forge spawns " + id + " failed to load: " + ex);
				}
			}
			s_Cache[id] = rules;
		}
		return rules;
	}

	private static Run RunOf(SkillBattleDataBase skill)
	{
		Run run;
		if (!s_Runs.TryGetValue(skill, out run))
		{
			run = s_Runs[skill] = new Run();
		}
		return run;
	}

	// The enemy a shot lands right on: the attack's only target
	private static ICombatant Direct(SkillBattleDataBase skill)
	{
		return skill.m_Targets != null && skill.m_Targets.Count == 1 ? skill.m_Targets[0] : null;
	}

	// ---- events

	// The attack's own events: "impact" on each target it hits (pos = that target)
	public static void AttackEvent(SkillBattleDataBase skill, string kind, ICombatant target)
	{
		if (For(skill) == null || target == null)
		{
			return;
		}
		var at = BodyCentre(target);
		if (at != null)
		{
			Event(skill, "main", kind, at.Value, RunOf(skill).Done, Direct(skill), 0);
		}
	}

	// SkillBattleDataBase.ForgeEvent: the attack's projectile was fired / hit / bounced / stopped at pos
	public static void ProjectileEvent(SkillBattleDataBase skill, int timing, Vector3 pos)
	{
		var kind = KindOf(timing);
		if (kind != null && For(skill) != null)
		{
			Event(skill, "main", kind, pos, RunOf(skill).Done, Direct(skill), 0);
		}
	}

	private static string KindOf(int timing)
	{
		switch (timing)
		{
		case ForgeEffectExtras.TimingProjectileLaunch:
			return "launch";
		case ForgeEffectExtras.TimingProjectileHit:
			return "hit";
		case ForgeEffectExtras.TimingProjectileBounce:
			return "bounce";
		case ForgeEffectExtras.TimingProjectileEnd:
			return "end";
		default:
			return null;
		}
	}

	private static void Event(SkillBattleDataBase skill, string of, string kind, Vector3 pos, HashSet<string> done, ICombatant direct, int depth)
	{
		var rules = For(skill);
		if (rules == null || depth > MaxDepth || skill.m_Source == null)
		{
			return;
		}
		foreach (var rule in rules)
		{
			if (rule == null || rule.mode == "carry" || string.IsNullOrEmpty(rule.projectile) || (string.IsNullOrEmpty(rule.of) ? "main" : rule.of) != of || rule.on != kind)
			{
				continue;
			}
			if (rule.once)
			{
				if (done.Contains(rule.uid))
				{
					continue;
				}
				done.Add(rule.uid);
			}
			Fire(skill, rule, pos, direct, depth);
		}
	}

	private static int CountOf(SkillBattleDataBase skill, ForgeSpawnRule rule)
	{
		float value;
		var count = !string.IsNullOrEmpty(rule.countParam) && skill.Model.SkillParameters != null && skill.Model.SkillParameters.TryGetValue(rule.countParam, out value) ? value : rule.count;
		return Mathf.Clamp(Mathf.RoundToInt(count), 0, MaxCount);
	}

	private static List<ICombatant> PoolOf(SkillBattleDataBase skill, ForgeSpawnRule rule, ICombatant direct)
	{
		var source = skill.m_Source;
		var battle = skill.ForgeBattle;
		var want = rule.pool != null && rule.pool.Length > 0 ? rule.pool : new[] { "enemies" };
		var all = battle != null ? battle.m_CombatantsByInitiative.Where(CanBeHit).ToList() : new List<ICombatant>();
		var pool = new List<ICombatant>();
		if (want.Contains("enemies"))
		{
			pool.AddRange(all.Where(c => c.CombatantFaction != source.CombatantFaction && !(rule.notDirect && c == direct)));
		}
		if (want.Contains("allies"))
		{
			pool.AddRange(all.Where(c => c.CombatantFaction == source.CombatantFaction && c != source));
		}
		if (want.Contains("self") && CanBeHit(source))
		{
			pool.Add(source);
		}
		return pool;
	}

	// An "own" entry fires: its shots leave one after another at combatants from its pool
	private static void Fire(SkillBattleDataBase skill, ForgeSpawnRule rule, Vector3 pos, ICombatant direct, int depth)
	{
		var count = CountOf(skill, rule);
		var pool = PoolOf(skill, rule, direct);
		if (count <= 0 || pool.Count == 0)
		{
			return;
		}
		List<ICombatant> bag = null;
		if (rule.aim == "distinct")
		{
			bag = pool.OrderBy(_ => UnityEngine.Random.value).ToList();
			count = Mathf.Min(count, bag.Count);
		}
		var origin = Origin(skill, rule, pos, null);
		for (var i = 0; i < count; i++)
		{
			var victim = bag != null ? bag[i] : rule.aim == "each" ? pool[i % pool.Count] : pool[UnityEngine.Random.Range(0, pool.Count)];
			var wait = Mathf.Max(0f, rule.delay) + i * Mathf.Max(0f, rule.interval);
			Shoot(skill, rule, origin, victim, wait, depth, delegate
			{
				Land(skill, rule, victim);
			});
		}
	}

	private static Vector3 Origin(SkillBattleDataBase skill, ForgeSpawnRule rule, Vector3 eventPos, ICombatant from)
	{
		if (rule.from == "hand")
		{
			var hand = MainHand(skill.m_Source);
			if (hand != null)
			{
				return hand.Value;
			}
		}
		if (rule.from == "self" || (rule.from == "hand"))
		{
			var body = BodyCentre(skill.m_Source);
			if (body != null)
			{
				return body.Value;
			}
		}
		var at = from != null ? BodyCentre(from) : null;
		return at ?? eventPos;
	}

	// One shot: flies after `wait` s, then `land` runs and its own hit event reaches the entries that come out of it
	private static void Shoot(SkillBattleDataBase skill, ForgeSpawnRule rule, Vector3 from, ICombatant victim, float wait, int depth, Action land)
	{
		var run = RunOf(skill);
		run.Pending++;
		var kid = new HashSet<string>();
		Action<int, Vector3> onEvent = (timing, at) =>
		{
			var kind = KindOf(timing);
			if (kind != null && kind != "hit")
			{
				Event(skill, rule.uid, kind, at, kid, victim, depth + 1);
			}
		};
		After(skill.m_Source, wait, delegate
		{
			var flight = Fly(skill.m_Source, rule.projectile, from, victim, onEvent);
			if (!ForgeProjectiles.Has(rule.projectile))
			{
				Event(skill, rule.uid, "launch", from, kid, victim, depth + 1);
			}
			After(skill.m_Source, flight, delegate
			{
				run.Pending--;
				try
				{
					land();
				}
				catch (Exception ex)
				{
					DebugLog.Error("Spawned projectile landing failed: " + ex);
				}
				var at = BodyCentre(victim);
				if (at != null)
				{
					Event(skill, rule.uid, "hit", at.Value, kid, victim, depth + 1);
				}
			});
		});
	}

	// An own shot lands: its damage (collateral-style: the damage modifiers apply, perks don't) and Impact effects
	private static void Land(SkillBattleDataBase skill, ForgeSpawnRule rule, ICombatant victim)
	{
		if (!CanBeHit(victim))
		{
			return;
		}
		var percent = rule.damage;
		float value;
		if (!string.IsNullOrEmpty(rule.damageParam) && skill.Model.SkillParameters != null && skill.Model.SkillParameters.TryGetValue(rule.damageParam, out value))
		{
			percent = value;
		}
		var source = skill.m_Source;
		if (percent > 0f && victim.IsAlive)
		{
			var service = DIContainerLogic.GetBattleService();
			var damage = source.ModifiedAttack * (percent / 100f);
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
				service.DealDamageFromCurrentTurn(victim, skill.ForgeBattle, source);
				if (victim.IsAlive && victim.CombatantView != null)
				{
					victim.CombatantView.PlayHitAnimation();
				}
			}
			source.CurrentSkillAttackValue = before;
		}
		if (rule.impact)
		{
			skill.SpawnImpactOn(victim);
		}
	}

	// ---- carried hits

	// AttackSkillTemplate wraps its damage delegates in this, so the extra hits they hand to Ricochet.Hit can be carried
	public static void BeginCarry(SkillBattleDataBase skill)
	{
		s_Carrying = skill;
	}

	public static void EndCarry()
	{
		s_Carrying = null;
	}

	// Ricochet.Hit: an extra hit from `from` to `to`. With a "carry" entry it flies that entry's projectile and lands on
	// arrival (true); false leaves it to Ricochet.
	// Whether Carry would fly a hit to 'to' (the attack being run has a carrying entry)
	public static bool WouldCarry(ICombatant to)
	{
		var skill = s_Carrying;
		var rules = skill != null ? For(skill) : null;
		return rules != null && skill.m_Source != null && CanBeHit(to) && rules.Any(r => r != null && r.mode == "carry" && !string.IsNullOrEmpty(r.projectile));
	}

	public static bool Carry(ICombatant from, ICombatant to, Action land)
	{
		var skill = s_Carrying;
		var rules = skill != null ? For(skill) : null;
		var rule = rules != null ? rules.FirstOrDefault(r => r != null && r.mode == "carry" && !string.IsNullOrEmpty(r.projectile)) : null;
		if (rule == null || !CanBeHit(to) || skill.m_Source == null)
		{
			return false;
		}
		var origin = Origin(skill, rule, BodyCentre(to) ?? Vector3.zero, from);
		Shoot(skill, rule, origin, to, Mathf.Max(0f, rule.delay), 0, delegate
		{
			// the carrying projectile flew into it (RetaliationContact)
			var contactScope = RetaliationContact.Begin(HitContact.Projectile, null, to);
			try
			{
				land();
			}
			finally
			{
				RetaliationContact.End(contactScope);
			}
			if (rule.impact && CanBeHit(to))
			{
				skill.SpawnImpactOn(to);
			}
		});
		return true;
	}

	// ---- the attack's end

	// Waits (at most MaxWaitSeconds) until every spawned projectile has landed, then forgets this attack's run
	public static IEnumerator WaitAll(SkillBattleDataBase skill)
	{
		Run run;
		if (skill == null || !s_Runs.TryGetValue(skill, out run))
		{
			yield break;
		}
		var until = Time.time + MaxWaitSeconds;
		while (run.Pending > 0 && Time.time < until)
		{
			yield return null;
		}
		s_Runs.Remove(skill);
	}

	// ---- health bar preview: own shots with damage, from the attack's own events (not chained ones)

	public static void Preview(HealthPreviewContext ctx, SkillBattleDataBase skill, List<ICombatant> targets)
	{
		var rules = For(skill);
		if (rules == null)
		{
			return;
		}
		var direct = targets.Count == 1 ? targets[0] : null;
		foreach (var rule in rules)
		{
			if (rule == null || rule.mode == "carry" || (!string.IsNullOrEmpty(rule.of) && rule.of != "main"))
			{
				continue;
			}
			var percent = rule.damage;
			float value;
			if (!string.IsNullOrEmpty(rule.damageParam) && skill.Model.SkillParameters.TryGetValue(rule.damageParam, out value))
			{
				percent = value;
			}
			var count = CountOf(skill, rule);
			if (percent <= 0f || count <= 0)
			{
				continue;
			}
			// how many times it fires: once, or for each target hit
			var times = rule.on == "impact" && !rule.once ? Mathf.Max(1, targets.Count) : 1;
			var want = rule.pool != null && rule.pool.Length > 0 ? rule.pool : new[] { "enemies" };
			var pool = new List<ICombatant>();
			if (want.Contains("enemies"))
			{
				pool.AddRange(ctx.Enemies(ctx.Source).Where(c => c != null && c.IsAlive && !(rule.notDirect && c == direct)));
			}
			if (want.Contains("allies"))
			{
				pool.AddRange(ctx.FactionOf(ctx.Source).Where(c => c != null && c.IsAlive && c != ctx.Source));
			}
			if (want.Contains("self"))
			{
				pool.Add(ctx.Source);
			}
			if (pool.Count == 0)
			{
				continue;
			}
			var amount = ctx.Source.ModifiedAttack * (percent / 100f);
			for (var k = 0; k < pool.Count; k++)
			{
				var c = pool[k];
				if (rule.aim == "distinct")
				{
					ctx.AddHit(c, amount, times, false, Mathf.Min(1f, (float)count / pool.Count));
				}
				else if (rule.aim == "each")
				{
					var hits = (count / pool.Count + (k < count % pool.Count ? 1 : 0)) * times;
					if (hits > 0)
					{
						ctx.AddHit(c, amount, hits, false);
					}
				}
				else
				{
					// random with repeats: its nth shot at c shows at P(at least n of the shots pick it)
					var total = count * times;
					for (var n = 1; n <= total; n++)
					{
						var chance = AtLeast(n, total, 1f / pool.Count);
						if (chance > 0.001f)
						{
							ctx.AddHit(c, amount, 1, false, chance);
						}
					}
				}
			}
		}
	}

	private static float AtLeast(int n, int count, float p)
	{
		var below = 0.0;
		for (var i = 0; i < n; i++)
		{
			var choose = 1.0;
			for (var j = 1; j <= i; j++)
			{
				choose = choose * (count - i + j) / j;
			}
			below += choose * Math.Pow(p, i) * Math.Pow(1.0 - p, count - i);
		}
		return Mathf.Clamp01((float)(1.0 - below));
	}

	// ---- flying

	private static bool CanBeHit(ICombatant c)
	{
		return c != null && c.IsParticipating && c.CombatantView != null && c.CombatantView.m_AssetController != null && c.CombatantView.m_AssetController.BodyCenter;
	}

	public static Vector3? BodyCentre(ICombatant who)
	{
		return CanBeHit(who) ? who.CombatantView.m_AssetController.BodyCenter.position : (Vector3?)null;
	}

	// Where a combatant's main hand is (null when its rig has none)
	public static Vector3? MainHand(ICombatant who)
	{
		if (who == null || who.CombatantView == null || who.CombatantView.m_AssetController == null || who.CombatantView.m_AssetController.MainHandBone == null)
		{
			return null;
		}
		return who.CombatantView.m_AssetController.MainHandBone.position;
	}

	// Flies `projectile` from `from` to `to`'s body centre; the seconds until it arrives (0: nothing flew)
	public static float Fly(ICombatant source, string projectile, Vector3 from, ICombatant to, Action<int, Vector3> onEvent = null)
	{
		try
		{
			if (string.IsNullOrEmpty(projectile) || source == null || source.CombatantView == null || !CanBeHit(to))
			{
				return 0f;
			}
			var end = to.CombatantView.m_AssetController.BodyCenter;
			var rig = source.CombatantView.m_AssetController;
			var area = source.CombatantView.m_BattleMgr != null ? source.CombatantView.m_BattleMgr.m_BattleArea : null;
			if (rig == null)
			{
				return 0f;
			}
			if (ForgeProjectiles.Has(projectile))
			{
				var arrival = ForgeProjectiles.Spawn(projectile, area, from, new List<Vector3> { end.position }, end.position, rig.transform.localScale, rig.gameObject.layer, false, onEvent);
				return Mathf.Clamp(arrival, 0f, MaxFlightSeconds);
			}
			var go = DIContainerInfrastructure.ProjectileAssetProvider.InstantiateObject(projectile, area, from, Quaternion.identity);
			if (go == null)
			{
				return 0f;
			}
			go.transform.position = from;
			go.transform.localScale = rig.transform.localScale;
			// drawn for flying level toward the enemy side: turned toward where it goes (SkillBattleDataBase.AimProjectile)
			var forward = new Vector2(Mathf.Sign(end.position.x - rig.transform.position.x), 0f);
			var travel = new Vector2(end.position.x - from.x, end.position.y - from.y);
			if (travel.sqrMagnitude > 0.0001f && forward.x != 0f)
			{
				var angle = Mathf.Atan2(travel.y, travel.x) - Mathf.Atan2(forward.y, forward.x);
				go.transform.rotation = Quaternion.Euler(0f, 0f, angle * Mathf.Rad2Deg);
			}
			UnityHelper.SetLayerRecusively(go, rig.gameObject.layer);
			var tween = go.GetComponentInChildren<CHMotionTween>();
			if (!tween)
			{
				UnityEngine.Object.Destroy(go);
				return 0f;
			}
			tween.m_StartTransform = null;
			tween.m_StartOffset = Vector3.zero;
			tween.m_EndTransform = end;
			tween.InvertCurves(end.position.y < from.y);
			tween.Play();
			UnityEngine.Object.Destroy(go, Mathf.Max(tween.MovementDuration, tween.m_DurationInSeconds));
			return Mathf.Clamp(tween.MovementDuration, 0f, MaxFlightSeconds);
		}
		catch (Exception ex)
		{
			DebugLog.Error("Spawned projectile failed: " + ex);
			return 0f;
		}
	}

	// Runs `then` after `seconds` (at once when there's nothing to run the wait on)
	public static void After(ICombatant source, float seconds, Action then)
	{
		var mgr = source != null && source.CombatantView != null ? source.CombatantView.m_BattleMgr : null;
		if (seconds <= 0f || mgr == null)
		{
			then();
			return;
		}
		mgr.StartCoroutine(Wait(seconds, then));
	}

	private static IEnumerator Wait(float seconds, Action then)
	{
		yield return new WaitForSeconds(seconds);
		then();
	}
}
