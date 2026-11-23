using System;
using System.Collections.Generic;
using System.Linq;
using ABH.GameDatas.Interfaces;
using ABH.Shared.Generic;
using ABH.Shared.Models.Generic;

namespace ABH.GameDatas.Battle.Skills
{
	// Stone Guard's class rage (Ancestral Strike): Heroic Strike (hits the pig with the most health for
	// damage_in_percent) that deals bonus_per_curse_in_percent % more damage for every negative effect on the target
	// when it lands (curses, stuns and blinds; see CountNegativeEffects), e.g. 15 -> x1.15 with one, x1.45 with three.
	// Chosen over the bird's rage by ClassRageSkills.
	public class RageAncestralStrike : RageRedBird
	{
		private float m_DamagePercent;

		private float m_BonusPerCurse;

		public override void Init(SkillGameData model)
		{
			base.Init(model);
			if (!base.Model.SkillParameters.TryGetValue("damage_in_percent", out m_DamagePercent))
			{
				m_DamagePercent = 100f;
			}
			base.Model.SkillParameters.TryGetValue("bonus_per_curse_in_percent", out m_BonusPerCurse);
			ModificationsOnDamageCalculation.Add((damage, battle, source, target) => damage * GetCurseMultiplier(target));
		}

		private float GetCurseMultiplier(ICombatant target)
		{
			if (target == null)
			{
				return 1f;
			}
			return 1f + m_BonusPerCurse / 100f * CountNegativeEffects(target);
		}

		// One per effect entry that is a curse, a stun, or a blind (a Miss chance on the target's own attacks put there
		// by someone else; a self-applied Miss is a dodge passive). Most stuns/blinds are already filed as curses, but
		// some come in as Environmental/SetPassive etc., so the effect itself is checked too. Each entry counts once.
		public static int CountNegativeEffects(ICombatant target)
		{
			if (target == null || target.CurrrentEffects == null)
			{
				return 0;
			}
			return target.CurrrentEffects.Values.Count(e => e != null && !e.m_IsRemoved && (e.m_EffectType == SkillEffectTypes.Curse || (e.m_Effects != null && e.m_Effects.Any(x => IsStunOrBlind(e, x)))));
		}

		private static bool IsStunOrBlind(BattleEffectGameData effectData, BattleEffect effect)
		{
			if (effect.EffectType == BattleEffectType.Stun)
			{
				return true;
			}
			return effect.EffectType == BattleEffectType.Miss && effect.EffectTrigger == EffectTriggerType.BeforeDealDamage && effectData.m_Source != null && effectData.m_Source != effectData.m_Target;
		}

		protected override float GetPreviewDamageMultiplier(HealthPreviewContext ctx, ICombatant target)
		{
			return GetCurseMultiplier(target);
		}

		public override string GetLocalizedDescription(ICombatant invoker)
		{
			var dictionary = new Dictionary<string, string>();
			dictionary.Add("{value_1}", string.Empty + Convert.ToInt32(m_DamagePercent / 100f * invoker.ModifiedAttack));
			dictionary.Add("{value_2}", string.Empty + m_BonusPerCurse);
			return DIContainerInfrastructure.GetLocaService().GetSkillDescriptions(base.Model.SkillDescription, dictionary);
		}
	}
}
