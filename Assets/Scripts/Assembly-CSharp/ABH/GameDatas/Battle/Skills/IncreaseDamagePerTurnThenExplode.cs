using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using ABH.GameDatas.Interfaces;
using ABH.Shared.Generic;
using ABH.Shared.Models.Generic;
using SmoothMoves;
using UnityEngine;

namespace ABH.GameDatas.Battle.Skills
{
	// Powder keg passive (Captain Cacho): the holder's damage goes up by increase_in_percent (10) at the start of every
	// turn, up to max_increase_in_percent (100). Once an attack of his deals damage with the full bonus, he explodes and
	// dies when that skill (or counter attack) is over.
	// The bonus is a plain OnDealDamage IncreaseDamage effect whose Values[0] this skill raises from the holder's
	// TurnStarted event, so the battle maths and the health preview need no extra code. BattleService's IncreaseDamage
	// delegate calls MarkUsed; CharacterControllerBattleGround(Base) calls OnSkillFinished after the holder's skill.
	// Visual effects (Combatant Forge list of the skill): Start (0) plays on the holder each time the bonus grows,
	// Affected (3) plays on him when he explodes.
	// Values: [0] bonus in percent, [1] gain per turn, [2] max bonus, [3] last turn counted.
	public class IncreaseDamagePerTurnThenExplode : SkillBattleDataBase
	{
		private const int BonusIndex = 0;

		private const int StepIndex = 1;

		private const int MaxIndex = 2;

		private const int TurnIndex = 3;

		private static readonly ConditionalWeakTable<ICombatant, Action<int>> s_Handlers = new ConditionalWeakTable<ICombatant, Action<int>>();

		// NameIds of the skills made with this template, so the IncreaseDamage delegate can tell their effects apart
		private static readonly HashSet<string> s_SkillIds = new HashSet<string>();

		// holders whose current skill has hit with the full bonus
		private static readonly HashSet<ICombatant> s_Armed = new HashSet<ICombatant>();

		private float m_IncreaseInPercent = 10f;

		private float m_MaxIncreaseInPercent = 100f;

		public override void BoneAnimationUserTrigger(UserTriggerEvent triggerEvent)
		{
			base.BoneAnimationUserTrigger(triggerEvent);
		}

		public override void Init(SkillGameData model)
		{
			base.Init(model);
			float value;
			if (model.SkillParameters != null && model.SkillParameters.TryGetValue("increase_in_percent", out value))
			{
				m_IncreaseInPercent = value;
			}
			if (model.SkillParameters != null && model.SkillParameters.TryGetValue("max_increase_in_percent", out value) && value > 0f)
			{
				m_MaxIncreaseInPercent = value;
			}
			s_SkillIds.Add(model.Balancing.NameId);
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
			s_Armed.Remove(target);
			var values = new List<float> { 0f, m_IncreaseInPercent, m_MaxIncreaseInPercent, float.MinValue };
			var battleEffectGameData = new BattleEffectGameData(source, target, new List<BattleEffect>
			{
				new BattleEffect
				{
					EffectTrigger = EffectTriggerType.OnDealDamage,
					EffectType = BattleEffectType.IncreaseDamage,
					AfflicionType = base.Model.Balancing.EffectType,
					Values = values,
					Duration = base.Model.Balancing.EffectDuration,
					EffectAssetId = base.Model.Balancing.EffectIconAssetId,
					EffectAtlasId = base.Model.Balancing.EffectIconAtlasId
				}
			}, base.Model.Balancing.EffectDuration, battle, base.Model.Balancing.AssetId, base.Model.Balancing.EffectType, GetLocalizedName(), base.Model.SkillNameId);
			battleEffectGameData.AddEffect();
			Subscribe(target, base.Model.SkillNameId);
		}

		// One handler per combatant: re-applying the passive (swap crystal, re-init) replaces the old one.
		private static void Subscribe(ICombatant holder, string skillNameId)
		{
			Action<int> old;
			if (s_Handlers.TryGetValue(holder, out old))
			{
				holder.TurnStarted -= old;
				s_Handlers.Remove(holder);
			}
			Action<int> handler = turn => OnTurnStarted(holder, skillNameId, turn);
			holder.TurnStarted += handler;
			s_Handlers.Add(holder, handler);
		}

