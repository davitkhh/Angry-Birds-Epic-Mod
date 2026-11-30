using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using ABH.GameDatas.Interfaces;
using ABH.Shared.Generic;
using ABH.Shared.Models.Generic;
using SmoothMoves;
using UnityEngine;

namespace ABH.GameDatas.Battle.Skills
{
	// "Berserked" passive: attacks deal damage_per_health_lost_percent (1) % extra damage for every 1% of max health the
	// holder has lost in total. Healing does not lower the bonus (lose 30% -> +30%, heal it back, lose another 20% -> +50%).
	// The bonus resets when the holder is knocked out, i.e. before an Undead revive.
	// The bonus is a plain OnDealDamage IncreaseDamage effect whose Values[0] this skill keeps up to date from the
	// holder's HealthChanged event, so the battle maths and the health preview need no extra code.
	// Values: [0] bonus in percent, [1] total health lost in percent, [2] damage percent per health percent lost.
	public class IncreaseDamageByHealthLost : SkillBattleDataBase
	{
		private const int BonusIndex = 0;

		private const int LostIndex = 1;

		private const int RatioIndex = 2;

		private static readonly ConditionalWeakTable<ICombatant, Action<float, float>> s_Handlers = new ConditionalWeakTable<ICombatant, Action<float, float>>();

		// Which Berserked skill each holder carries, for the counter in the tap-and-hold overlay (BerserkedUI)
		private static readonly ConditionalWeakTable<ICombatant, string> s_SkillIds = new ConditionalWeakTable<ICombatant, string>();

		private float m_DamagePerHealthLostPercent = 1f;

		public override void BoneAnimationUserTrigger(UserTriggerEvent triggerEvent)
		{
			base.BoneAnimationUserTrigger(triggerEvent);
		}

		public override void Init(SkillGameData model)
		{
			base.Init(model);
			float value;
			if (model.SkillParameters != null && model.SkillParameters.TryGetValue("damage_per_health_lost_percent", out value))
			{
				m_DamagePerHealthLostPercent = value;
			}
		}

		public override IEnumerator DoAction(BattleGameData battle, ICombatant source, ICombatant target, bool shared = false, bool illusion = false)
		{
			DoActionInstant(battle, source, target);
			yield break;
		}

		public override void DoActionInstant(BattleGameData battle, ICombatant source, ICombatant target)
		{
			DebugLog.Log("Trigger passive skill: " + base.Model.Balancing.NameId + "; Target: " + target.CombatantName);
			m_Source = source;
			var values = new List<float> { 0f, 0f, m_DamagePerHealthLostPercent };
			var battleEffectGameData = new BattleEffectGameData(source, target, new List<BattleEffect>
			{
				new BattleEffect
				{
					EffectTrigger = EffectTriggerType.OnDealDamage,
					EffectType = BattleEffectType.IncreaseDamage,
					AfflicionType = base.Model.Balancing.EffectType,
					Values = values,
					Duration = base.Model.Balancing.EffectDuration,
					EffectAssetId = base.Model.Balancing.EffectIconAssetId,
					EffectAtlasId = base.Model.Balancing.EffectIconAtlasId
				}
			}, base.Model.Balancing.EffectDuration, battle, base.Model.Balancing.AssetId, base.Model.Balancing.EffectType, GetLocalizedName(), base.Model.SkillNameId);
			battleEffectGameData.AddEffect();
			Subscribe(target, base.Model.SkillNameId);
		}

		// One handler per combatant: re-applying the passive (swap crystal, re-init) replaces the old one.
		private static void Subscribe(ICombatant holder, string skillNameId)
		{
			Action<float, float> old;
			if (s_Handlers.TryGetValue(holder, out old))
			{
				holder.HealthChanged -= old;
				s_Handlers.Remove(holder);
			}
			Action<float, float> handler = (oldHealth, newHealth) => OnHealthChanged(holder, skillNameId, oldHealth, newHealth);
			holder.HealthChanged += handler;
			s_Handlers.Add(holder, handler);
			s_SkillIds.Remove(holder);
			s_SkillIds.Add(holder, skillNameId);
		}

		// The holder's current damage bonus in percent; false when it has no live Berserked effect.
		public static bool TryGetBonus(ICombatant holder, out float bonus)
		{
			bonus = 0f;
			string skillNameId;
			if (holder == null || !s_SkillIds.TryGetValue(holder, out skillNameId))
			{
				return false;
			}
			var effect = FindEffect(holder, skillNameId);
			if (effect == null)
			{
				return false;
			}
			bonus = effect.Values[BonusIndex];
			return true;
		}

		private static void OnHealthChanged(ICombatant holder, string skillNameId, float oldHealth, float newHealth)
		{
			var effect = FindEffect(holder, skillNameId);
			if (effect == null)
			{
				return;
			}
			if (newHealth <= 0f)
			{
				// Knocked out: an Undead revive starts over without the bonus
				effect.Values[LostIndex] = 0f;
				effect.Values[BonusIndex] = 0f;
				return;
			}
			var maxHealth = holder.ModifiedHealth;
			if (newHealth >= oldHealth || maxHealth <= 0f)
			{
				return;
			}
			effect.Values[LostIndex] += (oldHealth - newHealth) / maxHealth * 100f;
			effect.Values[BonusIndex] = Mathf.Floor(effect.Values[LostIndex]) * effect.Values[RatioIndex];
			DebugLog.Log("[Berserked] " + holder.CombatantName + ": lost " + effect.Values[LostIndex].ToString("0.#") + "% in total -> +" + effect.Values[BonusIndex].ToString("0") + "% damage");
		}

		private static BattleEffect FindEffect(ICombatant holder, string skillNameId)
		{
			if (holder == null || holder.CurrrentEffects == null)
			{
				return null;
			}
			foreach (var data in holder.CurrrentEffects.Values)
			{
				if (data == null || data.m_IsRemoved || data.m_Effects == null || data.m_SkillIdent != skillNameId)
				{
					continue;
				}
				var effect = data.m_Effects.FirstOrDefault(e => e.EffectType == BattleEffectType.IncreaseDamage && e.Values != null && e.Values.Count > RatioIndex);
				if (effect != null)
				{
					return effect;
				}
			}
			return null;
		}

		public override string GetLocalizedDescription(ICombatant invoker)
		{
			var effect = FindEffect(invoker, base.Model.SkillNameId);
			var dictionary = new Dictionary<string, string>();
			dictionary.Add("{value_1}", m_DamagePerHealthLostPercent.ToString("0.#"));
			dictionary.Add("{value_2}", (effect == null ? 0f : effect.Values[BonusIndex]).ToString("0"));
			return DIContainerInfrastructure.GetLocaService().GetSkillDescriptions(base.Model.SkillDescription, dictionary);
		}

		public override string GetLocalizedName()
		{
			return DIContainerInfrastructure.GetLocaService().GetSkillName(base.Model.SkillDescription, new Dictionary<string, string>());
		}
	}
}
