using System;
using System.Collections.Generic;
using ABH.GameDatas.Interfaces;
using ABH.Shared.Generic;
using ABH.Shared.Models.Generic;

namespace ABH.GameDatas.Battle.Skills
{
	// Hex: a (charged) attack that leaves a curse lasting EffectDuration turns. If the curse runs out instead of
	// being cleansed, the target is killed. The curse is keyed by the skill's AssetId, so its lasting visual is that
	// VisualEffectSetting's Affected entry (SkillFX_Curse_Hex: the spinning sigil under the target's feet).
	// Ticks with the caster's side like every effect a pig applies, and outlives a defeated caster.
	public class AttackAndApplyHex : AttackSkillTemplate
	{
		private float m_DamageMod;

		private float m_ChargeTurns;

		public override void Init(SkillGameData model)
		{
			base.Init(model);
			var value = 0f;
			base.Model.SkillParameters.TryGetValue("damage_in_percent", out value);
			m_DamageMod = value / 100f;
			base.Model.SkillParameters.TryGetValue("charge", out m_ChargeTurns);
			ActionsAfterDamageDealt.Add(delegate(float damage, BattleGameData battle, ICombatant source, ICombatant target)
			{
				ShareableActionPart(battle, source, target, false);
			});
		}

		public override void ShareableActionPart(BattleGameData battle, ICombatant source, ICombatant target, bool isShared)
		{
			if (!target.IsAlive)
			{
				return;
			}
			var battleEffectGameData = new BattleEffectGameData(source, target, new List<BattleEffect>
			{
				new BattleEffect
				{
					EffectTrigger = EffectTriggerType.OnDealDamagePerTurn,
					EffectType = BattleEffectType.None,
					Values = new List<float> { 0f },
					AfflicionType = base.Model.Balancing.EffectType,
					Duration = base.Model.Balancing.EffectDuration,
					EffectAssetId = base.Model.Balancing.EffectIconAssetId,
					EffectAtlasId = base.Model.Balancing.EffectIconAtlasId
				}
			}, base.Model.Balancing.EffectDuration, battle, base.Model.Balancing.AssetId, SkillEffectTypes.Curse, GetLocalizedName(), base.Model.SkillNameId);
			battleEffectGameData.EffectRemovedAction = delegate(BattleEffectGameData e)
			{
				OnHexRemoved(battle, source, target, e);
			};
			battleEffectGameData.AddEffect();
		}

		// Cleansing (or a re-hex replacing this one) removes the effect with turns left: nothing happens.
		private static void OnHexRemoved(BattleGameData battle, ICombatant source, ICombatant target, BattleEffectGameData effect)
		{
			if (effect.GetTurnsLeft() > 0 || target == null || !target.IsAlive || target.CombatantView == null)
			{
				return;
			}
			DebugLog.Log("[Hex] ran out on " + target.CombatantName + ": killed");
			// Straight to the health: damage reduction, shields and perks don't apply. Revive effects
			// (OnAllHealthLost) still do.
			target.ReceiveDamage(target.CurrentHealth, source);
			DIContainerLogic.GetBattleService().DealDamageFromCurrentTurn(target, battle, source, true, true, false, true);
			if (target.IsAlive)
			{
				target.CombatantView.PlayHitAnimation();
			}
		}

		public override string GetLocalizedDescription(ICombatant invoker)
		{
			var dictionary = new Dictionary<string, string>();
			dictionary.Add("{value_1}", string.Empty + Convert.ToInt32(m_DamageMod * invoker.ModifiedAttack));
			dictionary.Add("{value_2}", string.Empty + base.Model.Balancing.EffectDuration);
			dictionary.Add("{value_5}", string.Empty + m_ChargeTurns);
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