		private static void OnTurnStarted(ICombatant holder, string skillNameId, int turn)
		{
			var data = FindData(holder, skillNameId);
			if (data == null || !holder.IsAlive)
			{
				return;
			}
			var effect = data.m_Effects.First(IsBonusEffect);
			// once per battle turn (knocked-out turns raise TurnStarted too)
			if (Mathf.RoundToInt(effect.Values[TurnIndex]) == turn || effect.Values[BonusIndex] >= effect.Values[MaxIndex])
			{
				return;
			}
			effect.Values[TurnIndex] = turn;
			effect.Values[BonusIndex] = Mathf.Min(effect.Values[MaxIndex], effect.Values[BonusIndex] + effect.Values[StepIndex]);
			DebugLog.Log("[PowderKeg] " + holder.CombatantName + ": +" + effect.Values[BonusIndex].ToString("0") + "% damage");
			PlayEffects(holder, skillNameId, VisualEffectSpawnTiming.Start);
		}

		// Called by the IncreaseDamage delegate whenever an IncreaseDamage effect adds damage
		public static void MarkUsed(BattleEffectGameData data, BattleEffect effect)
		{
			if (data == null || effect == null || data.m_Source == null || data.m_Target == null || data.m_SkillIdent == null || !s_SkillIds.Contains(data.m_SkillIdent))
			{
				return;
			}
			if (IsBonusEffect(effect) && effect.Values[BonusIndex] >= effect.Values[MaxIndex])
			{
				s_Armed.Add(data.m_Target);
			}
		}

		// After the holder's skill or counter attack: if it hit with the full bonus he explodes and dies.
		// Returns how long the explosion wants before the turn goes on.
		public static float OnSkillFinished(BattleGameData battle, ICombatant holder)
		{
			if (holder == null || !s_Armed.Remove(holder) || battle == null || !holder.IsAlive)
			{
				return 0f;
			}
			var data = holder.CurrrentEffects == null ? null : holder.CurrrentEffects.Values.FirstOrDefault(d => d != null && !d.m_IsRemoved && d.m_SkillIdent != null && s_SkillIds.Contains(d.m_SkillIdent));
			DebugLog.Log("[PowderKeg] " + holder.CombatantName + " attacked with the full bonus and explodes");
			if (data != null)
			{
				PlayEffects(holder, data.m_SkillIdent, VisualEffectSpawnTiming.Affected);
			}
			holder.ReceiveDamage(holder.CurrentHealth, holder);
			DIContainerLogic.GetBattleService().DealDamageFromCurrentTurn(holder, battle, holder, true);
			return holder.CombatantView != null ? 0.8f : 0f;
		}

		private static void PlayEffects(ICombatant holder, string skillNameId, VisualEffectSpawnTiming timing)
		{
			VisualEffectSetting setting;
			if (holder.CombatantView == null || holder.CombatantView.m_BattleMgr == null || !ForgeSkillEffects.TryGet(skillNameId, out setting))
			{
				return;
			}
			foreach (var visualEffect in setting.VisualEffects)
			{
				if (visualEffect.SpawnTiming == timing)
				{
					holder.CombatantView.m_BattleMgr.InstantiateEffect(holder, visualEffect, setting, new List<ICombatant> { holder }, false);
				}
			}
		}

		private static bool IsBonusEffect(BattleEffect e)
		{
			return e != null && e.EffectType == BattleEffectType.IncreaseDamage && e.Values != null && e.Values.Count > TurnIndex;
		}

		private static BattleEffectGameData FindData(ICombatant holder, string skillNameId)
		{
			if (holder == null || holder.CurrrentEffects == null)
			{
				return null;
			}
			return holder.CurrrentEffects.Values.FirstOrDefault(d => d != null && !d.m_IsRemoved && d.m_Effects != null && d.m_SkillIdent == skillNameId && d.m_Effects.Any(IsBonusEffect));
		}

		public override string GetLocalizedDescription(ICombatant invoker)
		{
			var data = FindData(invoker, base.Model.SkillNameId);
			var dictionary = new Dictionary<string, string>();
			dictionary.Add("{value_1}", m_IncreaseInPercent.ToString("0.#"));
			dictionary.Add("{value_2}", m_MaxIncreaseInPercent.ToString("0.#"));
			dictionary.Add("{value_3}", (data == null ? 0f : data.m_Effects.First(IsBonusEffect).Values[BonusIndex]).ToString("0"));
			return DIContainerInfrastructure.GetLocaService().GetSkillDescriptions(base.Model.SkillDescription, dictionary);
		}

		public override string GetLocalizedName()
		{
			return DIContainerInfrastructure.GetLocaService().GetSkillName(base.Model.SkillDescription, new Dictionary<string, string>());
		}
	}
}
