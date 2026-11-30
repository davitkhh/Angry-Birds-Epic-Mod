using System.Collections.Generic;
using System.Linq;
using ABH.GameDatas.Interfaces;
using ABH.Shared.Generic;
using ABH.Shared.Models.Generic;
using ABH.Shared.BalancingData;
using UnityEngine;

namespace ABH.GameDatas.Battle
{
	public class BirdCombatant : BaseCombatant<BirdGameData>
	{
		private bool m_useRage;

		private bool m_pvpBird;

		private SkillBattleDataBase m_PassiveSkill;

		// Enemies this bird has already hit this battle (GroundZero perk)
		public readonly HashSet<ICombatant> FirstStrikeTargets = new HashSet<ICombatant>();

		public override InterruptAction InterruptAction
		{
			get
			{
				return Model.ClassItem.BalancingData.InterruptAction;
			}
		}

		public override List<InterruptCondition> InterruptCondition
		{
			get
			{
				return Model.ClassItem.m_InterruptCondition;
			}
		}

		public override List<AiCombo> AiCombos
		{
			get
			{
				return m_pvpBird ? Model.PvPSkillCombos : Model.SkillCombos;
			}
		}

		public override bool UseRage
		{
			get
			{
				return m_useRage;
			}
			set
			{
				m_useRage = value;
			}
		}

		public override string CombatantNameId
		{
			get
			{
				return Model.BalancingData.NameId;
			}
		}

		public override string CombatantName
		{
			get
			{
				return DIContainerInfrastructure.GetLocaService().GetCharacterName(Model.BalancingData.LocaId);
			}
		}

		public override string CombatantAssetId
		{
			get
			{
				return Model.BalancingData.AssetId;
			}
		}

		public override Faction CombatantFaction
		{
			get
			{
				return Faction.Birds;
			}
			set
			{
			}
		}

		public override bool IsCharging
		{
			get
			{
				var result = false;
				foreach (var value in CurrrentEffects.Values)
				{
					for (var i = 0; i < value.m_Effects.Count; i++)
					{
						if (value.m_Effects[i].EffectType == BattleEffectType.Charge)
						{
							result = true;
						}
					}
				}
				return result;
			}
		}
		
		public SkillBattleDataBase PassiveSkill
		{
			get
			{
				if (m_PassiveSkill == null)
					m_PassiveSkill = GenerateSkillBattleData(ApplyGoldTeeth(Model.PassiveSkill));

				return m_PassiveSkill;
			}
			set { m_PassiveSkill = value; }
		}

		public override bool UsedConsumable { get; set; }

		public BirdCombatant(BirdGameData model)
			: base(model)
		{
			KnockOutOnDefeat = true;
		}

		public BirdCombatant SetPvPBird(bool isPvP)
		{
			m_pvpBird = isPvP;
			return this;
		}

		public override bool AutoBattleDoRage()
		{
			return (CombatantView.m_BattleMgr as BattleMgr).AutoBattleDoRage();
		}

