using System.Collections;
using System.Collections.Generic;
using System.Linq;
using ABH.GameDatas.Interfaces;
using ABH.Shared.Generic;
using ABH.Shared.Models.Generic;
using UnityEngine;

namespace ABH.GameDatas.Battle.Skills
{
	// "Amputate": removes one Blessing (positive status effect) from an ally, or the caster itself, and heals it by
	// (turns the Blessing had left) * "heal_per_turn_in_percent"% of its max health. "Turns left" is the number its
	// bubble shows. Permanent Blessings (no duration) are never picked. An Intellegent caster chooses the ally AND the
	// Blessing (IntellegentPlanner scores every pair, so it also decides whether Amputate beats its other moves);
	// anyone else picks a random valid ally and a random Blessing. With no valid ally the AI does not pick this skill
	// (hooks in BattleService.GetCurrentSkillFromComboAndUpdateCombo and GetNextTarget).
	public class Amputate : SkillBattleDataBase
	{
		private float m_HealPerTurn;

		public override void Init(SkillGameData model)
		{
			base.Init(model);
			if (!base.Model.SkillParameters.TryGetValue("heal_per_turn_in_percent", out m_HealPerTurn))
			{
				m_HealPerTurn = 15f;
			}
		}

		public static bool IsAmputateSkill(SkillGameData skill)
		{
			return skill != null && skill.Balancing.SkillTemplateType == typeof(Amputate).Name;
		}

		public static float HealPerTurn(SkillGameData skill)
		{
			float value;
			return skill != null && skill.SkillParameters.TryGetValue("heal_per_turn_in_percent", out value) ? value : 15f;
		}

		// Blessings on the ally that Amputate can take off: timed, still running, and not shielded by ImmunityToPurge.
		public static List<BattleEffectGameData> RemovableBlessings(ICombatant ally)
		{
			var result = new List<BattleEffectGameData>();
			if (ally == null || ally.CurrrentEffects == null)
			{
				return result;
			}
			if (ally.CurrrentEffects.Values.Any(e => e != null && !e.m_IsRemoved && e.m_Effects != null && e.m_Effects.Any(effect => effect.EffectType == BattleEffectType.ImmunityToPurge)))
			{
				return result;
			}
			foreach (var e in ally.CurrrentEffects.Values)
			{
				if (e != null && !e.m_IsRemoved && e.m_EffectType == SkillEffectTypes.Blessing && e.TotalDuration >= 0 && e.GetTurnsLeft() > 0)
				{
					result.Add(e);
				}
			}
			return result;
		}

		public static bool IsValidAlly(ICombatant source, ICombatant ally)
		{
			return ally != null && source != null && ally.CombatantFaction == source.CombatantFaction && ally.IsParticipating && ally.IsAlive && ally.CombatantView != null && RemovableBlessings(ally).Count > 0;
		}

		public static List<ICombatant> ValidAllies(BattleGameData battle, ICombatant source)
		{
			return battle.m_CombatantsByInitiative.Where(c => IsValidAlly(source, c)).ToList();
		}

		// A random ally with a Blessing Amputate can remove, or null.
		public static ICombatant PickAlly(BattleGameData battle, ICombatant source)
		{
			var allies = ValidAllies(battle, source);
			return allies.Count == 0 ? null : allies[Random.Range(0, allies.Count)];
		}

