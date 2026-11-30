using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using ABH.GameDatas.Interfaces;

namespace ABH.GameDatas.Battle.Skills
{
	public class AttackWithCritChanceSkill : AttackSkillTemplate
	{
		private float m_DamageMod;

		private float m_ChargeTurns;

		private float m_AttackCount;

		private float m_CritChance;

		private float m_CritDamage;

		// "crit_every": crit on every Nth consecutive hit of the same combatant on the same target instead of rolling "chance"
		private int m_CritEvery;

		private class CritCounter
		{
			public int Hits;

			public ICombatant LastTarget;
		}

		private static readonly ConditionalWeakTable<ICombatant, CritCounter> s_CritCounters = new ConditionalWeakTable<ICombatant, CritCounter>();

		private bool RollCrit(ICombatant source, ICombatant target)
		{
			if (m_CritEvery <= 0)
			{
				return !(m_CritChance / 100f < UnityEngine.Random.value);
			}
			var counter = s_CritCounters.GetOrCreateValue(source);
			// Switching targets restarts the count
			if (counter.LastTarget != target)
			{
				counter.LastTarget = target;
				counter.Hits = 0;
			}
			counter.Hits++;
			return counter.Hits % m_CritEvery == 0;
		}

		public override void Init(SkillGameData model)
		{
			base.Init(model);
			var value = 0f;
			base.Model.SkillParameters.TryGetValue("damage_in_percent", out value);
			m_DamageMod = value / 100f;
			base.Model.SkillParameters.TryGetValue("charge", out m_ChargeTurns);
			base.Model.SkillParameters.TryGetValue("attack_count", out m_AttackCount);
			base.Model.SkillParameters.TryGetValue("chance", out m_CritChance);
			base.Model.SkillParameters.TryGetValue("extra_damage_in_percent", out m_CritDamage);
			var critEvery = 0f;
			base.Model.SkillParameters.TryGetValue("crit_every", out critEvery);
			m_CritEvery = (int)critEvery;
			ModificationsOnDamageCalculation.Add(delegate(float damage, BattleGameData battle, ICombatant source, ICombatant target)
			{
				if (!RollCrit(source, target))
				{
					return damage;
				}
				VisualEffectSetting setting = null;
				if (DIContainerLogic.GetVisualEffectsBalancing().TryGetVisualEffectSetting("Crit", out setting))
				{
					SpawnVisualEffects(VisualEffectSpawnTiming.Affected, setting, new List<ICombatant> { source });
				}
				return damage * (1f + m_CritDamage / 100f);
			});
		}

		public override string GetLocalizedDescription(ICombatant invoker)
		{
			var dictionary = new Dictionary<string, string>();
			var num = Convert.ToInt32(m_DamageMod * invoker.ModifiedAttack);
			dictionary.Add("{value_1}", string.Empty + num);
			dictionary.Add("{value_2}", string.Empty + m_ChargeTurns);
			dictionary.Add("{value_3}", string.Empty + m_CritChance);
			dictionary.Add("{value_4}", string.Empty + m_AttackCount);
			dictionary.Add("{value_6}", string.Empty + m_CritDamage);
			dictionary.Add("{value_7}", string.Empty + m_CritEvery);
			return DIContainerInfrastructure.GetLocaService().GetSkillDescriptions(base.Model.SkillDescription, dictionary);
		}

		public override string GetLocalizedName()
		{
			return DIContainerInfrastructure.GetLocaService().GetSkillName(base.Model.SkillDescription, new Dictionary<string, string>());
		}
	}
}
