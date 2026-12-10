using System.Collections;
using System.Collections.Generic;
using ABH.GameDatas.Interfaces;
using ABH.Shared.Generic;
using ABH.Shared.Models.Generic;
using SmoothMoves;

namespace ABH.GameDatas.Battle.Skills
{
	public class IgnoreDamage : SkillBattleDataBase
	{
		private float m_ModifiedReferencedDamageInPercent;

		private float m_LowerOrHigher;

		public override void BoneAnimationUserTrigger(UserTriggerEvent triggerEvent)
		{
			base.BoneAnimationUserTrigger(triggerEvent);
		}

		public override void Init(SkillGameData model)
		{
			base.Init(model);
			model.SkillParameters.TryGetValue("refdamage_percent", out m_ModifiedReferencedDamageInPercent);
			model.SkillParameters.TryGetValue("lower_or_higher", out m_LowerOrHigher);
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
			if (m_LowerOrHigher < 0f)
			{
				var list = new List<float>();
				list.Add(m_ModifiedReferencedDamageInPercent);
				AddLowerEffectValues(list);
				var values = list;
				var battleEffectGameData = new BattleEffectGameData(source, target, new List<BattleEffect>
				{
					new BattleEffect
					{
						EffectTrigger = EffectTriggerType.OnReceiveDamage,
						EffectType = BattleEffectType.IgnoreDamageIfLower,
						AfflicionType = base.Model.Balancing.EffectType,
						Values = values,
						Duration = base.Model.Balancing.EffectDuration,
						EffectAssetId = base.Model.Balancing.EffectIconAssetId,
						EffectAtlasId = base.Model.Balancing.EffectIconAtlasId
					}
				}, base.Model.Balancing.EffectDuration, battle, base.Model.Balancing.AssetId, base.Model.Balancing.EffectType, GetLocalizedName(), base.Model.SkillNameId);
				battleEffectGameData.AddEffect();
			}
			else if (m_LowerOrHigher > 0f)
			{
				var list = new List<float>();
				list.Add(m_ModifiedReferencedDamageInPercent);
				var values2 = list;
				var battleEffectGameData2 = new BattleEffectGameData(source, target, new List<BattleEffect>
				{
					new BattleEffect
					{
						EffectTrigger = EffectTriggerType.OnReceiveDamage,
						EffectType = BattleEffectType.IgnoreDamageIfHigher,
						AfflicionType = base.Model.Balancing.EffectType,
						Values = values2,
						Duration = base.Model.Balancing.EffectDuration,
						EffectAssetId = base.Model.Balancing.EffectIconAssetId,
						EffectAtlasId = base.Model.Balancing.EffectIconAtlasId
					}
				}, base.Model.Balancing.EffectDuration, battle, base.Model.Balancing.AssetId, base.Model.Balancing.EffectType, GetLocalizedName(), base.Model.SkillNameId);
				battleEffectGameData2.AddEffect();
			}
		}

		// Extra Values for the IgnoreDamageIfLower effect after the threshold (IroncladThorns adds the recoil %)
		protected virtual void AddLowerEffectValues(List<float> values)
		{
		}

		public float EvaluateIgnoreDamage(ICombatant invoker)
		{
			var num = 0;
			var gameConstantsBalancingDataProvider= DIContainerBalancing.GameConstantsBalancingDataProvider;
			var currentBattleGameData = ClientInfo.CurrentBattleGameData;
			if (m_LowerOrHigher < 0f)
			{
				if (currentBattleGameData != null && currentBattleGameData.m_ironCladValue != 0f)
				{
					return currentBattleGameData.m_ironCladValue * m_ModifiedReferencedDamageInPercent / 100f;
				}
				num = (int)(DIContainerLogic.GetBattleService().GetReferenceDamageIronclad(invoker.CharacterModel.Level, DIContainerInfrastructure.GetCurrentPlayer().Data.Level, gameConstantsBalancingDataProvider.ReferenceAttackValueBase, gameConstantsBalancingDataProvider.ReferenceAttackValuePerLevelInPercent) * m_ModifiedReferencedDamageInPercent / 100f);
			}
			else
			{
				if (currentBattleGameData != null && currentBattleGameData.m_dodgeValue != 0f)
				{
					return currentBattleGameData.m_dodgeValue * m_ModifiedReferencedDamageInPercent / 100f;
				}
				num = (int)(DIContainerLogic.GetBattleService().GetReferenceDamageDodge(invoker.CharacterModel.Level, DIContainerInfrastructure.GetCurrentPlayer().Data.Level, gameConstantsBalancingDataProvider.ReferenceAttackValueBase, gameConstantsBalancingDataProvider.ReferenceAttackValuePerLevelInPercent) * m_ModifiedReferencedDamageInPercent / 100f);
			}
			return num;
		}

		public override string GetLocalizedDescription(ICombatant invoker)
		{
			var dictionary = new Dictionary<string, string>();
			var gameConstantsBalancingDataProvider = DIContainerBalancing.GameConstantsBalancingDataProvider;
			var num = 0;
			var currentBattleGameData = ClientInfo.CurrentBattleGameData;
			dictionary.Add("{value_1}", (m_LowerOrHigher < 0f ? currentBattleGameData == null || currentBattleGameData.m_ironCladValue == 0f ? (int)(DIContainerLogic.GetBattleService().GetReferenceDamageIronclad(invoker.CharacterModel.Level, DIContainerInfrastructure.GetCurrentPlayer().Data.Level, gameConstantsBalancingDataProvider.ReferenceAttackValueBase, gameConstantsBalancingDataProvider.ReferenceAttackValuePerLevelInPercent) * m_ModifiedReferencedDamageInPercent / 100f) : (int)(currentBattleGameData.m_ironCladValue * m_ModifiedReferencedDamageInPercent / 100f) : currentBattleGameData == null || currentBattleGameData.m_dodgeValue == 0f ? (int)(DIContainerLogic.GetBattleService().GetReferenceDamageDodge(invoker.CharacterModel.Level, DIContainerInfrastructure.GetCurrentPlayer().Data.Level, gameConstantsBalancingDataProvider.ReferenceAttackValueBase, gameConstantsBalancingDataProvider.ReferenceAttackValuePerLevelInPercent) * m_ModifiedReferencedDamageInPercent / 100f) : (int)(currentBattleGameData.m_dodgeValue * m_ModifiedReferencedDamageInPercent / 100f)).ToString("0"));
			return DIContainerInfrastructure.GetLocaService().GetSkillDescriptions(base.Model.SkillDescription, dictionary);
		}

		public override string GetLocalizedName()
		{
			return DIContainerInfrastructure.GetLocaService().GetSkillName(base.Model.SkillDescription, new Dictionary<string, string>());
		}
	}
}
