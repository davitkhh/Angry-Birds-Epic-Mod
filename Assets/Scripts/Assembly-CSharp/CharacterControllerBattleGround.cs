using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using ABH.GameDatas.Battle;
using ABH.GameDatas.Interfaces;
using ABH.Shared.Generic;
using SmoothMoves;
using UnityEngine;

public class CharacterControllerBattleGround : CharacterControllerBattleGroundBase
{
	[SerializeField]
	private CharacterHealthBar m_HealthBarPrefab;

	[SerializeField]
	private CharacterHealthBar m_BossHealthBarPrefab;

	private CharacterHealthBar m_HealthBar;

	private bool m_ClickedThisTurn;

	public bool m_IsTapping;

	private GlowController m_CurrentGlow;

	[SerializeField]
	private CharacterControlHUD m_ControlHUDPrefab;

	private CharacterControlHUD m_CurrentControlHUD;

	private Camera m_sceneryCamera;

	// Slingshot targeting (TargetingStyle): where the drag started; the ring is aimed mirrored through it.
	private bool m_SlingAnchored;

	private Vector2 m_SlingPress;

	private bool m_CachedTargetInvalid;

	// The hovered target is valid but the skill for it lacks ammo
	private bool m_CachedTargetNoAmmo;

	private bool m_rageUsed;

	private bool m_autoBattleTurn;

	private Transform m_cachedOverCharacterTransform;

	private CharacterControllerBattleGroundBase m_cachedOverCharacter;

	private bool m_NoSelfSelection;

	public override CharacterControlHUD GetControlHUD()
	{
		return m_CurrentControlHUD;
	}

	private void OnTapReleased()
	{
		DIContainerInfrastructure.GetCoreStateMgr().m_InfoOverlays.HideCharacterOverlay();
		m_IsTapping = false;
		m_BattleMgr.LockDragVisualizationByCode = false;
	}

	private void OnTapEnd()
	{
		DIContainerInfrastructure.GetCoreStateMgr().m_InfoOverlays.HideCharacterOverlay();
		m_IsTapping = false;
		m_BattleMgr.LockDragVisualizationByCode = false;
	}

	private void OnTapBegin()
	{
		DebugLog.Log("OnTapBegin");
		if (GetModel().IsKnockedOut && !m_BattleMgr.Model.IsPvP)
		{
			DebugLog.Log(GetType(), "OnTapBegin: NOT showing character info overlay because combatant is knocked out");
			return;
		}
		DIContainerInfrastructure.GetCoreStateMgr().m_InfoOverlays.ShowCharacterOverlay(m_AssetController.BodyCenter, m_Model, false, m_BattleMgr.Model.IsPvP);
		RegisterShowToolTip();
		m_BattleMgr.LockDragVisualizationByCode = true;
		m_IsTapping = true;
	}

	public void UserTrigger(UserTriggerEvent triggerEvent)
	{
	}

	private void OnDestroy()
	{
		DeregisterEventHandler();
		if (m_CurrentControlHUD)
		{
			UnityEngine.Object.Destroy(m_CurrentControlHUD.gameObject);
		}
		for (var i = 0; i < LastingVisualEffects.Count; i++)
		{
			var gameObject = LastingVisualEffects.Values.ElementAt(i);
			if (gameObject)
			{
				UnityEngine.Object.Destroy(gameObject);
			}
		}
		if (m_GoalMarkerBubble != null)
		{
			m_GoalMarkerBubble.transform.parent = null;
			m_GoalMarkerBubble.Hide();
		}
		if (m_AssetController && DIContainerInfrastructure.GetCharacterAssetProvider(false))
		{
			DIContainerInfrastructure.GetCharacterAssetProvider(false).DestroyObject(m_Model.CombatantAssetId, m_AssetController.gameObject);
		}
		m_Model.CharacterModel.LevelChanged -= LevelChanged;
		if (m_IsTapping)
		{
			OnTapReleased();
			if (m_TapHoldTrigger)
			{
				m_TapHoldTrigger.ResetUICamera();
			}
		}
	}

	public override void RecreateAssetController()
	{
		m_sceneryCamera = BirdUnlockSequence.SceneryCamera();
		if (m_Model != null && m_AssetController == null)
		{
			m_AssetController = null;
			if (m_Model.IsBanner)
			{
				m_AssetController = DIContainerInfrastructure.GetBannerAssetProvider().InstantiateObject(m_Model.CombatantAssetId, base.transform, Vector3.zero, Quaternion.identity, !m_Model.IsBanner).GetComponent<CharacterAssetController>();
			}
			else
			{
				m_AssetController = DIContainerInfrastructure.GetCharacterAssetProvider(false).InstantiateObject(m_Model.CombatantAssetId, base.transform, Vector3.zero, Quaternion.identity, !m_Model.IsBanner).GetComponent<CharacterAssetController>();
			}
			m_AssetController.SetModel(m_Model.CharacterModel, false);
			var bossAssetController = m_AssetController as BossAssetController;
			if (bossAssetController != null)
			{
				bossAssetController.SetController(this);
			}
			var tentacleAssetController = m_AssetController as TentacleAssetController;
			if (tentacleAssetController != null)
			{
				tentacleAssetController.SetController(this);
			}
			var vector = Vector3.one;
			if (AssetIsOnWrongSide(m_AssetController.m_AssetFaction, m_Model.CombatantFaction))
			{
				vector = new Vector3(-1f, 1f, 1f);
			}
			base.transform.localScale = new Vector3(vector.x * m_Model.CharacterModel.Scale, vector.y * m_Model.CharacterModel.Scale, 1f);
			ReSizeCollider();
		}
	}

	private void OnEnable()
	{
		if (m_AssetController)
		{
			m_AssetController.PlayIdleAnimationQueued();
		}
	}

	public override void UpdateHealthBar()
	{
		m_HealthBar.UpdateHealth();
	}

	public override void SpawnHealthBar()
	{
		GetComponent<Collider>().enabled = true;
		if (m_WasKnockedOut)
		{
			m_WasKnockedOut = false;
		}
		if (!m_HealthBar)
		{
			var vector = Vector3.Scale(m_AssetController.HealthBarPosition, m_AssetController.transform.localScale);
			if (GetModel() is BossCombatant || m_Model.CombatantNameId.Contains("hogrider"))
			{
				m_HealthBar = UnityEngine.Object.Instantiate(m_BossHealthBarPrefab);
			}
			else
			{
				m_HealthBar = UnityEngine.Object.Instantiate(m_HealthBarPrefab);
			}
			m_HealthBar.gameObject.SetActive(true);
			m_HealthBar.transform.parent = base.transform;
			m_HealthBar.transform.localPosition = new Vector3(vector.x, vector.y, m_AssetController.HealthBarPosition.z);
			m_HealthBar.SetModel(m_Model);
		}
	}

	protected override void RegisterEventHandler()
	{
		base.RegisterEventHandler();
		if (m_AssetController)
		{
			m_AssetController.m_BoneAnimation.RegisterUserTriggerDelegate(UserTrigger);
		}
		m_TapHoldTrigger.OnTapBegin += OnTapBegin;
		m_TapHoldTrigger.OnTapEnd += OnTapEnd;
		m_TapHoldTrigger.OnTapReleased += OnTapReleased;
	}

	protected override void m_Model_KnockedOut()
	{
		base.m_Model_KnockedOut();
		m_WasKnockedOut = true;
		if (m_Model.CombatantFaction == Faction.Birds && !m_BattleMgr.Model.IsPvP && m_IsTapping)
		{
			OnTapReleased();
			if (m_TapHoldTrigger)
			{
				m_TapHoldTrigger.ResetUICamera();
			}
		}
		m_BattleMgr.OnCombatantKnockedOut(m_Model);
		ActivateControlHUD(false);
	}

	protected override void m_Model_Defeated()
	{
		base.m_Model_Defeated();
		m_WasKnockedOut = true;
		ActivateControlHUD(false);
	}

	protected override void LevelChanged(int oldLevel, int newLevel)
	{
		m_BattleMgr.m_blocked = true;
		StartCoroutine(SpawnLevelUpEffect());
	}

	public override void RefreshFromStun()
	{
		base.RefreshFromStun();
		if (m_BattleMgr.m_BirdTurnStarted)
		{
			m_BoxCollider.enabled = true;
			if (!m_CommandGiven)
			{
				StartCoroutine(m_BattleMgr.StartCombatantTurnImmeadiatly(m_Model));
			}
		}
	}

	private IEnumerator SpawnLevelUpEffect()
	{
		while (!DIContainerInfrastructure.GetCoreStateMgr().m_GenericUI.IsPlayingLevelUp())
		{
			yield return new WaitForEndOfFrame();
		}
		yield return new WaitForSeconds(DIContainerLogic.GetPacingBalancing().LevelUpDelayOnCharacters);
		VisualEffectSetting setting = null;
		if (DIContainerLogic.GetVisualEffectsBalancing().TryGetVisualEffectSetting("LevelUp", out setting))
		{
			DebugLog.Log("Try to instantiate Leveled Up effect");
			var effect = DIContainerInfrastructure.GetBattleEffectAssetProvider().InstantiateObject(setting.VisualEffects[0].PrefabName, m_AssetController.BodyRoot, m_AssetController.BodyRoot.position, Quaternion.identity);
			effect.transform.localPosition = Vector3.zero;
			effect.transform.localScale = Vector3.one;
			UnityEngine.Object.Destroy(effect, effect.GetComponent<Animation>()["LevelUpFX"].clip.length);
		}
		m_Model.RaiseBuffsChanged();
		m_BattleMgr.m_blocked = false;
	}

	public override CharacterAssetController SwapAssetController(CharacterAssetController newAsset)
	{
		var oldAsset = base.SwapAssetController(newAsset);
		if (oldAsset)
		{
			// Registered twice on spawn: RegisterEventHandler's DeregisterEventHandler call registers it too.
			oldAsset.m_BoneAnimation.UnregisterUserTriggerDelegate(UserTrigger);
			oldAsset.m_BoneAnimation.UnregisterUserTriggerDelegate(UserTrigger);
		}
		return oldAsset;
	}

