using System.Collections;
using System.Collections.Generic;
using System.Linq;
using ABH.GameDatas.Interfaces;
using ABH.Shared.BalancingData;
using ABH.Shared.Generic;
using UnityEngine;

namespace ABH.GameDatas.Battle.Skills
{
	public class SummonCombatant : SkillBattleDataBase
	{
		private float m_DamageMod;

		private float m_ChargeTurns;

		private float m_AttackCount;

		private float m_SummonedAmount;

		private string m_TableKey;

		private bool m_Spawn;

		private float m_ChargeMin;

		private bool m_UseAmount;

		private bool m_TableByQueuedCharge;

		public override void Init(SkillGameData model)
		{
			base.Init(model);
			base.Model.SkillParameters.TryGetValue("charge", out m_ChargeTurns);
			base.Model.SkillParameters.TryGetValue("charge_min", out m_ChargeMin);
			m_Spawn = base.Model.SkillParameters.ContainsKey("spawn");
			m_UseAmount = base.Model.SkillParameters.ContainsKey("use_amount");
			m_TableByQueuedCharge = base.Model.SkillParameters.TryGetValue("table_by_queued_charge", out var byQueued) && byQueued > 0f;
			m_TableKey = base.Model.SkillParameters.Keys.FirstOrDefault();
			base.Model.SkillParameters.TryGetValue(m_TableKey, out m_SummonedAmount);
		}

		public override IEnumerator DoAction(BattleGameData battle, ICombatant source, ICombatant target, bool shared = false, bool illusion = false)
		{
			m_Source = source;
			m_Targets = new List<ICombatant>();
			if (EvaluateCharge(battle, source, m_Targets, target))
			{
				m_Source.CombatantView.targetSheltered = null;
				yield break;
			}
			yield return source.CombatantView.m_BattleMgr.StartCoroutine(SummonWave(battle, source, false));
		}

		// The summon itself, without the charge. StrongestWaveSkill runs it straight away on every pirate captain
		// (strongest = the table of the longest charge that has one, whatever was rolled); the captain's own charge, if
		// any, is left alone.
		public IEnumerator SummonWave(BattleGameData battle, ICombatant source, bool strongest)
		{
			m_Source = source;
			m_Targets = new List<ICombatant>();
			SpawnVisualEffects(VisualEffectSpawnTiming.Start, m_VisualEffectSetting);
			yield return new WaitForSeconds(source.CombatantView.PlaySupportAnimation());
			var waveBalancing = DIContainerBalancing.Service.GetBalancingData<BattleParticipantTableBalancingData>(m_TableKey);
			// Random-length charges (charge_min) summon from "<table>_charge<turns>" when that table exists. Turns are the
			// charge as rolled when table_by_queued_charge is 1, otherwise what it took after being shortened/delayed.
			var chargeTurns = m_TableByQueuedCharge ? QueuedChargeDuration : FiredChargeDuration;
			BattleParticipantTableBalancingData chargeTable;
			if (strongest && m_ChargeMin > 0f)
			{
				for (var turns = Mathf.Max((int)m_ChargeTurns, (int)m_ChargeMin); turns >= 1; turns--)
				{
					if (DIContainerBalancing.Service.TryGetBalancingData<BattleParticipantTableBalancingData>(m_TableKey + "_charge" + turns, out chargeTable))
					{
						chargeTurns = turns;
						break;
					}
				}
			}
			if (m_ChargeMin > 0f && DIContainerBalancing.Service.TryGetBalancingData<BattleParticipantTableBalancingData>(m_TableKey + "_charge" + chargeTurns, out chargeTable))
			{
				waveBalancing = chargeTable;
			}
			// Bacon Draft: the summons join the summoner's side, next to it (the arena layout has no room for more).
			var draftBattle = source.CombatantView.m_BattleMgr as BattleMgr;
			if (BaconDraft.IsActive(battle) && draftBattle != null)
			{
				yield return draftBattle.StartCoroutine(BaconDraftDirector.For(draftBattle).Summon(source, waveBalancing, Mathf.Max(1, (int)m_SummonedAmount)));
				yield break;
			}
			var pigList = new List<PigGameData>();
			foreach (var entry in waveBalancing.BattleParticipants)
			{
				pigList.Add(new PigGameData(entry.NameId).SetDifficulties(battle.GetPlayerLevelForHotSpot(), battle.Balancing));
			}

			var maxPigsInBattle = DIContainerBalancing.GameConstantsBalancingDataProvider.MaxPigsInBattle;
			
			var piggies = battle.m_CombatantsByInitiative
				.Where(c => c.CombatantFaction == m_Source.CombatantFaction)
				.ToList();
			
			piggies.AddRange(battle.m_CombatantsPerFaction[Faction.Pigs].Where(p => p.IsKnockedOut));
			
			var summonedList = DIContainerLogic.GetBattleService().GenerateSummonsWeighted(piggies, waveBalancing, battle, (int)m_SummonedAmount, maxPigsInBattle, m_UseAmount);
			foreach (var summon in summonedList)
			{
				if (!battle.m_CombatantsPerFaction.ContainsKey(summon.CombatantFaction))
				{
					battle.m_CombatantsPerFaction.Add(summon.CombatantFaction, new List<ICombatant>());
				}
				summon.CurrentInitiative = m_Source.CurrentInitiative + 1;
				battle.m_CombatantsPerFaction[summon.CombatantFaction].Add(summon);
				summon.HasUsageDelay = true;
				summon.summoningType = SummoningType.Summoned;
			}
			if (summonedList.Count == 0)
			{
				source.CombatantView.m_AssetController.PlayMournAnim();
				yield return new WaitForSeconds(source.CombatantView.m_AssetController.GetMournAnimationLength());
				yield break;
			}
			yield return m_Source.CombatantView.m_BattleMgr.StartCoroutine(m_Source.CombatantView.m_BattleMgr.PlaceCharacter(m_Source.CombatantView.m_BattleMgr.m_PigCenterPosition, Faction.Pigs));
			if (m_Spawn)
			{
				yield return m_Source.CombatantView.m_BattleMgr.StartCoroutine(m_Source.CombatantView.m_BattleMgr.SpawnPigs());
			}
			else
			{
				yield return m_Source.CombatantView.m_BattleMgr.StartCoroutine(m_Source.CombatantView.m_BattleMgr.EnterPigs());
			}
			foreach (PigCombatant pig in summonedList)
			{
				if (pig.PassiveSkill != null)
				{
					pig.CombatantView.StartCoroutine(pig.PassiveSkill.DoAction(battle, pig, pig));
					pig.IsAttacking = false;
				}
			}
			DIContainerLogic.GetBattleService().AddPassiveEffects(battle);
			m_Source.CombatantView.m_BattleMgr.SpawnHealthBars();
		}

		public override string GetLocalizedDescription(ICombatant invoker)
		{
			var dictionary = new Dictionary<string, string>();
			dictionary.Add("{value_1}", string.Empty + m_SummonedAmount);
			dictionary.Add("{value_2}", string.Empty + m_ChargeTurns);
			dictionary.Add("{value_3}", string.Empty + m_ChargeMin);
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
