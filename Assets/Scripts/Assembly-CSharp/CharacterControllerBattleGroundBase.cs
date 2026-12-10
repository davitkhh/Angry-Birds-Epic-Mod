using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using ABH.GameDatas;
using ABH.GameDatas.Battle;
using ABH.GameDatas.Interfaces;
using ABH.Shared.BalancingData;
using ABH.Shared.Generic;
using ABH.Shared.Models.Generic;
using UnityEngine;

public abstract class CharacterControllerBattleGroundBase : MonoBehaviour
{
	[SerializeField]
	private GameObject m_ReviveMePrefab;

	private GameObject m_InstantiatedReviveMe;

	public BattleMgrBase m_BattleMgr;

	protected ICombatant m_Model;

	protected ICombatant m_CounterModel;

	protected ICombatant m_CounterModelTarget;

	protected bool m_RetargetDeadCounterModel;
	
	public bool m_WasKnockedOut;

	public bool m_AlreadyPlaced;

	// This turn's skill has "no_focus": the combatant acts from its own slot, not the focus point.
	public bool m_SkipFocusThisTurn;

	// Row PlaceCharacter last put this combatant in; higher rows are further from the center (rightmost for pigs).
	[HideInInspector]
	public int m_PlacedRow;

	public bool m_AllowClick = true;

	public bool m_AllowDrag = true;

	public float m_StartPositionY;

	public bool m_reviveClicked;

	public bool m_CommandGiven;

	public bool m_stunnedDuringAttack;

	public float m_maxSpawnDelay;

	public float m_minSpawnDelay;
	
	private bool m_hidden;

	public Dictionary<string, GameObject> LastingVisualEffects = new Dictionary<string, GameObject>();

	public ScrollingCombatText m_ScrollingCombatTextPrefab;

	public ScrollingCombatText m_ScrollingCombatTextWithLabelPrefab;

	public GameObject m_CriticalAdditionalEffect;

	public ScorePopup m_ScorePopup;

	public CharacterSpeechBubble m_CharacterSpeechBubblePrefab;

	public UITapHoldTrigger m_TapHoldTrigger;

	public CHMotionTween m_TweenMovement;

	[HideInInspector]
	public PerkType m_CurrentPerkType;

	// Crit/BLAST-OFF! hit texts spawned on this combatant (PerkHitLabels)
	[System.NonSerialized]
	public PerkHitLabels.State m_PerkHitLabels = new PerkHitLabels.State();

	[HideInInspector]
	public CharacterAssetController m_AssetController;

	public Dictionary<string, CharacterSpeechBubble> m_SpeechBubbles = new Dictionary<string, CharacterSpeechBubble>();

	public BoxCollider m_BoxCollider;

	// The only combatant of its faction this one may target: a taunter, or else the target of its running charge
	// (CheckForTauntTarget). A charge only locks out everything else while the charged skill is the one move left
	// for that side; otherwise the lock is checked per skill (IsChargeLockedOut). Setting null clears both.
	public ICombatant m_tauntedTarget
	{
		get
		{
			if (m_TauntSource != null)
			{
				return m_TauntSource;
			}
			return m_ChargeLockTarget != null && ChargeLockBlocksAll() ? m_ChargeLockTarget : null;
		}
		set
		{
			m_TauntSource = value;
			if (value == null)
			{
				m_ChargeLockTarget = null;
			}
		}
	}

	private ICombatant m_TauntSource;

	private ICombatant m_ChargeLockTarget;

	// Whether a taunt or a charge locks this combatant onto target.
	public bool IsLockedOn(ICombatant target)
	{
		return target != null && (m_TauntSource == target || m_ChargeLockTarget == target);
	}

	[HideInInspector]
	public bool m_IsWaitingForInput;

	[HideInInspector]
	public SkillBattleDataBase m_SkillToDo;

	[HideInInspector]
	public SkillBattleDataBase m_CounterSkillToDo;

	protected float m_CachedZ;

	public Transform m_CachedTransform;

	protected bool m_TooltipTapBegan;

	protected CharacterSpeechBubble m_GoalMarkerBubble;

	protected float m_BeShelteredRetreatValue = -150f;

	protected bool m_ReadyToDestroy;

	protected Vector3 m_StartPosition;

	protected float m_LastHealthUpdate;

	public float OffsetFromEnemyZ = -10f;

	[SerializeField]
	private Vector3 m_BirdFocusPosOffset = new Vector3(300f, 0f, 0f);

	// Where a bird steps to on its turn, relative to its slot.
	public Vector3 BirdFocusPosOffset
	{
		get
		{
			return m_BirdFocusPosOffset;
		}
	}

	[SerializeField]
	private BattleFXController m_RankUpEffect;

	[HideInInspector]
	public Vector3 m_InitialStartPosOffset = default(Vector3);

	private Vector3 m_CachedFocusPos;

	private Vector3 m_CachedUnfocusedPos;

	private Vector3 m_StartSize;

	// Walk-in from the start position: when it ends and how fast it moves (units/sec), so a reposition
	// while still walking in keeps that pace (and the Move_Loop playing) instead of snapping into place.
	private float m_EnterEndTime;

	private float m_EnterUnitsPerSecond;

	private float m_EnterAnimSpeed = 1f;

	private Coroutine m_EnterAnimRoutine;

	public Vector3 Center
	{
		get
		{
			return m_AssetController.ColliderOffset * GetCharacterAssetScale();
		}
	}

	public Vector2 Extents
	{
		get
		{
			return m_AssetController.ColliderSize * GetCharacterAssetScale() / 2f;
		}
	}

	public Vector2 Size
	{
		get
		{
			return m_AssetController.ColliderSize * GetCharacterAssetScale();
		}
	}

	public bool m_CounterAttack { get; set; }

	public ICombatant targetSheltered { get; set; }

	public Vector3 CachedUnfocusedPos
	{
		get
		{
			return m_CachedUnfocusedPos;
		}
		set
		{
			m_CachedFocusPos = value + m_BirdFocusPosOffset;
			m_CachedUnfocusedPos = value;
		}
	}

	[method: MethodImpl(32)]
	public event Action UsedConsumable;

	[method: MethodImpl(32)]
	public event Action<ICombatant> ShowTooltip;

	[method: MethodImpl(32)]
	public event Action<ICombatant> Clicked;

	public virtual CharacterControlHUD GetControlHUD()
	{
		return null;
	}

	public virtual void ActivateControlHUD(bool activate)
	{
	}

	public void SetModel(ICombatant model, BattleMgrBase battleMgr)
	{
		base.gameObject.name = model.CombatantNameId;
		m_Model = model;
		m_BattleMgr = battleMgr;
		m_Model.CombatantView = this;
		m_CachedTransform = base.transform;
		SetCachedUnfocusedPos(base.transform.position);
		RecreateAssetController();
		SetInitialHUD();
		RegisterEventHandler();
		m_StartSize = m_AssetController.gameObject.GetComponent<ScaleController>().m_BaseScale;
		UpdateHurtState();
	}

	protected virtual void SetInitialHUD()
	{
	}

	public void CheckForTauntTarget()
	{
		m_tauntedTarget = null;
		if (!BaconDraft.IsPlayerControlled(m_Model))
		{
			return;
		}
		for (var i = 0; i < m_Model.CurrrentEffects.Count; i++)
		{
			var battleEffectGameData = m_Model.CurrrentEffects.Values.ElementAt(i);
			if (battleEffectGameData.m_Effects == null || battleEffectGameData.m_Effects.Count <= 0)
			{
				continue;
			}
			for (var j = 0; j < battleEffectGameData.m_Effects.Count; j++)
			{
				var battleEffect = battleEffectGameData.m_Effects[j];
				if (battleEffect.EffectType == BattleEffectType.Taunt)
				{
					m_TauntSource = battleEffectGameData.m_Source;
				}
			}
		}
		m_ChargeLockTarget = m_TauntSource == null ? GetChargeLockedTarget() : null;
	}

	// The charge lock covers the whole faction only while the charged skill is the one move this combatant has on that
	// side: a bird's slot, or a player's draft pig whose other attacks it can't afford. A draft pig with another attack
	// may use that one on anybody (a Rogue Leader's Backstab while Over There! charges).
	private bool ChargeLockBlocksAll()
	{
		var charged = m_Model.ChachedSkill;
		var draftPig = m_Model as BaconDraftPigCombatant;
		if (charged == null || draftPig == null || !draftPig.IsPlayerSide || m_ChargeLockTarget.CombatantFaction == m_Model.CombatantFaction)
		{
			return true;
		}
		return !draftPig.Attacks.Any(a => a != charged && Ammo.CanAfford(m_Model, a));
	}

	// True when skill is the running charge and target isn't the one it was started on (but on that one's side).
	public bool IsChargeLockedOut(SkillBattleDataBase skill, ICombatant target)
	{
		return m_ChargeLockTarget != null && skill != null && target != null && skill == m_Model.ChachedSkill && target != m_ChargeLockTarget && target.CombatantFaction == m_ChargeLockTarget.CombatantFaction;
	}

	// A player-controlled bird advances a charge by using the charged skill again (AttackSkillTemplate). A single-target
	// charge only continues on the combatant it was started on, so that one works like a taunter for its faction;
	// the bird's other skill stays free to use.
	private ICombatant GetChargeLockedTarget()
	{
		var charged = m_Model.ChachedSkill;
		if (charged == null || charged.Model.SkillParameters.ContainsKey("all"))
		{
			return null;
		}
		var target = charged.m_InitialTargetSelection;
		return target != null && target.IsParticipating ? target : null;
	}

	// True when the combatant stands on its own slot (a "no_focus" skill that didn't move it).
	public bool IsAtUnfocusedPos()
	{
		var center = m_Model.CombatantFaction == Faction.Birds ? m_BattleMgr.m_BirdCenterPosition : m_BattleMgr.m_PigCenterPosition;
		return center != null && Vector2.Distance(transform.position, center.position + CachedUnfocusedPos) < 1f;
	}

	public void SetCachedUnfocusedPos(Vector3 startPoint)
	{
		if (m_Model.CombatantFaction == Faction.Birds)
		{
			CachedUnfocusedPos = startPoint - m_BattleMgr.m_BirdCenterPosition.position;
		}
		else
		{
			CachedUnfocusedPos = startPoint - m_BattleMgr.m_PigCenterPosition.position;
		}
	}

	public bool CheckAndContainsVisualEffect(string nameId)
	{
		GameObject value = null;
		if (LastingVisualEffects.TryGetValue(nameId, out value))
		{
			if (value)
			{
				return true;
			}
			DebugLog.Warn("Effect gameobject isn't present anymore, removed it!");
			LastingVisualEffects.Remove(nameId);
			return false;
		}
		return false;
	}

	public ICombatant GetModel()
	{
		return m_Model;
	}

	public void RegisterShowToolTip()
	{
		if (this.ShowTooltip != null)
		{
			this.ShowTooltip(m_Model);
		}
	}

	public void RegisterClicked()
	{
		if (this.Clicked != null)
		{
			this.Clicked(m_Model);
		}
	}

	protected virtual void LevelChanged(int oldLevel, int newLevel)
	{
		m_BattleMgr.m_blocked = true;
	}

	public virtual void RecreateAssetController()
	{
		if (m_Model != null && m_AssetController == null)
		{
			m_AssetController = DIContainerInfrastructure.GetCharacterAssetProvider(false).InstantiateObject(m_Model.CombatantAssetId, base.transform, Vector3.zero, Quaternion.identity, !m_Model.IsBanner).GetComponent<CharacterAssetController>();
			m_AssetController.SetModel(m_Model.CharacterModel, false);
			ReSizeCollider();
			base.transform.localScale = Vector3.one * m_Model.CharacterModel.Scale;
		}
	}

	// Swap crystal (SwapCrystalDirector): makes newAsset, built for the model's new form, this view's rig. Returns
	// the old rig, still alive, for the caller to fade out and destroy.
	public virtual CharacterAssetController SwapAssetController(CharacterAssetController newAsset)
	{
		var oldAsset = m_AssetController;
		m_AssetController = newAsset;
		base.gameObject.name = m_Model.CombatantNameId;
		RegisterEventHandler();
		var scaleController = newAsset.GetComponent<ScaleController>();
		if (scaleController != null)
		{
			m_StartSize = scaleController.m_BaseScale;
		}
		ReSizeCollider();
		UpdateHurtState();
		return oldAsset;
	}

	public float GetCharacterAssetScale()
	{
		return m_Model.CharacterModel.Scale;
	}

