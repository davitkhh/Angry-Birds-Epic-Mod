using System;
using System.Collections.Generic;
using System.Linq;
using ABH.GameDatas.Interfaces;
using ABH.Shared.Generic;

namespace ABH.GameDatas.Battle.Skills
{
	public class AttackWithCollateralDamage : AttackSkillTemplate
	{
		private float m_DamageMod;

		private float m_ChargeTurns;

		private float m_AttackCount;

		private float m_CollateralDamageMod;

		private float m_CollateralDamage;

		private float m_AdditionalEnemiesAffected;

		private string m_AddtionalEffectInfo = string.Empty;

		public override void Init(SkillGameData model)
		{
			base.Init(model);
			var value = 0f;
			base.Model.SkillParameters.TryGetValue("damage_in_percent", out value);
			m_DamageMod = value / 100f;
			base.Model.SkillParameters.TryGetValue("charge", out m_ChargeTurns);
			base.Model.SkillParameters.TryGetValue("attack_count", out m_AttackCount);
			base.Model.SkillParameters.TryGetValue("additional_enemies_affected", out m_AdditionalEnemiesAffected);
			base.Model.SkillParameters.TryGetValue("collateral_damage_in_percent", out m_CollateralDamage);
			m_CollateralDamageMod = m_CollateralDamage / 100f;
			foreach (var key in base.Model.SkillParameters.Keys)
			{
				if (Math.Abs(base.Model.SkillParameters[key] - -1f) < 0.5f)
				{
					m_AddtionalEffectInfo = key;
				}
			}
			ActionsOnDamageDealt.Add(delegate(float damage, BattleGameData battle, ICombatant source, ICombatant target)
			{
				SpawnVisualEffects(VisualEffectSpawnTiming.Start, m_VisualEffectSetting);
				var list = battle.m_CombatantsByInitiative.Where(c => c.CombatantFaction != source.CombatantFaction && target != c && c.CombatantView != null).ToList();
				if (list.Count > 0)
				{
					var num = 0;
					while (list.Count > 0 && (float)num < m_AdditionalEnemiesAffected)
					{
						var combatant = list[UnityEngine.Random.Range(0, list.Count)];
						list.Remove(combatant);
						Ricochet.Hit(Ricochet.LastHit(target), combatant, delegate
						{
							HitCollateral(battle, source, combatant);
						});
						num++;
					}
				}
			});
		}

		// One collateral hit; with a projectile it lands when the ricochet arrives (Ricochet)
		private void HitCollateral(BattleGameData battle, ICombatant source, ICombatant combatant)
		{
			var effectedParam = 1f;
			var effectedParam2 = 1f;
			var num2 = source.ModifiedAttack * m_CollateralDamageMod;
			var currentSkillAttackValue = m_Source.CurrentSkillAttackValue;
			m_Source.CurrentSkillAttackValue = num2;
			effectedParam2 = DIContainerLogic.GetBattleService().ApplyEffectsOnTriggerType(effectedParam2, EffectTriggerType.OnDealDamage, m_Source, combatant);
			num2 *= effectedParam2;
			effectedParam = DIContainerLogic.GetBattleService().ApplyEffectsOnTriggerType(effectedParam, EffectTriggerType.OnReceiveDamage, combatant, m_Source);
			combatant.ReceiveDamage(num2 * effectedParam, source);
			VisualEffectSetting setting = null;
			if (DIContainerLogic.GetVisualEffectsBalancing().TryGetVisualEffectSetting(m_AddtionalEffectInfo, out setting))
			{
				SpawnVisualEffects(VisualEffectSpawnTiming.Start, setting, new List<ICombatant> { combatant });
			}
			DIContainerLogic.GetBattleService().DealDamageFromCurrentTurn(combatant, battle, source);
			m_Source.CurrentSkillAttackValue = currentSkillAttackValue;
		}

		// Health bar preview: collateral damage on up to m_AdditionalEnemiesAffected random other enemies
		protected override void PreviewAfterHit(HealthPreviewContext ctx, ICombatant target, HealthChange hit, float chance)
		{
			if (m_CollateralDamageMod <= 0f || m_AdditionalEnemiesAffected <= 0f)
			{
				return;
			}
			var others = ctx.Battle.m_CombatantsByInitiative.Where(c => c.CombatantFaction != ctx.Source.CombatantFaction && c != target && c.IsAlive && c.CombatantView != null).ToList();
			if (others.Count == 0)
			{
				return;
			}
			var picked = Math.Min(others.Count, (int)Math.Round(m_AdditionalEnemiesAffected));
			foreach (var other in others)
			{
				ctx.AddHit(other, ctx.Source.ModifiedAttack * m_CollateralDamageMod, 1, false, chance * picked / others.Count);
			}
		}

		public override string GetLocalizedDescription(ICombatant invoker)
		{
			var dictionary = new Dictionary<string, string>();
			var num = Convert.ToInt32(m_DamageMod * invoker.ModifiedAttack);
			dictionary.Add("{value_1}", string.Empty + num);
			dictionary.Add("{value_2}", string.Empty + m_ChargeTurns);
			dictionary.Add("{value_4}", string.Empty + m_AttackCount);
			dictionary.Add("{value_7}", string.Empty + DIContainerInfrastructure.GetFormatProvider().GetBattleStatsFormat(invoker.ModifiedAttack * (m_CollateralDamage / 100f)));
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