	public override void DeregisterEventHandler()
	{
		base.DeregisterEventHandler();
		if (m_AssetController)
		{
			m_AssetController.m_BoneAnimation.RegisterUserTriggerDelegate(UserTrigger);
		}
		if (m_TapHoldTrigger)
		{
			m_TapHoldTrigger.OnTapBegin -= OnTapBegin;
			m_TapHoldTrigger.OnTapEnd -= OnTapEnd;
			m_TapHoldTrigger.OnTapReleased -= OnTapReleased;
		}
	}

	public override IEnumerator DoTurn(int turn)
	{
		m_ReadyToDestroy = false;
		base.m_CounterAttack = false;
		m_stunnedDuringAttack = false;
		m_CounterModel = null;
		if (m_BoxCollider != null)
		{
			if (m_Model.IsStunned)
			{
				m_BoxCollider.enabled = false;
			}
			else
			{
				m_BoxCollider.enabled = true;
			}
		}
		CheckForTauntTarget();
		ABH.GameDatas.Battle.Skills.ClockworkPlanner.OnTurnStarted(m_Model);
		// Bacon Draft: a player's pig starts each turn on its first attack (the player picks; no AI roll).
		var draftPig = m_Model as BaconDraftPigCombatant;
		if (draftPig != null)
		{
			draftPig.PrepareTurn(m_BattleMgr.Model, !m_BattleMgr.AutoBattle);
		}
		if (m_Model is BirdCombatant && m_BattleMgr.AutoBattle && m_BattleMgr.Model.IsRageFull(Faction.Birds) && !m_BattleMgr.Model.m_CombatantsPerFaction[Faction.Birds].Any(b => b is BirdCombatant && (b as BirdCombatant).UseRage) && m_BattleMgr is BattleMgr)
		{
			(m_BattleMgr as BattleMgr).AutoBattleSelectRageSkillWithFallback();
		}
		if (m_Model is BirdCombatant && m_BattleMgr.AutoBattle && m_BattleMgr.Model.IsRageFull(Faction.Birds) && (m_Model as BirdCombatant).UseRage && (m_BattleMgr as BattleMgr).AutoBattleDoRage() && !ABH.GameDatas.Battle.Skills.AttackAndForceMoveOrder.IsRageBlocked(m_BattleMgr.Model, m_Model))
		{
			if (m_BattleMgr.Model.m_CombatantsPerFaction[Faction.Pigs].Any(p => p.CurrentHealth != 0f))
			{
				m_SkillToDo = m_Model.GetSkill(2);
			}
		}
		else if (m_Model.ChachedSkill != null)
		{
			m_SkillToDo = m_Model.ChachedSkill;
			if (m_Model.AttackTarget != null && !m_Model.AttackTarget.IsParticipating)
			{
				SafeEvaluateTarget();
			}
			DIContainerLogic.GetBattleService().ApplyEffectsOnTriggerType(0f, EffectTriggerType.OnTarget, m_Model, m_Model.AttackTarget);
		}
		else
		{
			// An ally given an order (DictateAllyMove) carries it out; a Clockwork combatant carries out the move it
			// planned (and showed) in advance. Casters still reacting to stale orders finish first.
			if (ABH.GameDatas.Battle.Skills.DictateAllyMove.IsReactionPlaying(m_BattleMgr.Model))
			{
				yield return StartCoroutine(ABH.GameDatas.Battle.Skills.DictateAllyMove.BeforeTurn(m_BattleMgr.Model, m_Model));
			}
			ICombatant plannedTarget;
			var plannedSkill = ABH.GameDatas.Battle.Skills.DictateAllyMove.TakeOrder(m_BattleMgr.Model, m_Model, out plannedTarget) ?? ABH.GameDatas.Battle.Skills.ClockworkPlanner.TakePlan(m_BattleMgr.Model, m_Model, out plannedTarget);
			if (plannedSkill != null)
			{
				m_SkillToDo = plannedSkill;
				m_Model.AttackTarget = plannedTarget;
			}
			else
			{
				m_SkillToDo = DIContainerLogic.GetBattleService().GetNextSkill(m_BattleMgr.Model, m_Model);
				SafeEvaluateTarget();
			}
			DIContainerLogic.GetBattleService().ApplyEffectsOnTriggerType(0f, EffectTriggerType.OnTarget, m_Model, m_Model.AttackTarget);
			// The player picks a manual bird's skill later; a charge starts once that skill runs (AttackSkillTemplate).
			var playerPicksSkill = BaconDraft.IsPlayerControlled(m_Model) && !m_BattleMgr.AutoBattle;
			// A merged Forge move (ForgeVariantSkill) becomes the variant this target gets, before its charge starts
			// (a player's pick is resolved in DoTurnAfterInput, on the target the player chose).
			if (m_SkillToDo != null && !playerPicksSkill && m_Model.AttackTarget != null)
			{
				m_SkillToDo = m_SkillToDo.ResolveVariant(m_Model, m_Model.AttackTarget);
			}
			if (m_SkillToDo != null && !playerPicksSkill && m_SkillToDo.IsChargeStarting(m_Model))
			{
				var beforeCharge = m_SkillToDo.BeforeChargeStart(m_Model);
				if (beforeCharge > 0f)
				{
					yield return new WaitForSeconds(beforeCharge);
				}
			}
			if (m_SkillToDo != null && !playerPicksSkill && m_SkillToDo.EvaluateCharge(m_BattleMgr.Model, m_Model, new List<ICombatant> { m_Model.AttackTarget }, null))
			{
				yield return new WaitForSeconds(DIContainerLogic.GetPacingBalancing().TimeForPigToChooseTargetAndDoSkillInSec);
			}
		}
		// Bacon Draft: the opponent's hero ally uses its rage as soon as the opponent's chili is full.
		if (BaconDraft.IsHero(m_BattleMgr.Model, m_Model) && m_Model.CombatantFaction == Faction.Pigs && m_Model.GetSkill(2) != null && m_BattleMgr.Model.IsRageFull(Faction.Pigs) && !m_Model.IsStunned && !IsRageBlockedByEffect(m_Model) && !ABH.GameDatas.Battle.Skills.AttackAndForceMoveOrder.IsRageBlocked(m_BattleMgr.Model, m_Model))
		{
			m_SkillToDo = m_Model.GetSkill(2);
			if (!DIContainerLogic.GetBattleService().GetNextTarget(m_BattleMgr.Model, m_Model, m_SkillToDo.Model, m_Model.CombatantFaction))
			{
				DIContainerLogic.GetBattleService().GetRandomTarget(m_BattleMgr.Model, m_Model, m_SkillToDo.Model, m_Model.CombatantFaction);
			}
		}
		if (!m_BattleMgr.Model.IsRageFull(Faction.Birds) && m_Model.CombatantFaction == Faction.Birds && m_Model.GetSkill(2) == m_SkillToDo)
		{
			m_SkillToDo = null;
			if (m_Model is BirdCombatant)
			{
				(m_Model as BirdCombatant).UseRage = false;
			}
		}
		// A rage-blocked Bacon Draft hero picks an ordinary move instead.
		if (BaconDraft.IsActive(m_BattleMgr.Model) && m_SkillToDo != null && m_Model.GetSkill(2) == m_SkillToDo && IsRageBlockedByEffect(m_Model))
		{
			m_SkillToDo = null;
			m_Model.AttackTarget = null;
		}
		if (((m_Model is BirdCombatant && m_BattleMgr.AutoBattle) || (m_Model is PigCombatant && m_BattleMgr.Model.IsPvP)) && m_Model.GetSkill(2) == m_SkillToDo)
		{
			if (m_BattleMgr.Model.IsRageFull(Faction.Birds) || (BaconDraft.IsActive(m_BattleMgr.Model) && m_BattleMgr.Model.IsRageFull(m_Model.CombatantFaction)))
			{
				ActivateRageSkill();
				m_rageUsed = true;
			}
		}
		else if (m_SkillToDo == null || m_Model.AttackTarget == null)
		{
			SafeEvaluateTarget();
		}
		// Porky's Duel hops him straight from his slot to the bird's line.
		m_SkipFocusThisTurn = m_SkillToDo.Model.SkillParameters.ContainsKey("no_focus");
		if (!m_SkipFocusThisTurn && !m_SkillToDo.Model.SkillParameters.ContainsKey("tentacle_grab") && !(m_SkillToDo is ABH.GameDatas.Battle.Skills.DuelKnockback))
		{
			yield return new WaitForSeconds(PlayGoToFocusPosition());
		}
		if (m_Model is PigCombatant || m_Model is BossCombatant || m_BattleMgr.AutoBattle)
		{
			yield return new WaitForSeconds(DIContainerLogic.GetPacingBalancing().TimeForPigToChooseTargetAndDoSkillInSec);
		}
		FocusInitiaive();
		DIContainerLogic.GetBattleService().ApplyEffectsOnTriggerType(turn, EffectTriggerType.OnCharge, m_Model, null);
		// 1-turn charges go off this same turn (like their missing bubble): no charging animation or pause for them
		var chargeEffects = m_Model.CurrrentEffects.Values.Where(e => e.m_Effects.Any(ef => ef.EffectTrigger == EffectTriggerType.OnCharge) && !(e.TotalDuration == 1 && e.m_Effects.Any(ef => ef.EffectType == BattleEffectType.Charge))).ToList();
		if (m_Model is PigCombatant && !BaconDraft.IsPlayerPig(m_Model) && chargeEffects.Count > 0)
		{
			PlayAffectedAnimation();
			for (var j = chargeEffects.Count - 1; j >= 0; j--)
			{
				if ((m_Model as PigCombatant).ChargeDone)
				{
					var effectGameData = chargeEffects[j];
					effectGameData.IncrementCurrentTurnManual(false);
				}
				yield return new WaitForSeconds(DIContainerLogic.GetPacingBalancing().TimeForFocusInituativeAndDOTS);
			}
		}
		else if (BaconDraft.IsPlayerPig(m_Model) && chargeEffects.Count > 0)
		{
			// A player's pig in the middle of a charge powers up at its turn's start like an AI pig (the player's next use
			// of the move advances the charge).
			PlayAffectedAnimation();
			yield return new WaitForSeconds(DIContainerLogic.GetPacingBalancing().TimeForFocusInituativeAndDOTS);
		}
		else if (m_Model is BossCombatant && chargeEffects.Count > 0)
		{
			PlayAffectedAnimation();
			for (var i = chargeEffects.Count - 1; i >= 0; i--)
			{
				if ((m_Model as BossCombatant).ChargeDone)
				{
					var effectGameData2 = chargeEffects[i];
					effectGameData2.IncrementCurrentTurnManual(false);
				}
				yield return new WaitForSeconds(DIContainerLogic.GetPacingBalancing().TimeForFocusInituativeAndDOTS);
			}
		}
		if (!m_Model.IsParticipating)
		{
			m_ReadyToDestroy = true;
			yield return new WaitForSeconds(!(m_Model.CombatantView != null) ? DIContainerLogic.GetPacingBalancing().TimeForPigToChooseTargetAndDoSkillInSec : m_Model.CombatantView.m_AssetController.GetDefeatAnimationLength());
			yield break;
		}
		m_Model.UsedConsumable = false;
		if (m_Model.CombatantFaction == Faction.Birds)
		{
			DebugLog.Log("Register for input: " + base.gameObject.name);
			RegisterForInput();
			if (!m_Model.IsBanner)
			{
				DIContainerInfrastructure.TutorialMgr.ShowTutorialGuideIfNecessary("bird_turn_started", m_Model.CharacterModel.Name);
			}
			// Bird unlock tutorials point at the move to make (BirdUnlockSequence).
			var unlockBattle = m_BattleMgr as BattleMgr;
			if (unlockBattle != null && unlockBattle.m_BirdUnlock != null)
			{
				unlockBattle.m_BirdUnlock.OnBirdAwaitingInput(unlockBattle, this);
			}
		}
		var autoBattle = true;
		if (BaconDraft.IsPlayerControlled(m_Model) && !m_BattleMgr.AutoBattle)
		{
			DebugLog.Log("Waiting for input: " + base.gameObject.name);
			ActivateControlHUD(true);
			while (m_IsWaitingForInput && m_Model.IsParticipating && m_Model.StartedHisTurn && !m_BattleMgr.AutoBattle)
			{
				yield return new WaitForEndOfFrame();
				if (m_stunnedDuringAttack)
				{
					yield break;
				}
			}
			m_autoBattleTurn = m_BattleMgr.AutoBattle;
			if (!m_BattleMgr.AutoBattle)
			{
				autoBattle = false;
				if (!m_Model.StartedHisTurn)
				{
					DebugLog.Log("Breaked Turn!");
					// Bacon Draft's move limit can end the turn before the input wait even began.
					if (BaconDraft.IsActive(m_BattleMgr.Model))
					{
						ActivateControlHUD(false);
						DeregisterFromInput();
					}
					yield break;
				}
				ActivateControlHUD(false);
				DeregisterFromInput();
				DebugLog.Log("Input processed: " + base.gameObject.name);
				// Bacon Draft: each player has a limited number of moves per turn.
				if (BaconDraft.IsActive(m_BattleMgr.Model) && m_BattleMgr is BattleMgr)
				{
					BaconDraftDirector.For((BattleMgr)m_BattleMgr).OnMoveCommitted(m_Model);
				}
				if (!m_Model.IsParticipating)
				{
					m_ReadyToDestroy = true;
					yield break;
				}
				yield return StartCoroutine(m_BattleMgr.QueueOrExecuteCharacterAction(m_Model.CombatantNameId, DoTurnAfterInput(), false));
			}
			else
			{
				DebugLog.Log("End Wait for Input Auto Battle");
			}
		}
		m_autoBattleTurn = m_BattleMgr.AutoBattle;
		if ((BaconDraft.IsPlayerPig(m_Model) || (!(m_Model is BossCombatant) && !(m_Model is PigCombatant))) && !autoBattle)
		{
			yield break;
		}
		if (m_Model.ChachedSkill != null)
		{
			m_SkillToDo = m_Model.ChachedSkill;
		}
		if (m_SkillToDo == null || m_Model.AttackTarget == null)
		{
			SafeEvaluateTarget();
			if (m_Model.AttackTarget == null)
			{
				DebugLog.Log("m_Model.AttackTarget == null");
				yield break;
			}
		}
		if (m_Model is PigCombatant || m_Model is BossCombatant)
		{
			yield return StartCoroutine(DoTurnAfterInput());
		}
		else
		{
			yield return StartCoroutine(m_BattleMgr.QueueOrExecuteCharacterAction(m_Model.CombatantNameId, DoTurnAfterInput(), true));
		}
	}