		public override bool AutoBattleReadyForRage()
		{
			if (!IsRageAvailiable)
			{
				return false;
			}
			if (!(CombatantView.m_BattleMgr as BattleMgr).IsLastWave() && !CombatantView.m_BattleMgr.Model.m_CombatantsPerFaction[Faction.Pigs].Any(p => p.CurrentHealth / p.ModifiedHealth > 0.5f))
			{
				return false;
			}
			switch (Model.BalancingData.LocaId)
			{
			case "bird_red":
			{
				var value2 = 0f;
				GetSkill(2).Model.SkillParameters.TryGetValue("damage_in_percent", out value2);
				var damage = value2 / 100f * ModifiedAttack;
				damage /= 2f;
				if (CombatantView.m_BattleMgr.Model.m_CombatantsPerFaction[DIContainerLogic.GetBattleService().GetOppositeFaction(CombatantFaction)].All(p => p.CurrentHealth <= damage))
				{
					return false;
				}
				break;
			}
			case "bird_black":
				if (CombatantView.m_BattleMgr.Model.m_CombatantsPerFaction[DIContainerLogic.GetBattleService().GetOppositeFaction(CombatantFaction)].Count(p => p.CurrentHealth > 0f) == 1 || CombatantView.m_BattleMgr.Model.m_CombatantsPerFaction[Faction.Birds].Any(b => b.CharacterModel.Name.Contains("bird_merchant") || b.CharacterModel.Name.Contains("bird_prince_porky")))
				{
					return false;
				}
				break;
			case "bird_merchant":
			case "bird_white":
			{
				var value = 0f;
				GetSkill(2).Model.SkillParameters.TryGetValue("health_in_percent", out value);
				var num = value / 100f;
				var num2 = 0f;
				var num3 = 0f;
				foreach (var item in CombatantView.m_BattleMgr.Model.m_CombatantsPerFaction[CombatantFaction])
				{
					if (item.CurrentHealth > 0f)
					{
						num2 += Mathf.Max(0f, item.ModifiedHealth * num - (item.ModifiedHealth - item.CurrentHealth));
						num3 += item.ModifiedHealth * num;
					}
				}
				if (num2 > num3 / 2f)
				{
					return false;
				}
				break;
			}
			case "bird_blue":
				if (CombatantView.m_BattleMgr.Model.m_CombatantsPerFaction[DIContainerLogic.GetBattleService().GetOppositeFaction(CombatantFaction)].Count(p => p.CurrentHealth > 0f) > 2 && CombatantView.m_BattleMgr.Model.m_CombatantsPerFaction[CombatantFaction].Any(b => b.CharacterModel.Name.Contains("bird_black") || b.CharacterModel.Name.Contains("bird_yellow")))
				{
					return false;
				}
				break;
			case "bird_yellow":
				if (CombatantView.m_BattleMgr.Model.m_CombatantsPerFaction[DIContainerLogic.GetBattleService().GetOppositeFaction(CombatantFaction)].Count(p => p.CurrentHealth > 0f) == 1 && CombatantView.m_BattleMgr.Model.m_CombatantsPerFaction[CombatantFaction].Any(b => b.CharacterModel.Name.Contains("bird_red")))
				{
					return false;
				}
				break;
			case "bird_adventurer":
			case "bird_prince_porky":
				if (CombatantView.m_BattleMgr.Model.m_CombatantsPerFaction[DIContainerLogic.GetBattleService().GetOppositeFaction(CombatantFaction)].Count(p => p.CurrentHealth > 0f) == 1)
				{
					return false;
				}
				break;
			}
			return CurrentHealth > 0f && !ActedThisTurn;
		}

		private void model_LevelChanged(int arg1, int arg2)
		{
			RaiseLevelChanged(arg1, arg2);
			RaiseBuffsChanged();
		}

		public override void RaiseCombatantKnockedOut()
		{
			base.RaiseCombatantKnockedOut();
			if (m_pvpBird && ClientInfo.CurrentBattleGameData != null && !ClientInfo.CurrentBattleGameData.IsBaconDraft && ClientInfo.CurrentBattleGameData.CurrentCombatant != null && ClientInfo.CurrentBattleGameData.CurrentCombatant.CombatantFaction == Faction.Pigs)
			{
				Debug.Log("Trying to recalculate turn...");
				DIContainerLogic.GetBattleService().m_PvpIntelligence.CalculateTurn();
			}
			KnockOutOnDefeat = false;
		}

		public override void RaiseCombatantDefeated()
		{
			base.RaiseCombatantDefeated();
		}

		public override SkillBattleDataBase GetSkill(int index)
		{
			if (Model.ClassItem == null)
			{
				DebugLog.Log("Class Item is null!");
				return null;
			}
			if (m_Skills.Count == 0)
			{
				AddBattleSkillImpl(ApplyGoldTeeth(ApplySetChargeReduction(ApplyExtraHits(ApplyDynamitePerk(!m_pvpBird ? Model.ClassItem.PrimarySkill : Model.ClassItem.PrimaryPvPSkill)))));
				AddBattleSkillImpl(ApplyGoldTeeth(ApplySetChargeReduction(ApplySupportPerk(ApplySupportUpgrades(!m_pvpBird ? Model.ClassItem.SecondarySkill : Model.ClassItem.SecondaryPvPSkill)))));
				AddBattleSkillImpl(ApplyGoldTeeth(ApplySetChargeReduction(ApplyExtraHits(ApplyRageUpgrades(ClassRageSkills.GetRageSkill(Model, m_pvpBird))))));
				if (Model.PassiveSkill != null)
					AddBattleSkillImpl(ApplyGoldTeeth(Model.PassiveSkill));
			}
			var skill = m_Skills.Count <= index ? null : m_Skills[index];
			if (skill != null)
			{
				skill = skill.CheckForReplacement(this);
			}
			return skill;
		}