	public void ReSizeCollider()
	{
		if (!m_AssetController)
		{
			return;
		}
		if (m_BoxCollider == null && GetComponent<Collider>())
		{
			m_BoxCollider = GetComponent<Collider>().GetComponent<BoxCollider>();
		}
		var num = 1f;
		var t = 1f;
		if (m_BattleMgr != null && m_BattleMgr.m_ScaleMgr != null)
		{
			t = (base.transform.localPosition.z - m_BattleMgr.m_ScaleMgr.m_Near_z_Border) / (m_BattleMgr.m_ScaleMgr.m_Far_z_Border - m_BattleMgr.m_ScaleMgr.m_Near_z_Border);
		}
		var num2 = Mathf.Lerp(0.85f, 1.33f, t);
		if (m_Model != null && m_Model.CharacterModel != null)
		{
			switch (m_Model.CharacterModel.CharacterSize)
			{
			case CharacterSizeType.Boss:
				num = 0.85f;
				break;
			case CharacterSizeType.Large:
				num = 0.85f;
				break;
			case CharacterSizeType.Medium:
				num = 1f;
				break;
			case CharacterSizeType.Small:
				num = 1.33f;
				break;
			}
		}

		if (m_BoxCollider == null) 
			return;
		
		m_BoxCollider.size = num2 * num * Vector3.Scale(m_AssetController.ColliderSize, m_AssetController.transform.localScale);
		m_BoxCollider.center = Vector3.Scale(m_AssetController.ColliderOffset, m_AssetController.transform.localScale) + new Vector3(0f, 0f, -30f);
	}

	public virtual void SpawnHealthBar()
	{
	}

	// Hurt animations: below 30 HP (+5 per level above 1) plus 10% of max HP, rigs with X_Hurt clips play those, and
	// the hit that crosses the line plays Hit_to_Hurt.
	public const float HurtThresholdFlat = 20f;

	public const float HurtThresholdFlatPerLevel = 3f;

	public const float HurtThresholdMaxHealthShare = 0.1f;

	public static float GetHurtThreshold(ICombatant combatant)
	{
		var level = combatant.CharacterModel != null ? combatant.CharacterModel.Level : 1;
		return HurtThresholdFlat + HurtThresholdFlatPerLevel * Mathf.Max(0, level - 1) + HurtThresholdMaxHealthShare * combatant.ModifiedHealth;
	}

	public void UpdateHurtState()
	{
		if (m_Model != null)
		{
			UpdateHurtState(m_Model.CurrentHealth, false);
		}
	}

	// fromDamage / fromHeal: the HP change came from this moment's clip, so the state flip plays X_to_Hurt / X_Restored.
	protected void UpdateHurtState(float health, bool fromDamage, bool fromHeal = false)
	{
		if (m_AssetController == null || m_Model == null)
		{
			return;
		}
		var hurt = m_Model.BaseHealth >= 0f && health < GetHurtThreshold(m_Model);
		if (hurt && fromDamage && health > 0f && !m_AssetController.IsHurt)
		{
			m_AssetController.MarkHurtTransition();
		}
		else if (!hurt && fromHeal && m_AssetController.IsHurt)
		{
			m_AssetController.MarkRestoredTransition();
		}
		m_AssetController.SetHurt(hurt);
	}

	protected virtual void OnHealthChanged(float oldHealth, float newHealth)
	{
		var zero = Vector3.zero;
		if (m_AssetController == null)
		{
			return;
		}
		UpdateHurtState(newHealth, newHealth < oldHealth, newHealth > oldHealth);
		if (Time.time - m_LastHealthUpdate <= DIContainerLogic.GetPacingBalancing().TimeForFillHealthBarChangedInSec)
		{
			zero.x = UnityEngine.Random.Range((0f - m_AssetController.ColliderSize.x) * 0.5f, m_AssetController.ColliderSize.x * 0.5f);
		}
		if (oldHealth > newHealth)
		{
			var scrollingCombatText = InstantiateScrollingCombatText(m_ScrollingCombatTextPrefab);
			SetLayerRecusively(scrollingCombatText.gameObject, base.gameObject.layer);
			scrollingCombatText.ShowHealthChange((int)(newHealth - oldHealth));
			scrollingCombatText.transform.parent = base.transform;
			scrollingCombatText.transform.Translate(zero);
			HandleAfterDamageAnim();
		}
		else if (oldHealth < newHealth)
		{
			var scrollingCombatText2 = InstantiateScrollingCombatText(m_ScrollingCombatTextPrefab);
			SetLayerRecusively(scrollingCombatText2.gameObject, base.gameObject.layer);
			scrollingCombatText2.transform.parent = base.transform;
			scrollingCombatText2.transform.Translate(zero);
			scrollingCombatText2.ShowHealthChange((int)(newHealth - oldHealth));
			if (m_Model.CombatantFaction == Faction.Pigs && !m_Model.IsPvPBird)
			{
				PlayAffectedAnim();
			}
		}
		else
		{
			var scrollingCombatText3 = InstantiateScrollingCombatText(m_ScrollingCombatTextPrefab);
			scrollingCombatText3.ShowHealthChange((int)(newHealth - oldHealth));
			scrollingCombatText3.transform.parent = base.transform;
			scrollingCombatText3.transform.Translate(zero);
		}
		m_CurrentPerkType = PerkType.None;
		m_LastHealthUpdate = Time.time;
	}

	private ScrollingCombatText InstantiateScrollingCombatText(ScrollingCombatText prefab)
	{
		return Instantiate(prefab, m_CachedTransform.position + Vector3.Scale(m_AssetController.CombatTextPosition, new Vector3(RigFacing.UnturnedScale(m_AssetController.transform).x, m_AssetController.transform.localScale.y, 1f * prefab.transform.localScale.z)), Quaternion.identity);
	}

	public void PlayIdle()
	{
		if (m_AssetController)
		{
			m_AssetController.PlayIdleAnimation();
		}
	}

	internal void PlayStunnedAnimation()
	{
		if (m_AssetController && !IsImmune())
		{
			m_AssetController.PlayStunnedAnimation();
		}
	}

	private bool IsImmune()
	{
		for (var i = 0; i < m_Model.CurrrentEffects.Count; i++)
		{
			var battleEffectGameData = m_Model.CurrrentEffects.Values.ElementAt(i);
			for (var j = 0; j < battleEffectGameData.m_Effects.Count; j++)
			{
				var battleEffect = battleEffectGameData.m_Effects[j];
				if (battleEffect.EffectType == BattleEffectType.ImmunityToCurses)
				{
					return true;
				}
			}
		}
		return false;
	}

	public void PlayMissed()
	{
		var scrollingCombatText = InstantiateScrollingCombatText(m_ScrollingCombatTextWithLabelPrefab);
		var gameObject = UnityEngine.Object.Instantiate(m_CriticalAdditionalEffect);
		gameObject.transform.parent = m_AssetController.BodyRoot;
		gameObject.transform.localPosition = Vector3.zero;
		scrollingCombatText.ShowHealthChangedWithText(0, DIContainerInfrastructure.GetLocaService().Tr("btl_miss", "MISS"), "CombatText_Damage_Critical");
		scrollingCombatText.transform.parent = base.transform;
	}

	// A label-only combat text over the combatant (like MISS), e.g. "Combo!" or a combo's name.
	public void ShowCombatLabel(string text, Color color)
	{
		if (m_ScrollingCombatTextWithLabelPrefab == null || m_AssetController == null)
		{
			return;
		}
		var scrollingCombatText = InstantiateScrollingCombatText(m_ScrollingCombatTextWithLabelPrefab);
		SetLayerRecusively(scrollingCombatText.gameObject, base.gameObject.layer);
		scrollingCombatText.ShowHealthChangedWithText(0, text, "CombatText_Damage_Critical");
		if (scrollingCombatText.m_LabelHealthChange != null)
		{
			scrollingCombatText.m_LabelHealthChange.text = string.Empty;
		}
		if (scrollingCombatText.m_LabelText != null)
		{
			scrollingCombatText.m_LabelText.color = color;
		}
		scrollingCombatText.transform.parent = base.transform;
	}

	// A stunned combatant doesn't cheer (Affected/Cheer) at blessings, heals, charges etc.: it stays in its Stunned
	// loop. Returns true (after making sure Stunned is playing) when the cheer should be skipped.
	private bool SkipCheerWhileStunned()
	{
		if (m_Model == null || !m_Model.IsStunned)
		{
			return false;
		}
		if (m_AssetController && !m_AssetController.IsPlayingAnimation("Stunned"))
		{
			PlayStunnedAnimation();
		}
		return true;
	}

	private float PlayAffectedAnim()
	{
		if (m_AssetController)
		{
			if (SkipCheerWhileStunned())
			{
				return 0f;
			}
			m_AssetController.PlayAffectedAnim();
			return m_AssetController.GetAffectedAnimationLength();
		}
		return 0f;
	}

	internal float PlayAttentionAnimation()
	{
		if (m_AssetController)
		{
			m_AssetController.PlayAttentionAnimation();
			if (m_Model.IsStunned)
			{
				m_AssetController.PlayStunnedAnimation();
			}
			return m_AssetController.GetAttentionAnimationLength();
		}
		return 0f;
	}

	public float PlayReviveAnimation()
	{
		if (m_AssetController)
		{
			m_AssetController.PlayReviveAnim();
			return m_AssetController.GetReviveAnimationLength();
		}
		return 0f;
	}

	protected void HandleAfterDamageAnim()
	{
		if (m_Model.IsParticipating)
		{
			if (!m_Model.OverrideHitAnimation)
			{
				PlayHitAnim();
			}
		}
		else
		{
			DIContainerLogic.GetBattleService().RemoveCombatantFromBattle(m_BattleMgr.Model, m_Model);
		}
	}

	protected float PlayHitAnim()
	{
		if (m_AssetController)
		{
			m_AssetController.PlayHitAnim();
			if (m_Model.IsStunned)
			{
				m_AssetController.PlayStunnedAnimation();
			}
			TentacleBossReaction();
			return m_AssetController.GetHitAnimationLength();
		}
		return 0f;
	}

	private void TentacleBossReaction()
	{
		if (m_AssetController is TentacleAssetController)
		{
			var componentInChildren = m_BattleMgr.GetComponentInChildren<BossAssetController>();
			if (componentInChildren != null)
			{
				componentInChildren.PlayCustomReactionAnimation();
			}
		}
	}

	protected virtual void RegisterEventHandler()
	{
		DeregisterEventHandler();
		m_Model.CharacterModel.LevelChanged += LevelChanged;
		m_Model.Defeated += m_Model_Defeated;
		m_Model.KnockedOut += m_Model_KnockedOut;
		if (m_Model is BirdCombatant)
		{
			m_Model.CombatantClass.RankUpFromLevel += RankUpFromLevel;
		}
		if (m_Model != null)
		{
			m_Model.HealthChanged += OnHealthChanged;
			m_Model.Runaway += m_Model_Runaway;
			m_Model.PerkUsed += m_Model_PerkUsed;
			m_Model.DropItems += m_Model_DropItems;
		}
	}

	private void RankUpFromLevel(IInventoryItemGameData item, int fromLevel)
	{
		if (m_RankUpEffect)
		{
			m_RankUpEffect.m_Text.text = item.ItemData.Level.ToString("0");
			return;
		}
		m_RankUpEffect = DIContainerInfrastructure.GetBattleEffectAssetProvider().InstantiateObject("CharacterFX_MasteryUp", m_AssetController.BodyRoot, m_AssetController.BodyRoot.position, Quaternion.identity).GetComponent<BattleFXController>();
		m_RankUpEffect.m_Text.text = item.ItemData.Level.ToString("0");
		StartCoroutine(DelayRankUpEffectTillOnBasePos());
	}

	private IEnumerator DelayRankUpEffectTillOnBasePos()
	{
		yield return new WaitForSeconds(DIContainerLogic.GetPacingBalancing().LevelUpDelayOnCharacters);
		m_RankUpEffect.gameObject.SetActive(true);
		m_RankUpEffect.transform.localScale = Vector3.one;
		UnityEngine.Object.Destroy(m_RankUpEffect.gameObject, m_RankUpEffect.gameObject.PlayAnimationOrAnimatorState("CharacterFX_RankUp"));
	}

	private void m_Model_DropItems(List<IInventoryItemGameData> obj)
	{
		var transform = !m_AssetController.OffHandBone ? m_AssetController.BodyCenter : m_AssetController.OffHandBone;
		m_BattleMgr.SpawnLootEffects(obj, transform.position + new Vector3(0f, 0f, -5f), base.transform.localScale, false);
	}

	private void m_Model_PerkUsed(PerkType type, ICombatant target)
	{
		VisualEffectSetting setting = null;
		if (DIContainerLogic.GetVisualEffectsBalancing().TryGetVisualEffectSetting(GetPerkVisualEffectIdent(type), out setting))
		{
			var perkVisualEffectTarget = GetPerkVisualEffectTarget(type, m_Model, target);
			if (type == PerkType.GroundZero && perkVisualEffectTarget != null)
			{
				PerkHitLabels.RequestBlastOff(perkVisualEffectTarget.CombatantView);
			}
			for (var i = 0; i < setting.VisualEffects.Count; i++)
			{
				var effect = setting.VisualEffects[i];
				m_BattleMgr.InstantiateEffect(m_Model, effect, setting, new List<ICombatant> { perkVisualEffectTarget }, false);
			}
		}
	}

	private ICombatant GetPerkVisualEffectTarget(PerkType type, ICombatant source, ICombatant target)
	{
		if (type == PerkType.HocusPokus || type == PerkType.HocusPokusChiliDrain)
		{
			return source;
		}
		return target;
	}