	// A charge move chosen by the player (not autobattle, not a knocked-out revive) whose template isn't an attack
	// template: those templates count no first charge for player picks and play no power-up animation.
	private bool IsPlayerChargeMove(SkillBattleDataBase skill)
	{
		return skill != null && !skill.m_IsRageSkill && !(skill is AttackSkillTemplate) && BaconDraft.IsPlayerControlled(m_Model) && !m_BattleMgr.AutoBattle && !m_Model.IsKnockedOut && m_Model.IsAlive && skill.Model.SkillParameters != null && skill.Model.SkillParameters.ContainsKey("charge");
	}

	// A rage block (Freezing Cold and the like: a RageBlocked effect) stops the combatant's rage.
	private static bool IsRageBlockedByEffect(ICombatant combatant)
	{
		return combatant.CurrrentEffects != null && combatant.CurrrentEffects.Values.Any(e => e.m_Effects != null && e.m_Effects.Any(f => f.EffectType == BattleEffectType.RageBlocked));
	}

	private void SafeEvaluateTarget()
	{
		if (m_SkillToDo == null)
		{
			EvaluateFallbackSkillsAndTargets();
		}
		else if (!DIContainerLogic.GetBattleService().GetNextTarget(m_BattleMgr.Model, m_Model, m_SkillToDo.Model, m_Model.CombatantFaction))
		{
			EvaluateFallbackSkillsAndTargets();
		}
	}

	private void EvaluateFallbackSkillsAndTargets()
	{
		m_SkillToDo = DIContainerLogic.GetBattleService().GetFallbackSkill(m_Model);
		if (m_SkillToDo != null && m_Model != null && !DIContainerLogic.GetBattleService().GetNextTarget(m_BattleMgr.Model, m_Model, m_SkillToDo.Model, m_Model.CombatantFaction))
		{
			m_SkillToDo = DIContainerLogic.GetBattleService().GetSupportSkill(m_Model);
			if (m_SkillToDo != null && !DIContainerLogic.GetBattleService().GetNextTarget(m_BattleMgr.Model, m_Model, m_SkillToDo.Model, m_Model.CombatantFaction))
			{
				DIContainerLogic.GetBattleService().GetRandomTarget(m_BattleMgr.Model, m_Model, m_SkillToDo.Model, m_Model.CombatantFaction);
			}
		}
	}

