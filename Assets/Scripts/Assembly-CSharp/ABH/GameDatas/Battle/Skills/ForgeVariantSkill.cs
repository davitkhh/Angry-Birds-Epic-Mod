using System.Collections;
using System.Collections.Generic;
using System.Linq;
using ABH.GameDatas.Interfaces;
using UnityEngine;

namespace ABH.GameDatas.Battle.Skills
{
	// One move that is really several skills ("variants"), merged in the Combatant Forge (Abilities tab → Merge). The
	// combatant lists only this skill; once its target is known, the turn swaps in the variant whose condition holds
	// (CharacterControllerBattleGround.DoTurn / DoTurnAfterInput call ResolveVariant), and that variant charges, animates,
	// plays its own effects and deals its own damage exactly as it would on its own.
	//
	// Parameters: "variant:<skill NameId>" = order * 100 + condition. Conditions (Forge: web/variants.js RULES):
	//   0  otherwise (used when no other variant's condition holds)
	//   1  the target was not picked the last time this move was used (also the first use)
	//   2  the target is the one picked the last time this move was used
	// The merged move shows as one ability card. Its description may hold, per variant (<order> from 1):
	// {variant_<order>} its own description, {variant_<order>_charge} its charge turns, {variant_<order>_damage} the damage
	// of one hit (damage_in_percent of the attack), {variant_<order>_hits} its hits (attack_count, at least 1).
	//
	// A variant still charging keeps going whatever the target (a player's pig picks the move again each turn).
	public class ForgeVariantSkill : AttackSkillTemplate
	{
		public const string Prefix = "variant:";

		public const int Otherwise = 0;

		public const int NewTarget = 1;

		public const int SameTarget = 2;

		private class Variant
		{
			public SkillBattleDataBase Skill;

			public int Order;

			public int Condition;
		}

		private readonly List<Variant> m_Variants = new List<Variant>();

		// The target picked the last time this move was used (per combatant: every combatant has its own instance).
		private ICombatant m_LastTarget;

		private bool m_Used;

		public override void Init(SkillGameData model)
		{
			base.Init(model);
			m_Variants.Clear();
			foreach (var pair in base.Model.SkillParameters)
			{
				if (!pair.Key.StartsWith(Prefix))
				{
					continue;
				}
				var nameId = pair.Key.Substring(Prefix.Length);
				var data = new SkillGameData(nameId);
				if (data.Balancing == null)
				{
					DebugLog.Error("[ForgeVariantSkill] " + base.Model.Balancing.NameId + ": no skill " + nameId);
					continue;
				}
				var skill = System.Activator.CreateInstance(System.Type.GetType("ABH.GameDatas.Battle.Skills." + data.Balancing.SkillTemplateType, true, true)) as SkillBattleDataBase;
				skill.Init(data);
				var code = Mathf.RoundToInt(pair.Value);
				m_Variants.Add(new Variant { Skill = skill, Order = code / 100, Condition = code % 100 });
			}
			m_Variants.Sort((a, b) => a.Order.CompareTo(b.Order));
		}

		public IEnumerable<SkillBattleDataBase> Variants
		{
			get
			{
				return m_Variants.Select(v => v.Skill);
			}
		}

		private bool Holds(int condition, ICombatant target)
		{
			switch (condition)
			{
			case NewTarget:
				return !m_Used || target != m_LastTarget;
			case SameTarget:
				return m_Used && target == m_LastTarget;
			default:
				return false;
			}
		}

		// The variant in the middle of a charge, if any.
		private SkillBattleDataBase Charging(ICombatant source)
		{
			if (source == null)
			{
				return null;
			}
			foreach (var v in m_Variants)
			{
				if (source.ChachedSkill == v.Skill)
				{
					return v.Skill;
				}
			}
			if (source.CurrrentEffects != null)
			{
				foreach (var v in m_Variants)
				{
					if (v.Skill.Model.SkillParameters.ContainsKey("charge") && source.CurrrentEffects.ContainsKey("Charge_" + v.Skill.Model.Balancing.AssetId))
					{
						return v.Skill;
					}
				}
			}
			return null;
		}

		// Which variant this target gets, without remembering anything (previews, descriptions).
		public SkillBattleDataBase PeekVariant(ICombatant source, ICombatant target)
		{
			var charging = Charging(source);
			if (charging != null)
			{
				return charging;
			}
			foreach (var v in m_Variants)
			{
				if (v.Condition != Otherwise && Holds(v.Condition, target))
				{
					return v.Skill;
				}
			}
			var fallback = m_Variants.FirstOrDefault(v => v.Condition == Otherwise) ?? m_Variants.LastOrDefault();
			return fallback != null ? fallback.Skill : null;
		}

		// The move is used on target now: pick its variant and remember the target for next time.
		public override SkillBattleDataBase ResolveVariant(ICombatant source, ICombatant target)
		{
			var charging = Charging(source);
			if (charging != null)
			{
				return charging;
			}
			var skill = PeekVariant(source, target);
			if (skill == null)
			{
				return this;
			}
			m_LastTarget = target;
			m_Used = true;
			return skill;
		}

		// Run directly (a path that didn't resolve first): resolve here and run the variant like a turn would.
		public override IEnumerator DoAction(BattleGameData battle, ICombatant source, ICombatant target, bool shared = false, bool illusion = false)
		{
			var skill = ResolveVariant(source, target);
			if (skill == this || skill == null)
			{
				yield break;
			}
			yield return skill.DoAction(battle, source, target, shared, illusion);
		}

		public override void PreviewHealthChanges(HealthPreviewContext ctx)
		{
			var skill = PeekVariant(ctx.Source, ctx.Target);
			if (skill == null || skill == this)
			{
				return;
			}
			var own = ctx.Skill;
			ctx.Skill = skill;
			skill.PreviewHealthChanges(ctx);
			ctx.Skill = own;
		}

		public override string GetLocalizedDescription(ICombatant invoker)
		{
			var dictionary = new Dictionary<string, string>();
			foreach (var v in m_Variants)
			{
				dictionary["{variant_" + v.Order + "}"] = v.Skill.GetLocalizedDescription(invoker);
				dictionary["{variant_" + v.Order + "_charge}"] = string.Empty + v.Skill.GetChargeDuration();
				var percent = 0f;
				v.Skill.Model.SkillParameters.TryGetValue("damage_in_percent", out percent);
				dictionary["{variant_" + v.Order + "_damage}"] = string.Empty + System.Convert.ToInt32(percent / 100f * invoker.ModifiedAttack);
				var hits = 1f;
				if (!v.Skill.Model.SkillParameters.TryGetValue("attack_count", out hits) || hits < 1f)
				{
					hits = 1f;
				}
				dictionary["{variant_" + v.Order + "_hits}"] = string.Empty + Mathf.RoundToInt(hits);
			}
			return DIContainerInfrastructure.GetLocaService().GetSkillDescriptions(base.Model.SkillDescription, dictionary);
		}

		public override string GetLocalizedName()
		{
			return DIContainerInfrastructure.GetLocaService().GetSkillName(base.Model.SkillDescription, new Dictionary<string, string>());
		}
	}
}
