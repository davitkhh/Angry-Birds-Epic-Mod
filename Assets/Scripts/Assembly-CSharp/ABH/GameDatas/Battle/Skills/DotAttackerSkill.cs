using System;
using System.Collections;
using System.Collections.Generic;
using ABH.GameDatas.Interfaces;
using ABH.Shared.Generic;
using ABH.Shared.Models.Generic;
using UnityEngine;

namespace ABH.GameDatas.Battle.Skills
{
	// Itching Pierce: blesses the target for EffectDuration turns. Every hit an enemy lands on it deals that enemy
	// enemy_damage_retaliated_percent of the caster's attack at once (like Reflect) and curses it with
	// damage over time (dot_damage_in_percent of the caster's attack each turn for dot_duration turns). Each hit adds its
	// own curse, so attacking the target several times stacks the damage.
	public class DotAttackerSkill : SkillBattleDataBase
	{
		private const string DotIconAssetId = "AttackCurse";

		private static int s_DotCounter;

		private int m_BuffDuration;

		private float m_DotPercent;

		private int m_DotDuration;

		private float m_RetaliatePercent;

		private bool m_Self;

		public override void Init(SkillGameData model)
		{
			base.Init(model);
			m_BuffDuration = base.Model.Balancing.EffectDuration;
			base.Model.SkillParameters.TryGetValue("dot_damage_in_percent", out m_DotPercent);
			var duration = 0f;
			m_DotDuration = base.Model.SkillParameters.TryGetValue("dot_duration", out duration) ? (int)duration : m_BuffDuration;
			base.Model.SkillParameters.TryGetValue("enemy_damage_retaliated_percent", out m_RetaliatePercent);
			m_Self = base.Model.SkillParameters.ContainsKey("self");
		}

		// The instant damage is fixed when the blessing is cast, as ThornSkill does (Brilliance excluded).
		private float RetaliateDamage(ICombatant caster)
		{
			return caster == null ? 0f : m_RetaliatePercent / 100f * caster.GetModifiedAttackExcludingPerk(PerkType.Brilliance);
		}

		private string EffectIdent
		{
			get { return string.IsNullOrEmpty(base.Model.Balancing.AssetId) ? base.Model.Balancing.NameId : base.Model.Balancing.AssetId; }
		}

		public override IEnumerator DoAction(BattleGameData battle, ICombatant source, ICombatant target, bool shared = false, bool illusion = false)
		{
			DebugLog.Log("Trigger support skill: " + base.Model.Balancing.NameId + "; Target: " + target.CombatantName);
			m_Source = source;
			m_Targets = new List<ICombatant> { m_Self ? source : target };
			SpawnVisualEffects(VisualEffectSpawnTiming.Start, m_VisualEffectSetting);
			yield return new WaitForSeconds(source.CombatantView.PlaySupportAnimation());
			if (target != source)
			{
				target.CombatantView.PlayCheerCharacter();
			}
			foreach (var blessed in m_Targets)
			{
				var effect = new BattleEffectGameData(source, blessed, new List<BattleEffect>
				{
					new BattleEffect
					{
						EffectTrigger = EffectTriggerType.OnReceiveDamage,
						EffectType = BattleEffectType.DotAttacker,
						AfflicionType = base.Model.Balancing.EffectType,
						Values = new List<float> { m_DotPercent, m_DotDuration, RetaliateDamage(source) },
						Duration = m_BuffDuration,
						EffectAssetId = base.Model.Balancing.EffectIconAssetId,
						EffectAtlasId = base.Model.Balancing.EffectIconAtlasId
					}
				}, m_BuffDuration, battle, EffectIdent, base.Model.Balancing.EffectType, GetLocalizedName(), base.Model.SkillNameId);
				effect.AddEffect();
			}
		}

		// Called by BattleService's DotAttacker handler for each hit on the blessed target. The curse belongs to the
		// caster, so its damage follows the caster's attack (BattleService DoDamage).
		public static void ApplyDot(BattleEffectGameData blessing, BattleEffect effect, ICombatant attacker)
		{
			if (blessing == null || effect == null || attacker == null || !attacker.IsAlive || effect.Values == null || effect.Values.Count < 2)
			{
				return;
			}
			var duration = (int)effect.Values[1];
			if (duration <= 0 || effect.Values[0] <= 0f)
			{
				return;
			}
			var ident = blessing.m_EffectIdent + "_dot_" + (++s_DotCounter);
			var curse = new BattleEffectGameData(blessing.m_Source, attacker, new List<BattleEffect>
			{
				new BattleEffect
				{
					EffectTrigger = EffectTriggerType.OnDealDamagePerTurn,
					EffectType = BattleEffectType.DoDamage,
					AfflicionType = SkillEffectTypes.Curse,
					Values = new List<float> { effect.Values[0] },
					Duration = duration,
					EffectAssetId = DotIconAssetId,
					EffectAtlasId = effect.EffectAtlasId
				}
			}, duration, blessing.m_Battle, ident, SkillEffectTypes.Curse, blessing.m_LocalizedName, blessing.m_SkillIdent);
			curse.m_AppliedBy = blessing.AppliedBy;
			curse.AddEffect();
		}

		public override string GetLocalizedDescription(ICombatant invoker)
		{
			var dictionary = new Dictionary<string, string>();
			dictionary.Add("{value_1}", string.Empty + Convert.ToInt32(m_DotPercent / 100f * invoker.ModifiedAttack));
			dictionary.Add("{value_2}", string.Empty + m_BuffDuration);
			dictionary.Add("{value_3}", string.Empty + m_DotDuration);
			dictionary.Add("{value_4}", string.Empty + Convert.ToInt32(RetaliateDamage(invoker)));
			return DIContainerInfrastructure.GetLocaService().GetSkillDescriptions(base.Model.SkillDescription, dictionary);
		}

		public override string GetLocalizedName()
		{
			return DIContainerInfrastructure.GetLocaService().GetSkillName(base.Model.SkillDescription, new Dictionary<string, string>());
		}
	}
}