	private IEnumerator DoTurnAfterInput()
	{
		var skillUsed = m_SkillToDo;
		if (m_Model.GetSkill(2) != m_SkillToDo)
		{
			m_rageUsed = false;
		}
		else
		{
			m_rageUsed = true;
		}
		if (m_Model is BirdCombatant && (m_Model as BirdCombatant).UseRage)
		{
			(m_Model as BirdCombatant).UseRage = false;
		}
		if ((!m_BattleMgr.AutoBattle && m_autoBattleTurn) || m_BattleMgr.IsBattleEnded() || (BaconDraft.IsPlayerControlled(m_Model) && (m_Model.AttackTarget == null || !m_Model.AttackTarget.IsParticipating)))
		{
			m_autoBattleTurn = m_BattleMgr.AutoBattle;
			yield return new WaitForEndOfFrame();
			if (m_BattleMgr.AutoBattle && !m_BattleMgr.IsBattleEnded())
			{
				DebugLog.Log("[CharacterControllerBattleGround] Auto Battle: DoTurnAfterInput m_Model.AttackTarget dead");
				SafeEvaluateTarget();
				if (m_Model.AttackTarget == null || !m_Model.AttackTarget.IsParticipating)
				{
					DebugLog.Log("[CharacterControllerBattleGround] Auto Battle: DoTurnAfterInput m_Model.AttackTarget still dead");
					yield break;
				}
				DIContainerLogic.GetBattleService().ApplyEffectsOnTriggerType(0f, EffectTriggerType.OnTarget, m_Model, m_Model.AttackTarget);
			}
			else
			{
				DebugLog.Log("Waiting for input: " + base.gameObject.name);
				m_IsWaitingForInput = true;
				if (!m_BattleMgr.IsBattleEnded() && !m_BattleMgr.AutoBattle)
				{
					m_BattleMgr.IsConsumableUsePossible = true;
				}
				if (m_BattleMgr.actingCharacters.Count > 0 && m_BattleMgr.actingCharacters.Peek() == m_Model.CombatantNameId)
				{
					m_BattleMgr.actingCharacters.Dequeue();
				}
				ActivateControlHUD(true);
				while (m_IsWaitingForInput && m_Model.IsParticipating && (!m_BattleMgr.AutoBattle || m_BattleMgr.IsBattleEnded()))
				{
					yield return new WaitForEndOfFrame();
				}
				ActivateControlHUD(false);
				DeregisterFromInput();
				if (m_BattleMgr.AutoBattle)
				{
					m_autoBattleTurn = m_BattleMgr.AutoBattle;
					SafeEvaluateTarget();
					DIContainerLogic.GetBattleService().ApplyEffectsOnTriggerType(0f, EffectTriggerType.OnTarget, m_Model, m_Model.AttackTarget);
				}
				DebugLog.Log("Input processed: " + base.gameObject.name);
			}
			if (!m_Model.IsParticipating)
			{
				m_ReadyToDestroy = true;
				DIContainerLogic.GetBattleService().RemoveCombatantFromBattle(m_BattleMgr.Model, m_Model);
				yield break;
			}
			if (m_Model.AttackTarget == null)
			{
				yield break;
			}
			yield return StartCoroutine(m_BattleMgr.QueueOrExecuteCharacterAction(m_Model.CombatantNameId, DoTurnAfterInput(), m_BattleMgr.AutoBattle));
		}
		if (m_SkillToDo != null)
		{
			// An Intellegent or Clockwork combatant keeps its own plan, an ordered one its order, instead of the PvP AI's.
			if (m_BattleMgr.Model.IsPvP && !BaconDraft.IsActive(m_BattleMgr.Model) && GetModel().CombatantFaction == Faction.Pigs && ABH.GameDatas.Battle.Skills.Intellegent.Of(GetModel()) == null && ABH.GameDatas.Battle.Skills.Clockwork.Of(GetModel()) == null && !ABH.GameDatas.Battle.Skills.DictateAllyMove.IsObeying(GetModel()))
			{
				var aiTurn = DIContainerLogic.GetBattleService().m_PvpIntelligence.GetCommand(GetModel());
				if (aiTurn != null && aiTurn.m_Target != null && aiTurn.m_Target.IsAlive)
				{
					DebugLog.Log("Overwriting skillusage by Pvp AI: Target: " + aiTurn.m_Target.CombatantNameId + "  skill: " + aiTurn.m_UsedSkill.Model.Balancing.NameId);
					m_Model.AttackTarget = aiTurn.m_Target;
					m_SkillToDo = aiTurn.m_UsedSkill;
				}
			}
			// A forced move order (King DJ) also binds the PvP AI and skills picked before the curse landed.
			var ordered = ABH.GameDatas.Battle.Skills.AttackAndForceMoveOrder.ForceSkill(m_BattleMgr.Model, m_Model, m_SkillToDo);
			if (ordered != m_SkillToDo)
			{
				m_SkillToDo = ordered;
				if (!DIContainerLogic.GetBattleService().GetNextTarget(m_BattleMgr.Model, m_Model, m_SkillToDo.Model, m_Model.CombatantFaction))
				{
					DIContainerLogic.GetBattleService().GetRandomTarget(m_BattleMgr.Model, m_Model, m_SkillToDo.Model, m_Model.CombatantFaction);
				}
			}
			if (!Ammo.CanAfford(m_Model, m_SkillToDo))
			{
				// AI picks avoid skills without ammo; this catches the rest (PvP AI, cached skills)
				var affordable = Ammo.GetAffordableSkill(m_Model, m_SkillToDo);
				if (affordable != m_SkillToDo)
				{
					m_SkillToDo = affordable;
					if (!DIContainerLogic.GetBattleService().GetNextTarget(m_BattleMgr.Model, m_Model, m_SkillToDo.Model, m_Model.CombatantFaction))
					{
						DIContainerLogic.GetBattleService().GetRandomTarget(m_BattleMgr.Model, m_Model, m_SkillToDo.Model, m_Model.CombatantFaction);
					}
				}
			}
			// A merged Forge move picked by the player (or rolled here) becomes the variant this target gets.
			m_SkillToDo = m_SkillToDo.ResolveVariant(m_Model, m_Model.AttackTarget);
			if (m_AssetController)
			{
				m_AssetController.m_BoneAnimation.UnregisterUserTriggerDelegate(m_SkillToDo.BoneAnimationUserTrigger);
				m_AssetController.m_BoneAnimation.RegisterUserTriggerDelegate(m_SkillToDo.BoneAnimationUserTrigger);
			}
			if (m_Model.CombatantFaction == m_Model.AttackTarget.CombatantFaction)
			{
				DIContainerLogic.GetBattleService().ApplyEffectsOnTriggerType(0f, EffectTriggerType.OnSupportSkillReceived, m_Model.AttackTarget, m_Model);
			}
			var lightningBird = GetModel().CombatantClass != null && GetModel().CombatantClass.BalancingData.NameId.Contains("lightningbird");
			var skulker = GetModel().CombatantClass != null && GetModel().CombatantClass.BalancingData.NameId.Contains("skulker");
			ICombatant cachedTarget = null;
			if (lightningBird || skulker)
			{
				cachedTarget = m_Model.AttackTarget.AttackTarget;
			}
			if (m_Model.CombatantFaction != m_Model.AttackTarget.CombatantFaction)
			{
				DIContainerLogic.GetBattleService().ApplyEffectsOnTriggerType(0f, EffectTriggerType.BeforeAttack, m_Model, m_Model.AttackTarget);
			}
			Ammo.OnSkillStarted(m_Model, m_SkillToDo);
			BattleStars.OnSkillStarted(m_BattleMgr.Model, m_Model, m_SkillToDo);
			// A player's charge move starts at one charge, as an AI's does (its turn start already counted one).
			// AttackSkillTemplate counts it itself; the other charge templates only advance it.
			var playerCharge = IsPlayerChargeMove(m_SkillToDo);
			if (playerCharge && !m_Model.ChargeDone && (m_Model.CurrrentEffects == null || !m_Model.CurrrentEffects.ContainsKey("Charge_" + m_SkillToDo.Model.Balancing.AssetId)))
			{
				m_SkillToDo.EvaluateCharge(m_BattleMgr.Model, m_Model, new List<ICombatant> { m_Model.AttackTarget }, m_Model.AttackTarget);
			}
			m_ClipSkill = m_SkillToDo;
			if (m_BattleMgr.m_IllusionistCombatant != null && m_BattleMgr.m_IllusionistCombatant == m_Model && m_SkillToDo == m_Model.GetSkill(0))
			{
				var attack = m_Model.GetSkill(0) as AttackSkillTemplate;
				if (attack != null && attack.IsMeeleAttack(m_Model))
				{
					StartCoroutine(m_SkillToDo.DoAction(m_BattleMgr.Model, m_Model, m_Model.AttackTarget));
					yield return new WaitForSeconds(0.25f);
					yield return StartCoroutine(MirrorAttackMelee());
				}
				else if (attack != null)
				{
					StartCoroutine(m_SkillToDo.DoAction(m_BattleMgr.Model, m_Model, m_Model.AttackTarget));
					yield return new WaitForSeconds(0.25f);
					yield return StartCoroutine(MirrorAttackRanged());
				}
				else
				{
					DebugLog.Error("[Mirror Image] First Skill is not attack an attack skill!");
					yield return StartCoroutine(m_SkillToDo.DoAction(m_BattleMgr.Model, m_Model, m_Model.AttackTarget));
				}
				m_BattleMgr.m_IllusionistCombatant = null;
			}
			else
			{
				if (m_Model.CombatantFaction == m_Model.AttackTarget.CombatantFaction && m_SkillToDo.Model.Balancing.TargetType == SkillTargetTypes.Support && !m_SkillToDo.m_IsRageSkill)
				{
					DIContainerLogic.GetPvpObjectivesService().SupportSkillUsed(m_Model.AttackTarget);
				}
				yield return StartCoroutine(m_SkillToDo.DoAction(m_BattleMgr.Model, m_Model, m_Model.AttackTarget));
				// Still charging after the use: it powers up (AttackSkillTemplate plays this itself).
				if (playerCharge && m_Model.IsParticipating && m_Model.CurrrentEffects != null && m_Model.CurrrentEffects.ContainsKey("Charge_" + m_SkillToDo.Model.Balancing.AssetId))
				{
					yield return new WaitForSeconds(PlayAffectedAnimation());
				}
			}
			m_ClipSkill = null;
			BattleStars.OnSkillFinished(m_BattleMgr.Model, m_Model);
			Ammo.OnSkillFinished(m_Model, m_SkillToDo);
			HypeBonus.OnSkillFinished(m_BattleMgr.Model, m_Model, m_SkillToDo);
			StrikeOut.OnSkillFinished(m_BattleMgr.Model, m_Model, m_SkillToDo);
			ABH.GameDatas.Battle.Skills.AttackAndForceMoveOrder.OnMoveFinished(m_Model, m_SkillToDo);
			// Powder keg passive: an attack with the full bonus blows the attacker up
			var kegWait = ABH.GameDatas.Battle.Skills.IncreaseDamagePerTurnThenExplode.OnSkillFinished(m_BattleMgr.Model, m_Model);
			if (kegWait > 0f)
			{
				yield return new WaitForSeconds(kegWait);
			}
			if (m_SkillToDo.m_IsRageSkill)
			{
				foreach (var enemy in m_BattleMgr.Model.m_CombatantsByInitiative.Where(c => c.CombatantFaction != m_Model.CombatantFaction))
				{
					DIContainerLogic.GetBattleService().ApplyEffectsOnTriggerType(1f, EffectTriggerType.AfterEnemyRageUsed, enemy, m_Model);
				}
				foreach (var ally in m_BattleMgr.Model.m_CombatantsByInitiative.Where(c => c.CombatantFaction == m_Model.CombatantFaction))
				{
					DIContainerLogic.GetBattleService().ApplyEffectsOnTriggerType(1f, EffectTriggerType.AfterOwnRageUsed, ally, m_Model);
				}
			}
			if (base.targetSheltered != null)
			{
				yield return new WaitForSeconds(DIContainerLogic.GetPacingBalancing().TimeAfterSheltering);
				base.targetSheltered.CombatantView.PlayGoToBasePosition();
				m_Model.AttackTarget.CombatantView.PlayGoToBasePosition();
				base.targetSheltered = null;
			}
			if ((lightningBird || skulker) && m_Model.AttackTarget.CombatantView.targetSheltered != null && !m_Model.AttackTarget.GetSkill(0).Model.SkillParameters.ContainsKey("all"))
			{
				yield return new WaitForSeconds(DIContainerLogic.GetPacingBalancing().TimeAfterSheltering);
				m_Model.AttackTarget.CombatantView.targetSheltered.CombatantView.PlayGoToBasePosition();
				m_Model.AttackTarget.AttackTarget.CombatantView.PlayGoToBasePosition();
				m_Model.AttackTarget.CombatantView.targetSheltered = null;
				m_Model.AttackTarget.AttackTarget = cachedTarget;
			}
			if (m_AssetController)
			{
				if (m_SkillToDo != null)
				{
					m_AssetController.m_BoneAnimation.UnregisterUserTriggerDelegate(m_SkillToDo.BoneAnimationUserTrigger);
				}
				else
				{
					DebugLog.Error("m_SkillToDo == null");
				}
			}
			m_SkillToDo = null;
		}
		DIContainerLogic.GetBattleService().ApplyEffectsOnTriggerType(0f, EffectTriggerType.AfterSkillUse, m_Model, m_Model.AttackTarget);
		if (m_rageUsed && m_Model is BirdCombatant)
		{
			StartCoroutine((m_Model as BirdCombatant).CombatantView.m_BattleMgr.m_BattleUI.m_RageMeter.ResetRageMeterAfterUse());
		}
		m_rageUsed = false;
		DebugLog.Log("Character finished his turn: " + m_Model.CombatantNameId);
		// Porky's goad already hopped him back to his spot (and gave the ally's damage its own wait), so there is nothing to wait for.
		var goad = skillUsed as ABH.GameDatas.Battle.Skills.GoadAllyIntoAttack;
		// Same for his Duel: he already walked to his spot in the duel area.
		var duel = skillUsed as ABH.GameDatas.Battle.Skills.DuelKnockback;
		// Pyropig's Repeat After Me walks him back before his apprentices repeat his move.
		var repeat = skillUsed as ABH.GameDatas.Battle.Skills.RepeatAfterMe;
		var alreadyHome = (goad != null && goad.ReturnedToBasePosition) || (duel != null && duel.ReturnedToBasePosition) || (repeat != null && repeat.ReturnedToBasePosition);
		if (!alreadyHome)
		{
			yield return new WaitForSeconds(DIContainerLogic.GetPacingBalancing().TimeForShowDamageAndReturnToBasePosInSec);
		}
		// A "no_focus" skill that never moved him (King DJ's sound wave) leaves him on his slot.
		alreadyHome = alreadyHome || (m_SkipFocusThisTurn && !(m_Model is BirdCombatant) && IsAtUnfocusedPos());
		if (!m_Model.IsParticipating)
		{
			m_ReadyToDestroy = true;
			DIContainerLogic.GetBattleService().RemoveCombatantFromBattle(m_BattleMgr.Model, m_Model);
			yield break;
		}
		if (alreadyHome)
		{
			// Walking there again would make him step in place.
		}
		else if (m_Model is BirdCombatant && (m_BattleMgr.CanCharactersAct(1, m_Model.CombatantNameId) || base.m_CounterAttack))
		{
			yield return new WaitForSeconds(PlayGoToFocusPosition());
		}
		else if (m_BattleMgr.Model.m_CombatantsOutOfInitiativeOrder.Count > 0 && m_BattleMgr.Model.m_CombatantsOutOfInitiativeOrder.FirstOrDefault() == m_Model)
		{
			yield return new WaitForSeconds(PlayGoToBasePosition());
		}
		else
		{
			yield return new WaitForSeconds(PlayGoToBasePosition() * DIContainerLogic.GetPacingBalancing().WaitFactorForReturnToBasePos);
		}
		yield return new WaitForEndOfFrame();
	}