		// Amplify off hands raise every value of the support skill by PerkValue%.
		// Percentages and chances scale exactly; whole-number values (charges, turn durations, the
		// skill's EffectDuration) are rounded, so they only grow once they are large enough
		// (3 * 1.15 = 3.45 stays 3, 6 * 1.15 = 6.9 becomes 7). Flags (value 1) therefore never change.
		// Works on a per-bird copy: the class item's SkillGameData is shared by every bird of that class.
		private SkillGameData ApplySupportPerk(SkillGameData support)
		{
			var amplify = UpgradeBlueprints.FindEquippedPerk(this, PerkType.Amplify);
			if (support == null || amplify == null)
			{
				return support;
			}
			var factor = 1f + amplify.PerkValue / 100f;
			var parameters = new Dictionary<string, float>();
			foreach (var pair in support.SkillParameters)
			{
				var exact = pair.Key.Contains("percent") || pair.Key.Contains("chance");
				parameters.Add(pair.Key, exact ? pair.Value * factor : Mathf.Round(pair.Value * factor));
			}
			var balancing = CloneSkillBalancing(support.Balancing);
			balancing.EffectDuration = Mathf.RoundToInt(balancing.EffectDuration * factor);
			return new SkillGameData(support.SkillNameId, parameters).OverrideBalancing(balancing);
		}

		// Upgrade blueprints can raise support skill parameters, and a Bulwark perk (McCool's shield upgrades) adds its
		// value to the support's "percent" (Red's Protect 55% -> 65%). Applied before Amplify scales the skill.
		private SkillGameData ApplySupportUpgrades(SkillGameData support)
		{
			if (support == null)
			{
				return null;
			}
			var bonuses = UpgradeBlueprints.GetSupportSkillBonuses(Model);
			var bulwark = UpgradeBlueprints.FindEquippedPerk(this, PerkType.Bulwark);
			if (bulwark != null && bulwark.PerkValue != 0f)
			{
				float percent;
				bonuses.TryGetValue("percent", out percent);
				bonuses["percent"] = percent + bulwark.PerkValue;
			}
			var parameters = new Dictionary<string, float>(support.SkillParameters);
			var changed = false;
			foreach (var pair in bonuses)
			{
				float value;
				if (parameters.TryGetValue(pair.Key, out value))
				{
					parameters[pair.Key] = value + pair.Value;
					changed = true;
				}
			}
			if (!changed)
			{
				return support;
			}
			var balancing = CloneSkillBalancing(support.Balancing);
			balancing.SkillParameters = parameters;
			return new SkillGameData(support.Balancing.NameId, parameters).OverrideBalancing(balancing);
		}

		// Upgrade blueprints on the class or equipped items can raise rage skill parameters (e.g. +1 Speed of Light
		// attack_count). Per-bird copy, like ApplySupportPerk: the bird's SkillGameData is cached and reused.
		private SkillGameData ApplyRageUpgrades(SkillGameData rage)
		{
			if (rage == null)
			{
				return null;
			}
			var bonuses = UpgradeBlueprints.GetRageSkillBonuses(Model);
			var renamed = UpgradeBlueprints.GetRageSkillNameOverride(Model, rage);
			var parameters = new Dictionary<string, float>(rage.SkillParameters);
			var changed = renamed != null;
			foreach (var pair in bonuses)
			{
				float value;
				if (parameters.TryGetValue(pair.Key, out value))
				{
					parameters[pair.Key] = value + pair.Value;
					changed = true;
				}
			}
			if (!changed)
			{
				return rage;
			}
			var balancing = CloneSkillBalancing(rage.Balancing);
			balancing.SkillParameters = parameters;
			var upgraded = new SkillGameData(rage.Balancing.NameId, parameters).OverrideBalancing(balancing);
			upgraded.LocalizedNameOverride = renamed ?? rage.LocalizedNameOverride;
			return upgraded;
		}

		// Dynamite main hands turn the class attack into DynamiteThrowSkillId (a ThrowMainHandAttack like the Dynamite
		// Rogue's): PerkValue2 = charge turns. PerkValue (the throw's power, % of attack) is already taken off the
		// weapon's damage stat (EquipmentGameData.ApplyDynamiteToMainStat), so the throw hits with its own 100%. It keeps the class attack's NameId, which the AI
		// combos and GetSkill(name) look it up by; class bonuses (e.g. Pick Pocket) still apply as it fills skill slot 0.
		private const string DynamiteThrowSkillId = "bird_attack_dynamite_throw";

