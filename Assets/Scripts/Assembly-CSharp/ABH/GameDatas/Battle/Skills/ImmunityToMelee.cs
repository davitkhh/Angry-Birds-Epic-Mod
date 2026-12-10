using System.Collections;
using System.Collections.Generic;
using System.Linq;
using ABH.GameDatas.Interfaces;
using ABH.Shared.Generic;

namespace ABH.GameDatas.Battle.Skills
{
	// Passive: melee attacks can't hit this combatant. AttackSkillTemplate drops it from a melee attack's targets, so the
	// attacker still swings, but there is no damage, rage, perk or effect. Ranged and multi-target attacks hit as normal.
	public class ImmunityToMelee : SkillBattleDataBase
	{
		public static bool IsImmune(ICombatant target)
		{
			return target.GetSkills().Any(s => s is ImmunityToMelee);
		}

		// AI: this attack would be a melee swing at an immune target (no damage, no effect).
		public static bool IsWastedOn(BattleGameData battle, ICombatant source, SkillBattleDataBase skill, ICombatant target)
		{
			var attack = skill as AttackSkillTemplate;
			if (attack == null || target == null || source == null || target.CombatantFaction == source.CombatantFaction || !IsImmune(target))
			{
				return false;
			}
			try
			{
				return attack.WouldBeMelee(battle, source, target);
			}
			catch
			{
				return false;
			}
		}

		public static bool IsWastedOn(BattleGameData battle, ICombatant source, SkillGameData skill, ICombatant target)
		{
			return skill != null && IsWastedOn(battle, source, InstanceOf(source, skill), target);
		}

		// The source's own instance of skill (it carries the attack's melee state), else a fresh one.
		public static SkillBattleDataBase InstanceOf(ICombatant source, SkillGameData skill)
		{
			var own = source.GetSkills().FirstOrDefault(s => s != null && s.Model == skill);
			return own ?? skill.GenerateSkillBattleData();
		}

		private static List<ICombatant> Foes(BattleGameData battle, ICombatant source)
		{
			return battle.m_CombatantsByInitiative.Where(c => c.CombatantFaction != source.CombatantFaction && c.IsParticipating && c.IsAlive).ToList();
		}

		// Every foe the attack could go for is immune to it.
		public static bool IsWastedOnAll(BattleGameData battle, ICombatant source, SkillBattleDataBase skill)
		{
			if (!(skill is AttackSkillTemplate) || battle == null || source == null)
			{
				return false;
			}
			var foes = Foes(battle, source);
			return foes.Count > 0 && foes.All(f => IsWastedOn(battle, source, skill, f));
		}

		// Drops the targets the attack would whiff on, unless that leaves none.
		public static List<ICombatant> DropWasted(BattleGameData battle, ICombatant source, SkillGameData skill, List<ICombatant> targets)
		{
			if (battle == null || skill == null || targets == null || targets.Count == 0 || !targets.Any(IsImmune))
			{
				return targets;
			}
			var instance = InstanceOf(source, skill);
			var kept = targets.Where(t => !IsWastedOn(battle, source, instance, t)).ToList();
			return kept.Count > 0 ? kept : targets;
		}

		// A foe the attack can hurt in place of an immune pick (random), or null when every foe is immune.
		public static ICombatant Retarget(BattleGameData battle, ICombatant source, SkillGameData skill)
		{
			var instance = InstanceOf(source, skill);
			var foes = Foes(battle, source).Where(f => !IsWastedOn(battle, source, instance, f)).ToList();
			return foes.Count > 0 ? foes[UnityEngine.Random.Range(0, foes.Count)] : null;
		}

		// When the picked attack would whiff on every foe (only melee-immune ones left), another move of the source that
		// isn't wasted: an attack that lands (ranged or multi-target), else a support skill with a target. Otherwise skill.
		public static SkillBattleDataBase AvoidWastedMove(BattleGameData battle, ICombatant source, SkillBattleDataBase skill)
		{
			if (skill == null || skill.m_IsRageSkill || source == null || source.IsCharging || !IsWastedOnAll(battle, source, skill))
			{
				return skill;
			}
			var moves = source.GetSkills().Where(s => s != null && s != skill && !s.m_IsRageSkill && Ammo.CanAfford(source, s)).ToList();
			var attack = moves.FirstOrDefault(s => s.Model.Balancing.TargetType == SkillTargetTypes.Attack && !s.Model.SkillParameters.ContainsKey("charge") && !IsWastedOnAll(battle, source, s))
				?? moves.FirstOrDefault(s => s.Model.Balancing.TargetType == SkillTargetTypes.Attack && !IsWastedOnAll(battle, source, s));
			if (attack != null)
			{
				return attack;
			}
			var service = DIContainerLogic.GetBattleService();
			var keptTarget = source.AttackTarget;
			try
			{
				foreach (var support in moves.Where(s => s.Model.Balancing.TargetType == SkillTargetTypes.Support))
				{
					if (service.GetNextTarget(battle, source, support.Model, source.CombatantFaction))
					{
						source.ComboInfo = null;
						return support;
					}
				}
			}
			catch
			{
			}
			finally
			{
				source.AttackTarget = keptTarget;
			}
			return skill;
		}

		public override IEnumerator DoAction(BattleGameData battle, ICombatant source, ICombatant target, bool shared = false, bool illusion = false)
		{
			yield break;
		}

		public override string GetLocalizedDescription(ICombatant invoker)
		{
			return DIContainerInfrastructure.GetLocaService().GetSkillDescriptions(base.Model.SkillDescription, new Dictionary<string, string>());
		}

		public override string GetLocalizedName()
		{
			return DIContainerInfrastructure.GetLocaService().GetSkillName(base.Model.SkillDescription, new Dictionary<string, string>());
		}
	}
}