	private IEnumerator MirrorAttackRanged()
	{
		var attackTarget = m_Model.AttackTarget;
		yield return new WaitForSeconds(0.5f);
		var skill = m_Model.GetSkills().FirstOrDefault(s => s.Model.Balancing.TargetType == SkillTargetTypes.Attack);
		var copyOffset = Mathf.Sign(m_Model.CombatantView.transform.position.x) * 100f;
		if (m_Model.CombatantFaction == Faction.Pigs)
		{
			copyOffset = 0f - copyOffset;
		}
		m_BattleMgr.m_IllusionistCopy = DIContainerInfrastructure.GetCharacterAssetProvider(false).InstantiateObject(m_Model.CombatantAssetId, null, Vector3.zero, Quaternion.identity).GetComponent<CharacterAssetController>();
		m_BattleMgr.m_IllusionistCopy.transform.position = new Vector3(m_Model.CombatantView.transform.position.x - copyOffset, m_Model.CombatantView.transform.position.y, m_Model.CombatantView.transform.position.z);
		m_BattleMgr.m_IllusionistCopy.transform.parent = m_Model.CombatantView.transform.parent;
		m_BattleMgr.m_IllusionistCopy.transform.rotation = m_Model.CombatantView.transform.rotation;
		m_BattleMgr.m_CurrentOriginal = m_Model;
		m_BattleMgr.m_IllusionistCopy.SetModel(m_Model.CharacterModel, false);
		m_BattleMgr.m_IllusionistCopy.m_IsIllusion = true;
		switch (m_Model.CharacterModel.AssetName)
		{
		default:
			if (m_Model.CombatantFaction != Faction.Pigs)
			{
				break;
			}
			goto case "PrincePorky";
		case "PrincePorky":
		case "MerchantPig":
		case "PigPirate":
			m_BattleMgr.m_IllusionistCopy.GetComponent<ScaleController>().m_BaseScale = new Vector3(-1f, 1f, 1f);
			break;
		}
		yield return new WaitForSeconds(0.5f);
		m_Model.Defeated -= skillTarget_Defeated;
		m_Model.Defeated += skillTarget_Defeated;
		var cachedModifier = m_Model.DamageModifier;
		m_Model.DamageModifier = m_BattleMgr.m_IllusionistDamageFactor / 100f;
		var originalAsset = m_Model.CombatantView.m_AssetController;
		m_Model.CombatantView.m_AssetController = m_BattleMgr.m_IllusionistCopy;
		yield return m_Model.CombatantView.StartCoroutine(skill.DoAction(m_BattleMgr.Model, m_Model, attackTarget, false, true));
		m_Model.CombatantView.m_AssetController = originalAsset;
		m_Model.DamageModifier = cachedModifier;
		m_Model.Defeated -= skillTarget_Defeated;
		m_BattleMgr.m_IllusionistCopy.PlayAnimation("Move_Once");
		var motion = m_BattleMgr.m_IllusionistCopy.gameObject.AddComponent<CHMotionTween>();
		motion.m_DurationInSeconds = DIContainerLogic.GetPacingBalancing().TimeFromBasePosToFocusPosInSec;
		motion.m_EndTransform = m_Model.CombatantView.transform;
		motion.Play();
		yield return new WaitForSeconds(motion.m_DurationInSeconds);
		UnityEngine.Object.Destroy(m_BattleMgr.m_IllusionistCopy.gameObject);
	}

	private IEnumerator MirrorAttackMelee()
	{
		var attackTarget = m_Model.AttackTarget;
		var skill = m_Model.GetSkills().FirstOrDefault(s => s.Model.Balancing.TargetType == SkillTargetTypes.Attack);
		m_BattleMgr.m_IllusionistCopy = DIContainerInfrastructure.GetCharacterAssetProvider(false).InstantiateObject(m_Model.CombatantAssetId, null, Vector3.zero, Quaternion.identity).GetComponent<CharacterAssetController>();
		m_BattleMgr.m_IllusionistCopy.transform.position = new Vector3(m_Model.CombatantView.transform.position.x, m_Model.CombatantView.transform.position.y, m_Model.CombatantView.transform.position.z);
		m_BattleMgr.m_IllusionistCopy.transform.parent = m_Model.CombatantView.transform.parent;
		m_BattleMgr.m_IllusionistCopy.transform.rotation = m_Model.CombatantView.transform.rotation;
		m_BattleMgr.m_CurrentOriginal = m_Model;
		m_BattleMgr.m_IllusionistCopy.SetModel(m_Model.CharacterModel, false);
		m_BattleMgr.m_IllusionistCopy.m_IsIllusion = true;
		switch (m_Model.CharacterModel.AssetName)
		{
		default:
			if (m_Model.CombatantFaction != Faction.Pigs)
			{
				break;
			}
			goto case "PrincePorky";
		case "PrincePorky":
		case "MerchantPig":
		case "PigPirate":
			m_BattleMgr.m_IllusionistCopy.GetComponent<ScaleController>().m_BaseScale = new Vector3(-1f, 1f, 1f);
			break;
		}
		yield return new WaitForSeconds(0.1f);
		var motion = m_BattleMgr.m_IllusionistCopy.gameObject.AddComponent<CHMotionTween>();
		m_Model.Defeated -= skillTarget_Defeated;
		m_Model.Defeated += skillTarget_Defeated;
		var originalAsset = m_Model.CombatantView.m_AssetController;
		m_Model.CombatantView.m_AssetController = m_BattleMgr.m_IllusionistCopy;
		yield return new WaitForSeconds(0.5f);
		if (attackTarget == null || attackTarget.CombatantView == null)
		{
			UnityEngine.Object.Destroy(m_BattleMgr.m_IllusionistCopy.gameObject);
			m_Model.CombatantView.m_AssetController = originalAsset;
			m_Model.Defeated -= skillTarget_Defeated;
			yield break;
		}
		var targetOffset = new Vector3((0f - (m_BattleMgr.m_IllusionistCopy.OffsetFromEnemyX + attackTarget.CombatantView.m_AssetController.OffsetFromEnemyX)) * m_BattleMgr.m_IllusionistCopy.transform.localScale.x, 0f, -15f);
		if (attackTarget.IsBanner)
		{
			targetOffset += new Vector3(targetOffset.x / 1.5f, 0f, 0f);
		}
		m_BattleMgr.m_IllusionistCopy.PlayAttackAnim(false);
		motion.m_StartTransform = m_Model.CombatantView.m_BattleMgr.m_BirdCenterPosition;
		motion.m_StartOffset = m_Model.CombatantView.CachedUnfocusedPos;
		motion.m_EndTransform = attackTarget.CombatantView.transform;
		motion.m_EndOffset = targetOffset;
		var duration = DIContainerLogic.GetPacingBalancing().TimeFromFocusPosToAttackPosInSec;
		motion.m_DurationInSeconds = duration;
		motion.Play();
		var cachedModifier = m_Model.DamageModifier;
		m_Model.DamageModifier = m_BattleMgr.m_IllusionistDamageFactor / 100f;
		yield return m_Model.CombatantView.StartCoroutine(skill.DoAction(m_BattleMgr.Model, m_Model, attackTarget, false, true));
		m_Model.CombatantView.m_AssetController = originalAsset;
		m_Model.DamageModifier = cachedModifier;
		m_Model.Defeated -= skillTarget_Defeated;
		yield return new WaitForSeconds(motion.m_DurationInSeconds);
		UnityEngine.Object.Destroy(m_BattleMgr.m_IllusionistCopy.gameObject);
	}