	private string GetPerkVisualEffectIdent(PerkType type)
	{
		switch (type)
		{
		case PerkType.ChainAttack:
			return "Chain";
		case PerkType.CriticalStrike:
		case PerkType.GroundZero:
			return "Crit";
		case PerkType.Dispel:
			return "Purge";
		case PerkType.HocusPokus:
		case PerkType.HocusPokusChiliDrain:
			return "Heal_Weak";
		default:
			return string.Empty;
		}
	}

	protected virtual void m_Model_KnockedOut()
	{
		DIContainerLogic.GetBattleService().RemoveCombatantFromBattle(m_BattleMgr.Model, m_Model);
		RemoveCharacterFromChargeBubbles();
		RemoveTauntsFromOpponents();
		var score = 0;
		if (m_BattleMgr.Model.IsPvP)
		{
			if (m_Model.CombatantFaction == Faction.Pigs && !m_Model.IsBanner)
			{
				score = DIContainerLogic.GetBattleService().GetScoreForPig(m_Model, m_BattleMgr.Model, true);
				DIContainerLogic.GetBattleService().AddScore(score, m_BattleMgr.Model);
			}
			CheckKillAchievement();
		}
		m_CounterAttack = false;
		if (m_Model.CombatantFaction == Faction.Birds && !m_BattleMgr.Model.IsPvP && DIContainerConfig.GetClientConfig().EnableSingleBirdRevive)
		{
			StartCoroutine(KnockOutBird());
		}
		else
		{
			StartCoroutine(KnockOutCharacter(score));
		}
	}

	private void CheckKillAchievement()
	{
		var achievementTracking = DIContainerInfrastructure.GetCurrentPlayer().Data.AchievementTracking;
		if (achievementTracking.DefeatedClasses == null)
		{
			achievementTracking.DefeatedClasses = new List<string>();
		}
		// Bacon Draft pigs (an undead knocked out) have no class to count.
		if (achievementTracking.DefeatedClasses.Contains("$AchievementTracked$") || GetModel().IsBanner || GetModel().CombatantClass == null)
		{
			return;
		}
		if (!achievementTracking.DefeatedClasses.Contains(GetModel().CombatantClass.BalancingData.NameId))
		{
			achievementTracking.DefeatedClasses.Add(GetModel().CombatantClass.BalancingData.NameId);
		}
		var num = 0;
		var list = DIContainerBalancing.Service.GetBalancingDataList<ClassItemBalancingData>() as List<ClassItemBalancingData>;
		for (var i = 0; i < list.Count; i++)
		{
			var classItemBalancingData = list[i];
			if (!string.IsNullOrEmpty(classItemBalancingData.RestrictedBirdId) && !classItemBalancingData.Inactive)
			{
				num++;
			}
		}
		if (achievementTracking.DefeatedClasses.Count == num)
		{
			var achievementIdForStoryItemIfExists = DIContainerInfrastructure.GetAchievementService().GetAchievementIdForStoryItemIfExists("defeatAllClasses");
			if (!string.IsNullOrEmpty(achievementIdForStoryItemIfExists))
			{
				DIContainerInfrastructure.GetAchievementService().ReportUnlocked(achievementIdForStoryItemIfExists);
				achievementTracking.DefeatedClasses.Add("$AchievementTracked$");
			}
		}
	}

	private void RemoveCharacterFromChargeBubbles()
	{
		var source = m_BattleMgr.Model.m_CombatantsByInitiative.Where(c => c.CombatantFaction != m_Model.CombatantFaction && c.AttackTarget == m_Model && c.IsCharging);
		for (var i = 0; i < source.Count(); i++)
		{
			var combatant = source.ElementAt(i);
			var model = GetModel();
			if (combatant.ChachedSkill != null && !DIContainerLogic.GetBattleService().GetNextTarget(m_BattleMgr.Model, combatant, combatant.ChachedSkill.Model, combatant.CombatantFaction))
			{
				combatant.AttackTarget = model;
			}
			var characterSpeechBubble = combatant.CombatantView.m_SpeechBubbles.Values.FirstOrDefault();
			if (characterSpeechBubble != null && characterSpeechBubble.m_IsTargetedBubble)
			{
				if (combatant.AttackTarget != null)
				{
					characterSpeechBubble.SetTargetIcon("Target_" + combatant.AttackTarget.CombatantAssetId);
				}
				characterSpeechBubble.UpdateSkill();
			}
		}
	}

	private void RemoveTauntsFromOpponents()
	{
		var source = m_BattleMgr.Model.m_CombatantsByInitiative.Where(c => c.CombatantFaction != m_Model.CombatantFaction);
		for (var i = 0; i < source.Count(); i++)
		{
			var combatant = source.ElementAt(i);
			var characterControllerBattleGround = combatant.CombatantView as CharacterControllerBattleGround;
			if (characterControllerBattleGround && characterControllerBattleGround.IsLockedOn(m_Model))
			{
				characterControllerBattleGround.m_tauntedTarget = null;
			}
		}
	}

	protected virtual void m_Model_Defeated()
	{
		DIContainerLogic.GetBattleService().RemoveCombatantFromBattle(m_BattleMgr.Model, m_Model);
		RemoveCharacterFromChargeBubbles();
		RemoveTauntsFromOpponents();
		m_CounterAttack = false;
		var score = 0;
		if (m_Model.CombatantFaction == Faction.Pigs && (!m_Model.IsPvPBird || m_Model.IsBanner))
		{
			score = DIContainerLogic.GetBattleService().GetScoreForPig(m_Model, m_BattleMgr.Model, true);
			DIContainerLogic.GetBattleService().AddScore(score, m_BattleMgr.Model);
		}
		// Bacon Draft pigs on the player's side fall like pigs (their deck replaces them).
		if (m_Model.CombatantFaction == Faction.Birds && !m_Model.IsPvPBird && !BaconDraft.IsDraftPig(m_Model) && DIContainerConfig.GetClientConfig().EnableSingleBirdRevive)
		{
			StartCoroutine(KnockOutBird());
		}
		else
		{
			StartCoroutine(DefeatCharacter(score));
		}
	}

	private void m_Model_Runaway()
	{
		StartCoroutine(RunawayCoroutine());
	}

	private IEnumerator RunawayCoroutine()
	{
		yield return new WaitForSeconds(PlayGoToStartPositionFromBasePosition(true));
		DestroyCharacter();
	}

	public virtual void DeregisterEventHandler()
	{
		if (m_Model != null)
		{
			if (m_Model is BirdCombatant)
			{
				m_Model.CombatantClass.RankUpFromLevel -= RankUpFromLevel;
			}
			m_Model.CharacterModel.LevelChanged -= LevelChanged;
			m_Model.Defeated -= m_Model_Defeated;
			m_Model.KnockedOut -= m_Model_KnockedOut;
			m_Model.HealthChanged -= OnHealthChanged;
			m_Model.Runaway -= m_Model_Runaway;
			m_Model.PerkUsed -= m_Model_PerkUsed;
			m_Model.DropItems -= m_Model_DropItems;
		}
	}

	public abstract IEnumerator DoTurn(int turn);

	public void ActivateRageSkill()
	{
		DebugLog.Log("User activated rage skill: " + m_Model.CombatantNameId);
		if (m_Model.GetSkill(2) == null)
		{
			DebugLog.Error("No Rage Skill!");
			return;
		}
		m_SkillToDo = m_Model.GetSkill(2);
		m_SkillToDo.m_IsRageSkill = true;
		DebugLog.Log("Character triggered rage skill");
		if (m_SkillToDo.Model.Balancing.TargetType == SkillTargetTypes.Attack)
		{
			m_Model.AttackTarget = m_BattleMgr.Model.m_CombatantsByInitiative.FirstOrDefault(c => c.CombatantFaction == DIContainerLogic.GetBattleService().GetOppositeFaction(m_Model.CombatantFaction));
		}
		else
		{
			m_Model.AttackTarget = m_BattleMgr.Model.m_CombatantsByInitiative.FirstOrDefault(c => c.CombatantFaction == m_Model.CombatantFaction);
		}
		m_BattleMgr.Model.SetFactionRage(m_Model.CombatantFaction, 0f);
		m_BattleMgr.Model.RegisterRageUsed(100f, m_Model);
		m_BattleMgr.Model.m_BattleEndData.m_RageUsedByBird.Add(GetModel().CombatantNameId);
		m_IsWaitingForInput = false;
	}

	public void ActivateConsumableSkill(ConsumableItemGameData consumable)
	{
		StartCoroutine(DoConsumableSkill(consumable));
	}

	public IEnumerator DoConsumableSkill(ConsumableItemGameData consumable)
	{
		DeregisterFromInput();
		if (!DIContainerLogic.GetBattleService().UseConsumable(m_BattleMgr.Model.m_ControllerInventory, consumable, m_Model, m_BattleMgr.Model))
		{
			yield break;
		}
		if (!m_BattleMgr.Model.m_PotionsUsed.ContainsKey(consumable.Name))
		{
			m_BattleMgr.Model.m_PotionsUsed.Add(consumable.Name, 0);
		}
		Dictionary<string, int> potionsUsed;
		var dictionary = potionsUsed = m_BattleMgr.Model.m_PotionsUsed;
		string key;
		var key2 = key = consumable.Name;
		var num = potionsUsed[key];
		dictionary[key2] = num + 1;
		var values = new Dictionary<string, string> { { "ConsumableName", consumable.Name } };
		ABHAnalyticsHelper.AddPlayerStatusToTracking(values);
		DIContainerInfrastructure.GetAnalyticsSystem(true).LogEventWithParameters(ABHAnalyticsEvents.ConsumableUsed, values);
		m_BattleMgr.Model.m_LastUsedConsumable = consumable.BalancingData.NameId;
		DIContainerLogic.GetBattleService().ApplyEffectsOnTriggerType(0f, EffectTriggerType.OnConsumableUsed, m_Model, m_Model);
		DIContainerInfrastructure.GetCurrentPlayer().SavePlayerData();
		if (m_AssetController)
		{
			m_AssetController.m_BoneAnimation.UnregisterUserTriggerDelegate(consumable.CombatSkill.BoneAnimationUserTrigger);
			m_AssetController.m_BoneAnimation.RegisterUserTriggerDelegate(consumable.CombatSkill.BoneAnimationUserTrigger);
		}
		if (consumable.ConsumableSkill.Balancing.TargetType == SkillTargetTypes.Attack)
		{
			m_BattleMgr.IsConsumableUsePossible = false;
			yield return StartCoroutine(consumable.CombatSkill.DoAction(m_BattleMgr.Model, m_Model, m_BattleMgr.Model.m_CombatantsByInitiative.FirstOrDefault(c => c.CombatantFaction != m_Model.CombatantFaction)));
		}
		else
		{
			yield return StartCoroutine(consumable.CombatSkill.DoAction(m_BattleMgr.Model, m_Model, m_Model));
		}
		if (m_AssetController)
		{
			m_AssetController.m_BoneAnimation.UnregisterUserTriggerDelegate(consumable.CombatSkill.BoneAnimationUserTrigger);
		}
		m_BattleMgr.m_BattleUI.m_ConsumableBar.RefreshCoins();
		if (this.UsedConsumable != null)
		{
			this.UsedConsumable();
		}
	}

	protected abstract void FocusInitiaive();

	public float PlayGoToBasePositionFromStartPosition(float speedMultiplier = 1f)
	{
		if (m_Model.IsBanner)
		{
			return 0f;
		}
		if (m_Model.CombatantFaction == Faction.Birds)
		{
			m_StartPosition = m_InitialStartPosOffset;
			SetupTweenMovementPositions(null, Vector3.zero, m_BattleMgr.m_BirdCenterPosition, CachedUnfocusedPos);
		}
		else
		{
			m_StartPosition = m_InitialStartPosOffset;
			if (m_Model is BossCombatant)
			{
				SetupTweenMovementPositions(null, Vector3.zero, base.transform.parent, CachedUnfocusedPos);
			}
			else
			{
				if (m_hidden)
				{
					StartCoroutine(PlaySpawnWithDelay());
					return 0f;
				}
				SetupTweenMovementPositions(null, Vector3.zero, m_BattleMgr.m_PigCenterPosition, CachedUnfocusedPos);
			}
		}
		var num = DIContainerLogic.GetPacingBalancing().BaseBattleEnterDelay;
		if (m_Model.CombatantNameId.Contains("boss_tinker"))
		{
			m_BattleMgr.m_CameraAnimationRoot.GetComponent<Animation>().Play("Camera_Shake_BossMovement");
			m_BattleMgr.m_CameraAnimationRoot.GetComponent<Animation>().wrapMode = WrapMode.Loop;
			Invoke("StopCameraShake", 3.5f);
			num *= 3.5f;
		}
		else if (m_Model.CombatantNameId.Contains("boss_kraken"))
		{
			m_BattleMgr.m_CameraAnimationRoot.GetComponent<Animation>().Play("Camera_Reset");
			m_BattleMgr.m_CameraAnimationRoot.GetComponent<Animation>().Play("Camera_Shake_KrakenBossMovement");
			num *= 2.5f;
		}
		if (speedMultiplier > 0f && speedMultiplier != 1f)
		{
			num /= speedMultiplier;
		}
		m_TweenMovement.m_DurationInSeconds = num;
		m_TweenMovement.Play();
		num = TweenTime(num);
		m_EnterEndTime = Time.time + num;
		m_EnterUnitsPerSecond = num > 0f ? m_TweenMovement.GetMoveDistance() / num : 0f;
		m_EnterAnimSpeed = speedMultiplier > 0f ? speedMultiplier : 1f;
		PlayEnterWalkAnim();
		ReSizeCollider();
		return num;
	}

