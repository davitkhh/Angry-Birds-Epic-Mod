using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using ABH.GameDatas.Interfaces;
using ABH.Shared.Generic;
using ABH.Shared.Models.Generic;
using UnityEngine;

namespace ABH.GameDatas.Battle
{
	public class BattleEffectGameData
	{
		public List<BattleEffect> m_Effects;

		public BattleGameData m_Battle;

		public SkillEffectTypes m_EffectType;

		public Action<BattleEffectGameData> EffectRemovedAction;

		public Action<BattleEffectGameData> EffectAppliedAction;

		public string m_EffectIdent;

		public ICombatant m_Target;

		public ICombatant m_Source;

		// Who the effect counts as applied by when it differs from m_Source (a curse spawned by someone else's blessing)
		public ICombatant m_AppliedBy;

		public string m_SkillIdent;

		public string m_LocalizedName;

		public string m_IconAssetId;

		public string m_IconAtlasId;

		public bool m_IsRemoved;

		public bool m_HasManualTurns;

		public bool m_TargetAll;

		public int m_SummonTurnCounter;

		// Net turns IncreaseChargeByTurns added to this charge (negative when shortened)
		public int m_ChargeTurnsAdded;

		// When this effect was put on its target, relative to all other effects: higher = more recent
		public int m_AddedOrder;

		// How many times this effect is stacked (Hype perk); shown as "Nx" on the effect's info row when above 1
		public int m_Stacks = 1;

		// Pep Rally (BlessingAmplifier): > 0 makes this effect amplify its target's other blessings by this percent,
		// growing by m_BlessingAmplifyStep each time the target applies a status effect
		public float m_BlessingAmplifyPercent;

		public float m_BlessingAmplifyStep;

		private static int s_LastAddedOrder;

		private bool m_PersistIfDefeated = true;

		private int m_StartTurn;

		private int m_EndTurn;

		private int m_Duration;

		private int m_LastTurn;

		private int currentTurn;

		private BattleEffectGameData m_LinkedEffect;

		[method: MethodImpl(32)]
		public event Action<BattleEffectGameData> EffectRemoved;

		public BattleEffectGameData(BattleEffectGameData original, ICombatant source = null, ICombatant target = null)
		{
			m_Effects = new List<BattleEffect>();
			foreach (var effect in original.m_Effects)
			{
				m_Effects.Add(new BattleEffect
				{
					AfflicionType = effect.AfflicionType,
					Duration = effect.Duration,
					EffectAssetId = effect.EffectAssetId,
					EffectAtlasId = effect.EffectAtlasId,
					EffectTrigger = effect.EffectTrigger,
					EffectType = effect.EffectType,
					Values = effect.Values
				});
			}
			m_Battle = original.m_Battle;
			m_EffectType = original.m_EffectType;
			m_EffectIdent = original.m_EffectIdent;
			if (target != null)
			{
				m_Target = target;
			}
			else
			{
				m_Target = original.m_Target;
			}
			if (source != null)
			{
				m_Source = source;
			}
			else
			{
				m_Source = original.m_Source;
			}
			m_AppliedBy = original.m_AppliedBy;
			m_SkillIdent = original.m_SkillIdent;
			m_LocalizedName = original.m_LocalizedName;
			m_IconAssetId = original.m_IconAssetId;
			m_IconAtlasId = original.m_IconAtlasId;
			m_IsRemoved = original.m_IsRemoved;
			m_HasManualTurns = original.m_HasManualTurns;
			m_TargetAll = original.m_TargetAll;
			m_LastTurn = original.m_LastTurn;
			m_StartTurn = original.m_StartTurn;
			m_Duration = original.m_Duration;
			m_EndTurn = original.m_EndTurn;
			currentTurn = original.currentTurn;
			m_ChargeTurnsAdded = original.m_ChargeTurnsAdded;
			m_AddedOrder = original.m_AddedOrder;
			m_Stacks = original.m_Stacks;
			m_BlessingAmplifyPercent = original.m_BlessingAmplifyPercent;
			m_BlessingAmplifyStep = original.m_BlessingAmplifyStep;
			InitActions(m_Source, m_Battle);
		}

		public BattleEffectGameData(ICombatant source, ICombatant target, List<BattleEffect> effects, int duration, BattleGameData battle, string effectIdent, SkillEffectTypes type, string locaIdent, string skillIdent)
			: this(source, target, source, effects, duration, battle, effectIdent, type, locaIdent, skillIdent)
		{
		}

