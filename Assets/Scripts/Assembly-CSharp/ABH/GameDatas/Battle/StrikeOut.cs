using System.Collections.Generic;
using System.Linq;
using ABH.GameDatas.Interfaces;
using ABH.Shared.Generic;
using ABH.Shared.Models.Generic;
using UnityEngine;

namespace ABH.GameDatas.Battle
{
	// Strike Out perk (Bomb's baseball glove, bird_weapon_black_baseball_glove): when the wearer's support skill goes off,
	// every ally it targets that uses ammo gets +PerkValue ammo right away, and a "Strike Out" blessing for Duration turns.
	// While it lasts, each ammo gain of that ally gives +PerkValue2 more. Ammo is whole numbers, so the fraction is banked
	// (Ammo.State.GainFraction) and paid out once it reaches 1: with 0.5, every second gain is one bigger.
	// Allies without an ammo weapon get neither. Using the support again refreshes the blessing.
	// Targets: every living ally for supports with "all", otherwise the support's target (AttackTarget) when it is an ally.
	public static class StrikeOut
	{
		public const string EffectIdent = "StrikeOut";

		public const int Duration = 3;

		// Extra ammo per gain from combatant's Strike Out blessing (0 without one)
		public static float GetGainBonus(ICombatant combatant)
		{
			BattleEffectGameData effect;
			if (combatant == null || combatant.CurrrentEffects == null || !combatant.CurrrentEffects.TryGetValue(EffectIdent, out effect) || effect == null || effect.m_IsRemoved)
			{
				return 0f;
			}
			var values = effect.m_Effects != null && effect.m_Effects.Count > 0 ? effect.m_Effects[0].Values : null;
			return values != null && values.Count > 0 ? Mathf.Max(0f, values[0]) : 0f;
		}

		public static void OnSkillFinished(BattleGameData battle, ICombatant combatant, SkillBattleDataBase skill)
		{
			if (battle == null || combatant == null || skill == null || skill.Model == null || skill.m_IsRageSkill || skill.Model.Balancing.TargetType != SkillTargetTypes.Support)
			{
				return;
			}
			var perk = UpgradeBlueprints.FindEquippedPerk(combatant, PerkType.StrikeOut);
			if (perk == null)
			{
				return;
			}
			// A charging support skill hasn't gone off yet
			if (combatant.CurrrentEffects != null && combatant.CurrrentEffects.ContainsKey("Charge_" + skill.Model.Balancing.AssetId))
			{
				return;
			}
			var name = DIContainerInfrastructure.GetLocaService().Tr("perk_strikeout_name", "Strike Out");
			foreach (var target in GetTargets(battle, combatant, skill))
			{
				if (!Ammo.UsesAmmo(target))
				{
					continue;
				}
				Ammo.Gain(target, Mathf.RoundToInt(perk.PerkValue), false);
				if (perk.PerkValue2 <= 0f)
				{
					continue;
				}
				var effects = new List<BattleEffect>
				{
					new BattleEffect
					{
						EffectTrigger = EffectTriggerType.OnTarget,
						EffectType = BattleEffectType.None,
						AfflicionType = SkillEffectTypes.Blessing,
						Values = new List<float> { perk.PerkValue2 },
						Duration = Duration,
						EffectAssetId = "OverCharge",
						EffectAtlasId = "Skills_Birds_01"
					}
				};
				new BattleEffectGameData(combatant, target, effects, Duration, battle, EffectIdent, SkillEffectTypes.Blessing, name, EffectIdent).AddEffect();
			}
		}

		private static List<ICombatant> GetTargets(BattleGameData battle, ICombatant combatant, SkillBattleDataBase skill)
		{
			var result = new List<ICombatant>();
			float all;
			if (skill.Model.SkillParameters != null && skill.Model.SkillParameters.TryGetValue("all", out all) && all > 0f)
			{
				List<ICombatant> allies;
				if (battle.m_CombatantsPerFaction != null && battle.m_CombatantsPerFaction.TryGetValue(combatant.CombatantFaction, out allies))
				{
					result.AddRange(allies.Where(IsValidTarget));
				}
				return result;
			}
			var target = combatant.AttackTarget;
			if (target != null && target.CombatantFaction == combatant.CombatantFaction && IsValidTarget(target))
			{
				result.Add(target);
			}
			return result;
		}

		private static bool IsValidTarget(ICombatant combatant)
		{
			return combatant != null && combatant.IsAlive && combatant.IsParticipating && !combatant.IsBanner;
		}
	}
}