	private bool IsWalkingIn
	{
		get
		{
			return m_EnterAnimRoutine != null && Time.time < m_EnterEndTime && m_EnterUnitsPerSecond > 0f;
		}
	}

	// Move_Loop for the walk-in, played at the walk-in's speed multiplier so the steps match the movement;
	// switches to Idle once the (possibly extended) walk-in ends.
	private void PlayEnterWalkAnim()
	{
		if (m_EnterAnimRoutine != null)
		{
			StopCoroutine(m_EnterAnimRoutine);
		}
		m_AssetController.PlayAnimation("Move_Loop");
		SetMoveLoopSpeed(m_EnterAnimSpeed);
		m_EnterAnimRoutine = StartCoroutine(StopEnterWalkAnimWhenDone());
	}

	private IEnumerator StopEnterWalkAnimWhenDone()
	{
		while (Time.time < m_EnterEndTime)
		{
			yield return null;
		}
		m_EnterAnimRoutine = null;
		SetMoveLoopSpeed(1f);
		if (m_AssetController.HasNoBoneAnimation)
		{
			m_AssetController.gameObject.PlayAnimationOrAnimatorState("Idle");
			yield break;
		}
		m_AssetController.m_BoneAnimation.Stop("Move_Loop");
		m_AssetController.PlayAnimation("Idle");
	}

	private void SetMoveLoopSpeed(float speed)
	{
		if (!m_AssetController.HasNoBoneAnimation && m_AssetController.m_BoneAnimation != null && m_AssetController.m_BoneAnimation["Move_Loop"] != null)
		{
			m_AssetController.m_BoneAnimation["Move_Loop"].speed = speed;
		}
	}

	private IEnumerator PlaySpawnWithDelay()
	{
		yield return new WaitForSeconds(UnityEngine.Random.Range(m_minSpawnDelay, m_maxSpawnDelay));
		
		m_Model.CombatantView.transform.localScale = Vector3.one;
		m_Model.CombatantView.m_AssetController.PlayAnimationsQueued(new List<string>{ "Spawn", "Idle" });
		m_hidden = false;
		
		ReSizeCollider();
		
		yield return new WaitForEndOfFrame();
		
		if (GetComponentInChildren<CharacterHealthBar>())
		{
			GetComponentInChildren<CharacterHealthBar>().transform.localScale = Vector3.one;
		}
	}

	private void StopCameraShake()
	{
		m_BattleMgr.m_CameraAnimationRoot.GetComponent<Animation>().Play("Camera_Reset");
		m_BattleMgr.m_CameraAnimationRoot.GetComponent<Animation>().wrapMode = WrapMode.Once;
	}

	// For combatants that join mid-battle without entering from offscreen (PlaceCharacter never gives them an
	// offset): where they walk off to and back in from when the battle switches scenery (e.g. climbing a floor).
	public void SetStartPosOffset(Vector3 offset)
	{
		m_InitialStartPosOffset = offset;
		m_StartPosition = offset;
	}

	// For combatants removed from the battle by a script (not defeated): tears the view down after a delay.
	public void DestroyCharacterAfter(float delay)
	{
		Invoke("DestroyCharacter", delay);
	}

	public float PlayGoToStartPositionFromBasePosition(bool destroy)
	{
		if (m_Model.IsBanner)
		{
			return 0f;
		}
		SetupTweenMovementPositions(null, Vector3.zero, null, m_StartPosition);
		var baseBattleEnterDelay = DIContainerLogic.GetPacingBalancing().BaseBattleEnterDelay;
		if (m_TweenMovement)
		{
			m_TweenMovement.m_DurationInSeconds = baseBattleEnterDelay;
			m_TweenMovement.Play();
			baseBattleEnterDelay = TweenTime(baseBattleEnterDelay);
		}
		if (m_AssetController)
		{
			m_AssetController.PlayAnimationForTime("Move_Loop", "Idle", baseBattleEnterDelay);
		}
		if (base.gameObject != null && destroy)
		{
			Invoke("DestroyCharacter", baseBattleEnterDelay);
			UnityEngine.Object.Destroy(base.gameObject, baseBattleEnterDelay + 0.1f);
		}
		return baseBattleEnterDelay;
	}

	public float PlayGoToStartPositionFromFocusPosition(bool destroy)
	{
		if (m_Model.IsBanner)
		{
			return 0f;
		}
		SetupTweenMovementPositions(null, Vector3.zero, null, m_StartPosition - m_BirdFocusPosOffset);
		var baseBattleEnterDelay = DIContainerLogic.GetPacingBalancing().BaseBattleEnterDelay;
		m_TweenMovement.m_DurationInSeconds = baseBattleEnterDelay;
		m_TweenMovement.Play();
		baseBattleEnterDelay = TweenTime(baseBattleEnterDelay);
		m_AssetController.PlayAnimationForTime("Move_Loop", "Idle", baseBattleEnterDelay);
		if (destroy)
		{
			Invoke("DestroyCharacter", baseBattleEnterDelay);
			UnityEngine.Object.Destroy(base.gameObject, baseBattleEnterDelay);
		}
		return baseBattleEnterDelay;
	}

	public float PlayGoToFocusPositionFromStartPosition()
	{
		if (m_Model.IsBanner)
		{
			return 0f;
		}
		if (m_Model.CombatantFaction == Faction.Birds)
		{
			m_StartPosition = m_InitialStartPosOffset;
			SetupTweenMovementPositions(null, Vector3.zero, m_BattleMgr.m_BirdCenterPosition, m_CachedFocusPos);
		}
		else
		{
			m_StartPosition = m_InitialStartPosOffset;
			SetupTweenMovementPositions(null, Vector3.zero, m_BattleMgr.m_PigCenterPosition, m_CachedFocusPos);
		}
		var baseBattleEnterDelay = DIContainerLogic.GetPacingBalancing().BaseBattleEnterDelay;
		m_TweenMovement.m_DurationInSeconds = baseBattleEnterDelay;
		m_TweenMovement.Play();
		baseBattleEnterDelay = TweenTime(baseBattleEnterDelay);
		m_AssetController.PlayAnimationForTime("Move_Loop", !m_Model.IsStunned ? "Idle" : "Stunned", baseBattleEnterDelay);
		return baseBattleEnterDelay;
	}

	public float PlayGoToBasePosition()
	{
		// never walk home with a clenched glove (BaseballGlove; no-op unless one is shut)
		BaseballGlove.Release(m_AssetController);
		if (m_TweenMovement == null || m_BattleMgr == null || m_AssetController == null || m_Model == null ||
		    m_Model.IsBanner ||
		    (!m_AssetController.HasNoBoneAnimation && m_AssetController.m_BoneAnimation != null && m_AssetController.m_BoneAnimation.IsPlaying("Defeated")))
		{
			return 0f;
		}

		var isBoss = false;
		if (m_Model is BossCombatant && m_AssetController as BossAssetController != null)
		{
			if ((m_AssetController as BossAssetController).m_Stationary)
				return 0f;
			
			isBoss = true;
		}
		
		if (m_Model.CombatantFaction == Faction.Birds)
		{
			SetupTweenMovementPositions(base.transform, Vector3.zero, m_BattleMgr.m_BirdCenterPosition, CachedUnfocusedPos);
		}
		else
		{
			SetupTweenMovementPositions(base.transform, Vector3.zero, isBoss ? transform.parent : m_BattleMgr.m_PigCenterPosition, CachedUnfocusedPos);
		}
		
		var repositionTime = DIContainerLogic.GetPacingBalancing().TimeFromFocusPosToBasePosInSec;
		if (IsWalkingIn)
		{
			// Still walking in (e.g. a later summon re-laid the formation): keep the walk-in pace and
			// Move_Loop rather than covering the rest of the way in the short reposition time.
			var remaining = m_TweenMovement.GetMoveDistance() / m_EnterUnitsPerSecond;
			if (remaining > 0f)
			{
				m_TweenMovement.m_DurationInSeconds = remaining;
				m_TweenMovement.Play();
				m_EnterEndTime = Time.time + remaining;
				return Mathf.Min(remaining, repositionTime);
			}
		}
		m_TweenMovement.m_DurationInSeconds = repositionTime;
		m_TweenMovement.Play();
		PlayMoveAnim();
		return m_TweenMovement.MovementDuration;
	}

	private void PlayMoveAnim()
	{
		if (!m_Model.IsKnockedOut && !m_AssetController.IsPlayingAnimation("Defeated"))
		{
			m_AssetController.PlayAnimation("Move_Once");
			if (m_Model.IsStunned)
			{
				m_AssetController.PlayStunnedAnimation();
			}
			else
			{
				m_AssetController.PlayIdleAnimationQueued();
			}
		}
	}

	public float PlayGoToPosition(Vector3 offset, float timeToMove, bool run, Transform targetTransform = null)
	{
		if (m_Model.IsBanner)
		{
			return 0f;
		}
		SetupTweenMovementPositions(base.transform, Vector3.zero, targetTransform, offset);
		m_TweenMovement.m_DurationInSeconds = timeToMove;
		m_TweenMovement.Play();
		if (run)
		{
			m_AssetController.PlayAnimationForTime("Move_Loop", "Idle", timeToMove);
		}
		else
		{
			m_AssetController.PlayAnimationForTime("Move_Loop", "Idle", timeToMove);
		}
		return m_TweenMovement.MovementDuration;
	}

	// How long the move just started really takes: a spring drone's tween is stretched to the time its hops need
	// (SpringDrone via CHMotionTween.AdjustDuration); for everyone else it's the planned time.
	private float TweenTime(float planned)
	{
		return m_TweenMovement != null && m_TweenMovement.IsPlaying ? Mathf.Max(planned, m_TweenMovement.MovementDuration) : planned;
	}

	private void SetupTweenMovementPositions(Transform startTransform, Vector3 startOffset, Transform endTransform, Vector3 endOffset)
	{
		m_TweenMovement.m_StartTransform = startTransform;
		m_TweenMovement.m_StartOffset = startOffset;
		m_TweenMovement.m_EndTransform = endTransform;
		m_TweenMovement.m_EndOffset = endOffset;
	}

	public void BeSheltered()
	{
		if (!m_Model.IsBanner)
		{
			float num = m_Model.CombatantFaction == Faction.Birds ? 1 : -1;
			SetupTweenMovementPositions(base.transform, Vector3.zero, base.transform, new Vector3(m_BeShelteredRetreatValue * num, 0f, 0f));
			var timeToJumpInFrontOfAlly = DIContainerLogic.GetPacingBalancing().TimeToJumpInFrontOfAlly;
			m_TweenMovement.m_DurationInSeconds = timeToJumpInFrontOfAlly;
			m_TweenMovement.Play();
			PlayMoveAnim();
		}
	}

	public float Shelter(ICombatant victim)
	{
		if (m_Model.IsBanner || !m_Model.IsAlive)
		{
			return 0f;
		}
		if (victim.IsBanner)
		{
			var endOffset = Vector3.zero;
			var num = m_Model.CombatantFaction != 0 ? -1f : 1f;
			endOffset = new Vector3(num * (m_AssetController.OffsetFromEnemyX + victim.CombatantView.m_AssetController.OffsetFromEnemyX) * m_AssetController.transform.localScale.x, 0f, OffsetFromEnemyZ);
			SetupTweenMovementPositions(base.transform, Vector3.zero, victim.CombatantView.transform, endOffset);
		}
		else
		{
			SetupTweenMovementPositions(base.transform, Vector3.zero, victim.CombatantView.transform, Vector3.zero);
		}
		var timeToJumpInFrontOfAlly = DIContainerLogic.GetPacingBalancing().TimeToJumpInFrontOfAlly;
		m_TweenMovement.m_DurationInSeconds = timeToJumpInFrontOfAlly;
		m_TweenMovement.Play();
		PlayMoveAnim();
		return TweenTime(timeToJumpInFrontOfAlly);
	}

	// A bird standing where it steps forward to at the start of its turn (its attacking position)
	public bool IsAtBirdFocusPosition()
	{
		return m_BattleMgr != null && m_BattleMgr.m_BirdCenterPosition != null && Vector3.Magnitude(base.transform.position - (m_BattleMgr.m_BirdCenterPosition.position + m_CachedFocusPos)) < 1f;
	}

