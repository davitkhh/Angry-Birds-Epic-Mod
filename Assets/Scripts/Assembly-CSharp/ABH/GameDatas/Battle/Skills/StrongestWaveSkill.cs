using System.Collections;
using System.Collections.Generic;
using System.Linq;
using ABH.GameDatas.Interfaces;
using UnityEngine;

namespace ABH.GameDatas.Battle.Skills
{
	// "All Hands on Deck": when the charge ends, every pirate captain on the caster's side (the caster too) calls aid at
	// once, one after another, each summoning its strongest wave: the "<table>_charge<N>" table with the highest N
	// (SummonCombatant.SummonWave). The captains don't spend their turn, and a Call Aid they are charging keeps charging.
	public class StrongestWaveSkill : SkillBattleDataBase
	{
		public const string CaptainPrefix = "pig_moustache_pirate_captain";

		private float m_ChargeTurns;

		public override void Init(SkillGameData model)
		{
			base.Init(model);
			base.Model.SkillParameters.TryGetValue("charge", out m_ChargeTurns);
		}

		public static bool IsPirateCaptain(ICombatant combatant)
		{
			return combatant != null && combatant.CombatantNameId != null && combatant.CombatantNameId.StartsWith(CaptainPrefix);
		}

		private static SummonCombatant GetSummon(ICombatant combatant)
		{
			var skills = combatant.GetSkills();
			return skills != null ? skills.OfType<SummonCombatant>().FirstOrDefault() : null;
		}

		private static List<ICombatant> GetCaptains(BattleGameData battle, ICombatant source)
		{
			return battle.m_CombatantsByInitiative.Where(c => c.CombatantFaction == source.CombatantFaction && c.IsAlive && c.IsParticipating && IsPirateCaptain(c) && GetSummon(c) != null).ToList();
		}

		public override IEnumerator DoAction(BattleGameData battle, ICombatant source, ICombatant target, bool shared = false, bool illusion = false)
		{
			DebugLog.Log("Trigger support skill: " + base.Model.Balancing.NameId);
			m_Source = source;
			m_Targets = GetCaptains(battle, source);
			if (EvaluateCharge(battle, source, m_Targets, target))
			{
				yield break;
			}
			SpawnVisualEffects(VisualEffectSpawnTiming.Start, m_VisualEffectSetting);
			var captains = GetCaptains(battle, source);
			// The caster gives the order; a captain caster then calls aid as part of it.
			if (!captains.Contains(source))
			{
				yield return new WaitForSeconds(source.CombatantView.PlaySupportAnimation());
			}
			foreach (var captain in captains)
			{
				if (!captain.IsAlive || !captain.IsParticipating)
				{
					continue;
				}
				yield return source.CombatantView.m_BattleMgr.StartCoroutine(GetSummon(captain).SummonWave(battle, captain, true));
			}
		}

		public override string GetLocalizedDescription(ICombatant invoker)
		{
			var dictionary = new Dictionary<string, string>();
			dictionary.Add("{value_2}", m_ChargeTurns.ToString("0"));
			return DIContainerInfrastructure.GetLocaService().GetSkillDescriptions(base.Model.SkillDescription, dictionary);
		}

		public override string GetLocalizedName()
		{
			return DIContainerInfrastructure.GetLocaService().GetSkillName(base.Model.SkillDescription, new Dictionary<string, string>());
		}
	}
}