	private void skillTarget_Defeated()
	{
		if (m_BattleMgr.m_IllusionistCopy && m_BattleMgr.m_CurrentOriginal != null)
		{
			m_BattleMgr.m_CurrentOriginal.Defeated -= skillTarget_Defeated;
			UnityEngine.Object.Destroy(m_BattleMgr.m_IllusionistCopy.gameObject);
		}
	}

	// Bacon Draft: the player's moves for this turn are used up, so this combatant's turn ends without one.
	public void EndTurnWithoutMove()
	{
		m_IsWaitingForInput = false;
		if (m_BattleMgr.m_DraggedCharacter == this)
		{
			m_BattleMgr.m_DraggedCharacter = null;
			m_BattleMgr.LockDragVisualizationByCode = false;
		}
		if (m_CurrentControlHUD != null)
		{
			m_CurrentControlHUD.ResetControlHUD();
		}
		DisableGlow();
		HealthPreviewDirector.Clear();
		ActivateControlHUD(false);
		DeregisterFromInput();
	}

	public override void ActivateControlHUD(bool activate)
	{
		if (m_CurrentControlHUD)
		{
			if (activate)
			{
				m_CurrentControlHUD.SetCharacter(this);
				m_CurrentControlHUD.transform.position = base.transform.position;
				m_CurrentControlHUD.ResetControlHUD();
			}
			m_CurrentControlHUD.gameObject.SetActive(activate);
		}
	}

	protected override void SetInitialHUD()
	{
		base.SetInitialHUD();
		if (m_CurrentControlHUD == null && BaconDraft.IsPlayerControlled(m_Model))
		{
			m_CurrentControlHUD = UnityEngine.Object.Instantiate(m_ControlHUDPrefab, m_AssetController.BodyRoot.position, Quaternion.identity) as CharacterControlHUD;
			m_CurrentControlHUD.transform.parent = m_BattleMgr.m_BattleArea;
			m_CurrentControlHUD.gameObject.SetActive(m_Model.StartedHisTurn);
			m_CurrentControlHUD.ResetControlHUD();
			CancelInvoke("CheckSelectionMarker");
			InvokeRepeating("CheckSelectionMarker", 0.1f, 0.2f);
		}
	}

	protected override void OnCombatantClicked(ICombatant sender)
	{
		if (!Ammo.CanAfford(m_Model, sender.CombatantFaction == m_Model.CombatantFaction ? m_Model.GetSkill(1) : m_Model.GetSkill(0)))
		{
			DebugLog.Log("Not enough ammo for that skill");
			return;
		}
		if (IsChargeLockedOut(sender.CombatantFaction == m_Model.CombatantFaction ? m_Model.GetSkill(1) : m_Model.GetSkill(0), sender))
		{
			DebugLog.Log("The charge only continues on the combatant it was started on");
			return;
		}
		if (ABH.GameDatas.Battle.Skills.AttackAndForceMoveOrder.IsMoveBlocked(m_BattleMgr.Model, m_Model, sender.CombatantFaction == m_Model.CombatantFaction))
		{
			DebugLog.Log("The forced move order asks for the other move");
			return;
		}
		m_ClickedThisTurn = true;
		m_CommandGiven = true;
		m_Model.AttackTarget = sender;
		if (sender.CombatantFaction == m_Model.CombatantFaction)
		{
			DebugLog.Log("User activated support skill, clicked: " + sender.CombatantView.gameObject.name);
			if (m_Model.GetSkill(1) == null)
			{
				DebugLog.Error("No Support Skill!");
				return;
			}
			m_SkillToDo = m_Model.GetSkill(1);
			DebugLog.Log("Character triggered support skill");
			m_IsWaitingForInput = false;
		}
		else
		{
			DebugLog.Log("User activated active skill, clicked: " + sender.CombatantView.gameObject.name);
			if (m_Model.GetSkill(0) == null)
			{
				DebugLog.Error("No Offensive Skill!");
				return;
			}
			m_SkillToDo = m_Model.GetSkill(0);
			DebugLog.Log("Character triggered offensive skill");
			m_IsWaitingForInput = false;
		}
	}

	private void OnTouchDrag()
	{
		// Papers targeting: birds pick moves from their papers, not by dragging
		if (TargetingStyle.UsesPapers)
		{
			return;
		}
		if (m_AllowDrag)
		{
			HandleDrag();
		}
	}

	private void CheckSelectionMarker()
	{
		if (GetModel().ActedThisTurn && m_CurrentControlHUD && m_CurrentControlHUD.gameObject.activeInHierarchy)
		{
			ActivateControlHUD(false);
		}
	}

	private void HandleDrag()
	{
		// a dropped move's pick-a-move papers are up (PaperTargeting.OfferMoves): its X cancels first
		if (PaperTargeting.IsPickingMove)
		{
			return;
		}
		if (GetModel().CombatantFaction == Faction.Pigs || GetModel().ActedThisTurn || m_BattleMgr.m_LockControlHUDs || m_BattleMgr.AutoBattle || CurrentlyAnimating())
		{
			return;
		}
		if (m_IsTapping && m_CurrentControlHUD != null)
		{
			if (m_CurrentGlow && m_CurrentGlow.gameObject.activeInHierarchy)
			{
				m_CurrentGlow.GetComponent<Animation>().Play("CharacterSelectionGlow_Hide");
				Invoke("DisableGlow", m_CurrentGlow.GetComponent<Animation>()["CharacterSelectionGlow_Hide"].length);
			}
			m_CurrentControlHUD.ResetControlHUD();
			m_cachedOverCharacterTransform = null;
			m_BattleMgr.m_DraggedCharacter = null;
			m_cachedOverCharacter = null;
			HealthPreviewDirector.Clear();
			return;
		}
		if (m_tauntedTarget != null)
		{
			for (var i = 0; i < m_BattleMgr.Model.m_CombatantsByInitiative.Count; i++)
			{
				var combatant = m_BattleMgr.Model.m_CombatantsByInitiative[i];
				// Taunts lock the pigs; a charge lock (CheckForTauntTarget) can lock the birds instead.
				if (combatant != m_tauntedTarget && combatant.CombatantFaction == m_tauntedTarget.CombatantFaction)
				{
					m_BattleMgr.m_CharacterInteractionBlockedItems[i].SetActive(true);
					m_BattleMgr.m_CharacterInteractionBlockedItems[i].transform.position = combatant.CombatantView.m_AssetController.BodyCenter.position + new Vector3(0f, 0f, -5f);
				}
			}
		}
		for (var j = 0; j < m_BattleMgr.Model.m_CombatantsByInitiative.Count; j++)
		{
			var combatant2 = m_BattleMgr.Model.m_CombatantsByInitiative[j];
			var skill = DragSkillFor(combatant2);
			// Targets King DJ's Fog Machine forbids get no blocked icon: the HUD's marker turns into an X over them instead.
			if (!DIContainerLogic.GetBattleService().isTargetAllowedForSkill(combatant2, skill))
			{
				// No move for that side at all (a Bacon Draft pig without a support skill): the red circle shows only
				// while the ring cursor is over the target.
				if (skill == null && (m_cachedOverCharacter == null || m_cachedOverCharacter.GetModel() != combatant2))
				{
					m_BattleMgr.m_CharacterInteractionBlockedItems[j].SetActive(false);
					continue;
				}
				m_BattleMgr.m_CharacterInteractionBlockedItems[j].SetActive(true);
				m_BattleMgr.m_CharacterInteractionBlockedItems[j].transform.position = combatant2.CombatantView.m_AssetController.BodyCenter.position + new Vector3(0f, 0f, -5f);
			}
			else if (combatant2 != m_Model && combatant2.IsParticipating && !Ammo.CanAfford(m_Model, skill))
			{
				m_BattleMgr.m_CharacterInteractionBlockedItems[j].SetActive(true);
				m_BattleMgr.m_CharacterInteractionBlockedItems[j].transform.position = combatant2.CombatantView.m_AssetController.BodyCenter.position + new Vector3(0f, 0f, -5f);
				AmmoUI.ShowNoAmmo(m_BattleMgr.m_CharacterInteractionBlockedItems[j], m_Model);
			}
		}
		var slingshot = TargetingStyle.UsesSlingshot;
		if (slingshot && (!m_SlingAnchored || m_BattleMgr.m_DraggedCharacter != this))
		{
			m_SlingPress = Input.mousePosition;
			m_SlingAnchored = true;
		}
		else if (!slingshot)
		{
			m_SlingAnchored = false;
		}
		m_BattleMgr.LockDragVisualizationByCode = true;
		m_BattleMgr.m_DraggedCharacter = this;
		SetDragHUD(slingshot ? (Vector3)TargetingStyle.SlingshotAim(m_SlingPress, Input.mousePosition) : Input.mousePosition);
		UpdateSlingshotAimLine(slingshot);
	}

	// The dotted line from the bird to the real finger while aiming slingshot style.
	private void UpdateSlingshotAimLine(bool slingshot)
	{
		if (m_CurrentControlHUD == null)
		{
			return;
		}
		Vector3? finger = null;
		RaycastHit hitInfo;
		if (slingshot && Physics.Raycast(m_sceneryCamera.ScreenPointToRay(Input.mousePosition), out hitInfo, 10000f, (1 << LayerMask.NameToLayer("TutorialScenery")) | (1 << LayerMask.NameToLayer("Scenery"))))
		{
			finger = hitInfo.point;
		}
		m_CurrentControlHUD.SetAimLine(base.transform, finger);
	}