		public override IEnumerator DoAction(BattleGameData battle, ICombatant source, ICombatant target, bool shared = false, bool illusion = false)
		{
			m_Source = source;
			m_Battle = battle;
			m_InitialTarget = target;
			// The target was picked at the start of the turn; pick again if that ally no longer qualifies.
			// (Not for a player-controlled caster: the player's pick stands.)
			var ally = IsValidAlly(source, target) ? target : BaconDraft.UsesPickedTarget(source) ? null : PickAlly(battle, source);
			if (ally == null)
			{
				yield break;
			}
			DebugLog.Log("Trigger support skill: " + base.Model.Balancing.NameId + "; Target: " + ally.CombatantName);
			m_InitialTarget = ally;
			m_Targets = new List<ICombatant> { ally };
			SpawnVisualEffects(VisualEffectSpawnTiming.Start, m_VisualEffectSetting);
			yield return new WaitForSeconds(source.CombatantView.PlaySupportAnimation());
			// The animation took a while: re-read what is still on the ally.
			var blessings = RemovableBlessings(ally);
			if (blessings.Count == 0 || !ally.IsAlive)
			{
				yield break;
			}
			// An Intellegent caster takes off the Blessing it planned with (re-scored now); anyone else a random one.
			var blessing = IntellegentPlanner.BestAmputateBlessing(battle, source, ally, this);
			if (blessing == null || !blessings.Contains(blessing))
			{
				blessing = blessings[Random.Range(0, blessings.Count)];
			}
			var turnsLeft = blessing.GetTurnsLeft();
			var battleService = DIContainerLogic.GetBattleService();
			if (battleService.ApplyEffectsOnTriggerType(1f, EffectTriggerType.OnRemoveBlessing, ally, ally) == -1f)
			{
				yield break;
			}
			blessing.RemoveEffect();
			VisualEffectSetting setting = null;
			if (DIContainerLogic.GetVisualEffectsBalancing().TryGetVisualEffectSetting("Cleanse", out setting))
			{
				SpawnVisualEffects(VisualEffectSpawnTiming.Affected, setting, new List<ICombatant> { ally });
			}
			var heal = ally.ModifiedHealth * turnsLeft * m_HealPerTurn / 100f;
			if (heal > 0f)
			{
				if (DIContainerLogic.GetVisualEffectsBalancing().TryGetVisualEffectSetting(turnsLeft >= 2 ? "Heal_Strong" : "Heal_Weak", out setting))
				{
					SpawnVisualEffects(VisualEffectSpawnTiming.Affected, setting, new List<ICombatant> { ally });
				}
				ally.HealDamage(heal, source);
				battleService.HealCurrentTurn(ally, battle, true, false, false, false, true, source);
			}
			SpawnVisualEffects(VisualEffectSpawnTiming.Impact, m_VisualEffectSetting);
		}

		// Health bar preview: the Blessing is random, so the heal is drawn in layers: the smallest possible heal for sure,
		// each bigger one on top at the chance of healing at least that much. An Intellegent caster's pick is known.
		public override void PreviewHealthChanges(HealthPreviewContext ctx)
		{
			var ally = ctx.Target;
			if (!IsValidAlly(ctx.Source, ally))
			{
				return;
			}
			var blessings = RemovableBlessings(ally);
			var chosen = IntellegentPlanner.BestAmputateBlessing(ctx.Battle, ctx.Source, ally, this);
			if (chosen != null && blessings.Contains(chosen))
			{
				blessings = new List<BattleEffectGameData> { chosen };
			}
			var heals = blessings.Select(b => ally.ModifiedHealth * b.GetTurnsLeft() * m_HealPerTurn / 100f).OrderBy(h => h).ToList();
			var done = 0f;
			for (var i = 0; i < heals.Count; i++)
			{
				if (heals[i] - done < 0.5f)
				{
					continue;
				}
				// heals[i..] are all at least heals[i]
				ctx.AddHeal(ally, heals[i] - done, (float)(heals.Count - i) / heals.Count);
				done = heals[i];
			}
		}

		public override string GetLocalizedDescription(ICombatant invoker)
		{
			var dictionary = new Dictionary<string, string>();
			dictionary.Add("{value_1}", string.Empty + m_HealPerTurn);
			return DIContainerInfrastructure.GetLocaService().GetSkillDescriptions(base.Model.SkillDescription, dictionary);
		}

		public override string GetLocalizedName()
		{
			return DIContainerInfrastructure.GetLocaService().GetSkillName(base.Model.SkillDescription, new Dictionary<string, string>());
		}
	}
}