		public BattleEffectGameData(ICombatant source, ICombatant target, ICombatant caster, List<BattleEffect> effects, int duration, BattleGameData battle, string effectIdent, SkillEffectTypes type, string locaIdent, string skillIdent)
		{
			// Stinkeye: a pirate's curse on a marked bird lasts longer and hits harder
			duration = Skills.Stinkeye.AmplifyAppliedEffect(source, target, effectIdent, effects, duration);
			m_Effects = effects;
			m_Battle = battle;
			m_SkillIdent = skillIdent;
			m_LocalizedName = locaIdent;
			m_EffectType = type;
			m_Target = target;
			m_Source = source;
			m_StartTurn = battle.m_CurrentTurn;
			m_IconAssetId = effects.FirstOrDefault().EffectAssetId;
			m_IconAtlasId = effects.FirstOrDefault().EffectAtlasId;
			m_Duration = duration;
			m_EndTurn = m_Duration;
			m_EffectIdent = effectIdent;
			InitActions(source, battle);
			m_LastTurn = battle.m_CurrentTurn;
		}

		private void InitActions(ICombatant source, BattleGameData battle)
		{
			if (source.CombatantFaction == Faction.Birds)
			{
				battle.BirdsTurnStarted -= OnInvokerStartTurn;
				battle.BirdsTurnStarted += OnInvokerStartTurn;
			}
			else if (source.CombatantFaction == Faction.Pigs)
			{
				battle.PigsTurnStarted -= OnInvokerStartTurn;
				battle.PigsTurnStarted += OnInvokerStartTurn;
				battle.WaveDoneForEffect -= OnInvokerStartTurn;
				battle.WaveDoneForEffect += OnInvokerStartTurn;
			}
			source.Defeated -= OnInvokerDefeated;
			source.Defeated += OnInvokerDefeated;
			source.KnockedOut -= OnInvokerDefeated;
			source.KnockedOut += OnInvokerDefeated;
		}

		public ICombatant AppliedBy
		{
			get
			{
				return m_AppliedBy ?? m_Source;
			}
		}

		public BattleEffectGameData SetPersistanceAfterDefeat(bool persist)
		{
			m_PersistIfDefeated = persist;
			return this;
		}

		public BattleEffectGameData SetTargetAll(bool targetAll)
		{
			m_TargetAll = targetAll;
			return this;
		}

		public int TotalDuration
		{
			get
			{
				return m_Duration;
			}
		}

		public void IncrementDuration()
		{
			m_Duration++;
		}

		private void OnInvokerDefeated()
		{
			if (m_Effects.Any(e => e.EffectType == BattleEffectType.Taunt) || !m_PersistIfDefeated)
			{
				RemoveEffect();
				return;
			}
			m_Source.Defeated -= OnInvokerDefeated;
			m_Source.KnockedOut -= OnInvokerDefeated;
		}

		public BattleEffectGameData SetManualIncrement(bool manualIncrement)
		{
			m_HasManualTurns = manualIncrement;
			return this;
		}

		public void UpdateChargeTurnLeft()
		{
			UpdateEffect(GetTurnsLeft());
		}

		public void IncreaseChargeByTurns(int turns)
		{
			var before = currentTurn;
			currentTurn -= turns;
			if (currentTurn < 0)
			{
				currentTurn = 0;
			}
			m_ChargeTurnsAdded += before - currentTurn;
			UpdateEffect(GetTurnsLeft());
		}

		public void IncrementCurrentTurnManual(bool remove)
		{
			m_HasManualTurns = true;
			m_LastTurn = currentTurn;
			currentTurn++;
			UpdateEffect(GetTurnsLeft());
			if (m_Duration >= 0 && currentTurn >= m_Duration)
			{
				RemoveEffect(false, !remove);
			}
		}

		public void OnInvokerStartTurn(int turn)
		{
			if (m_Target != null && (!m_Target.IsStunned || !m_Effects.Any(e => e.AfflicionType == SkillEffectTypes.None)))
			{
				if (!m_HasManualTurns)
				{
					currentTurn += turn - m_LastTurn;
				}
				m_LastTurn = turn;
				UpdateEffect(m_Duration - currentTurn);
				if (m_Duration >= 0 && currentTurn >= m_Duration)
				{
					RemoveEffect();
				}
			}
		}

		public int GetTurnsLeft()
		{
			return Mathf.Max(m_Duration - currentTurn, 0);
		}

		private void UpdateEffect(int turn)
		{
			foreach (var effect in m_Effects)
			{
				effect.Duration = GetTurnsLeft();
			}
			if (m_Target.CombatantView != null && m_Target.CombatantView.m_SpeechBubbles.ContainsKey(m_EffectIdent))
			{
				var characterSpeechBubble = m_Target.CombatantView.m_SpeechBubbles[m_EffectIdent];
				characterSpeechBubble.UpdateBubbleTurnValue(GetTurnsLeft());
				if (m_Target.IsParticipating && (m_EffectType == SkillEffectTypes.Blessing || m_EffectType == SkillEffectTypes.Curse))
				{
					m_Source.CombatantView.PlayAffectedAnimation();
				}
			}
		}