	public float PlayGoToFocusPosition()
	{
		if (m_Model.IsBanner)
		{
			return 0f;
		}
		var num = Vector3.Magnitude(base.transform.position - (m_BattleMgr.m_BirdCenterPosition.position + m_CachedFocusPos));
		if (num < 1f)
		{
			return 0f;
		}
		if (m_Model.CombatantFaction == Faction.Birds)
		{
			SetupTweenMovementPositions(null, Vector3.zero, m_BattleMgr.m_BirdCenterPosition, m_CachedFocusPos);
			PlayMoveAnim();
		}
		else if (m_Model is BossCombatant && !(m_AssetController as BossAssetController).m_Stationary)
		{
			var assetController = (BossAssetController)m_AssetController;
			SetupTweenMovementPositions(null, Vector3.zero, null, assetController.m_FocusOffset);
			assetController.PlayMoveAnim();
		}
		else
		{
			SetupTweenMovementPositions(null, Vector3.zero, m_BattleMgr.m_PigFocusPosition, new Vector3(0f, 0f, -3.5f));
			PlayMoveAnim();
		}
		var timeFromBasePosToFocusPosInSec = DIContainerLogic.GetPacingBalancing().TimeFromBasePosToFocusPosInSec;
		if (m_TweenMovement == null || m_TweenMovement.GetMoveDistance() <= 0.5f)
		{
			return timeFromBasePosToFocusPosInSec;
		}
		m_TweenMovement.m_DurationInSeconds = timeFromBasePosToFocusPosInSec;
		m_TweenMovement.Play();
		return TweenTime(timeFromBasePosToFocusPosInSec);
	}

	public float PlayGoToAttackPosition(bool centerPosition = false, bool focusPosition = false)
	{
		if (m_Model.IsBanner)
		{
			return 0f;
		}
		if (m_Model.CombatantView.targetSheltered == null)
		{
			if (m_Model.CombatantFaction == Faction.Birds)
			{
				if (centerPosition)
				{
					SetupTweenMovementPositions(m_BattleMgr.m_BirdCenterPosition, m_CachedFocusPos, m_BattleMgr.m_PigCenterPosition, Vector3.zero);
				}
				else if (focusPosition)
				{
					SetupTweenMovementPositions(m_BattleMgr.m_BirdCenterPosition, m_CachedFocusPos, m_BattleMgr.m_BirdFocusPosition, Vector3.zero);
				}
				else
				{
					SetupTweenMovementPositions(m_BattleMgr.m_BirdCenterPosition, m_CachedFocusPos, m_Model.AttackTarget.CombatantView.transform, new Vector3(0f - (m_AssetController.OffsetFromEnemyX + m_Model.AttackTarget.CombatantView.m_AssetController.OffsetFromEnemyX) * m_AssetController.transform.localScale.x, 0f, OffsetFromEnemyZ));
				}
			}
			else if (centerPosition)
			{
				SetupTweenMovementPositions(m_BattleMgr.m_PigCenterPosition, m_CachedFocusPos, m_BattleMgr.m_BirdCenterPosition, Vector3.zero);
			}
			else if (focusPosition)
			{
				SetupTweenMovementPositions(m_Model.CombatantView.transform, Vector3.zero, m_BattleMgr.m_PigFocusPosition, Vector3.zero);
			}
			else
			{
				SetupTweenMovementPositions(m_BattleMgr.m_BirdFocusPosition, Vector3.zero, m_Model.AttackTarget.CombatantView.transform, new Vector3(m_AssetController.OffsetFromEnemyX + m_Model.AttackTarget.CombatantView.m_AssetController.OffsetFromEnemyX * m_AssetController.transform.localScale.x, 0f, OffsetFromEnemyZ));
			}
		}
		else if (m_Model.CombatantFaction == Faction.Birds)
		{
			var endOffset = new Vector3((0f - (m_AssetController.OffsetFromEnemyX + m_Model.AttackTarget.CombatantView.m_AssetController.OffsetFromEnemyX)) * m_AssetController.transform.localScale.x, 0f, OffsetFromEnemyZ);
			if (m_Model.AttackTarget.IsBanner)
			{
				endOffset += new Vector3(endOffset.x / 1.5f, 0f, 0f);
			}
			SetupTweenMovementPositions(m_BattleMgr.m_BirdCenterPosition, m_CachedFocusPos, m_Model.CombatantView.targetSheltered.CombatantView.transform, endOffset);
		}
		else
		{
			var endOffset2 = new Vector3((m_AssetController.OffsetFromEnemyX + m_Model.AttackTarget.CombatantView.m_AssetController.OffsetFromEnemyX) * m_AssetController.transform.localScale.x, 0f, OffsetFromEnemyZ);
			if (m_Model.AttackTarget.IsBanner)
			{
				endOffset2 += new Vector3(endOffset2.x / 1.5f, 0f, 0f);
			}
			SetupTweenMovementPositions(m_BattleMgr.m_BirdFocusPosition, Vector3.zero, m_Model.CombatantView.targetSheltered.CombatantView.transform, endOffset2);
		}
		var timeFromFocusPosToAttackPosInSec = DIContainerLogic.GetPacingBalancing().TimeFromFocusPosToAttackPosInSec;
		m_TweenMovement.m_DurationInSeconds = timeFromFocusPosToAttackPosInSec;
		m_TweenMovement.Play();
		timeFromFocusPosToAttackPosInSec = TweenTime(timeFromFocusPosToAttackPosInSec);
		// Porky kicks up dust as he dashes in to attack in the intro battle.
		if (m_Model.CombatantNameId == "pig_prince_porky_intro" && BattleMgr.IsIntroBattle(m_BattleMgr.Model) && m_AssetController)
		{
			StartCoroutine(DustTrail.For(m_AssetController.transform, Vector3.zero, timeFromFocusPosToAttackPosInSec, 30f, 3));
		}
		return timeFromFocusPosToAttackPosInSec;
	}

	protected void RegisterForInput()
	{
		m_IsWaitingForInput = true;
		for (var num = m_BattleMgr.Model.m_CombatantsByInitiative.Count - 1; num >= 0; num--)
		{
			var combatant = m_BattleMgr.Model.m_CombatantsByInitiative[num];
			if (combatant != null && combatant.CombatantView)
			{
				combatant.CombatantView.ReSizeCollider();
			}
		}
		if (m_BattleMgr.Model.m_CombatantsByInitiative.Any(c => c.CanUseConsumable))
		{
			m_BattleMgr.EnterConsumableButton();
		}
	}

	public void ReviveCombatant(ICombatant combatant, float healthPercentage)
	{
		combatant.HealDamage(combatant.ModifiedHealth * healthPercentage / 100f - combatant.CurrentHealth, combatant);
		DIContainerLogic.GetBattleService().HealCurrentTurn(combatant, m_BattleMgr.Model, true, true, false, true);
		if (combatant.IsKnockedOut)
		{
			combatant.IsKnockedOut = false;
			DIContainerLogic.GetBattleService().AddNewCombatantToBattle(m_BattleMgr.Model, combatant);
			DIContainerLogic.GetBattleService().ReCalculateInitiative(m_BattleMgr.Model);
			combatant.CombatantView.SpawnHealthBar();
		}
		if (m_InstantiatedReviveMe != null)
		{
			ToggleReviveme(false);
			Invoke("DestroyReviveMe", m_InstantiatedReviveMe.GetAnimationOrAnimatorStateLength("ReviveIndicator_Hide"));
		}
	}

	private void DestroyReviveMe()
	{
		UnityEngine.Object.Destroy(m_InstantiatedReviveMe);
	}

	protected abstract void OnCombatantClicked(ICombatant sender);

	protected void DeregisterFromInput()
	{
		for (var num = m_BattleMgr.Model.m_CombatantsByInitiative.Count - 1; num >= 0; num--)
		{
			var combatant = m_BattleMgr.Model.m_CombatantsByInitiative[num];
			var combatantView = combatant.CombatantView;
			if (combatantView != null)
			{
				combatantView.Clicked -= OnCombatantClicked;
			}
		}
	}

	public float PlayDefeatCharacter()
	{
		if (m_AssetController && (m_AssetController.HasNoBoneAnimation || !m_AssetController.GetComponent<Animation>().IsPlaying("Defeated")))
		{
			m_AssetController.PlayDefeatAnim();
			TentacleBossReaction();
			return m_AssetController.GetDefeatAnimationLength();
		}
		return 0f;
	}

	public float PlayCheerCharacter()
	{
		if (m_AssetController)
		{
			if (SkipCheerWhileStunned())
			{
				return 0f;
			}
			m_AssetController.PlayCheerAnim();
			return m_AssetController.GetCheerAnimationLength();
		}
		return 0f;
	}

	public float PlayKnockOutCharacter()
	{
		// The intro battle: the birds go down like in the arena (and Red gets back up in the raid cutscene).
		// Bacon Draft pigs go down as in story battles (an undead one waiting to revive keeps its usual look).
		var arenaKnockOut = (m_BattleMgr.Model.IsPvP && !BaconDraft.IsDraftPig(m_Model)) || (m_Model.CombatantFaction == Faction.Birds && BattleMgr.IsIntroBattle(m_BattleMgr.Model));
		if (m_AssetController && (!arenaKnockOut || m_Model.IsBanner))
		{
			m_AssetController.PlayDefeatAnim();
			return m_AssetController.GetDefeatAnimationLength();
		}
		if (m_AssetController)
		{
			m_AssetController.PlayKnockoutAnim();
			return m_AssetController.GetKnockOutAnimationLength();
		}
		return 0f;
	}

	// Combatant Forge: the skill this character is carrying out. A clip it names (ForgeSkillAnimation) replaces the usual
	// attack or support clip.
	[NonSerialized]
	public SkillBattleDataBase m_ClipSkill;

	// The length of the skill's own clip once it is playing, or -1 when the skill names none (or this rig lacks it).
	private float PlaySkillClip()
	{
		var clip = ForgeSkillAnimation.ClipFor(m_ClipSkill, m_AssetController);
		if (clip == null)
		{
			return -1f;
		}
		m_AssetController.PlayAnimation(clip);
		m_AssetController.PlayAnimationQueued("Idle");
		return m_AssetController.GetAnimationLength(clip);
	}

	public float PlayAttackAnimation(bool useOffhand = false)
	{
		if (m_AssetController)
		{
			HelmetBeams.OnSkillClip(this, HelmetBeams.Attack);
			ScytheBells.OnSkillClip(this, HelmetBeams.Attack);
			var own = PlaySkillClip();
			if (own >= 0f)
			{
				m_LastAttackClip = ForgeSkillAnimation.ClipFor(m_ClipSkill, m_AssetController);
				return ForgeAnimationEnd(own);
			}
			m_AssetController.PlayAttackAnim(useOffhand);
			m_LastAttackClip = m_AssetController.AttackClipName(useOffhand);
			return ForgeAnimationEnd(m_AssetController.GetAttackAnimationLength());
		}
		return 0f;
	}

	// the clip the last PlayAttackAnimation played (null: none known)
	private string m_LastAttackClip;

	// A ranged attack: once its clip has played through once, back to Idle. Some attack clips loop (MinionPig's
	// Action_Attack_3 and _4), so the Idle queued after them only came once the skill was over, i.e. the combatant kept
	// attacking until its projectile was gone.
	public void IdleAfterAttack(float seconds)
	{
		if (m_AssetController != null && !string.IsNullOrEmpty(m_LastAttackClip) && gameObject.activeInHierarchy)
		{
			StartCoroutine(IdleAfterAttackLater(m_LastAttackClip, seconds));
		}
	}

	private IEnumerator IdleAfterAttackLater(string clip, float seconds)
	{
		yield return new WaitForSeconds(Mathf.Max(0f, seconds));
		// only if nothing else took over meanwhile (a hit, another clip...)
		if (m_AssetController != null && m_LastAttackClip == clip && m_AssetController.IsPlayingAnimation(clip))
		{
			m_AssetController.PlayIdleAnimation();
		}
	}

	// Combatant Forge "when the animation ends": the skill's effects with that timing once its clip is over
	private float ForgeAnimationEnd(float length)
	{
		var skill = m_ClipSkill;
		if (skill != null && length > 0f && skill.HasForgeTiming(ForgeEffectExtras.TimingAnimationEnd) && gameObject.activeInHierarchy)
		{
			StartCoroutine(ForgeAnimationEndLater(skill, length));
		}
		return length;
	}

	private IEnumerator ForgeAnimationEndLater(SkillBattleDataBase skill, float length)
	{
		yield return new WaitForSeconds(length);
		skill.ForgeEvent(ForgeEffectExtras.TimingAnimationEnd, m_AssetController != null ? m_AssetController.transform.position : transform.position);
	}

	public float PlaySecondaryAttackAnimation()
	{
		if (m_AssetController)
		{
			m_AssetController.PlaySecondaryAttackAnim();
			return m_AssetController.GetSecondaryAttackAnimationLength();
		}
		return 0f;
	}

	public float PlayTumbledAnimation()
	{
		if (m_AssetController)
		{
			m_AssetController.PlayFailAnim();
			return m_AssetController.GetFailAnimationLength();
		}
		return 0f;
	}

	public float PlayMournAnimation()
	{
		if (m_AssetController)
		{
			m_AssetController.PlayMournAnim();
			return m_AssetController.GetMournAnimationLength();
		}
		return 0f;
	}

	public float PlaySurprisedAnimation()
	{
		if (m_AssetController)
		{
			m_AssetController.PlaySuprisedAnim(m_Model.IsStunned);
			return m_AssetController.GetSuprisedAnimationLength();
		}
		return 0f;
	}

