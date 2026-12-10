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
	// Santa's Little Helper's "Under the Missletoe": picks "target_count" random allies (never the caster unless it
	// is the only partner left), heals each of them for "heal_in_percent" of the pair's combined max health, then
	// gives each one a Gang Up (AttackSameEnemy, like Sea Dog) whose source is the other: when one of them attacks,
	// the other attacks the same target at "damage_in_percent" ("chance" % of the time) for EffectDuration turns.
	// A gang-up attack is a counter attack, and counter attackers can't trigger another counter, so the pair never
	// ping-pongs.
	// A player-controlled caster links the ally it was aimed at (itself allowed) plus one random other ally; an AI
	// caster picks both at random. Both Gang Ups end as soon as the caster is defeated or knocked out.
	public class UnderTheMissletoe : SkillBattleDataBase
	{
		private float m_TargetCount = 2f;

		private float m_HealPercent = 20f;

		private float m_Damage = 100f;

		private float m_Chance = 100f;

		public override void Init(SkillGameData model)
		{
			base.Init(model);
			if (!base.Model.SkillParameters.TryGetValue("target_count", out m_TargetCount))
			{
				m_TargetCount = 2f;
			}
			if (!base.Model.SkillParameters.TryGetValue("heal_in_percent", out m_HealPercent))
			{
				m_HealPercent = 20f;
			}
			if (!base.Model.SkillParameters.TryGetValue("damage_in_percent", out m_Damage))
			{
				m_Damage = 100f;
			}
			if (!base.Model.SkillParameters.TryGetValue("chance", out m_Chance))
			{
				m_Chance = 100f;
			}
		}

		public override IEnumerator DoAction(BattleGameData battle, ICombatant source, ICombatant target, bool shared = false, bool illusion = false)
		{
			DebugLog.Log("Trigger support skill: " + base.Model.Balancing.NameId + "; Target: " + (target != null ? target.CombatantName : "none"));
			m_Source = source;
			m_InitialTarget = target;
			m_Targets = PickAllies(battle, source, target);
			if (m_Targets.Count == 0)
			{
				yield break;
			}
			SpawnVisualEffects(VisualEffectSpawnTiming.Start, m_VisualEffectSetting, m_Targets);
			yield return new WaitForSeconds(source.CombatantView.PlaySupportAnimation());
			var combinedHealth = m_Targets.Sum(c => c.ModifiedHealth);
			var heal = m_HealPercent / 100f * combinedHealth;
			VisualEffectSetting healSetting = null;
			DIContainerLogic.GetVisualEffectsBalancing().TryGetVisualEffectSetting("Heal_Strong", out healSetting);
			foreach (var ally in m_Targets)
			{
				if (ally != source)
				{
					ally.CombatantView.PlayCheerCharacter();
				}
				if (healSetting != null)
				{
					SpawnVisualEffects(VisualEffectSpawnTiming.Affected, healSetting, new List<ICombatant> { ally });
				}
				ally.HealDamage(heal, source);
				DIContainerLogic.GetBattleService().HealCurrentTurn(ally, battle, true, false, false, false, true, source);
			}
			if (m_Targets.Count < 2)
			{
				yield break;
			}
			var valueList = new List<float> { m_Chance, m_Damage, 0f };
			var effects = new List<BattleEffectGameData>();
			for (var i = 0; i < m_Targets.Count; i++)
			{
				var ally = m_Targets[i];
				var partner = m_Targets[(i + 1) % m_Targets.Count];
				var effect = new BattleEffectGameData(partner, ally, new List<BattleEffect>
				{
					new BattleEffect
					{
						EffectTrigger = EffectTriggerType.AfterAttack,
						EffectType = BattleEffectType.AttackSameEnemy,
						AfflicionType = base.Model.Balancing.EffectType,
						Values = valueList,
						Duration = base.Model.Balancing.EffectDuration,
						EffectAssetId = base.Model.Balancing.EffectIconAssetId,
						EffectAtlasId = base.Model.Balancing.EffectIconAtlasId
					}
				}, base.Model.Balancing.EffectDuration, battle, base.Model.Balancing.AssetId, base.Model.Balancing.EffectType, GetLocalizedName(), base.Model.SkillNameId);
				effect.SetPersistanceAfterDefeat(false);
				effect.AddEffect();
				effects.Add(effect);
			}
			EndWithCaster(source, effects);
			DebugLog.Log("[UnderTheMissletoe] healed " + m_Targets.Count + " allies for " + heal + " each and linked them with Gang Up");
		}

		// The Gang Ups are sourced by each partner, so the caster's own defeat doesn't end them by itself: remove
		// whichever are still up when the caster goes down.
		private static void EndWithCaster(ICombatant caster, List<BattleEffectGameData> effects)
		{
			Action onDown = null;
			onDown = () =>
			{
				caster.Defeated -= onDown;
				caster.KnockedOut -= onDown;
				foreach (var effect in effects)
				{
					if (!effect.m_IsRemoved)
					{
						effect.RemoveEffect();
					}
				}
			};
			caster.Defeated += onDown;
			caster.KnockedOut += onDown;
		}

		private static bool IsValidAlly(ICombatant source, ICombatant c)
		{
			return c != null && c.CombatantFaction == source.CombatantFaction && c.IsParticipating && c.CurrentHealth > 0f;
		}

		// Random allies other than the caster; the caster fills in only when fewer than target_count others are left.
		// A player-controlled caster's picked ally (the caster itself allowed) takes the first slot and is never
		// picked again; if the pick no longer qualifies, nobody is linked.
		private List<ICombatant> PickAllies(BattleGameData battle, ICombatant source, ICombatant target)
		{
			var count = Mathf.Max(1, (int)m_TargetCount);
			var picked = new List<ICombatant>();
			if (BaconDraft.UsesPickedTarget(source))
			{
				if (!IsValidAlly(source, target))
				{
					return picked;
				}
				picked.Add(target);
			}
			picked.AddRange(battle.m_CombatantsByInitiative
				.Where(c => c != source && !picked.Contains(c) && IsValidAlly(source, c))
				.OrderBy(c => UnityEngine.Random.value)
				.Take(count - picked.Count));
			if (picked.Count < count && !picked.Contains(source) && source.IsParticipating)
			{
				picked.Add(source);
			}
			return picked;
		}

		// Health bar preview (the player picks the first ally): each pair member heals heal_in_percent of the pair's
		// combined max health. The partner is random, so each candidate heals at 1/candidates, and the picked ally's
		// heal is layered: the smallest pair total for sure, each bigger one on top at the chance of reaching it.
		// The Gang Up hits themselves show up later, in the linked allies' attack previews (AddGangUpFollowUps).
		public override void PreviewHealthChanges(HealthPreviewContext ctx)
		{
			var source = ctx.Source;
			var picked = ctx.Target;
			if (!IsValidAlly(source, picked))
			{
				return;
			}
			var partners = new List<ICombatant>();
			if (Mathf.Max(1, (int)m_TargetCount) > 1)
			{
				partners = ctx.Battle.m_CombatantsByInitiative.Where(c => c != source && c != picked && IsValidAlly(source, c)).ToList();
				if (partners.Count == 0 && picked != source && source.IsParticipating)
				{
					partners.Add(source);
				}
			}
			if (partners.Count == 0)
			{
				ctx.AddHeal(picked, m_HealPercent / 100f * picked.ModifiedHealth);
				return;
			}
			var weight = 1f / partners.Count;
			foreach (var partner in partners)
			{
				ctx.AddHeal(partner, m_HealPercent / 100f * (picked.ModifiedHealth + partner.ModifiedHealth), weight);
			}
			var heals = partners.Select(p => m_HealPercent / 100f * (picked.ModifiedHealth + p.ModifiedHealth)).OrderBy(h => h).ToList();
			var done = 0f;
			for (var i = 0; i < heals.Count; i++)
			{
				if (heals[i] - done < 0.5f)
				{
					continue;
				}
				ctx.AddHeal(picked, heals[i] - done, (float)(heals.Count - i) / heals.Count);
				done = heals[i];
			}
		}

		public override string GetLocalizedDescription(ICombatant invoker)
		{
			var dictionary = new Dictionary<string, string>();
			dictionary.Add("{value_1}", m_TargetCount.ToString("0"));
			dictionary.Add("{value_2}", m_HealPercent.ToString("0"));
			dictionary.Add("{value_3}", base.Model.Balancing.EffectDuration.ToString("0"));
			dictionary.Add("{value_4}", m_Damage.ToString("0"));
			dictionary.Add("{value_5}", m_Chance.ToString("0"));
			return DIContainerInfrastructure.GetLocaService().GetSkillDescriptions(base.Model.SkillDescription, dictionary);
		}

		public override string GetLocalizedName()
		{
			return DIContainerInfrastructure.GetLocaService().GetSkillName(base.Model.SkillDescription, new Dictionary<string, string>());
		}
	}
}