		public bool AddEffect(bool withVisuals = true)
		{
			if (m_EffectIdent == "SinisterSmite")
			{
				foreach (var key in m_Target.CurrrentEffects.Keys)
				{
					if (key == "SinisterSmite" && m_Target.CurrrentEffects[key].currentTurn == 0)
					{
						return false;
					}
				}
			}
			AddEffectValue(m_Target, m_EffectIdent, this);
			Skills.Stinkeye.RefreshIndicators(m_Battle);
			BlessingAmplifier.OnStatusApplied(this);
			if (DIContainerLogic.GetBattleService().ApplyEffectsOnTriggerType(0f, EffectTriggerType.OnAddEffect, m_Target, m_Target) > 0f)
			{
				return true;
			}
			if (withVisuals)
			{
				VisualEffectSetting setting = null;
				if (m_EffectType == SkillEffectTypes.Curse && m_Target.CombatantView != null && m_Target.IsParticipating && m_Target.CombatantFaction == Faction.Pigs && !m_Target.IsPvPBird)
				{
					m_Target.CombatantView.PlayAffectedAnimationQueued();
				}
				if (DIContainerLogic.GetVisualEffectsBalancing().TryGetVisualEffectSetting(m_EffectIdent, out setting))
				{
					SpawnVisualEffects(VisualEffectSpawnTiming.Affected, setting, m_EffectType == SkillEffectTypes.Curse);
				}
			}
			return true;
		}

		public void SpawnVisualEffects(VisualEffectSpawnTiming timing, VisualEffectSetting visualEffectSetting, bool isCurse)
		{
			if (visualEffectSetting == null)
			{
				return;
			}
			foreach (var visualEffect in visualEffectSetting.VisualEffects)
			{
				if (visualEffect.SpawnTiming == timing)
				{
					if (m_Target != null && m_Target.CombatantView != null)
					{
						m_Target.CombatantView.m_BattleMgr.InstantiateEffect(m_Source, visualEffect, visualEffectSetting, new List<ICombatant> { m_Target }, isCurse);
					}
					else if (m_Source.CombatantView != null)
					{
						m_Source.CombatantView.m_BattleMgr.InstantiateEffect(m_Source, visualEffect, visualEffectSetting, new List<ICombatant> { m_Target }, isCurse);
					}
				}
			}
		}

		public void RemoveEffect(bool onlyLogical = false, bool onlyVisual = false)
		{
			if (!onlyVisual)
			{
				m_IsRemoved = true;
				if (m_Source != null && m_Battle != null)
				{
					if (m_Source.CombatantFaction == Faction.Birds)
					{
						m_Battle.BirdsTurnStarted -= OnInvokerStartTurn;
					}
					else if (m_Source.CombatantFaction == Faction.Pigs)
					{
						m_Battle.PigsTurnStarted -= OnInvokerStartTurn;
						m_Battle.WaveDoneForEffect -= OnInvokerStartTurn;
					}
					m_Source.Defeated -= OnInvokerDefeated;
					m_Source.KnockedOut -= OnInvokerDefeated;
				}
				m_Target.CurrrentEffects.Remove(m_EffectIdent);
				Skills.Stinkeye.RefreshIndicators(m_Battle);
				if (m_LinkedEffect != null)
				{
					m_LinkedEffect.m_LinkedEffect = null;
					m_LinkedEffect.RemoveEffect();
					m_LinkedEffect = null;
				}
				if (this.EffectRemoved != null)
				{
					this.EffectRemoved(this);
				}
				if (EffectRemovedAction != null)
				{
					EffectRemovedAction(this);
				}
				if (onlyLogical)
				{
					return;
				}
			}
			if (m_Effects.Count(e => e.EffectType == BattleEffectType.Taunt) > 0)
			{
				m_Target.CombatantView.ResetBubbleTargetIcon();
				var characterControllerBattleGround = m_Target.CombatantView as CharacterControllerBattleGround;
				if (characterControllerBattleGround)
				{
					characterControllerBattleGround.m_tauntedTarget = null;
				}
			}
			if (m_Target.CombatantView.CheckAndContainsVisualEffect(m_EffectIdent))
			{
				var gameObject = m_Target.CombatantView.LastingVisualEffects[m_EffectIdent];
				if (gameObject != null)
				{
					var t = gameObject.PlayAnimationOrAnimatorState("End");
					UnityEngine.Object.Destroy(gameObject, t);
				}
				DebugLog.Log("Remove Visual and Logical Effect");
				m_Target.CombatantView.LastingVisualEffects.Remove(m_EffectIdent);
			}
			if (m_Source != null && m_Source.CombatantView.m_SpeechBubbles.ContainsKey(m_EffectIdent))
			{
				m_Source.CombatantView.m_SpeechBubbles[m_EffectIdent].RemoveBubble();
				m_Source.CombatantView.m_SpeechBubbles.Remove(m_EffectIdent);
			}
			if (m_Target.CombatantView.m_SpeechBubbles.ContainsKey(m_EffectIdent))
			{
				m_Target.CombatantView.m_SpeechBubbles[m_EffectIdent].RemoveBubble();
				m_Target.CombatantView.m_SpeechBubbles.Remove(m_EffectIdent);
			}
		}