	public void SetDragHUD(Vector3 currentScreenPos)
	{
		if (m_CurrentControlHUD == null)
		{
			return;
		}
		if (m_CurrentGlow == null)
		{
			m_CurrentGlow = m_BattleMgr.m_CurrentGlow;
			m_CurrentGlow.GetComponent<Animation>().Play("CharacterSelectionGlow_Show");
			m_CurrentGlow.gameObject.SetActive(false);
		}
		var ray = m_sceneryCamera.ScreenPointToRay(currentScreenPos);
		RaycastHit hitInfo;
		if (Physics.Raycast(ray, out hitInfo, 10000f, (1 << LayerMask.NameToLayer("TutorialScenery")) | (1 << LayerMask.NameToLayer("Scenery"))))
		{
			if (m_cachedOverCharacterTransform != hitInfo.transform)
			{
				m_cachedOverCharacterTransform = hitInfo.transform;
				var cachedOverCharacter = m_cachedOverCharacter;
				m_cachedOverCharacter = m_cachedOverCharacterTransform.GetComponent<CharacterControllerBattleGroundBase>();
				// Porky's duel: the other interaction is off limits (off screen, but a drag past the screen edge reaches it).
				if (m_cachedOverCharacter != null && DuelDirector.IsHiddenFromTargeting(m_BattleMgr, m_cachedOverCharacter.GetModel()))
				{
					m_cachedOverCharacter = null;
				}
				if (cachedOverCharacter != m_cachedOverCharacter)
				{
					if (m_cachedOverCharacter != null && (m_cachedOverCharacter.GetModel().IsKnockedOut || m_cachedOverCharacter.gameObject.layer != (!DIContainerInfrastructure.TutorialMgr.IsCurrentlyLocked ? LayerMask.NameToLayer("Scenery") : LayerMask.NameToLayer("TutorialScenery"))))
					{
						m_cachedOverCharacter = null;
					}
					if (m_cachedOverCharacter != null)
					{
						var skill = DragSkillFor(m_cachedOverCharacter.GetModel());
						m_CachedTargetInvalid = m_cachedOverCharacter != null && !DIContainerLogic.GetBattleService().isTargetAllowedForSkill(m_cachedOverCharacter.GetModel(), skill);
						m_CachedTargetNoAmmo = !m_CachedTargetInvalid && m_cachedOverCharacter != this && !Ammo.CanAfford(m_Model, skill);
						m_CachedTargetInvalid |= m_CachedTargetNoAmmo;
						m_CachedTargetInvalid |= m_cachedOverCharacter != this && ABH.GameDatas.Battle.Skills.AttackAndForceMoveOrder.IsMoveBlocked(m_BattleMgr.Model, m_Model, m_cachedOverCharacter.GetModel().CombatantFaction == m_Model.CombatantFaction);
					}
					else
					{
						m_CachedTargetNoAmmo = false;
					}
					if (m_cachedOverCharacter == null || m_cachedOverCharacter == this || (m_tauntedTarget != null && m_cachedOverCharacter.GetModel() != m_tauntedTarget && m_tauntedTarget.CombatantFaction == m_cachedOverCharacter.GetModel().CombatantFaction) || m_CachedTargetInvalid)
					{
						m_CurrentGlow.GetComponent<Animation>().Play("CharacterSelectionGlow_Hide");
						Invoke("DisableGlow", m_CurrentGlow.GetComponent<Animation>()["CharacterSelectionGlow_Hide"].length);
					}
					else
					{
						m_CurrentGlow.gameObject.SetActive(true);
						CancelInvoke("DisableGlow");
						m_CurrentGlow.GetComponent<Animation>().Play("CharacterSelectionGlow_Show");
						m_CurrentGlow.SetStateColor(m_cachedOverCharacter.GetModel().CombatantFaction != m_Model.CombatantFaction ? GlowState.Attack : GlowState.Support);
					}
				}
			}
			if (m_cachedOverCharacter && !(m_cachedOverCharacter == this) && (m_tauntedTarget == null || m_cachedOverCharacter.GetModel() == m_tauntedTarget || m_tauntedTarget.CombatantFaction != m_cachedOverCharacter.GetModel().CombatantFaction))
			{
				var num = 1f;
				switch (m_cachedOverCharacter.GetModel().CharacterModel.CharacterSize)
				{
				case CharacterSizeType.Boss:
					num = DIContainerLogic.GetVisualEffectsBalancing().EffectSizeFactorBoss;
					break;
				case CharacterSizeType.Large:
					num = DIContainerLogic.GetVisualEffectsBalancing().EffectSizeFactorLarge;
					break;
				case CharacterSizeType.Medium:
					num = DIContainerLogic.GetVisualEffectsBalancing().EffectSizeFactorMedium;
					break;
				case CharacterSizeType.Small:
					num = DIContainerLogic.GetVisualEffectsBalancing().EffectSizeFactorSmall;
					break;
				}
				m_CurrentGlow.transform.localScale = m_cachedOverCharacter.transform.localScale * num / m_cachedOverCharacter.GetModel().CharacterModel.Scale;
				m_CurrentGlow.transform.position = m_cachedOverCharacter.m_AssetController.BodyCenter.position;
			}
			UpdateHealthPreview();
			if (m_CachedTargetInvalid || (m_tauntedTarget != null && m_cachedOverCharacter != null && m_cachedOverCharacter.GetModel() != m_tauntedTarget && m_tauntedTarget.CombatantFaction == m_cachedOverCharacter.GetModel().CombatantFaction))
			{
				m_CurrentControlHUD.SetState(base.transform, m_cachedOverCharacter, hitInfo.point, m_BattleMgr, true, m_CachedTargetNoAmmo && m_cachedOverCharacter != null);
			}
			else
			{
				m_CurrentControlHUD.SetState(base.transform, m_cachedOverCharacter, hitInfo.point, m_BattleMgr);
			}
		}
		else
		{
			m_CurrentGlow.gameObject.SetActive(false);
			HealthPreviewDirector.Clear();
		}
	}

	// Health bars show what the move would do to the hovered target (and whoever else it affects)
	private void UpdateHealthPreview()
	{
		var over = m_cachedOverCharacter;
		if (over == null || over == this || m_CachedTargetInvalid || !over.GetModel().IsParticipating || (m_tauntedTarget != null && over.GetModel() != m_tauntedTarget && m_tauntedTarget.CombatantFaction == over.GetModel().CombatantFaction))
		{
			HealthPreviewDirector.Clear();
			return;
		}
		var skill = DragSkillFor(over.GetModel());
		HealthPreviewDirector.Show(m_BattleMgr.Model, m_Model, skill, over.GetModel(), false);
	}

	public override void DisableGlow()
	{
		if (m_CurrentGlow)
		{
			m_CurrentGlow.gameObject.SetActive(false);
		}
	}

	private void OnTouchClicked()
	{
		if (m_WasKnockedOut && m_BattleMgr.m_BirdTurnStarted && !m_reviveClicked && !m_BattleMgr.Model.IsPvP && DIContainerConfig.GetClientConfig().EnableSingleBirdRevive)
		{
			m_reviveClicked = true;
			m_BattleMgr.m_BattleUI.ShowSingleRevivePopup(m_Model);
		}
		if (m_AllowClick)
		{
			if (PaperTargeting.OnCombatantClicked(this))
			{
				return;
			}
			HandleClicked();
		}
	}

	// Papers targeting (PaperTargeting): this bird can open its papers / take a move now (control locks aside).
	public bool CanTakePaperCommand()
	{
		return m_Model != null && m_Model.CombatantFaction == Faction.Birds && BaconDraft.IsPlayerControlled(m_Model) && m_Model.IsParticipating && !m_Model.IsKnockedOut && !m_Model.IsStunned && m_Model.StartedHisTurn && !m_Model.ActedThisTurn && !m_BattleMgr.AutoBattle && !CurrentlyAnimating() && !m_BattleMgr.IsBattleEnded();
	}

	// Whether the move in slot (0 attack, 1 support) can be given target, with the same checks a drag release
	// (HandleReleaseOnTarget) and OnCombatantClicked make.
	public bool IsValidPaperTarget(CharacterControllerBattleGroundBase target, int slot)
	{
		if (target == null || slot < 0 || slot > 1)
		{
			return false;
		}
		var model = target.GetModel();
		var skill = m_Model.GetSkill(slot);
		if (model == null || skill == null || !model.IsParticipating || model.IsKnockedOut)
		{
			return false;
		}
		if (DuelDirector.IsHiddenFromTargeting(m_BattleMgr, model))
		{
			return false;
		}
		var layer = !DIContainerInfrastructure.TutorialMgr.IsCurrentlyLocked ? LayerMask.NameToLayer("Scenery") : LayerMask.NameToLayer("TutorialScenery");
		if (target.gameObject.layer != layer)
		{
			return false;
		}
		var ally = model.CombatantFaction == m_Model.CombatantFaction;
		if (ally != (slot == 1))
		{
			return false;
		}
		if (m_tauntedTarget != null && m_tauntedTarget != model && m_tauntedTarget.CombatantFaction == model.CombatantFaction)
		{
			return false;
		}
		if (IsChargeLockedOut(skill, model))
		{
			return false;
		}
		if (!DIContainerLogic.GetBattleService().isTargetAllowedForSkill(model, skill) || !Ammo.CanAfford(m_Model, skill))
		{
			return false;
		}
		return !ABH.GameDatas.Battle.Skills.AttackAndForceMoveOrder.IsMoveBlocked(m_BattleMgr.Model, m_Model, ally);
	}

	// The player's Bacon Draft pig (fully player-controlled, no AI): it may have several attacks.
	private BaconDraftPigCombatant PlayerDraftPig
	{
		get
		{
			var draftPig = m_Model as BaconDraftPigCombatant;
			return draftPig != null && draftPig.IsPlayerSide ? draftPig : null;
		}
	}

	// Whether attack can be used on target (the checks a drag release makes for the skill itself)
	public bool IsAttackUsableOn(ABH.GameDatas.Battle.SkillBattleDataBase attack, ICombatant target)
	{
		return attack != null && target != null && DIContainerLogic.GetBattleService().isTargetAllowedForSkill(target, attack) && Ammo.CanAfford(m_Model, attack) && !IsChargeLockedOut(attack, target);
	}