	public float PlayHitAnimation()
	{
		if (m_AssetController)
		{
			m_AssetController.PlayHitAnim();
			return m_AssetController.GetHitAnimationLength();
		}
		return 0f;
	}

	public float PlaySupportAnimation()
	{
		if (m_AssetController)
		{
			HelmetBeams.OnSkillClip(this, HelmetBeams.Support);
			ScytheBells.OnSkillClip(this, HelmetBeams.Support);
			var own = PlaySkillClip();
			if (own >= 0f)
			{
				return ForgeAnimationEnd(own);
			}
			m_AssetController.PlaySupportAnim();
			return ForgeAnimationEnd(m_AssetController.GetSupportAnimationLength());
		}
		return 0f;
	}

	public void PlayAffectedAnimationQueued()
	{
		if (m_AssetController)
		{
			if (SkipCheerWhileStunned())
			{
				return;
			}
			var returnAnimation = "Idle";
			if (m_Model.CombatantFaction == Faction.Pigs && !m_Model.IsPvPBird)
			{
				m_AssetController.PlayAffectedAnimQueued(returnAnimation);
			}
		}
	}

	public float PlayLaughAnimation()
	{
		if (m_AssetController)
		{
			m_AssetController.PlayLaughAnim();
			return m_AssetController.GetLaughAnimationLength();
		}
		return 0f;
	}

	public float PlayRageSkillAnimation()
	{
		if (m_AssetController)
		{
			HelmetBeams.OnSkillClip(this, HelmetBeams.Rage);
			ScytheBells.OnSkillClip(this, HelmetBeams.Rage);
			m_AssetController.PlayRageSkillAnim();
			return m_AssetController.GetRageSkillAnimationLength();
		}
		return 0f;
	}

	public float PlayRageAnimation()
	{
		if (m_AssetController)
		{
			m_AssetController.PlayRageAnim(m_Model.IsStunned);
			return m_AssetController.GetRageAnimationLength();
		}
		return 0f;
	}

	public float PlayAffectedAnimation()
	{
		if (m_AssetController)
		{
			if (SkipCheerWhileStunned())
			{
				return 0f;
			}
			m_AssetController.PlayAffectedAnim();
			return m_AssetController.GetAffectedAnimationLength();
		}
		return 0f;
	}

	public void HandleSummedDamage()
	{
		if (m_Model.SummedDamagePerTurn != 0f)
		{
			DebugLog.Log("End dmg after round: " + DIContainerLogic.GetBattleService().DealDamageFromCurrentTurn(m_Model, m_BattleMgr.Model, null));
		}
	}

	public abstract void UpdateInitiative();

	public IEnumerator DefeatCharacter(int score, bool spawnLoot = true, bool playAnimation = true)
	{
		var pigDefeatedLoot = m_Model.CharacterModel.DefeatLoot;
		var useBonus = false;
		var bonusBalancing = DIContainerLogic.GetBonusEventService.m_CurrentValidBalancing;
		if (m_BattleMgr.Model.IsChronicleCave && bonusBalancing != null && bonusBalancing.BonusType == BonusEventType.CcLootBonus)
		{
			useBonus = true;
			foreach (var lootData in pigDefeatedLoot.Values)
			{
				lootData.Value += (int)((float)lootData.Value * (bonusBalancing.BonusFactor / 100f));
			}
		}
		if (pigDefeatedLoot != null && pigDefeatedLoot.ContainsKey("experience"))
		{
			var extraPercentage = GetXpDifferenceFactor();
			pigDefeatedLoot["experience"].Value = (int)((float)pigDefeatedLoot["experience"].Value * extraPercentage);
		}
		if (m_BattleMgr.Model.Balancing.BonusLoot != null && m_BattleMgr.Model.CurrentWaveIndex == m_BattleMgr.Model.Balancing.BattleParticipantsIds.Count - 1 && m_BattleMgr.Model.m_CombatantsPerFaction[Faction.Pigs].Where(p => p.IsAlive).Count() == 0 && m_BattleMgr.Model.Balancing.BonusLoot.ContainsKey("experience") && !m_BattleMgr.m_bonusXpGained)
		{
			var bonusXp = m_BattleMgr.Model.Balancing.BonusLoot.Where(p => p.Key.Equals("experience")).FirstOrDefault().Value;
			if (pigDefeatedLoot.ContainsKey("experience"))
			{
				pigDefeatedLoot["experience"].Value += bonusXp;
			}
			else
			{
				var xpLoot = new LootInfoData
				{
					Value = bonusXp,
					Level = 1,
					Quality = 1
				};
				pigDefeatedLoot.Add("experience", xpLoot);
			}
			m_BattleMgr.m_bonusXpGained = true;
		}
		var loot = new List<IInventoryItemGameData>();
		if (spawnLoot && m_Model.CombatantFaction == Faction.Pigs && pigDefeatedLoot != null && !BaconDraft.IsActive(m_BattleMgr.Model))
		{
			loot = DIContainerLogic.GetLootOperationService().RewardLootGetInputCopy(m_BattleMgr.Model.m_ControllerInventory, 0, pigDefeatedLoot, "defeated_pig");
			if (m_Model.CombatantNameId == "pig_golden_pig")
			{
				DIContainerLogic.WorldMapService.HandleGoldenPigFinishState(DIContainerInfrastructure.GetCurrentPlayer(), GoldenPigFinishState.Defeated);
				DIContainerInfrastructure.GetCurrentPlayer().SavePlayerData();
			}
			else if (m_Model.CombatantNameId == "pig_golden_pig_boss")
			{
				DIContainerInfrastructure.GetCurrentPlayer().CurrentEventManagerGameData.CurrentMiniCampaign.CurrentHotspotGameData.Data.LastVisitDateTime = DIContainerLogic.GetTimingService().GetPresentTime();
				DIContainerInfrastructure.GetCurrentPlayer().SavePlayerData();
			}
			var masteryCount = 0;
			for (var i = 0; i < loot.Count; i++)
			{
				if (loot[i].ItemData.NameId.Equals("experience"))
				{
					masteryCount++;
				}
			}
			var classItemList = (from b in m_BattleMgr.Model.m_CombatantsPerFaction[Faction.Birds]
				where !b.CharacterModel.IsNPC
				select b into c
				select c.CombatantClass).ToList();
			DebugLog.Log("ADD " + masteryCount + " MASTERY TO " + classItemList.Count + " BIRDS");
			DIContainerLogic.InventoryService.AddMastery(m_BattleMgr.Model.m_ControllerInventory, classItemList, masteryCount);
		}
		if (!m_AssetController.HasNoBoneAnimation)
		{
			m_AssetController.m_BoneAnimation.playAutomatically = false;
		}
		if (!m_Model.IsKnockedOut)
		{
			if (m_Model is BossCombatant)
			{
				PlayDefeatCharacter();
				yield return new WaitForSeconds(1.5f);
			}
			else
			{
				yield return new WaitForSeconds(PlayDefeatCharacter());
			}
		}
		yield return new WaitForEndOfFrame();
		if (spawnLoot && (m_Model.CombatantFaction == Faction.Pigs || BaconDraft.IsDraftPig(m_Model)))
		{
			if (m_AssetController.BodyRoot != null)
			{
				m_BattleMgr.SpawnLootEffects(loot, m_AssetController.BodyRoot.position, base.transform.localScale, useBonus);
			}
			else
			{
				m_BattleMgr.SpawnLootEffects(loot, m_AssetController.transform.position, base.transform.localScale, useBonus);
			}
			VisualEffectSetting setting = null;
			switch (m_Model.CharacterModel.CharacterSize)
			{
			case CharacterSizeType.Small:
			{
				var effectName = "PigDefeated_Small";
				if (DIContainerLogic.GetVisualEffectsBalancing().TryGetVisualEffectSetting(effectName, out setting))
				{
					yield return StartCoroutine(m_BattleMgr.InstantiateEffects(m_Model, setting.VisualEffects[0], setting, new List<ICombatant> { m_Model }, false));
				}
				break;
			}
			case CharacterSizeType.Medium:
			{
				var effectName = "PigDefeated_Medium";
				if (DIContainerLogic.GetVisualEffectsBalancing().TryGetVisualEffectSetting(effectName, out setting))
				{
					yield return StartCoroutine(m_BattleMgr.InstantiateEffects(m_Model, setting.VisualEffects[0], setting, new List<ICombatant> { m_Model }, false));
				}
				break;
			}
			case CharacterSizeType.Large:
			{
				var effectName = "PigDefeated_Large";
				if (DIContainerLogic.GetVisualEffectsBalancing().TryGetVisualEffectSetting(effectName, out setting))
				{
					yield return StartCoroutine(m_BattleMgr.InstantiateEffects(m_Model, setting.VisualEffects[0], setting, new List<ICombatant> { m_Model }, false));
				}
				break;
			}
			case CharacterSizeType.Boss:
			{
				var effectName = "PigDefeated_VeryLarge";
				if (DIContainerLogic.GetVisualEffectsBalancing().TryGetVisualEffectSetting(effectName, out setting))
				{
					yield return StartCoroutine(m_BattleMgr.InstantiateEffects(m_Model, setting.VisualEffects[0], setting, new List<ICombatant> { m_Model }, false));
				}
				break;
			}
			default:
				throw new ArgumentOutOfRangeException();
			}
		}
		if (m_Model.CombatantFaction == Faction.Pigs && (!m_Model.IsPvPBird || m_Model.IsBanner) && score > 0)
		{
			ShowScore(score);
		}
		if (!(m_Model is BossCombatant) || m_Model.CombatantNameId.Contains("hogrider"))
		{
			DestroyCharacter();
		}
	}

	private float GetXpDifferenceFactor()
	{
		float num = DIContainerInfrastructure.GetCurrentPlayer().Data.Level;
		float num2 = m_Model.CharacterModel.Level;
		var num3 = num2 - num;
		if (num3 == 0f)
		{
			return 1f;
		}
		foreach (var item in from b in DIContainerBalancing.Service.GetBalancingDataList<ExperienceScalingBalancingData>()
			orderby b.Difference
			select b)
		{
			if (item.Difference >= num3)
			{
				return item.XpModifier / 100f;
			}
		}
		return 1f;
	}

	public IEnumerator KnockOutBird()
	{
		if (!m_AssetController.HasNoBoneAnimation)
		{
			m_AssetController.m_BoneAnimation.playAutomatically = false;
		}
		PlayGoToBasePosition();
		m_AssetController.PlayKnockoutAnim();
		yield return new WaitForSeconds(m_AssetController.GetKnockOutAnimationLength());
		for (var i = 0; i < LastingVisualEffects.Count; i++)
		{
			var effect = LastingVisualEffects.Values.ElementAt(i);
			if (effect)
			{
				UnityEngine.Object.Destroy(effect);
			}
		}
		if (m_ReviveMePrefab != null && !m_BattleMgr.Model.IsPvP && DIContainerConfig.GetClientConfig().EnableSingleBirdRevive && !BattleMgr.IsIntroBattle(m_BattleMgr.Model))
		{
			SpawnReviveMe();
		}
	}

	private void SpawnReviveMe()
	{
		var vector = Vector3.Scale(m_AssetController.HealthBarPosition, m_AssetController.transform.localScale);
		m_InstantiatedReviveMe = UnityEngine.Object.Instantiate(m_ReviveMePrefab);
		m_InstantiatedReviveMe.transform.parent = base.transform;
		m_InstantiatedReviveMe.transform.localPosition = new Vector3(vector.x, vector.y, m_AssetController.HealthBarPosition.z);
		if (m_BattleMgr.m_BirdTurnStarted)
		{
			ToggleReviveme(true);
		}
	}