		private SkillGameData ApplyDynamitePerk(SkillGameData attack)
		{
			var dynamite = UpgradeBlueprints.FindEquippedPerk(this, PerkType.Dynamite);
			SkillBalancingData throwBalancing;
			if (attack == null || dynamite == null || !DIContainerBalancing.Service.TryGetBalancingData<SkillBalancingData>(DynamiteThrowSkillId, out throwBalancing))
			{
				return attack;
			}
			var parameters = new Dictionary<string, float>(throwBalancing.SkillParameters ?? new Dictionary<string, float>());
			parameters["charge"] = dynamite.PerkValue2;
			var balancing = CloneSkillBalancing(throwBalancing);
			balancing.NameId = attack.SkillNameId;
			balancing.SkillParameters = parameters;
			return new SkillGameData(DynamiteThrowSkillId, parameters).OverrideBalancing(balancing);
		}

		// Extra-hit weapons (ExtraHitWeapon, e.g. Red's Set_05 sword): the attack and the rage get more hits that share the
		// same total damage. Per-bird copy like the others.
		private SkillGameData ApplyExtraHits(SkillGameData skill)
		{
			if (skill == null)
			{
				return null;
			}
			var parameters = ExtraHitWeapon.Spread(skill.SkillParameters, ExtraHitWeapon.GetExtraHits(Model));
			if (parameters == null)
			{
				return skill;
			}
			var balancing = CloneSkillBalancing(skill.Balancing);
			balancing.SkillParameters = parameters;
			var spread = new SkillGameData(skill.Balancing.NameId, parameters).OverrideBalancing(balancing);
			spread.LocalizedNameOverride = skill.LocalizedNameOverride;
			return spread;
		}

		// Glass Cannon set: every charge is shorter by the set's charge_reduction, but lasts at least 1 turn.
		// The charge is also read from the balancing (SkillBattleDataBase.EvaluateCharge), so both are replaced.
		private SkillGameData ApplySetChargeReduction(SkillGameData skill)
		{
			float charge;
			if (skill == null || !skill.SkillParameters.TryGetValue("charge", out charge))
			{
				return skill;
			}
			var glassCannon = CustomEquipmentSets.GetGlassCannon(Model);
			if (glassCannon == null || glassCannon.ChargeReduction <= 0f)
			{
				return skill;
			}
			var parameters = new Dictionary<string, float>(skill.SkillParameters);
			parameters["charge"] = Mathf.Max(1f, charge - glassCannon.ChargeReduction);
			var balancing = CloneSkillBalancing(skill.Balancing);
			balancing.SkillParameters = parameters;
			var reduced = new SkillGameData(skill.Balancing.NameId, parameters).OverrideBalancing(balancing);
			reduced.LocalizedNameOverride = skill.LocalizedNameOverride;
			return reduced;
		}

		// Gold tooth trinkets: +2 percentage points per tooth on every chance parameter (GoldTeeth.cs). Applied last,
		// after Amplify and blueprints, so it is a flat bonus on the final chance. Per-bird copy like the others.
		private SkillGameData ApplyGoldTeeth(SkillGameData skill)
		{
			if (skill == null || m_pvpBird)
			{
				return skill;
			}
			var parameters = GoldTeeth.BoostChances(skill.SkillParameters, GoldTeeth.ChanceBonus(Model));
			if (parameters == null)
			{
				return skill;
			}
			var balancing = CloneSkillBalancing(skill.Balancing);
			balancing.SkillParameters = parameters;
			var boosted = new SkillGameData(skill.Balancing.NameId, parameters).OverrideBalancing(balancing);
			boosted.LocalizedNameOverride = skill.LocalizedNameOverride;
			return boosted;
		}

		private static SkillBalancingData CloneSkillBalancing(SkillBalancingData source)
		{
			var clone = new SkillBalancingData();
			foreach (var property in typeof(SkillBalancingData).GetProperties())
			{
				if (property.CanRead && property.CanWrite)
				{
					property.SetValue(clone, property.GetValue(source, null), null);
				}
			}
			return clone;
		}

		public override void RaiseSkillTriggered(ICombatant invoker, ICombatant target)
		{
			if (ExtraTurns > 0)
			{
				ExtraTurns--;
			}
			else
			{
				ActedThisTurn = true;
				RaiseTurnEnded(0);
			}
			base.RaiseSkillTriggered(invoker, target);
		}

		public override bool AddBonusTurns(int turns)
		{
			ExtraTurns += turns;
			return false;
		}

		public override void CleansedCurse(BattleEffect effect, bool ignoreAfterStunEffect = false)
		{
			base.CleansedCurse(effect);
			if (effect.EffectType == BattleEffectType.Stun && !ignoreAfterStunEffect)
			{
				CombatantView.RefreshFromStun();
			}
		}
	}
}