	// The move a drag onto target stands for. A player's draft pig with several attacks counts as able to hit an enemy
	// when any of them can: the current one if it can, else the first that can (the papers on release pick the real one).
	private ABH.GameDatas.Battle.SkillBattleDataBase DragSkillFor(ICombatant target)
	{
		var ally = target != null && target.CombatantFaction == m_Model.CombatantFaction;
		var draftPig = PlayerDraftPig;
		if (draftPig == null || ally || target == null)
		{
			return BaconDraft.InputSkill(m_Model, ally);
		}
		var current = draftPig.AttackSkill;
		if (IsAttackUsableOn(current, target))
		{
			return current;
		}
		foreach (var attack in draftPig.Attacks)
		{
			if (IsAttackUsableOn(attack, target))
			{
				return attack;
			}
		}
		return current;
	}

	// Drag style: dropped on an enemy, a player's draft pig with more than one attack always asks which one, from papers
	// stacked above the target (PaperTargeting.OfferMoves; attacks that can't hit it are faded). With a single attack
	// the drop just uses it. True when the papers are up (the release then waits for them).
	private bool OfferMoveChoice(CharacterControllerBattleGroundBase target)
	{
		var draftPig = PlayerDraftPig;
		if (TargetingStyle.UsesPapers || draftPig == null || target == null || target.GetModel().CombatantFaction == m_Model.CombatantFaction)
		{
			return false;
		}
		var attacks = draftPig.Attacks;
		if (attacks.Count < 2)
		{
			return false;
		}
		return PaperTargeting.OfferMoves(this, target, attacks, 0);
	}

	// Gives the move on target (the skill follows target's side, as with a drag release); true if the bird took it.
	public bool CommandPaperMove(CharacterControllerBattleGroundBase target)
	{
		if (target == null || !CanTakePaperCommand() || m_BattleMgr.m_LockControlHUDs)
		{
			return false;
		}
		HealthPreviewDirector.Commit();
		target.Clicked -= OnCombatantClicked;
		target.Clicked += OnCombatantClicked;
		target.RegisterClicked();
		target.Clicked -= OnCombatantClicked;
		// OnCombatantClicked stops the wait for input when it takes the move
		return !m_IsWaitingForInput;
	}

	public void HandleClicked()
	{
		for (var i = 0; i < m_BattleMgr.m_CharacterInteractionBlockedItems.Count; i++)
		{
			m_BattleMgr.m_CharacterInteractionBlockedItems[i].SetActive(false);
		}
		if (!m_IsTapping && !m_BattleMgr.m_LockControlHUDs && !CurrentlyAnimating() && GetModel().CombatantFaction != Faction.Pigs && !GetModel().ActedThisTurn)
		{
			if (m_CurrentGlow == null)
			{
				m_CurrentGlow = m_BattleMgr.m_CurrentGlow;
				m_CurrentGlow.GetComponent<Animation>().Play("CharacterSelectionGlow_Show");
				m_CurrentGlow.gameObject.SetActive(false);
			}
			var num = 1f;
			switch (m_Model.CharacterModel.CharacterSize)
			{
			case CharacterSizeType.Boss:
				num = DIContainerLogic.GetVisualEffectsBalancing().EffectSizeFactorBoss;
				break;
			case CharacterSizeType.Large:
				num = DIContainerLogic.GetVisualEffectsBalancing().EffectSizeFactorLarge;
				break;
			case CharacterSizeType.Medium:
				num = DIContainerLogic.GetVisualEffectsBalancing().EffectSizeFactorMedium;
				break;
			case CharacterSizeType.Small:
				num = DIContainerLogic.GetVisualEffectsBalancing().EffectSizeFactorSmall;
				break;
			}
			m_CurrentGlow.transform.localScale = base.transform.localScale * num / GetModel().CharacterModel.Scale;
			m_CurrentGlow.transform.position = m_AssetController.BodyCenter.position;
			m_CurrentGlow.gameObject.SetActive(true);
			m_CurrentGlow.SetStateColor(GlowState.Support);
			CancelInvoke("DisableGlow");
			m_CurrentGlow.GetComponent<Animation>().Play("CharacterSelectionGlow_Show");
			m_CurrentGlow.GetComponent<Animation>().PlayQueued("CharacterSelectionGlow_Hide");
			Invoke("DisableGlow", m_CurrentGlow.GetComponent<Animation>()["CharacterSelectionGlow_Show"].length + m_CurrentGlow.GetComponent<Animation>()["CharacterSelectionGlow_Hide"].length);
			if (m_AllowClick)
			{
				base.Clicked -= OnCombatantClicked;
				base.Clicked += OnCombatantClicked;
				RegisterClicked();
				base.Clicked -= OnCombatantClicked;
			}
		}
	}

	private bool CurrentlyAnimating()
	{
		return !m_IsWaitingForInput || m_Model.IsAttacking;
	}

	private void OnTouchReleased()
	{
		Vector2 releasePos = Input.mousePosition;
		if (m_SlingAnchored)
		{
			releasePos = TargetingStyle.SlingshotAim(m_SlingPress, releasePos);
			m_SlingAnchored = false;
		}
		HandleRelease(releasePos);
	}

	public void HandleRelease(Vector2 releasePos)
	{
		HandleReleaseOnTarget(releasePos);
		// no-op when the release committed the preview
		HealthPreviewDirector.Clear();
	}

	private void HandleReleaseOnTarget(Vector2 releasePos)
	{
		for (var i = 0; i < m_BattleMgr.m_CharacterInteractionBlockedItems.Count; i++)
		{
			m_BattleMgr.m_CharacterInteractionBlockedItems[i].SetActive(false);
		}
		if (m_IsTapping || (CurrentlyAnimating() && m_BattleMgr.m_DraggedCharacter == null))
		{
			m_NoSelfSelection = false;
			return;
		}
		if (GetModel().CombatantFaction == Faction.Pigs || GetModel().ActedThisTurn)
		{
			m_BattleMgr.m_DraggedCharacter = null;
			m_NoSelfSelection = false;
			return;
		}
		if (!m_BattleMgr.m_DraggedCharacter)
		{
			m_BattleMgr.m_DraggedCharacter = null;
			m_NoSelfSelection = false;
			return;
		}
		if (m_CurrentGlow != null)
		{
			m_CurrentGlow.GetComponent<Animation>().Stop();
			m_CurrentGlow.GetComponent<Animation>().Play("CharacterSelectionGlow_Hide");
			Invoke("DisableGlow", m_CurrentGlow.GetComponent<Animation>()["CharacterSelectionGlow_Hide"].length);
		}
		if (m_CurrentControlHUD != null)
		{
			m_CurrentControlHUD.ResetControlHUD();
		}
		m_BattleMgr.LockDragVisualizationByCode = false;
		if (CurrentlyAnimating())
		{
			m_BattleMgr.m_DraggedCharacter = null;
			m_NoSelfSelection = false;
			return;
		}
		var ray = m_sceneryCamera.ScreenPointToRay(releasePos);
		RaycastHit hitInfo;
		if (!Physics.Raycast(ray, out hitInfo, 10000f, !DIContainerInfrastructure.TutorialMgr.IsCurrentlyLocked ? 1 << LayerMask.NameToLayer("Scenery") : 1 << LayerMask.NameToLayer("TutorialScenery")))
		{
			m_BattleMgr.m_DraggedCharacter = null;
			m_NoSelfSelection = false;
			return;
		}
		DebugLog.Log("RayCastHit! " + hitInfo.transform.gameObject.name);
		var component = hitInfo.transform.GetComponent<CharacterControllerBattleGroundBase>();
		if (component != null && DuelDirector.IsHiddenFromTargeting(m_BattleMgr, component.GetModel()))
		{
			component = null;
		}
		if (component != null)
		{
			var skill = DragSkillFor(component.GetModel());
			if ((m_tauntedTarget != null && component != null && m_tauntedTarget != component.GetModel() && m_tauntedTarget.CombatantFaction == component.GetModel().CombatantFaction) || !DIContainerLogic.GetBattleService().isTargetAllowedForSkill(component.GetModel(), skill) || (component != this && !Ammo.CanAfford(m_Model, skill)) || (component != this && ABH.GameDatas.Battle.Skills.AttackAndForceMoveOrder.IsMoveBlocked(m_BattleMgr.Model, m_Model, component.GetModel().CombatantFaction == m_Model.CombatantFaction)))
			{
				return;
			}
		}
		if (!component || !component.GetModel().IsParticipating)
		{
			m_BattleMgr.m_DraggedCharacter = null;
			m_NoSelfSelection = false;
			return;
		}
		if (m_BattleMgr.m_DraggedCharacter.GetModel().CombatantNameId != component.GetModel().CombatantNameId)
		{
			DebugLog.Log("Acting Character: " + m_BattleMgr.m_DraggedCharacter.GetModel().CombatantName);
			DebugLog.Log("Targeted Character: " + component.GetModel().CombatantName);
			if (OfferMoveChoice(component))
			{
				m_BattleMgr.m_DraggedCharacter = null;
				m_NoSelfSelection = false;
				return;
			}
			HealthPreviewDirector.Commit();
			component.Clicked -= OnCombatantClicked;
			component.Clicked += OnCombatantClicked;
			component.RegisterClicked();
			component.Clicked -= OnCombatantClicked;
		}
		m_BattleMgr.m_DraggedCharacter = null;
		m_NoSelfSelection = false;
	}

	public override void UpdateInitiative()
	{
		if (m_AssetController != null && m_HealthBar != null)
		{
			m_HealthBar.RefreshInitative();
		}
	}

	public void LateUpdate()
	{
		if (m_CachedTransform && Math.Abs(m_CachedZ - m_CachedTransform.position.y) > 1f && m_HealthBar)
		{
			m_HealthBar.transform.localPosition = Vector3.Scale(m_AssetController.HealthBarPosition, new Vector3(m_AssetController.transform.localScale.x, m_AssetController.transform.localScale.y, 1f * m_HealthBar.transform.localScale.z));
		}
	}

	protected override void FocusInitiaive()
	{
		m_HealthBar.Focus();
	}
}