	public IEnumerator KnockOutCharacter(int score)
	{
		if (!m_AssetController.HasNoBoneAnimation)
		{
			m_AssetController.m_BoneAnimation.playAutomatically = false;
		}
		PlayGoToBasePosition();
		RemoveAllAppliedEffects();
		// Arena knock-outs get back up (a Bacon Draft hero ally too: BaconDraftDirector.ReviveTick runs its revive).
		// Bacon Draft pigs keep their own revive (undead), as in story battles.
		if (m_BattleMgr.Model.IsPvP && !m_Model.IsBanner && !BaconDraft.IsDraftPig(m_Model))
		{
			m_Model.KnockOutOnDefeat = true;
			if (m_Model.KnockedOutSkill == null)
			{
				m_Model.KnockedOutSkill = new SkillGameData("pvp_support_knockout_revive_self").GenerateSkillBattleData();
			}
			if (m_Model.CombatantFaction == Faction.Pigs && score > 0)
			{
				ShowScore(score);
			}
		}
		var knockOutTime = PlayKnockOutCharacter();
		// In the intro battle Chuck is knocked back to the left while he bounces (his rig slides, so the battle's own
		// moves of the view don't fight it).
		if (m_Model.CombatantNameId == "bird_yellow_cinematic" && BattleMgr.IsIntroBattle(m_BattleMgr.Model) && m_AssetController)
		{
			StartCoroutine(SlideRig(m_AssetController.transform, m_AssetController.m_BoneAnimation));
			// The feather on his mage hat lies by the beach: drawn on its own between the waves and the wet sand under them.
			SplitBoneSprite.Split(m_AssetController.m_BoneAnimation, "Headgear", base.transform, Resources.Load<Sprite>(IntroHatPath), Resources.Load<Sprite>(IntroFeatherPath), IntroFeatherDepth);
			// His shadow sits a little lower and larger under him while he lies there.
			BoneNudge.Apply(m_AssetController.m_BoneAnimation.GetBoneTransform("Shadow"), new Vector3(0f, 0f - IntroShadowDrop, 0f), IntroShadowScale, knockOutTime);
		}
		yield return new WaitForSeconds(knockOutTime);
		if (m_Model.KnockedOutSkill != null)
		{
			m_Model.KnockOutOnDefeat = true;
			if (m_Model.CombatantView.m_AssetController)
			{
				m_Model.CombatantView.m_AssetController.m_BoneAnimation.UnregisterUserTriggerDelegate(m_Model.KnockedOutSkill.BoneAnimationUserTrigger);
				m_Model.CombatantView.m_AssetController.m_BoneAnimation.RegisterUserTriggerDelegate(m_Model.KnockedOutSkill.BoneAnimationUserTrigger);
			}
			m_Model.AttackTarget = m_Model;
			yield return StartCoroutine(m_Model.KnockedOutSkill.DoAction(m_BattleMgr.Model, m_Model, m_Model.AttackTarget));
			if (m_Model.CombatantView.m_AssetController)
			{
				m_Model.CombatantView.m_AssetController.m_BoneAnimation.UnregisterUserTriggerDelegate(m_Model.KnockedOutSkill.BoneAnimationUserTrigger);
			}
		}
		// The intro's knocked out birds stay on the field like in the arena (the raid cutscene needs them).
		if (m_Model is BirdCombatant && !m_BattleMgr.Model.IsPvP && !BattleMgr.IsIntroBattle(m_BattleMgr.Model))
		{
			base.gameObject.SetActive(false);
		}
	}

	// How fast Chuck slides left while KnockedOut has him in the air, and how hard he slows down on the ground after his
	// last bounce (rig units).
	private const float IntroKnockBackAirSpeed = 150f;

	private const float IntroKnockBackGroundDeceleration = 600f;

	// KnockedOut's Center bone rests at about 47 lying down (55 standing): above this, no part of him touches the ground.
	private const float AirborneCenterHeight = 60f;

	// His last bounce lands at about frame 16.8 of KnockedOut's 18.
	private const float LastLandingFraction = 16.5f / 18f;

	// Between the waves (Prop_Ocean_Front 595, Prop_Ocean 596) and the wet sand under them (Ocean_Shadow 597).
	private const float IntroFeatherDepth = 596.5f;

	// Chuck's starting mage hat (Headgear_Mage) cut in two: the hat, and the feather sticking out of it.
	private const string IntroHatPath = "Textures/Intro/Intro_ChuckHat_NoFeather";

	private const string IntroFeatherPath = "Textures/Intro/Intro_ChuckHat_Feather";

	// How far Chuck's shadow bone drops, and how much it grows, while he lies knocked out (rig units).
	private const float IntroShadowDrop = 7f;

	private const float IntroShadowScale = 1.2f;

	// Slides the rig left only while KnockedOut has Chuck in the air (between bounces he stops); after his last landing he
	// slides on along the ground, slowing to a stop, with a dust trail.
	private static IEnumerator SlideRig(Transform rig, SmoothMoves.BoneAnimation bones)
	{
		var center = bones != null ? bones.GetBoneTransform("Center") : null;
		var start = rig.localPosition;
		var travelled = 0f;
		yield return null;
		while (rig != null && bones != null && bones.IsPlaying("KnockedOut"))
		{
			var airborne = center == null || center.localPosition.y > AirborneCenterHeight;
			// SmoothMoves states run in frames (their speed is the clip's fps), so go by the normalized time.
			if (!airborne && bones["KnockedOut"].normalizedTime >= LastLandingFraction)
			{
				break;
			}
			if (airborne)
			{
				travelled += IntroKnockBackAirSpeed * Time.deltaTime;
				rig.localPosition = start - new Vector3(travelled, 0f, 0f);
			}
			yield return null;
		}
		var dust = rig != null ? DustTrail.Begin(rig, Vector3.zero, 40f, 6) : null;
		for (var speed = IntroKnockBackAirSpeed; speed > 0f && rig != null; speed -= IntroKnockBackGroundDeceleration * Time.deltaTime)
		{
			travelled += speed * Time.deltaTime;
			rig.localPosition = start - new Vector3(travelled, 0f, 0f);
			yield return null;
		}
		DustTrail.End(dust);
	}

	public void RemoveAllAppliedEffects()
	{
		if (m_Model.CurrrentEffects != null)
		{
			var list = m_Model.CurrrentEffects.Values.ToList();
			for (var num = list.Count - 1; num >= 0; num--)
			{
				list[num].RemoveEffect();
			}
		}
	}

	private void DestroyCharacter()
	{
		StartCoroutine(CheckIfDestroyBeforeEndOfTurn());
	}

	private IEnumerator CheckIfDestroyBeforeEndOfTurn()
	{
		while (m_BattleMgr.Model.CurrentCombatant == m_Model && !m_ReadyToDestroy)
		{
			yield return new WaitForEndOfFrame();
		}
		for (var i = 0; i < LastingVisualEffects.Count; i++)
		{
			var effect = LastingVisualEffects.Values.ElementAt(i);
			if (effect)
			{
				UnityEngine.Object.Destroy(effect);
			}
		}
		if (m_AssetController)
		{
			DIContainerInfrastructure.GetCharacterAssetProvider(false).DestroyObject(m_Model.CombatantAssetId, m_AssetController.gameObject);
			m_AssetController = null;
		}
		UnityEngine.Object.Destroy(base.gameObject);
	}

	public void InstantiateChargeBubble(SkillGameData skill, List<ICombatant> targets, ICombatant source, int duration)
	{
		StartCoroutine(SpawnChargeBubble(skill, targets, source, duration));
	}

	private IEnumerator SpawnChargeBubble(SkillGameData skill, List<ICombatant> targets, ICombatant source, int duration)
	{
		var character = source.CombatantView;
		if (character == null || (!character.m_Model.IsParticipating && !character.m_Model.IsKnockedOut))
		{
			yield break;
		}
		var speechBubble = GenerateChargeBubble();
		SetupChargeBubble(duration, character, speechBubble);
		speechBubble.DisableTargetIcon(false);
		if (targets.Count > 1)
		{
			if (targets[0].CombatantFaction == Faction.Pigs)
			{
				speechBubble.SetTargetIcon("Target_Pigs");
			}
			else
			{
				speechBubble.SetTargetIcon("Target_Birds");
			}
		}
		else if (targets.Count == 1)
		{
			if (targets[0].CombatantFaction == Faction.Pigs)
			{
				speechBubble.SetTargetIcon("Target_Pig");
				yield break;
			}
			speechBubble.SetTargetIcon("Target_" + targets.FirstOrDefault().CombatantAssetId);
			speechBubble.m_IsTargetedBubble = true;
		}
	}

	public void InstantiateBubble(BubbleSetting m_BubbleSetting, List<ICombatant> m_Targets, ICombatant m_Source, int duration)
	{
		StartCoroutine(InstantiateBubbleCoroutine(m_BubbleSetting, m_Targets, m_Source, duration));
	}

	private IEnumerator InstantiateBubbleCoroutine(BubbleSetting setting, List<ICombatant> m_Targets, ICombatant m_Source, int duration)
	{
		var targetedCharacters = new List<CharacterControllerBattleGroundBase>();
		var source = m_Source.CombatantView;
		if (m_Targets != null)
		{
			for (var i = 0; i < m_Targets.Count; i++)
			{
				targetedCharacters.Add(m_Targets[i].CombatantView);
			}
		}
		switch (setting.TargetCombatant)
		{
		case VisualEffectTargetCombatant.Origin:
			yield return StartCoroutine(SpawnBubblesOnSource(setting, targetedCharacters, source, duration));
			break;
		case VisualEffectTargetCombatant.Target:
			yield return StartCoroutine(SpawnBubblesOnTargets(setting, targetedCharacters, source, duration));
			break;
		default:
			yield return StartCoroutine(SpawnBubblesOnTargets(setting, targetedCharacters, source, duration));
			break;
		}
	}

	public void ResetBubbleTargetIcon()
	{
		if (m_SpeechBubbles != null)
		{
			var characterSpeechBubble = m_SpeechBubbles.Values.FirstOrDefault(b => b.m_IsTargetedBubble);
		}
	}

	private IEnumerator SpawnBubblesOnTargets(BubbleSetting setting, List<CharacterControllerBattleGroundBase> targets, CharacterControllerBattleGroundBase source, int duration)
	{
		for (var i = 0; i < targets.Count; i++)
		{
			var character = targets[i];
			if (character == null || !character.m_Model.IsParticipating || character.m_GoalMarkerBubble != null)
			{
				continue;
			}
			if (setting.CharacterIcon)
			{
				var targetingBubble = character.m_SpeechBubbles.Values.FirstOrDefault();
				if (targetingBubble != null)
				{
					if (targetingBubble.m_IsTargetedBubble)
					{
						targetingBubble.SetTargetIcon("Target_" + source.m_Model.CombatantAssetId);
						targetingBubble.UpdateSkill();
					}
					continue;
				}
			}
			var speechBubble = GenerateBubble(setting);
			SetupBubble(setting, duration, character, speechBubble);
			if (setting.CharacterIcon)
			{
				speechBubble.SetTargetIcon("Target_" + source.m_Model.CombatantAssetId);
			}
			switch (setting.Type)
			{
			case BubbleType.Large:
				yield return new WaitForSeconds(speechBubble.ShowAndMinimize());
				break;
			case BubbleType.Text:
				yield return new WaitForSeconds(speechBubble.ShowAndMinimize());
				break;
			case BubbleType.Icon:
				yield return new WaitForSeconds(speechBubble.ShowAndMinimize());
				break;
			case BubbleType.Targeted:
				speechBubble.PlayEmotion();
				speechBubble.RemoveBubble();
				character.m_SpeechBubbles.Remove(setting.BalancingId);
				break;
			default:
				yield return new WaitForSeconds(speechBubble.ShowAndMinimize());
				break;
			}
		}
	}

	private IEnumerator SpawnBubblesOnSource(BubbleSetting setting, List<CharacterControllerBattleGroundBase> targets, CharacterControllerBattleGroundBase source, int duration)
	{
		if (source == null || (!source.m_Model.IsParticipating && !source.m_Model.IsKnockedOut))
		{
			yield break;
		}
		var speechBubble = GenerateBubble(setting);
		SetupBubble(setting, duration, source, speechBubble);
		if (setting.CharacterIcon)
		{
			speechBubble.DisableTargetIcon(false);
			if (setting.AtAll)
			{
				if (setting.AtPigs)
				{
					speechBubble.SetTargetIcon("Target_Pigs");
				}
				else
				{
					speechBubble.SetTargetIcon("Target_Birds");
				}
			}
			else if (setting.AtPigs)
			{
				speechBubble.SetTargetIcon("Target_Pig");
			}
			else
			{
				speechBubble.SetTargetIcon("Target_" + targets.FirstOrDefault().m_Model.CombatantAssetId);
				speechBubble.m_IsTargetedBubble = true;
			}
		}
		else
		{
			speechBubble.DisableTargetIcon(true);
		}
		switch (setting.Type)
		{
		case BubbleType.Large:
			yield return new WaitForSeconds(speechBubble.ShowAndMinimize());
			break;
		case BubbleType.Text:
			yield return new WaitForSeconds(speechBubble.ShowAndMinimize());
			break;
		case BubbleType.Icon:
			yield return new WaitForSeconds(speechBubble.ShowAndMinimize());
			break;
		case BubbleType.Targeted:
			speechBubble.PlayEmotion();
			speechBubble.RemoveBubble();
			source.m_SpeechBubbles.Remove(setting.BalancingId);
			break;
		default:
			yield return new WaitForSeconds(speechBubble.ShowAndMinimize());
			break;
		}
	}

	private void SetupChargeBubble(int duration, CharacterControllerBattleGroundBase character, CharacterSpeechBubble speechBubble)
	{
		PositionBubble(character, speechBubble.gameObject);
		if (character.m_SpeechBubbles.ContainsKey("Charge"))
		{
			UnityEngine.Object.Destroy(character.m_SpeechBubbles["Charge"].gameObject);
			character.m_SpeechBubbles.Remove("Charge");
		}
		character.m_SpeechBubbles.Add("Charge", speechBubble);
		speechBubble.SetModel(character.m_Model, null, duration);
		if (IsAssetAtWrongSide())
		{
			speechBubble.transform.localScale = new Vector3(0f - speechBubble.transform.localScale.x, speechBubble.transform.localScale.y, speechBubble.transform.localScale.z);
		}
		// Player-side charges get the outer bubble (body + warning flash) mirrored; the bar and target icon stay as they are.
		if (character.m_Model.CombatantFaction == Faction.Birds)
		{
			speechBubble.FlipOuterBubble();
		}
	}

