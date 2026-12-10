using System.Collections;
using System.Collections.Generic;
using System.Linq;
using ABH.GameDatas.Interfaces;
using ABH.Shared.Generic;
using ABH.Shared.Models.Generic;
using SmoothMoves;

namespace ABH.GameDatas.Battle.Skills
{
	public class ModifyDamageByDefeatedPigs : SkillBattleDataBase
	{
		private float m_PercentagePerDefeatedPig;

		public override void BoneAnimationUserTrigger(UserTriggerEvent triggerEvent)
		{
			base.BoneAnimationUserTrigger(triggerEvent);
		}

		public override void Init(SkillGameData model)
		{
			base.Init(model);
			model.SkillParameters.TryGetValue("percent_per_pig", out m_PercentagePerDefeatedPig);
		}

		public override IEnumerator DoAction(BattleGameData battle, ICombatant source, ICombatant target, bool shared = false, bool illusion = false)
		{
			DoActionInstant(battle, source, target);
			yield break;
		}

		public override void DoActionInstant(BattleGameData battle, ICombatant source, ICombatant target)
		{
			DebugLog.Log("Trigger passive skill: " + base.Model.Balancing.NameId + "; Target: " + target.CombatantName);
			m_Source = source;
			var list = new List<float>();
			list.Add(m_PercentagePerDefeatedPig);
			var values = list;
			var battleEffectGameData = new BattleEffectGameData(source, target, new List<BattleEffect>
			{
				new BattleEffect
				{
					EffectTrigger = EffectTriggerType.OnDealDamage,
					EffectType = BattleEffectType.ModifyDamageByDefeatedPig,
					AfflicionType = base.Model.Balancing.EffectType,
					Values = values,
					Duration = base.Model.Balancing.EffectDuration,
					EffectAssetId = base.Model.Balancing.EffectIconAssetId,
					EffectAtlasId = base.Model.Balancing.EffectIconAtlasId
				}
			}, base.Model.Balancing.EffectDuration, battle, base.Model.Balancing.AssetId, base.Model.Balancing.EffectType, GetLocalizedName(), base.Model.SkillNameId);
			battleEffectGameData.AddEffect();
		}

		// Allies of the passive's owner that are down (summons don't count). Outside Bacon Draft that is the pig side, as
		// before. In Bacon Draft it is the owner's own side, and its defeated card pigs keep counting after they leave
		// the field (BaconDraftDirector.DefeatedCardPigs).
		public static int CountDefeatedAllies(BattleGameData battle, ICombatant owner)
		{
			if (battle == null)
			{
				return 0;
			}
			var faction = battle.IsBaconDraft && owner != null ? owner.CombatantFaction : Faction.Pigs;
			List<ICombatant> list;
			if (!battle.m_CombatantsPerFaction.TryGetValue(faction, out list))
			{
				list = new List<ICombatant>();
			}
			if (!battle.IsBaconDraft || BaconDraftDirector.Active == null)
			{
				return list.Count(c => !c.IsParticipating && c.summoningType != SummoningType.Summoned);
			}
			var defeated = BaconDraftDirector.Active.DefeatedCardPigs(faction);
			return defeated.Count + list.Count(c => !c.IsParticipating && c.summoningType != SummoningType.Summoned && !defeated.Contains(c));
		}

		public override string GetLocalizedDescription(ICombatant invoker)
		{
			var dictionary = new Dictionary<string, string>();
			dictionary.Add("{value_3}", m_PercentagePerDefeatedPig.ToString("0"));
			return DIContainerInfrastructure.GetLocaService().GetSkillDescriptions(base.Model.SkillDescription, dictionary);
		}

		public override string GetLocalizedName()
		{
			return DIContainerInfrastructure.GetLocaService().GetSkillName(base.Model.SkillDescription, new Dictionary<string, string>());
		}
	}
}
