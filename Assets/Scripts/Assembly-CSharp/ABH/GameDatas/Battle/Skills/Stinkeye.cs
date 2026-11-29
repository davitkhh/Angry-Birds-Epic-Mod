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
	// Pirate captain attack: marks the target. Every pirate attack is bonus_in_percent more effective on a marked bird
	// (yellow crosshair): damage, the values and durations of the curses it puts on the bird, heals pirates get from the
	// hit, rage it drains. Once every bird is marked, all marks refresh to empowered_duration turns and are empowered:
	// empowered_bonus_in_percent instead (red skull crosshair), and no bird can be marked until the empowered marks are gone.
	public class Stinkeye : AttackSkillTemplate
	{
		public const string EffectIdent = "Stinkeye";

		public const string AimIdent = "Stinkeye_Aim";

		public const string EmpoweredAimIdent = "Stinkeye_AimEmpowered";

		// The spinning crosshair on each marked bird (StinkeyeMark.cs, SkillFX_Curse_StinkeyeMark)
		public const string MarkIdent = "Stinkeye_Mark";

		private static bool s_RefreshingIndicators;

		// The marked bird a pirate's attack is resolving a hit on right now (AttackSkillTemplate), and how much more
		// effective it is; 1 = no hit in progress
		private static ICombatant s_HitTarget;

		private static float s_HitMultiplier = 1f;

		private float m_DamageMod;

		private float m_AttackCount;

		private float m_BonusPercent;

		private float m_EmpoweredBonusPercent;

		private float m_EmpoweredDuration;

		public override void Init(SkillGameData model)
		{
			base.Init(model);
			var value = 0f;
			base.Model.SkillParameters.TryGetValue("damage_in_percent", out value);
			m_DamageMod = value / 100f;
			base.Model.SkillParameters.TryGetValue("attack_count", out m_AttackCount);
			base.Model.SkillParameters.TryGetValue("bonus_in_percent", out m_BonusPercent);
			base.Model.SkillParameters.TryGetValue("empowered_bonus_in_percent", out m_EmpoweredBonusPercent);
			base.Model.SkillParameters.TryGetValue("empowered_duration", out m_EmpoweredDuration);
			ActionsAfterDamageDealt.Add(delegate(float damage, BattleGameData battle, ICombatant source, ICombatant target)
			{
				ShareableActionPart(battle, source, target, false);
			});
		}

		public override void ShareableActionPart(BattleGameData battle, ICombatant source, ICombatant target, bool isShared)
		{
			if (target.CombatantFaction != Faction.Birds || target.IsBanner || IsEmpowerActive(battle))
			{
				return;
			}
			AddMark(battle, source, target, base.Model.Balancing.EffectDuration, false);
			var birds = GetMarkableBirds(battle);
			if (birds.Count > 0 && birds.All(b => GetMark(b) != null))
			{
				foreach (var bird in birds)
				{
					AddMark(battle, source, bird, (int)m_EmpoweredDuration, true);
				}
			}
			RefreshIndicators(battle);
		}

		private void AddMark(BattleGameData battle, ICombatant source, ICombatant target, int duration, bool empowered)
		{
			new BattleEffectGameData(source, target, new List<BattleEffect>
			{
				new BattleEffect
				{
					EffectTrigger = EffectTriggerType.OnReceiveDamage,
					EffectType = BattleEffectType.Stinkeye,
					AfflicionType = base.Model.Balancing.EffectType,
					Values = new List<float> { m_BonusPercent, m_EmpoweredBonusPercent, empowered ? 1f : 0f },
					Duration = duration,
					EffectAssetId = base.Model.Balancing.EffectIconAssetId,
					EffectAtlasId = base.Model.Balancing.EffectIconAtlasId
				}
			}, duration, battle, EffectIdent, base.Model.Balancing.EffectType, GetLocalizedName(), base.Model.SkillNameId).AddEffect();
		}

		// Values: [bonus %, empowered bonus %, empowered (1/0)]
		public static bool IsEmpowered(BattleEffect effect)
		{
			return effect.Values.Count > 2 && effect.Values[2] > 0f;
		}

		public static float GetBonusPercent(BattleEffect effect)
		{
			return IsEmpowered(effect) ? effect.Values[1] : effect.Values[0];
		}

		public static bool IsPirate(ICombatant combatant)
		{
			return combatant is PigCombatant && combatant.CombatantNameId.Contains("pirate");
		}

		private static BattleEffect GetMark(ICombatant combatant)
		{
			var mark = GetMarkData(combatant);
			return mark == null ? null : mark.m_Effects.FirstOrDefault(e => e.EffectType == BattleEffectType.Stinkeye);
		}

		private static BattleEffectGameData GetMarkData(ICombatant combatant)
		{
			BattleEffectGameData mark;
			if (combatant.CurrrentEffects == null || !combatant.CurrrentEffects.TryGetValue(EffectIdent, out mark) || mark.m_IsRemoved || !mark.m_Effects.Any(e => e.EffectType == BattleEffectType.Stinkeye))
			{
				return null;
			}
			return mark;
		}

		private static List<ICombatant> GetMarkableBirds(BattleGameData battle)
		{
			List<ICombatant> birds;
			if (!battle.m_CombatantsPerFaction.TryGetValue(Faction.Birds, out birds))
			{
				return new List<ICombatant>();
			}
			return birds.Where(b => b.IsParticipating && !b.IsBanner).ToList();
		}

		private static List<ICombatant> GetMarkedBirds(BattleGameData battle, bool empowered)
		{
			return GetMarkableBirds(battle).Where(b => GetMark(b) != null && IsEmpowered(GetMark(b)) == empowered).ToList();
		}

		public static bool IsEmpowerActive(BattleGameData battle)
		{
			return GetMarkedBirds(battle, true).Count > 0;
		}

		// How much more effective source's attacks are on target: 1 + mark bonus for a pirate vs a marked enemy, else 1
		public static float GetEffectiveness(ICombatant source, ICombatant target)
		{
			if (source == null || target == null || source == target || !IsPirate(source) || target.CombatantFaction == source.CombatantFaction)
			{
				return 1f;
			}
			var mark = GetMark(target);
			return mark == null ? 1f : 1f + GetBonusPercent(mark) / 100f;
		}

		// Brackets a pirate attack's hit on one target, so heals and rage drains it causes are boosted too
		public static void BeginHit(ICombatant source, ICombatant target)
		{
			s_HitMultiplier = GetEffectiveness(source, target);
			s_HitTarget = s_HitMultiplier > 1f ? target : null;
		}

		public static void EndHit()
		{
			s_HitMultiplier = 1f;
			s_HitTarget = null;
		}

		// A heal on healed during a pirate's hit on a marked bird (life steal, heal-on-hit perks, ...)
		public static float ModifyHeal(ICombatant healed, float heal)
		{
			return s_HitTarget != null && heal > 0f && IsPirate(healed) ? heal * s_HitMultiplier : heal;
		}

		// Rage drained from target's faction during a pirate's hit on it
		public static float ModifyRageReduction(ICombatant target, float reduce)
		{
			return s_HitTarget != null && target == s_HitTarget ? reduce * s_HitMultiplier : reduce;
		}

		// Effects whose Values[0] is a strength that scales (damage over time %, debuff %). Capped where 100% is total.
		private static readonly Dictionary<BattleEffectType, float> s_ScaledValueCaps = new Dictionary<BattleEffectType, float>
		{
			{ BattleEffectType.DoDamage, float.MaxValue },
			{ BattleEffectType.DoWeaponDamage, float.MaxValue },
			{ BattleEffectType.IncreaseDamageReceived, float.MaxValue },
			{ BattleEffectType.ReduceRage, float.MaxValue },
			{ BattleEffectType.ReduceDamageDealt, 100f },
			{ BattleEffectType.ReduceDamageDealtAgainstSource, 100f },
			{ BattleEffectType.ReduceHealingReceived, 100f }
		};

		// A curse a pirate puts on a marked bird: longer (positive durations) and, for the types above, stronger.
		// Returns the new duration for the effect data.
		public static int AmplifyAppliedEffect(ICombatant source, ICombatant target, string effectIdent, List<BattleEffect> effects, int duration)
		{
			if (effectIdent == EffectIdent || effects == null || effects.Any(e => e.EffectType == BattleEffectType.Stinkeye))
			{
				return duration;
			}
			var multiplier = GetEffectiveness(source, target);
			if (multiplier <= 1f)
			{
				return duration;
			}
			foreach (var effect in effects)
			{
				if (effect.Duration > 0)
				{
					effect.Duration = ScaleDuration(effect.Duration, multiplier);
				}
				float cap;
				if (effect.Values != null && effect.Values.Count > 0 && s_ScaledValueCaps.TryGetValue(effect.EffectType, out cap))
				{
					// skills share one Values list between effects; scale a copy
					effect.Values = new List<float>(effect.Values);
					effect.Values[0] = Math.Min(effect.Values[0] * multiplier, Math.Max(cap, effect.Values[0]));
				}
			}
			return duration > 0 ? ScaleDuration(duration, multiplier) : duration;
		}

		public static int ScaleDuration(int duration, float multiplier)
		{
			return Math.Max(duration, Mathf.RoundToInt(duration * multiplier));
		}

		// Shows the yellow crosshair on every pirate while regular marks exist, the red skull crosshair while marks are
		// empowered. Called whenever effects change.
		public static void RefreshIndicators(BattleGameData battle)
		{
			List<ICombatant> pigs;
			if (battle == null || s_RefreshingIndicators || !battle.m_CombatantsPerFaction.TryGetValue(Faction.Pigs, out pigs))
			{
				return;
			}
			s_RefreshingIndicators = true;
			try
			{
				var marked = GetMarkedBirds(battle, false);
				var empowered = IsEmpowerActive(battle);
				var aimIcon = marked.Count == 1 ? "Target_" + marked[0].CombatantAssetId : "Target_Birds";
				foreach (var pig in pigs.ToList())
				{
					if (pig.CombatantView == null || pig.CombatantView.m_AssetController == null || pig.CombatantView.m_BattleMgr == null)
					{
						continue;
					}
					var pirate = pig.IsParticipating && IsPirate(pig);
					SetIndicator(pig, EmpoweredAimIdent, pirate && empowered, null);
					SetIndicator(pig, AimIdent, pirate && !empowered && marked.Count > 0, aimIcon);
				}
				RefreshMarks(battle);
			}
			finally
			{
				s_RefreshingIndicators = false;
			}
		}

		// The crosshair on every marked bird: spun up again when its mark is re-applied, red with blades once empowered
		private static void RefreshMarks(BattleGameData battle)
		{
			List<ICombatant> birds;
			if (!battle.m_CombatantsPerFaction.TryGetValue(Faction.Birds, out birds))
			{
				return;
			}
			foreach (var bird in birds.ToList())
			{
				var view = bird.CombatantView;
				if (view == null || view.m_AssetController == null || view.m_BattleMgr == null)
				{
					continue;
				}
				var data = GetMarkData(bird);
				if (data == null || !bird.IsParticipating || bird.IsBanner)
				{
					// a re-applied mark is removed and then added: only hide if it is still gone a frame later
					if (view.CheckAndContainsVisualEffect(MarkIdent))
					{
						view.m_BattleMgr.StartCoroutine(HideMarkLater(bird));
					}
					continue;
				}
				SetIndicator(bird, MarkIdent, true, null);
				if (!view.CheckAndContainsVisualEffect(MarkIdent))
				{
					continue;
				}
				var mark = view.LastingVisualEffects[MarkIdent].GetComponent<StinkeyeMark>();
				if (mark == null)
				{
					continue;
				}
				var empowered = IsEmpowered(GetMark(bird));
				if (mark.m_MarkData != data)
				{
					if (mark.m_MarkData != null && !empowered)
					{
						mark.Kick();
					}
					mark.m_MarkData = data;
				}
				mark.SetEmpowered(empowered);
			}
		}

		private static IEnumerator HideMarkLater(ICombatant bird)
		{
			yield return null;
			var view = bird.CombatantView;
			if (view != null && (GetMarkData(bird) == null || !bird.IsParticipating) && view.CheckAndContainsVisualEffect(MarkIdent))
			{
				SetIndicator(bird, MarkIdent, false, null);
			}
		}

		private static void SetIndicator(ICombatant pig, string ident, bool show, string icon)
		{
			var view = pig.CombatantView;
			var shown = view.CheckAndContainsVisualEffect(ident);
			if (!show)
			{
				if (shown)
				{
					var indicator = view.LastingVisualEffects[ident];
					UnityEngine.Object.Destroy(indicator, indicator.PlayAnimationOrAnimatorState("End"));
					view.LastingVisualEffects.Remove(ident);
				}
				return;
			}
			if (!shown)
			{
				VisualEffectSetting setting;
				if (!DIContainerLogic.GetVisualEffectsBalancing().TryGetVisualEffectSetting(ident, out setting))
				{
					return;
				}
				foreach (var visualEffect in setting.VisualEffects.Where(v => v.SpawnTiming == VisualEffectSpawnTiming.Affected))
				{
					view.m_BattleMgr.InstantiateEffect(pig, visualEffect, setting, new List<ICombatant> { pig }, false);
				}
			}
			if (icon != null && view.CheckAndContainsVisualEffect(ident))
			{
				var fx = view.LastingVisualEffects[ident].GetComponentInChildren<BattleFXController>();
				if (fx)
				{
					fx.SendParameter(icon);
				}
			}
		}

		public override string GetLocalizedDescription(ICombatant invoker)
		{
			var dictionary = new Dictionary<string, string>();
			var num = Convert.ToInt32(m_DamageMod * invoker.ModifiedAttack);
			dictionary.Add("{value_1}", string.Empty + num);
			dictionary.Add("{value_2}", string.Empty + base.Model.Balancing.EffectDuration);
			dictionary.Add("{value_3}", string.Empty + (100f + m_BonusPercent));
			dictionary.Add("{value_4}", string.Empty + m_AttackCount);
			dictionary.Add("{value_5}", string.Empty + m_EmpoweredDuration);
			dictionary.Add("{value_6}", string.Empty + (100f + m_EmpoweredBonusPercent));
			return DIContainerInfrastructure.GetLocaService().GetSkillDescriptions(base.Model.SkillDescription, dictionary);
		}

		public override string GetLocalizedName()
		{
			return DIContainerInfrastructure.GetLocaService().GetSkillName(base.Model.SkillDescription, new Dictionary<string, string>());
		}
	}
}