	public bool IsAssetAtWrongSide()
	{
		return AssetIsOnWrongSide(m_AssetController.m_AssetFaction, m_Model.CombatantFaction);
	}

	protected bool AssetIsOnWrongSide(AssetFaction assetFaction, Faction faction)
	{
		switch (assetFaction)
		{
		case AssetFaction.Pig:
			return faction == Faction.Birds;
		case AssetFaction.Bird:
			return faction == Faction.Pigs;
		default:
			return false;
		}
	}

	private void SetupBubble(BubbleSetting setting, int duration, CharacterControllerBattleGroundBase character, CharacterSpeechBubble speechBubble)
	{
		PositionBubble(character, speechBubble.gameObject);
		speechBubble.m_ReverseFill = setting.ReverseFill;
		if (character.m_SpeechBubbles.ContainsKey(setting.BalancingId))
		{
			UnityEngine.Object.Destroy(character.m_SpeechBubbles[setting.BalancingId].gameObject);
			character.m_SpeechBubbles.Remove(setting.BalancingId);
		}
		character.m_SpeechBubbles.Add(setting.BalancingId, speechBubble);
		speechBubble.SetModel(character.m_Model, string.Empty, duration);
		if (AssetIsOnWrongSide(m_AssetController.m_AssetFaction, m_Model.CombatantFaction))
		{
			speechBubble.transform.localScale = new Vector3(0f - speechBubble.transform.localScale.x, speechBubble.transform.localScale.y, speechBubble.transform.localScale.z);
		}
	}

	public void PositionBubble(CharacterControllerBattleGroundBase character, GameObject speechBubble)
	{
		speechBubble.transform.parent = character.transform;
		speechBubble.transform.localScale = Vector3.one / character.m_Model.CharacterModel.Scale;
		var vector = Vector3.Scale(character.m_AssetController.BubblePosition, RigFacing.UnturnedScale(m_AssetController.transform));
		speechBubble.transform.localPosition = new Vector3(vector.x, vector.y, character.m_AssetController.BubblePosition.z);
		speechBubble.transform.position = new Vector3(speechBubble.transform.position.x, speechBubble.transform.position.y, Mathf.Max(character.m_AssetController.BubblePosition.z, -600f));
		speechBubble.transform.localRotation = Quaternion.identity;
	}

	private CharacterSpeechBubble GenerateBubble(BubbleSetting setting)
	{
		CharacterSpeechBubble characterSpeechBubble;
		switch (setting.Type)
		{
		case BubbleType.Large:
			characterSpeechBubble = UnityEngine.Object.Instantiate(DIContainerLogic.GetVisualEffectsBalancing().LargeBubble);
			break;
		case BubbleType.Text:
			characterSpeechBubble = UnityEngine.Object.Instantiate(DIContainerLogic.GetVisualEffectsBalancing().OnlyTimerBubble);
			break;
		case BubbleType.Icon:
			characterSpeechBubble = UnityEngine.Object.Instantiate(DIContainerLogic.GetVisualEffectsBalancing().OnlyIconBubble);
			break;
		case BubbleType.Targeted:
			characterSpeechBubble = UnityEngine.Object.Instantiate(DIContainerLogic.GetVisualEffectsBalancing().TargetedBubble);
			break;
		case BubbleType.KnockedOut:
			characterSpeechBubble = UnityEngine.Object.Instantiate(DIContainerLogic.GetVisualEffectsBalancing().KoBubble);
			break;
		default:
			characterSpeechBubble = UnityEngine.Object.Instantiate(DIContainerLogic.GetVisualEffectsBalancing().LargeBubble);
			break;
		}
		SetLayerRecusively(characterSpeechBubble.gameObject, base.gameObject.layer);
		return characterSpeechBubble;
	}

	private CharacterSpeechBubble GenerateChargeBubble()
	{
		var characterSpeechBubble = UnityEngine.Object.Instantiate(DIContainerLogic.GetVisualEffectsBalancing().LargeBubble);
		SetLayerRecusively(characterSpeechBubble.gameObject, base.gameObject.layer);
		return characterSpeechBubble;
	}

	private void SetLayerRecusively(GameObject go, int layer)
	{
		go.layer = layer;
		for (var i = 0; i < go.transform.childCount; i++)
		{
			SetLayerRecusively(go.transform.GetChild(i).gameObject, layer);
		}
	}

	public virtual void RefreshFromStun()
	{
	}

	public void InitCounterAttack(ICombatant attacker, ICombatant target, ICombatant victim, float damageModifier, bool retargetVictim)
	{
		if (attacker == null || !attacker.IsAlive || (!attacker.CombatantView.m_CounterAttack && !attacker.CombatantView.m_AssetController.m_IsIllusion))
		{
			DebugLog.Log("Try init Counter!");
			m_CounterModel = victim;
			m_CounterSkillToDo = victim.GetSkill(0);
			m_CounterModelTarget = target;
			m_RetargetDeadCounterModel = retargetVictim;
			// No counter without the ammo for the attack
			if (m_CounterModel == null || m_CounterModel.IsStunned || !m_CounterModel.IsParticipating || !Ammo.CanAfford(m_CounterModel, m_CounterSkillToDo))
			{
				DebugLog.Log("Init Counter invalid!");
				m_CounterModel = null;
				m_CounterSkillToDo = null;
				m_CounterModelTarget = null;
				m_RetargetDeadCounterModel = false;
			}
			else
			{
				DebugLog.Log("Init Counter valid!");
				m_CounterAttack = true;
				m_CounterModel.DamageModifier = damageModifier / 100f;
			}
		}
	}

	public IEnumerator CounterAttack()
	{
		var cachedTarget = m_CounterModel.AttackTarget;
		if (m_RetargetDeadCounterModel && !m_CounterModelTarget.IsParticipating)
		{
			var counterTargetEnemies = m_BattleMgr.Model.m_CombatantsByInitiative
				.Where(c => c.CombatantFaction != m_CounterModel.CombatantFaction)
				.ToList();
			m_CounterModelTarget = counterTargetEnemies[UnityEngine.Random.Range(0, counterTargetEnemies.Count)];
		}
		m_CounterModel.AttackTarget = m_CounterModelTarget;
		DebugLog.Log("Try start Counter!");
		if (m_CounterModel.IsStunned || m_CounterModel.AttackTarget == null || !m_CounterModel.IsParticipating || !m_CounterModel.AttackTarget.IsParticipating)
		{
			DebugLog.Log("Counter invalid!");
			m_CounterModel.DamageModifier = 1f;
			m_CounterAttack = false;
			m_CounterModel.AttackTarget = cachedTarget;
			m_RetargetDeadCounterModel = false;
			m_CounterModel = null;
			m_CounterModelTarget = null;
			yield break;
		}
		DebugLog.Log("Counter valid!");
		VisualEffectSetting setting = null;
		if (DIContainerLogic.GetVisualEffectsBalancing().TryGetVisualEffectSetting("BonusAttack", out setting))
		{
			DIContainerLogic.GetBattleService().SpawnVisualEffects(VisualEffectSpawnTiming.Triggered, setting, new List<ICombatant> { m_CounterModel.AttackTarget }, m_CounterModel, false);
		}
		yield return new WaitForSeconds(PlayGoToFocusPosition());
		if (m_CounterModel.AttackTarget != m_CounterModelTarget)
		{
			cachedTarget = m_CounterModel.AttackTarget;
			m_CounterModel.AttackTarget = m_CounterModelTarget;
		}
		if (m_AssetController)
		{
			m_AssetController.m_BoneAnimation.UnregisterUserTriggerDelegate(m_CounterSkillToDo.BoneAnimationUserTrigger);
			m_AssetController.m_BoneAnimation.RegisterUserTriggerDelegate(m_CounterSkillToDo.BoneAnimationUserTrigger);
		}
		Ammo.OnSkillStarted(m_Model, m_CounterSkillToDo);
		yield return StartCoroutine(m_CounterSkillToDo.DoAction(m_BattleMgr.Model, m_Model, m_CounterModel.AttackTarget));
		HypeBonus.Consume(m_Model);
		var kegWait = ABH.GameDatas.Battle.Skills.IncreaseDamagePerTurnThenExplode.OnSkillFinished(m_BattleMgr.Model, m_Model);
		if (kegWait > 0f)
		{
			yield return new WaitForSeconds(kegWait);
		}
		BattleEffectGameData chargeEffect = null;
		if (m_CounterModel.CurrrentEffects != null && m_CounterModel.CurrrentEffects.TryGetValue("Charge_" + m_CounterSkillToDo.Model.Balancing.AssetId, out chargeEffect) && chargeEffect.GetTurnsLeft() == m_CounterSkillToDo.GetChargeDuration())
		{
			m_SkillToDo = m_CounterSkillToDo;
			cachedTarget = m_CounterModel.AttackTarget;
			if (m_CounterSkillToDo.EvaluateCharge(m_BattleMgr.Model, m_Model, new List<ICombatant> { m_CounterModel.AttackTarget }, null))
			{
				yield return new WaitForSeconds(DIContainerLogic.GetPacingBalancing().TimeForPigToChooseTargetAndDoSkillInSec);
			}
		}
		if (m_AssetController)
		{
			m_AssetController.m_BoneAnimation.UnregisterUserTriggerDelegate(m_CounterSkillToDo.BoneAnimationUserTrigger);
		}
		yield return new WaitForSeconds(DIContainerLogic.GetPacingBalancing().TimeForShowDamageAndReturnToBasePosInSec);
		if (m_CounterModel != null)
		{
			m_CounterModel.DamageModifier = 1f;
		}
		if (!m_Model.IsParticipating)
		{
			m_CounterAttack = false;
			m_CounterModelTarget = null;
			m_CounterModel.AttackTarget = cachedTarget;
			yield break;
		}
		if (m_Model.CombatantFaction == Faction.Birds && m_BattleMgr.m_BirdTurnStarted)
		{
			yield return new WaitForSeconds(PlayGoToFocusPosition() * DIContainerLogic.GetPacingBalancing().WaitFactorForReturnToBasePos);
		}
		else
		{
			yield return new WaitForSeconds(PlayGoToBasePosition() * DIContainerLogic.GetPacingBalancing().WaitFactorForReturnToBasePos);
		}
		if (targetSheltered != null)
		{
			yield return new WaitForSeconds(DIContainerLogic.GetPacingBalancing().TimeAfterSheltering);
			targetSheltered.CombatantView.PlayGoToBasePosition();
			m_Model.AttackTarget.CombatantView.PlayGoToBasePosition();
			targetSheltered = null;
		}
		m_CounterAttack = false;
		if (m_CounterModel != null && m_CounterModel.AttackTarget == m_CounterModelTarget)
		{
			m_CounterModel.AttackTarget = cachedTarget;
		}
		m_CounterModelTarget = null;
	}

	public virtual void DisableGlow()
	{
	}

	public void ShowScore(int score)
	{
		if (score != 0)
		{
			DebugLog.Log("Show score for " + m_Model.CombatantName + ": " + score);
			var scorePopup = UnityEngine.Object.Instantiate(m_ScorePopup);
			scorePopup.transform.position = m_CachedTransform.position + Vector3.Scale(m_AssetController.CombatTextPosition, m_AssetController.transform.localScale);
			scorePopup.ShowScore(score, m_BattleMgr.Model, GetComponentInChildren<CharacterHealthBar>(), m_Model.CombatantFaction);
		}
	}

	public void ToggleReviveme(bool show)
	{
		if (!m_BattleMgr.Model.IsPvP && m_InstantiatedReviveMe != null)
		{
			m_InstantiatedReviveMe.SetActive(true);
			if (show)
			{
				m_InstantiatedReviveMe.PlayAnimationOrAnimatorState("ReviveIndicator_Show");
			}
			if (!show)
			{
				m_InstantiatedReviveMe.PlayAnimationOrAnimatorState("ReviveIndicator_Hide");
			}
		}
	}

	public void CleanBlessingsWithDelay(float delay)
	{
		StartCoroutine(CleanBlessingsWithDelayCoroutine(delay));
	}

	public void CleanCursesWithDelay(float delay)
	{
		StartCoroutine(CleanCursesWithDelayCoroutine(delay));
	}

	private IEnumerator CleanBlessingsWithDelayCoroutine(float delay)
	{
		yield return new WaitForSeconds(delay);
		DIContainerLogic.GetBattleService().RemoveBattleEffects(GetModel(), SkillEffectTypes.Blessing, true);
	}

	private IEnumerator CleanCursesWithDelayCoroutine(float delay)
	{
		yield return new WaitForSeconds(delay);
		DIContainerLogic.GetBattleService().RemoveBattleEffects(GetModel(), SkillEffectTypes.Curse, true);
	}

	public virtual void UpdateHealthBar()
	{
	}

	public void GrowCharacter(float growValue)
	{
		if (m_AssetController != null && m_AssetController.gameObject.GetComponent<ScaleController>() != null)
		{
			m_AssetController.gameObject.GetComponent<ScaleController>().m_BaseScale += m_StartSize * growValue;
		}
	}
	
	public void PlayHideAnimation()
	{
		if (m_AssetController)
		{
			m_AssetController.PlayHideAnimation();
			m_hidden = true;
		}
	}
}
