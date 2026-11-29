using System.Collections;
using System.Collections.Generic;
using System.Linq;
using ABH.GameDatas.Interfaces;
using ABH.Shared.Generic;
using ABH.Shared.Models.Generic;
using SmoothMoves;
using UnityEngine;

namespace ABH.GameDatas.Battle.Skills
{
	// "Conserve" passive: every heal the holder receives is cut by reduce_in_percent (20), and carry_multiplier (2) times
	// the amount cut is banked and added to the next heal. That sum is cut again, so the bank keeps rolling forward:
	//   total = heal + bank; received = total * 0.8; bank = (total - received) * 2.
	// The bank lives in the effect's Values[2]. BattleService.HealCurrentTurn calls Apply after all other heal modifiers
	// (the effect's EffectType has no trigger handler, so ApplyEffectsOnTriggerType ignores it).
	public class Conserve : SkillBattleDataBase
	{
		private const int ReduceIndex = 0;

		private const int MultiplierIndex = 1;

		private const int BankIndex = 2;

		private float m_ReduceInPercent = 20f;

		private float m_CarryMultiplier = 2f;

		public override void BoneAnimationUserTrigger(UserTriggerEvent triggerEvent)
		{
			base.BoneAnimationUserTrigger(triggerEvent);
		}

		public override void Init(SkillGameData model)
		{
			base.Init(model);
			float value;
			if (model.SkillParameters != null && model.SkillParameters.TryGetValue("reduce_in_percent", out value))
			{
				m_ReduceInPercent = value;
			}
			if (model.SkillParameters != null && model.SkillParameters.TryGetValue("carry_multiplier", out value))
			{
				m_CarryMultiplier = value;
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
			var values = new List<float> { m_ReduceInPercent, m_CarryMultiplier, 0f };
			var battleEffectGameData = new BattleEffectGameData(source, target, new List<BattleEffect>
			{
				new BattleEffect
				{
					EffectTrigger = EffectTriggerType.OnReceiveHealing,
					EffectType = BattleEffectType.Conserve,
					AfflicionType = base.Model.Balancing.EffectType,
					Values = values,
					Duration = base.Model.Balancing.EffectDuration,
					EffectAssetId = base.Model.Balancing.EffectIconAssetId,
					EffectAtlasId = base.Model.Balancing.EffectIconAtlasId
				}
			}, base.Model.Balancing.EffectDuration, battle, base.Model.Balancing.AssetId, base.Model.Balancing.EffectType, GetLocalizedName(), base.Model.SkillNameId);
			battleEffectGameData.AddEffect();
		}

		private static BattleEffect FindEffect(ICombatant target)
		{
			if (target == null || target.CurrrentEffects == null)
			{
				return null;
			}
			foreach (var data in target.CurrrentEffects.Values)
			{
				if (data == null || data.m_IsRemoved || data.m_Effects == null)
				{
					continue;
				}
				var effect = data.m_Effects.FirstOrDefault(e => e.EffectType == BattleEffectType.Conserve && e.Values != null && e.Values.Count > BankIndex);
				if (effect != null)
				{
					return effect;
				}
			}
			return null;
		}

		public static bool Has(ICombatant target)
		{
			return FindEffect(target) != null;
		}

		// The bank the holder's next heal starts with (0 without the passive).
		public static float Bank(ICombatant target)
		{
			var effect = FindEffect(target);
			return effect == null ? 0f : effect.Values[BankIndex];
		}

		// Pure maths shared by the real heal and the health preview: returns the healing received and the new bank.
		public static int Compute(int heal, float bank, float reduceInPercent, float multiplier, out float newBank)
		{
			var total = heal + bank;
			var received = Mathf.RoundToInt(total * Mathf.Clamp(100f - reduceInPercent, 0f, 100f) / 100f);
			newBank = Mathf.Max(0f, (total - received) * multiplier);
			return received;
		}

		// Called by BattleService.HealCurrentTurn with the heal after every other modifier. Updates the bank.
		public static int Apply(ICombatant target, int heal)
		{
			var effect = FindEffect(target);
			if (effect == null || heal <= 0)
			{
				return heal;
			}
			float newBank;
			var received = Compute(heal, effect.Values[BankIndex], effect.Values[ReduceIndex], effect.Values[MultiplierIndex], out newBank);
			DebugLog.Log("[Conserve] " + target.CombatantName + ": heal " + heal + " + bank " + effect.Values[BankIndex].ToString("0.#") + " -> " + received + ", new bank " + newBank.ToString("0.#"));
			effect.Values[BankIndex] = newBank;
			return received;
		}

		// Side-effect-free version for the health preview. bank = the simulated bank (Bank(target) for the first heal).
		public static int Preview(ICombatant target, int heal, ref float bank)
		{
			var effect = FindEffect(target);
			if (effect == null || heal <= 0)
			{
				return heal;
			}
			float newBank;
			var received = Compute(heal, bank, effect.Values[ReduceIndex], effect.Values[MultiplierIndex], out newBank);
			bank = newBank;
			return received;
		}

		public override string GetLocalizedDescription(ICombatant invoker)
		{
			var dictionary = new Dictionary<string, string>();
			dictionary.Add("{value_1}", m_ReduceInPercent.ToString("0"));
			dictionary.Add("{value_2}", m_CarryMultiplier.ToString("0.#"));
			return DIContainerInfrastructure.GetLocaService().GetSkillDescriptions(base.Model.SkillDescription, dictionary);
		}

		public override string GetLocalizedName()
		{
			return DIContainerInfrastructure.GetLocaService().GetSkillName(base.Model.SkillDescription, new Dictionary<string, string>());
		}
	}
}
