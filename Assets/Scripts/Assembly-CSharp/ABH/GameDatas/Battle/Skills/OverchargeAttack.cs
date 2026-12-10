using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using ABH.GameDatas.Interfaces;
using ABH.Shared.Generic;
using ABH.Shared.Models.Generic;
using UnityEngine;

namespace ABH.GameDatas.Battle.Skills
{
	// Attacks (use "all" for every enemy) and counts how many turns in a row the caster has used it. On the
	// overcharge_uses-th use in a row (default 3) the caster explodes once the attack is done: it deals
	// explode_damage_in_percent of its attack to itself and every ally, and the count starts over.
	// "In a row" = on consecutive battle turns: a turn spent stunned, charging or on another skill breaks the streak.
	// The explosion plays the ability's Affected (3) effects on the caster and its allies.
	public class OverchargeAttack : AttackSkillTemplate
	{
		private class Streak
		{
			public BattleGameData Battle;

			public int LastTurn;

			public int Count;
		}

		private static readonly Dictionary<ICombatant, Streak> s_Streaks = new Dictionary<ICombatant, Streak>();

		private float m_DamageInPercent;

		private float m_ExplodeDamageInPercent;

		private float m_UsesToExplode = 3f;

		private bool m_Illusion;

		private bool m_ExplodeThisAttack;

		public override void Init(SkillGameData model)
		{
			base.Init(model);
			base.Model.SkillParameters.TryGetValue("damage_in_percent", out m_DamageInPercent);
			if (!base.Model.SkillParameters.TryGetValue("explode_damage_in_percent", out m_ExplodeDamageInPercent))
			{
				m_ExplodeDamageInPercent = m_DamageInPercent;
			}
			base.Model.SkillParameters.TryGetValue("overcharge_uses", out m_UsesToExplode);
			if (m_UsesToExplode < 1f)
			{
				m_UsesToExplode = 3f;
			}
			// hitting every enemy: a melee run-up goes to the middle of their side
			m_UseCenterPosition = base.Model.SkillParameters.ContainsKey("all");
			ActionsOnStartSkill.Add(delegate(BattleGameData battle, ICombatant source, List<ICombatant> targets, ICombatant target)
			{
				m_ExplodeThisAttack = false;
				if (m_Illusion)
				{
					return 0f;
				}
				var streak = GetStreak(battle, source);
				streak.Count = streak.LastTurn == battle.m_CurrentTurn - 1 ? streak.Count + 1 : 1;
				streak.LastTurn = battle.m_CurrentTurn;
				if (streak.Count >= Mathf.RoundToInt(m_UsesToExplode))
				{
					streak.Count = 0;
					m_ExplodeThisAttack = true;
				}
				return 0f;
			});
			ActionsOnEnd.Add(delegate(BattleGameData battle, ICombatant source, ICombatant target)
			{
				if (!m_ExplodeThisAttack)
				{
					return 0f;
				}
				m_ExplodeThisAttack = false;
				return Explode(battle, source);
			});
		}

		public override IEnumerator DoAction(BattleGameData battle, ICombatant source, ICombatant target, bool shared = false, bool illusion = false)
		{
			m_Illusion = illusion;
			return base.DoAction(battle, source, target, shared, illusion);
		}

		private static Streak GetStreak(BattleGameData battle, ICombatant source)
		{
			Streak streak;
			if (!s_Streaks.TryGetValue(source, out streak) || streak.Battle != battle)
			{
				// entries from finished battles are dropped
				foreach (var stale in s_Streaks.Where(p => p.Value.Battle != battle).Select(p => p.Key).ToList())
				{
					s_Streaks.Remove(stale);
				}
				streak = new Streak { Battle = battle, LastTurn = int.MinValue, Count = 0 };
				s_Streaks[source] = streak;
			}
			return streak;
		}

		// How many uses in a row the caster has made so far (0 when the streak is broken).
		private int CurrentStreak(BattleGameData battle, ICombatant source)
		{
			Streak streak;
			if (battle == null || !s_Streaks.TryGetValue(source, out streak) || streak.Battle != battle || streak.LastTurn != battle.m_CurrentTurn - 1)
			{
				return 0;
			}
			return streak.Count;
		}

		private float Explode(BattleGameData battle, ICombatant source)
		{
			if (!source.IsAlive)
			{
				return 0f;
			}
			var service = DIContainerLogic.GetBattleService();
			var damage = source.ModifiedAttack * (m_ExplodeDamageInPercent / 100f);
			var victims = battle.m_CombatantsByInitiative.Where(c => c.CombatantFaction == source.CombatantFaction && c != source && c.IsAlive && !c.IsBanner).ToList();
			victims.Insert(0, source);
			SpawnVisualEffects(VisualEffectSpawnTiming.Affected, m_VisualEffectSetting, victims);
			foreach (var victim in victims)
			{
				if (!victim.IsAlive)
				{
					continue;
				}
				var received = service.ApplyEffectsOnTriggerType(1f, EffectTriggerType.OnReceiveDamage, victim, source);
				if (received <= 0f)
				{
					continue;
				}
				victim.ReceiveDamage(damage * received, source);
				service.DealDamageFromCurrentTurn(victim, battle, source, true);
			}
			return source.CombatantView != null ? 0.8f : 0f;
		}

		// Enemy hits come from AttackSkillTemplate; the explosion shows when this use would be the overcharging one.
		public override void PreviewHealthChanges(HealthPreviewContext ctx)
		{
			base.PreviewHealthChanges(ctx);
			if (ctx.Target.CombatantFaction == ctx.Source.CombatantFaction || PreviewStartsCharge(ctx.Source))
			{
				return;
			}
			if (CurrentStreak(ctx.Battle, ctx.Source) + 1 < Mathf.RoundToInt(m_UsesToExplode))
			{
				return;
			}
			var damage = ctx.Source.ModifiedAttack * (m_ExplodeDamageInPercent / 100f);
			foreach (var victim in ctx.FactionOf(ctx.Source).Where(c => c != null && c.IsAlive && !c.IsBanner))
			{
				ctx.AddHit(victim, damage, 1, false);
			}
		}

		public override string GetLocalizedDescription(ICombatant invoker)
		{
			var dictionary = new Dictionary<string, string>();
			dictionary.Add("{value_1}", string.Empty + Convert.ToInt32(m_DamageInPercent / 100f * invoker.ModifiedAttack));
			dictionary.Add("{value_2}", string.Empty + Mathf.RoundToInt(m_UsesToExplode));
			dictionary.Add("{value_3}", string.Empty + Convert.ToInt32(m_ExplodeDamageInPercent / 100f * invoker.ModifiedAttack));
			return DIContainerInfrastructure.GetLocaService().GetSkillDescriptions(base.Model.SkillDescription, dictionary);
		}

		public override string GetLocalizedName()
		{
			return DIContainerInfrastructure.GetLocaService().GetSkillName(base.Model.SkillDescription, new Dictionary<string, string>());
		}
	}
}
