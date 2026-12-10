using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using ABH.GameDatas.Interfaces;
using ABH.Shared.Generic;

namespace ABH.GameDatas.Battle.Skills
{
	public class AttackWithPurgeSkill : AttackSkillTemplate
	{
		private float m_DamageMod;

		private float m_ChargeTurns;

		private float m_AttackCount;

		private float m_PurgeChance;

		// "purge_every": purge on every Nth consecutive hit of the same combatant on the same target instead of rolling "purge_chance"
		private int m_PurgeEvery;

		private class PurgeCounter
		{
			public int Hits;

			public ICombatant LastTarget;

			public bool PurgeThisHit;
		}

		private static readonly ConditionalWeakTable<ICombatant, PurgeCounter> s_PurgeCounters = new ConditionalWeakTable<ICombatant, PurgeCounter>();

		private bool RollPurge(ICombatant source, ICombatant target, bool isShared)
		{
			if (m_PurgeEvery <= 0)
			{
				return UnityEngine.Random.value <= m_PurgeChance / 100f;
			}
			var counter = s_PurgeCounters.GetOrCreateValue(source);
			if (isShared)
			{
				// Shared hits follow the direct hit's result without advancing the count
				return counter.PurgeThisHit;
			}
			// Switching targets restarts the count
			if (counter.LastTarget != target)
			{
				counter.LastTarget = target;
				counter.Hits = 0;
			}
			counter.Hits++;
			counter.PurgeThisHit = counter.Hits % m_PurgeEvery == 0;
			return counter.PurgeThisHit;
		}

		public override void Init(SkillGameData model)
		{
			base.Init(model);
			var value = 0f;
			base.Model.SkillParameters.TryGetValue("damage_in_percent", out value);
			m_DamageMod = value / 100f;
			base.Model.SkillParameters.TryGetValue("charge", out m_ChargeTurns);
			base.Model.SkillParameters.TryGetValue("attack_count", out m_AttackCount);
			base.Model.SkillParameters.TryGetValue("purge_chance", out m_PurgeChance);
			var purgeEvery = 0f;
			base.Model.SkillParameters.TryGetValue("purge_every", out purgeEvery);
			m_PurgeEvery = (int)purgeEvery;
			ModificationsOnEarlyDamageDealtCalculation.Add(delegate(float damage, BattleGameData battle, ICombatant source, ICombatant target)
			{
				ShareableActionPart(battle, source, target, false);
				return damage;
			});
		}

		public override void ShareableActionPart(BattleGameData battle, ICombatant source, ICombatant target, bool isShared)
		{
			if (!RollPurge(source, target, isShared))
			{
				return;
			}
			var num = DIContainerLogic.GetBattleService().RemoveBattleEffects(target, SkillEffectTypes.Blessing);
			if (num > 0)
			{
				VisualEffectSetting setting = null;
				if (DIContainerLogic.GetVisualEffectsBalancing().TryGetVisualEffectSetting("Purge", out setting))
				{
					SpawnVisualEffects(VisualEffectSpawnTiming.Affected, setting, new List<ICombatant> { target });
				}
			}
		}

		public override string GetLocalizedDescription(ICombatant invoker)
		{
			var dictionary = new Dictionary<string, string>();
			var num = Convert.ToInt32(m_DamageMod * invoker.ModifiedAttack);
			dictionary.Add("{value_1}", string.Empty + num);
			dictionary.Add("{value_2}", string.Empty + m_ChargeTurns);
			dictionary.Add("{value_3}", string.Empty + m_PurgeChance);
			dictionary.Add("{value_4}", string.Empty + m_AttackCount);
			dictionary.Add("{value_6}", string.Empty + m_PurgeChance);
			dictionary.Add("{value_7}", string.Empty + m_PurgeEvery);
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