		public void EvaluateEffect(ICombatant target = null)
		{
			if (target == null)
			{
				target = m_Target;
			}
			if (target.CombatantView.CheckAndContainsVisualEffect(m_EffectIdent))
			{
				var gameObject = target.CombatantView.LastingVisualEffects[m_EffectIdent];
				// a thorn ring that retaliates: vines expand, spikes grow and flash (instead of its Trigger pop)
				var thornBurst = RetaliationContact.VisualOf(this) == RetaliationContact.Visual.Thorns && ThornShieldBurst.Play(gameObject);
				if (!thornBurst && gameObject.HasAnimation("Trigger"))
				{
					gameObject.PlayAnimationOrAnimatorStateQueued(new List<string> { "Trigger", "Loop" }, target.CombatantView);
				}
			}
			VisualEffectSetting setting = null;
			if (DIContainerLogic.GetVisualEffectsBalancing().TryGetVisualEffectSetting(m_EffectIdent, out setting))
			{
				SpawnVisualEffects(VisualEffectSpawnTiming.Triggered, setting, m_EffectType == SkillEffectTypes.Curse);
			}
			if (m_EffectType == SkillEffectTypes.Environmental)
			{
				m_Battle.RegisterEnvironmentalEffectTriggered(m_SkillIdent);
			}
		}

		public void AddEffectValue(ICombatant owner, string ident, BattleEffectGameData effect)
		{
			effect.m_AddedOrder = ++s_LastAddedOrder;
			if (owner.CurrrentEffects == null)
			{
				owner.CurrrentEffects = new Dictionary<string, BattleEffectGameData>();
			}
			if (owner.CurrrentEffects.ContainsKey(ident))
			{
				KeepStrongestShield(owner.CurrrentEffects[ident], effect);
				owner.CurrrentEffects[ident].RemoveEffect(true);
				owner.CurrrentEffects[ident] = effect;
				owner.LastAddedEffect = ident;
			}
			else
			{
				owner.CurrrentEffects.Add(ident, effect);
				owner.LastAddedEffect = ident;
			}
		}

		// A damage-reduction shield (e.g. an Apprentice's 40% support shield, or a weaker 60% copy of it through Pyropig's
		// Repeat After Me) replacing one with the same ident never weakens it: the new effect keeps the higher reduction
		// and the longer remaining duration of the two. Shields with different idents (Poke's "Protect" vs the support's
		// "Alarm") don't replace each other at all and add up in the ReduceDamageReceived handler.
		private static void KeepStrongestShield(BattleEffectGameData existing, BattleEffectGameData incoming)
		{
			if (existing == null || incoming == null || existing == incoming || existing.m_IsRemoved || !IsPlainShield(existing) || !IsPlainShield(incoming))
			{
				return;
			}
			var oldValue = existing.m_Effects[0].Values[0];
			if (oldValue > incoming.m_Effects[0].Values[0])
			{
				foreach (var e in incoming.m_Effects)
				{
					var values = new List<float>(e.Values);
					values[0] = oldValue;
					e.Values = values;
				}
			}
			int duration;
			if (existing.m_Duration < 0 || incoming.m_Duration < 0)
			{
				duration = -1;
			}
			else
			{
				duration = Mathf.Max(existing.GetTurnsLeft(), incoming.GetTurnsLeft()) + incoming.currentTurn;
			}
			if (duration != incoming.m_Duration)
			{
				DebugLog.Log("[Shield] " + incoming.m_EffectIdent + " keeps " + existing.GetTurnsLeft() + " turns left of the older shield");
				incoming.m_Duration = duration;
				incoming.m_EndTurn = duration;
				foreach (var e in incoming.m_Effects)
				{
					e.Duration = incoming.GetTurnsLeft();
				}
			}
		}

		private static bool IsPlainShield(BattleEffectGameData data)
		{
			return data.m_Effects != null && data.m_Effects.Count > 0 && data.m_Effects.All(e => e.EffectType == BattleEffectType.ReduceDamageReceived && e.EffectTrigger == EffectTriggerType.OnReceiveDamage && e.Values != null && e.Values.Count > 0);
		}

		public BattleEffectGameData LinkEffect(BattleEffectGameData effect)
		{
			m_LinkedEffect = effect;
			effect.m_LinkedEffect = this;
			return this;
		}
	}
}
