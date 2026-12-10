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
using UnityEngine;

public abstract class BattleMgrBase : MonoBehaviour
{
	[SerializeField]
	private BossSlot[] m_BossSlot;

	[SerializeField]
	private GameObject m_TinkerBossIntroPig;

	[SerializeField]
	private GameObject m_KrakenBossIntroPig;

	[SerializeField]
	private GameObject m_WarcryPrefab;

	private bool m_apocalypseTriggered;
	
	protected BattleGameData m_Model;

	public bool PlacedCharactersAtLeastOnce;

	[HideInInspector]
	public BattleUIStateMgr m_BattleUI;

	[HideInInspector]
	public BattlePausedPopup m_BattlePaused;

	[HideInInspector]
	public bool WaveEnded;

	public Transform m_BattlegroundCenterPosition;

	public Transform m_BirdCenterPosition;

	public Transform m_PigCenterPosition;

	public Transform m_UpperBorder;

	public Transform m_BirdBannerPosition;

	public Transform m_PigBannerPosition;

	public Transform m_BirdFocusPosition;

	public Transform m_PigFocusPosition;

	public Transform m_BattleSetup;

	public Transform m_BattleArea;

	public Transform m_BattleAreaPositioning;

	public Func<IEnumerator> m_CurrentSummonAction;

	// Scripted sequence played during a wave change (BattleMgr.SetupNextWave); any stage may be null.
	public class WaveClearedInterlude
	{
		// Runs to completion before the birds cheer.
		public Func<IEnumerator> BeforeCheer;

		// Runs alongside the birds' cheer; the wave change waits for it.
		public Func<IEnumerator> DuringCheer;

		// Runs alongside the birds walking off to the next scenery; the camera waits for it.
		public Func<IEnumerator> DuringBirdsLeave;
	}

	// Keyed by the index of the wave that was just cleared; each interlude plays once.
	public readonly Dictionary<int, WaveClearedInterlude> m_WaveClearedInterludes = new Dictionary<int, WaveClearedInterlude>();

	public GameObject m_CameraAnimationRoot;

	public GameObject m_ScreenFxRoot;

	public CharacterControllerBattleGroundBase m_CharacterControllerBattlegroundPrefab;

	public float m_StartPosOffset = 500f;

	public bool m_blocked;

	// While > 0, BattleMgr holds every turn at its stage-progress check (no timeout, unlike m_blocked),
	// so a mid-turn scripted sequence can finish before the battle moves on.
	[NonSerialized]
	public int m_ScriptedSequenceLocks;

	public bool m_HorizontalPositioning;

	public float m_PlaneDegree = 30f;

	public CharacterControllerBattleGroundBase m_DraggedCharacter;

	public bool m_ShowRevivePopup;

	public bool m_HasRevived;

	public float m_ShowRevivePopupTimeLeft;

	public bool m_HasConsumables;

	public bool m_BirdTurnStarted;

	private bool m_AutoBattle;

	private BossSlot m_correctBossSlot;

	public bool m_bonusXpGained;

	public bool m_IsRagedBlocked;

	public bool m_IsInShopForRevive;

	public bool m_ForcedCheckProgress;

	public bool m_LockControlHUDs;

	public bool m_BattleMainLoopDone;

	public List<GameObject> m_CharacterInteractionBlockedItems = new List<GameObject>();

	public CharacterControlHUD m_CurrentControlHUD;

	public GlowController m_CurrentGlow;

	public GameObject m_CurrentConsumableControlHUDRoot;

	public Camera m_SceneryCamera;

	public Camera m_InterfaceCamera;

	protected bool m_Ended;

	public ScaleMgr m_ScaleMgr;

	public Queue<string> actingCharacters = new Queue<string>();

	public CharacterAssetController m_IllusionistCopy;

	public ICombatant m_CurrentOriginal;

	public float m_IllusionistDamageFactor;

	public ICombatant m_IllusionistCombatant;

	private bool m_lockDragVisualizationByCode;

	private bool m_IsConsumableUsePossible;

	protected bool m_isAutoBattleUnlocked;

	public BattleGameData Model
	{
		get
		{
			return m_Model;
		}
	}

	public bool AutoBattle
	{
		get
		{
			return m_AutoBattle;
		}
		set
		{
			if (!DIContainerInfrastructure.TutorialMgr.IsCurrentlyLocked && m_isAutoBattleUnlocked)
			{
				m_AutoBattle = value;
			}
			else
			{
				m_AutoBattle = false;
			}
		}
	}

	public bool RestedBonus
	{
		get
		{
			return false;
		}
	}

	public bool LockDragVisualizationByCode
	{
		get
		{
			return m_lockDragVisualizationByCode;
		}
		set
		{
			if (this.DragVisualizationLocked != null)
			{
				this.DragVisualizationLocked(value);
			}
			m_lockDragVisualizationByCode = value;
		}
	}

	public bool CounterRunning
	{
		get
		{
			return Model.m_CombatantsByInitiative.Any(c => c.IsParticipating && c.CombatantView != null && c.CombatantView.m_CounterAttack);
		}
	}

	public bool IsConsumableUsePossible
	{
		get
		{
			return m_HasConsumables && m_IsConsumableUsePossible && !m_Model.IsPvP;
		}
		set
		{
			m_IsConsumableUsePossible = value;
		}
	}

	public bool IsRagemeterUsePossible
	{
		get
		{
			if (m_IsConsumableUsePossible)
			{
				return true;
			}
			// A bird playing its action blocks consumables, but the chili stays draggable: a drop on a waiting bird queues
			// its rage skill behind the running action, like any other command.
			return AnyCharacterIsActingOrInQueue() && !AutoBattle && !m_BattleMainLoopDone && !WaveEnded && !IsBattleEnded() && !DIContainerInfrastructure.TutorialMgr.IsCurrentlyLocked;
		}
	}

	// Set by BattleMgr.Awake when this battle is a bird unlock tutorial (BirdUnlockSequence): no pause, no auto battle.
	[NonSerialized]
	public BirdUnlockSequence m_BirdUnlock;

	private bool m_PausePossible;

	public bool IsPausePossible
	{
		get
		{
			return m_PausePossible && m_BirdUnlock == null;
		}
		set
		{
			m_PausePossible = value;
		}
	}

	public bool IsAutoBattlePossible
	{
		get
		{
			return !DIContainerInfrastructure.TutorialMgr.IsCurrentlyLocked && IsPausePossible && m_isAutoBattleUnlocked && !Model.IsPvP;
		}
	}

	[method: MethodImpl(32)]
	public event Action<bool> DragVisualizationLocked;

	public bool CharacterIsActing(string nameId)
	{
		if (!CounterRunning && (actingCharacters == null || actingCharacters.Count <= 0))
		{
			return false;
		}
		return CounterRunning || actingCharacters.Peek() == nameId;
	}

	public bool CounterIsRunning()
	{
		return CounterRunning;
	}

	public bool CharacterIsActingOrInQueue(string nameId)
	{
		return CounterRunning || (actingCharacters != null && actingCharacters.Contains(nameId));
	}

	protected virtual IEnumerator SetupInitialPositions()
	{
		var pigCount = m_Model.m_CombatantsPerFaction.ContainsKey(Faction.Pigs) ? m_Model.m_CombatantsPerFaction[Faction.Pigs].Count : 0;
		var maxDistance = 300f;
		var startPos = maxDistance / 2f;
		var offsetPos = maxDistance / (float)pigCount;
		yield return StartCoroutine(PlaceCharacter(m_BirdCenterPosition, Faction.Birds));
		yield return StartCoroutine(PlaceCharacter(m_PigCenterPosition, Faction.Pigs));
		SwapCrystalDirector.For(this).OnWavePigsPlaced();
		var summedEnterDelay = (float)m_Model.m_CombatantsByInitiative.Count * DIContainerLogic.GetPacingBalancing().PerCombatantEnterDelay + DIContainerLogic.GetPacingBalancing().BaseBattleEnterDelay;
		StartCoroutine(EnterCombatants());
		yield return new WaitForSeconds(summedEnterDelay);
		SpawnHealthBars();
		yield return new WaitForSeconds(DIContainerLogic.GetPacingBalancing().AfterEnterBattleGroundDelay - summedEnterDelay);
	}

	public void SpawnHealthBars()
	{
		for (var i = 0; i < m_Model.m_CombatantsByInitiative.Count; i++)
		{
			m_Model.m_CombatantsByInitiative[i].CombatantView.SpawnHealthBar();
		}
	}

	public bool IsBattleEnded()
	{
		var faction = DIContainerLogic.GetBattleService().EvaluateVictoryCondition(Model);
		return faction != Faction.None;
	}

	public void ReviveAllBirds()
	{
		m_HasRevived = true;
		m_Ended = false;
		IsPausePossible = true;
		var list = Model.m_CombatantsPerFaction[Faction.Birds];
		for (var i = 0; i < list.Count; i++)
		{
			var combatant = list[i];
			combatant.CombatantView.gameObject.SetActive(true);
			combatant.ActedThisTurn = false;
			combatant.CombatantView.m_IsWaitingForInput = true;
			combatant.CombatantView.ReviveCombatant(combatant, 100f);
		}
		for (var j = 0; j < Model.m_CombatantsPerFaction[Faction.Pigs].Count; j++)
		{
			var combatant2 = Model.m_CombatantsPerFaction[Faction.Pigs][j];
			combatant2.ActedThisTurn = false;
			combatant2.StartedHisTurn = false;
			combatant2.CombatantView.PlayGoToBasePosition();
		}
		DIContainerLogic.GetBattleService().ClearInitiative(Model);
		StartCoroutine(PlaceCharacter(m_BirdCenterPosition, Faction.Birds));
		Model.m_BattleEndData.m_ReviveUsed++;
		for (var k = 0; k < list.Count; k++)
		{
			var combatant3 = list[k];
			combatant3.CombatantView.SpawnHealthBar();
			
			BattleEffectGameData koCharge = null;
			if (m_Model.IsPvP && combatant3.CurrrentEffects != null && combatant3.CurrrentEffects.TryGetValue("Charge_KnockedOut", out koCharge))
			{
				koCharge.RemoveEffect();
			}
			
			if (combatant3 is BannerCombatant)
			{
				combatant3.CombatantView.PlayIdle();
			}
			
			if (m_Model.m_SponsoredEnvironmentalEffect != null)
			{
				m_Model.m_SponsoredEnvironmentalEffect.GenerateSkillBattleData().DoActionInstant(m_Model, combatant3, combatant3);
			}
		}
		if (DIContainerLogic.InventoryService.GetItemValue(m_Model.m_ControllerInventory, "xp_multiplier_consumable_01") > 0)
		{
			VisualEffectSetting setting = null;
			var ident = "Consumable_XP";
			if (DIContainerLogic.GetVisualEffectsBalancing().TryGetVisualEffectSetting(ident, out setting))
			{
				DebugLog.Log("Try to instantiate XP doubler effect");
				StartCoroutine(DelayedInstantiateXPEffect(list, setting));
			}
		}
		m_ShowRevivePopup = false;
	}

	public void ReviveBird(ICombatant bird)
	{
		IsPausePossible = true;
		bird.CombatantView.gameObject.SetActive(true);
		bird.CombatantView.ReviveCombatant(bird, 100f);
		bird.KnockOutOnDefeat = true;
		StartCoroutine(StartCombatantTurnImmeadiatly(bird));
		StartCoroutine(PlaceCharacter(m_BirdCenterPosition, Faction.Birds));
		Model.m_BattleEndData.m_ReviveUsed++;
		bird.CombatantView.SpawnHealthBar();
		if (DIContainerLogic.InventoryService.GetItemValue(m_Model.m_ControllerInventory, "xp_multiplier_consumable_01") > 0)
		{
			VisualEffectSetting setting = null;
			var ident = "Consumable_XP";
			if (DIContainerLogic.GetVisualEffectsBalancing().TryGetVisualEffectSetting(ident, out setting))
			{
				DebugLog.Log("Try to instantiate XP doubler effect");
				StartCoroutine(DelayedInstantiateXPEffect(new List<ICombatant> { bird }, setting));
			}
		}
	}

	private IEnumerator DelayedInstantiateXPEffect(List<ICombatant> allBirds, VisualEffectSetting setting)
	{
		yield return new WaitForSeconds(0.3f);
		StartCoroutine(InstantiateEffects(allBirds.FirstOrDefault(), setting.VisualEffects[1], setting, allBirds, false));
	}

	public IEnumerator QueueOrExecuteCharacterAction(string characterId, IEnumerator actionToContiniue, bool autoBattle)
	{
		if (!actingCharacters.Contains(characterId))
		{
			actingCharacters.Enqueue(characterId);
			IsConsumableUsePossible = false;
			DebugLog.Log("Try to start turn! " + characterId);
			if (CounterRunning || (actingCharacters.Count > 0 && actingCharacters.Peek() != characterId))
			{
				DebugLog.Log("Other Character is acting: " + actingCharacters.Peek());
			}
			while (CounterRunning || (actingCharacters.Count > 0 && actingCharacters.Peek() != characterId))
			{
				yield return new WaitForEndOfFrame();
			}
			if (!m_Model.m_CombatantsPerFaction[Faction.Birds].First(c => c.CombatantNameId == characterId).IsParticipating)
			{
				yield break;
			}
			yield return StartCoroutine(actionToContiniue);
			var dequeuedCharacter = string.Empty;
			if (actingCharacters.Count > 0)
			{
				dequeuedCharacter = actingCharacters.Dequeue();
			}
			if (actingCharacters.Count == 0 && CanCharactersAct(1, dequeuedCharacter))
			{
				IsConsumableUsePossible = true;
			}
		}
		else
		{
			DebugLog.Error("Character " + characterId + " is already in the queue");
		}
	}

	public bool CanCharactersAct(int count, string dequeuedCharacter)
	{
		return Model.m_CombatantsByInitiative.Count(c => c.CombatantNameId != dequeuedCharacter && c.IsParticipating && c.CombatantFaction == Faction.Birds && !c.ActedThisTurn) >= count;
	}

	public virtual IEnumerator PlaceCharacterBoss(Transform centerTransform, Vector3 offset, bool firstSpawn)
	{
		if (offset == Vector3.zero && m_correctBossSlot != null)
		{
			offset = m_correctBossSlot.GetComponentInChildren<BossAssetController>().m_SpawnOffset;
		}
		var scaleMgr = base.transform.GetComponentInChildren<ScaleMgr>();
		var factionCombatants = m_Model.m_CombatantsPerFaction[Faction.Pigs].Where(c => c.IsParticipating || c.IsKnockedOut).ToList();
		var combatantCount = factionCombatants.Count;
		var m_Characters = new List<CharacterControllerBattleGroundBase>();
		for (var i = 0; i < combatantCount; i++)
		{
			if (factionCombatants[i].CombatantView != null)
			{
				factionCombatants[i].CombatantView.m_AlreadyPlaced = true;
				m_Characters.Add(factionCombatants[i].CombatantView);
				continue;
			}
			var ccontr = UnityEngine.Object.Instantiate(m_CharacterControllerBattlegroundPrefab, centerTransform.position, Quaternion.identity) as CharacterControllerBattleGroundBase;
			ccontr.transform.parent = m_BattleArea;
			ccontr.SetModel(factionCombatants[i], this);
			UnityHelper.SetLayerRecusively(ccontr.gameObject, LayerMask.NameToLayer("Scenery"));
			ccontr.PlayIdle();
			yield return new WaitForEndOfFrame();
			ccontr.gameObject.SetActive(false);
			m_Characters.Add(ccontr);
		}
		factionCombatants = factionCombatants.OrderByDescending(c => c is BossCombatant).ToList();
		foreach (var character in factionCombatants)
		{
			if (character.CombatantView.gameObject.activeSelf)
			{
				continue;
			}
			character.CombatantView.gameObject.SetActive(true);
			character.CombatantView.SetModel(character, this);
			if (character is BossCombatant)
			{
				Transform BossPositionTransform = null;
				var bossSlot = m_BossSlot;
				foreach (var child in bossSlot)
				{
					if (child.transform.name == character.CharacterModel.AssetName)
					{
						m_correctBossSlot = child;
						BossPositionTransform = child.transform;
						break;
					}
				}
				if (BossPositionTransform != null)
				{
					character.CombatantView.transform.parent = BossPositionTransform;
					character.CombatantView.transform.localPosition = new Vector3(600f, 0f, 0f);
				}
				continue;
			}
			var freeSlot = false;
			if (m_correctBossSlot == null)
			{
				UnityEngine.Object.Destroy(character.CombatantView.gameObject);
				yield break;
			}
			foreach (var slot in m_correctBossSlot.m_MinionSlots)
			{
				if (slot.childCount == 0)
				{
					character.CombatantView.transform.parent = slot;
					if (m_correctBossSlot.GetComponentInChildren<BossAssetController>().m_ImmovableMinions)
					{
						character.CombatantView.transform.localPosition = Vector3.zero;
						character.CombatantView.m_minSpawnDelay = firstSpawn ? 1f : 0f;
						character.CombatantView.m_maxSpawnDelay = firstSpawn ? 3f : 0f;
						character.CombatantView.PlayHideAnimation();
					}
					else
					{
						character.CombatantView.transform.position = centerTransform.position + offset;
					}
					character.CombatantView.SetCachedUnfocusedPos(slot.position);
					freeSlot = true;
					break;
				}
			}
			if (freeSlot)
			{
				continue;
			}
			m_correctBossSlot.transform.GetChild(0).GetComponentInChildren<BossAssetController>().PlayMournAnim();
			m_Model.m_CombatantsPerFaction[character.CombatantFaction].Remove(character);
			UnityEngine.Object.Destroy(character.CombatantView.gameObject);
			yield break;
		}
		yield return new WaitForEndOfFrame();
		foreach (var factionCombatant in factionCombatants)
		{
			factionCombatant.CombatantView.m_StartPositionY = factionCombatant.CombatantView.CachedUnfocusedPos.z;
		}
		var newOrder = factionCombatants.OrderByDescending(c => c.CombatantView.m_StartPositionY).ToList();
		DIContainerLogic.GetBattleService().ReplaceInitiative(Model, newOrder, Faction.Pigs);
		DIContainerLogic.GetBattleService().ReSetCurrentInitiative(Model);
		var player = DIContainerInfrastructure.GetCurrentPlayer();
		if (player.Data.BossIntrosPlayed == null)
		{
			player.Data.BossIntrosPlayed = new List<string>();
		}
		if (!player.Data.BossIntrosPlayed.Contains(m_correctBossSlot.name))
		{
			player.Data.BossIntrosPlayed.Add(m_correctBossSlot.name);
			yield return StartCoroutine(PlayBossIntro(m_correctBossSlot.name));
		}
		yield return new WaitForSeconds(1f);
		PlacedCharactersAtLeastOnce = true;
		player.SavePlayerData();
	}

	public virtual IEnumerator PlaceCharacter(Transform centerTransform, Faction faction)
	{
		// Swap crystals never participate but still take a formation slot (and get an initiative from it). Once placed they
		// stay put: re-spacing still reserves a slot for them, and the pig given the spot nearest the crystal takes that slot.
		// During Porky's Duel this lays out the rest of the cast only; the two duelists keep their slots.
		var duel = DuelDirector.Find(this);
		var members = duel != null && duel.IsActive ? duel.FormationMembers(faction) : m_Model.m_CombatantsPerFaction[faction];
		var factionCombatants = members.Where(c => c.IsParticipating || (c is PigCombatant && c.IsKnockedOut) || c is SwapCrystalCombatant).ToList();
		var fixedCrystalSpots = factionCombatants.Where(c => c is SwapCrystalCombatant && c.CombatantView != null).ToDictionary(c => c, c => c.CombatantView.CachedUnfocusedPos);
		for (var i = 0; i < factionCombatants.Count; i++)
		{
			var comb = factionCombatants[i];
			if (comb is BossCombatant)
			{
				yield return StartCoroutine(PlaceCharacterBoss(centerTransform, Vector3.zero, true));
				yield break;
			}
		}
		var scaleMgr = base.transform.GetComponentInChildren<ScaleMgr>();
		var combatantCount = factionCombatants.Count;
		var m_Characters = new List<CharacterControllerBattleGroundBase>();
		var m_CharactersPerRow = new List<List<CharacterControllerBattleGroundBase>>();
		var m_Rows = new List<List<Rect>>();
		var m_SecondRow = new List<CharacterControllerBattleGroundBase>();
		var cc = centerTransform.GetComponent<ContainerControl>();
		var size = new Vector2(cc.m_Size.x, cc.m_Size.y);
		var planeDegree = Vector2.Angle(to: new Vector2(scaleMgr.m_Near_z_Border, scaleMgr.m_Far_z_Border).normalized, from: Vector2.up) + 45f;
		DebugLog.Log("Plane Degree: " + planeDegree);
		var sizeDiff = new Vector3(size.x, size.y) - Quaternion.Euler(0f - planeDegree, 0f, 0f) * size;
		size += new Vector2(sizeDiff.x, sizeDiff.y);
		var maxDistance = size.y;
		var maxShift = size.x;
		for (var k = 0; k < combatantCount; k++)
		{
			if (factionCombatants[k].CombatantView != null)
			{
				factionCombatants[k].CombatantView.m_AlreadyPlaced = true;
				m_Characters.Add(factionCombatants[k].CombatantView);
				continue;
			}
			var ccontr = UnityEngine.Object.Instantiate(m_CharacterControllerBattlegroundPrefab, centerTransform.position, Quaternion.identity) as CharacterControllerBattleGroundBase;
			ccontr.transform.parent = m_BattleArea;
			ccontr.SetModel(factionCombatants[k], this);
			UnityHelper.SetLayerRecusively(ccontr.gameObject, LayerMask.NameToLayer("Scenery"));
			ccontr.gameObject.SetActive(false);
			m_Characters.Add(ccontr);
		}
		yield return new WaitForEndOfFrame();
		var row = 0;
		var minOffset = 50f;
		var m_RowBounds = new List<Vector3>();
		if (Model.IsPvP)
		{
			switch (combatantCount)
			{
			case 4:
			{
				var ccontr5 = m_Characters[0];
				var ccontr8 = m_Characters[1];
				var ccontr10 = m_Characters[2];
				var cbanner = m_Characters[3];
				m_Rows.Add(new List<Rect>());
				m_Rows.Add(new List<Rect>());
				m_Rows.Add(new List<Rect>());
				m_RowBounds.Add(new Vector3(0f, 0f, 0f));
				m_RowBounds.Add(new Vector3(0f, 0f, 0f));
				m_RowBounds.Add(new Vector3(0f, 0f, 0f));
				m_CharactersPerRow.Add(new List<CharacterControllerBattleGroundBase>());
				m_CharactersPerRow.Add(new List<CharacterControllerBattleGroundBase>());
				m_CharactersPerRow.Add(new List<CharacterControllerBattleGroundBase>());
				m_RowBounds[1] += new Vector3(0f, ccontr5.Size.y, 0f);
				m_RowBounds[1] = new Vector3(Mathf.Max(m_RowBounds[1].x, ccontr5.Size.x), m_RowBounds[1].y, 0f);
				var position3 = new Rect(0f - ccontr5.Extents.x, 0f - (m_RowBounds[1].y - ccontr5.Extents.y + ccontr5.Center.y), ccontr5.Size.x, ccontr5.Size.y);
				m_CharactersPerRow[1].Add(ccontr5);
				m_Rows[1].Add(position3);
				m_RowBounds[0] += new Vector3(0f, ccontr8.Size.y, 0f);
				m_RowBounds[0] = new Vector3(Mathf.Max(m_RowBounds[0].x, ccontr8.Size.x), m_RowBounds[0].y, 0f);
				var position6 = new Rect(0f - ccontr5.Extents.x, 0f - (m_RowBounds[0].y - ccontr8.Extents.y + ccontr8.Center.y), ccontr8.Size.x, ccontr8.Size.y);
				m_CharactersPerRow[0].Add(ccontr8);
				m_Rows[0].Add(position6);
				m_RowBounds[1] += new Vector3(0f, ccontr10.Size.y, 0f);
				m_RowBounds[1] = new Vector3(Mathf.Max(m_RowBounds[1].x, ccontr10.Size.x), m_RowBounds[1].y, 0f);
				var position10 = new Rect(0f - ccontr5.Extents.x, 0f - (m_RowBounds[1].y - ccontr10.Extents.y + ccontr10.Center.y), ccontr10.Size.x, ccontr10.Size.y);
				m_CharactersPerRow[1].Add(ccontr10);
				m_Rows[1].Add(position10);
				m_RowBounds[2] += new Vector3(0f, cbanner.Size.y, 0f);
				m_RowBounds[2] = new Vector3(Mathf.Max(m_RowBounds[2].x, cbanner.Size.x), m_RowBounds[2].y, 0f);
				var position11 = new Rect(0f - cbanner.Extents.x, 0f - (m_RowBounds[2].y - cbanner.Extents.y + cbanner.Center.y), cbanner.Size.x, cbanner.Size.y);
				m_CharactersPerRow[2].Add(cbanner);
				m_Rows[2].Add(position11);
				break;
			}
			case 3:
			{
				var ccontr4 = m_Characters[0];
				var ccontr7 = m_Characters[1];
				var cBanner2 = m_Characters[2];
				m_Rows.Add(new List<Rect>());
				m_Rows.Add(new List<Rect>());
				m_RowBounds.Add(new Vector3(0f, 0f, 0f));
				m_RowBounds.Add(new Vector3(0f, 0f, 0f));
				m_CharactersPerRow.Add(new List<CharacterControllerBattleGroundBase>());
				m_CharactersPerRow.Add(new List<CharacterControllerBattleGroundBase>());
				m_RowBounds[0] += new Vector3(0f, ccontr4.Size.y, 0f);
				m_RowBounds[0] = new Vector3(Mathf.Max(m_RowBounds[0].x, ccontr4.Size.x), m_RowBounds[0].y, 0f);
				var position2 = new Rect(0f - ccontr4.Extents.x, 0f - (m_RowBounds[0].y - ccontr4.Extents.y + ccontr4.Center.y), ccontr4.Size.x, ccontr4.Size.y);
				m_CharactersPerRow[0].Add(ccontr4);
				m_Rows[0].Add(position2);
				m_RowBounds[0] += new Vector3(0f, ccontr7.Size.y, 0f);
				m_RowBounds[0] = new Vector3(Mathf.Max(m_RowBounds[0].x, ccontr7.Size.x), m_RowBounds[0].y, 0f);
				var position5 = new Rect(0f - ccontr4.Extents.x, 0f - (m_RowBounds[0].y - ccontr7.Extents.y + ccontr7.Center.y), ccontr7.Size.x, ccontr7.Size.y);
				m_CharactersPerRow[0].Add(ccontr7);
				m_Rows[0].Add(position5);
				m_RowBounds[1] += new Vector3(0f, cBanner2.Size.y, 0f);
				m_RowBounds[1] = new Vector3(Mathf.Max(m_RowBounds[1].x, cBanner2.Size.x), m_RowBounds[1].y, 0f);
				var position9 = new Rect(0f - ccontr4.Extents.x, 0f - (m_RowBounds[1].y - cBanner2.Extents.y + cBanner2.Center.y), cBanner2.Size.x, cBanner2.Size.y);
				m_CharactersPerRow[1].Add(cBanner2);
				m_Rows[1].Add(position9);
				break;
			}
			default:
			{
				var ccontr3 = m_Characters[0];
				var cBanner = m_Characters[1];
				m_Rows.Add(new List<Rect>());
				m_Rows.Add(new List<Rect>());
				m_RowBounds.Add(new Vector3(0f, 0f, 0f));
				m_RowBounds.Add(new Vector3(0f, 0f, 0f));
				m_CharactersPerRow.Add(new List<CharacterControllerBattleGroundBase>());
				m_CharactersPerRow.Add(new List<CharacterControllerBattleGroundBase>());
				m_RowBounds[0] += new Vector3(0f, ccontr3.Size.y, 0f);
				m_RowBounds[0] = new Vector3(Mathf.Max(m_RowBounds[0].x, ccontr3.Size.x), m_RowBounds[0].y, 0f);
				var position = new Rect(0f - ccontr3.Extents.x, 0f - (m_RowBounds[0].y - ccontr3.Extents.y + ccontr3.Center.y), ccontr3.Size.x, ccontr3.Size.y);
				m_CharactersPerRow[0].Add(ccontr3);
				m_Rows[0].Add(position);
				m_RowBounds[1] += new Vector3(0f, cBanner.Size.y, 0f);
				m_RowBounds[1] = new Vector3(Mathf.Max(m_RowBounds[1].x, cBanner.Size.x), m_RowBounds[1].y, 0f);
				var position8 = new Rect(0f - ccontr3.Extents.x, 0f - (m_RowBounds[1].y - cBanner.Extents.y + cBanner.Center.y), cBanner.Size.x, cBanner.Size.y);
				m_CharactersPerRow[1].Add(cBanner);
				m_Rows[1].Add(position8);
				break;
			}
			}
		}
		else if (faction == Faction.Birds && combatantCount == 3)
		{
			var ccontr2 = m_Characters[0];
			var ccontr6 = m_Characters[1];
			var ccontr9 = m_Characters[2];
			m_Rows.Add(new List<Rect>());
			m_Rows.Add(new List<Rect>());
			m_RowBounds.Add(new Vector3(0f, 0f, 0f));
			m_RowBounds.Add(new Vector3(0f, 0f, 0f));
			m_CharactersPerRow.Add(new List<CharacterControllerBattleGroundBase>());
			m_CharactersPerRow.Add(new List<CharacterControllerBattleGroundBase>());
			m_RowBounds[1] += new Vector3(0f, ccontr2.Size.y, 0f);
			m_RowBounds[1] = new Vector3(Mathf.Max(m_RowBounds[1].x, ccontr2.Size.x), m_RowBounds[1].y, 0f);
			var position0 = new Rect(0f - ccontr2.Extents.x, 0f - (m_RowBounds[1].y - ccontr2.Extents.y + ccontr2.Center.y), ccontr2.Size.x, ccontr2.Size.y);
			m_CharactersPerRow[1].Add(ccontr2);
			m_Rows[1].Add(position0);
			m_RowBounds[0] += new Vector3(0f, ccontr6.Size.y, 0f);
			m_RowBounds[0] = new Vector3(Mathf.Max(m_RowBounds[0].x, ccontr6.Size.x), m_RowBounds[0].y, 0f);
			var position4 = new Rect(0f - ccontr2.Extents.x, 0f - (m_RowBounds[0].y - ccontr6.Extents.y + ccontr6.Center.y), ccontr6.Size.x, ccontr6.Size.y);
			m_CharactersPerRow[0].Add(ccontr6);
			m_Rows[0].Add(position4);
			m_RowBounds[1] += new Vector3(0f, ccontr9.Size.y, 0f);
			m_RowBounds[1] = new Vector3(Mathf.Max(m_RowBounds[1].x, ccontr9.Size.x), m_RowBounds[1].y, 0f);
			var position7 = new Rect(0f - ccontr2.Extents.x, 0f - (m_RowBounds[1].y - ccontr9.Extents.y + ccontr9.Center.y), ccontr9.Size.x, ccontr9.Size.y);
			m_CharactersPerRow[1].Add(ccontr9);
			m_Rows[1].Add(position7);
		}
		else if (!CollectForcedRows(m_Characters, m_CharactersPerRow, m_Rows, m_RowBounds))
		{
			CollectExtents(m_Characters, m_CharactersPerRow, m_Rows, maxDistance, row, minOffset, m_RowBounds);
		}
		var offsetPos = maxDistance / (float)combatantCount;
		if (combatantCount >= 3)
		{
			offsetPos = maxDistance / (float)(combatantCount - 1);
		}
		var startPos = maxDistance / 2f;
		var shift = combatantCount > 3;
		var shiftValue = maxShift / 4f;
		var extentsX = 0f;
		for (var i2 = 0; i2 < m_RowBounds.Count; i2++)
		{
			extentsX += m_RowBounds[i2].x;
		}
		var rowDistance = maxShift / (float)m_RowBounds.Count;
		var rowShift = rowDistance * 0.5f * (float)(m_RowBounds.Count - 1);
		var possibleShiftX = Mathf.Max(maxShift - extentsX, 0f) / (float)m_RowBounds.Count;
		float sign = faction != 0 ? 1 : -1;
		for (var iRow = 0; iRow < m_CharactersPerRow.Count; iRow++)
		{
			var ExtentDelta = Mathf.Max(maxDistance - m_RowBounds[iRow].y, 0f);
			var ExtentDeltaPerCharacter = ExtentDelta / (float)(m_CharactersPerRow[iRow].Count + 1);
			DebugLog.Log("ExtentDeltaPerCharacter " + ExtentDeltaPerCharacter);
			for (var j3 = 0; j3 < m_CharactersPerRow[iRow].Count; j3++)
			{
				var character2 = m_CharactersPerRow[iRow][j3];
				character2.m_PlacedRow = iRow;
				var basePos = m_Rows[iRow][j3];
				var extentForThisCharacter = ExtentDeltaPerCharacter * (float)(j3 + 1);
				if (character2.GetModel().IsBanner && m_BirdBannerPosition != null && m_PigBannerPosition != null)
				{
					character2.transform.localPosition = character2.GetModel().CombatantFaction != 0 ? m_PigBannerPosition.localPosition : m_BirdBannerPosition.localPosition;
					DebugLog.Log("Character: " + character2.GetModel().CombatantNameId + " yPos: " + basePos.center.y + " Row: " + row);
					character2.gameObject.SetActive(true);
					character2.SetModel(character2.GetModel(), this);
					continue;
				}
				if (character2.m_AlreadyPlaced)
				{
					var cachedLocalPos = character2.transform.localPosition;
					character2.transform.localPosition = centerTransform.localPosition + (new Vector3(sign * (float)iRow * rowDistance + basePos.center.x + (0f - sign) * rowShift + (!character2.GetModel().IsBanner ? UnityEngine.Random.Range((0f - possibleShiftX) / 2f, possibleShiftX / 2f) : 0f - possibleShiftX), 0f, basePos.center.y + centerTransform.localPosition.z / 2f) - new Vector3(0f, 0f, extentForThisCharacter));
					for (var m = 0; m < iRow; m++)
					{
						if (m_CharactersPerRow[m].Count == m_CharactersPerRow[iRow].Count)
						{
							character2.transform.localPosition = new Vector3(character2.transform.localPosition.x, character2.transform.localPosition.y, character2.transform.localPosition.z - minOffset);
						}
					}
					character2.CachedUnfocusedPos = character2.transform.position - centerTransform.position;
					character2.transform.localPosition = cachedLocalPos;
					continue;
				}
				character2.transform.localPosition += new Vector3(sign * (float)iRow * rowDistance + basePos.center.x + (0f - sign) * rowShift + (!character2.GetModel().IsBanner ? UnityEngine.Random.Range((0f - possibleShiftX) / 2f, possibleShiftX / 2f) : 0f - possibleShiftX), 0f, basePos.center.y + centerTransform.localPosition.z / 2f) - new Vector3(0f, 0f, extentForThisCharacter);
				for (var n = 0; n < iRow; n++)
				{
					if (m_CharactersPerRow[n].Count == m_CharactersPerRow[iRow].Count)
					{
						character2.transform.localPosition = new Vector3(character2.transform.localPosition.x, character2.transform.localPosition.y, character2.transform.localPosition.z - minOffset);
					}
				}
				DebugLog.Log("Character: " + character2.GetModel().CombatantNameId + " yPos: " + basePos.center.y + " Row: " + row);
				character2.gameObject.SetActive(true);
				character2.SetModel(character2.GetModel(), this);
			}
		}
		KeepCrystalSpotsClear(factionCombatants, fixedCrystalSpots, centerTransform);
		var repositioningDelay = 0f;
		for (var l = 0; l < factionCombatants.Count; l++)
		{
			var character = factionCombatants[l];
			var characterTransform = character.CombatantView.transform;
			for (var j2 = 0; j2 < factionCombatants.Count; j2++)
			{
				var comparedCharacter = factionCombatants[j2];
				if (character.CombatantView.m_AlreadyPlaced || comparedCharacter.CombatantView.m_AlreadyPlaced || character == comparedCharacter || !character.IsBanner)
				{
					continue;
				}
				var comparedCharacterTransform = comparedCharacter.CombatantView.transform;
				if (Mathf.Abs(comparedCharacterTransform.localPosition.z - characterTransform.localPosition.z) < 20f)
				{
					DebugLog.Log("Positioning Adjustment due to near between: " + character.CombatantNameId + " and " + comparedCharacter.CombatantNameId);
					var offset = (0f - Mathf.Sign(comparedCharacterTransform.localPosition.z - characterTransform.localPosition.z)) * 20f;
					if (offset == 0f)
					{
						offset = 20f;
					}
					DebugLog.Log("Offset: " + offset);
					character.CombatantView.transform.localPosition = new Vector3(characterTransform.localPosition.x, characterTransform.localPosition.y, characterTransform.localPosition.z + offset);
					character.CombatantView.SetCachedUnfocusedPos(character.CombatantView.transform.position);
				}
			}
			if (character.CombatantView.m_AlreadyPlaced || character.IsBanner)
			{
				repositioningDelay = !character.StartedHisTurn || character.CombatantView.m_SkipFocusThisTurn ? Mathf.Max(character.CombatantView.PlayGoToBasePosition()) : Mathf.Max(repositioningDelay, character.CombatantView.PlayGoToFocusPosition());
			}
			else
			{
				character.CombatantView.m_InitialStartPosOffset = new Vector3(sign * m_StartPosOffset, 0f, 0f);
				character.CombatantView.transform.localPosition += character.CombatantView.m_InitialStartPosOffset;
			}
		}
		if (repositioningDelay > 0f)
		{
			yield return new WaitForSeconds(repositioningDelay);
		}
		yield return new WaitForEndOfFrame();
		for (var j = 0; j < factionCombatants.Count; j++)
		{
			var factionCombatant = factionCombatants[j];
			factionCombatant.CombatantView.m_StartPositionY = factionCombatant.CombatantView.CachedUnfocusedPos.z;
		}
		var newOrder = factionCombatants.OrderByDescending(c => c.CombatantView.m_StartPositionY).ToList();
		DIContainerLogic.GetBattleService().ReplaceInitiative(Model, newOrder, faction);
		PlacedCharactersAtLeastOnce = true;
	}

	// A placed crystal was given a new slot by the layout but stays where it stands. Whichever pig got the slot nearest
	// the crystal's spot swaps it for the crystal's new slot, so no pig ends up in front of or behind the crystal.
	private static void KeepCrystalSpotsClear(List<ICombatant> combatants, Dictionary<ICombatant, Vector3> fixedSpots, Transform centerTransform)
	{
		foreach (var fixedSpot in fixedSpots)
		{
			var crystalView = fixedSpot.Key.CombatantView;
			var freedSlot = crystalView.CachedUnfocusedPos;
			var freedRow = crystalView.m_PlacedRow;
			CharacterControllerBattleGroundBase nearest = null;
			var nearestDistance = Vector3.Distance(freedSlot, fixedSpot.Value);
			foreach (var combatant in combatants)
			{
				if (combatant is SwapCrystalCombatant || combatant.CombatantView == null)
				{
					continue;
				}
				var distance = Vector3.Distance(combatant.CombatantView.CachedUnfocusedPos, fixedSpot.Value);
				if (distance < nearestDistance)
				{
					nearest = combatant.CombatantView;
					nearestDistance = distance;
				}
			}
			crystalView.CachedUnfocusedPos = fixedSpot.Value;
			if (nearest == null)
			{
				continue;
			}
			crystalView.m_PlacedRow = nearest.m_PlacedRow;
			nearest.m_PlacedRow = freedRow;
			nearest.CachedUnfocusedPos = freedSlot;
			if (!nearest.m_AlreadyPlaced)
			{
				// New pigs stand in their slot until PlaceCharacter moves them offscreen to walk in.
				nearest.transform.position = centerTransform.position + freedSlot;
			}
		}
	}

	// Hand-picked formations: when a faction contains a trigger pig, the listed pigs go to the given row and everyone else
	// (including pigs summoned mid-battle) stays in the front row. Rows are not height-limited here.
	private static readonly Dictionary<string, Dictionary<string, int>> ForcedPigRows = new Dictionary<string, Dictionary<string, int>>
	{
		// First Prince Porky encounter (bpart_011): guards in front, rogue leader with Porky and the bird catcher behind.
		{
			"pig_prince_porky_firstencounter",
			new Dictionary<string, int>
			{
				{ "pig_minion_rogue_leader_bird3", 1 },
				{ "pig_prince_porky_firstencounter", 1 },
				{ "pig_minion_bird_catcher_bird3", 1 }
			}
		}
	};

	private static bool CollectForcedRows(List<CharacterControllerBattleGroundBase> m_Characters, List<List<CharacterControllerBattleGroundBase>> m_CharactersPerRow, List<List<Rect>> m_Rows, List<Vector3> m_RowBounds)
	{
		var nameIds = m_Characters.Select(c => c.GetModel().CombatantNameId).ToList();
		var trigger = ForcedPigRows.Keys.FirstOrDefault(nameIds.Contains);
		if (trigger == null)
		{
			return false;
		}
		var forcedRows = ForcedPigRows[trigger];
		var rowCount = forcedRows.Values.Max() + 1;
		for (var r = 0; r < rowCount; r++)
		{
			m_Rows.Add(new List<Rect>());
			m_RowBounds.Add(Vector3.zero);
			m_CharactersPerRow.Add(new List<CharacterControllerBattleGroundBase>());
		}
		for (var i = 0; i < m_Characters.Count; i++)
		{
			var character = m_Characters[i];
			int row;
			if (!forcedRows.TryGetValue(nameIds[i], out row))
			{
				row = 0;
			}
			m_RowBounds[row] += new Vector3(0f, character.Size.y, 0f);
			m_RowBounds[row] = new Vector3(Mathf.Max(m_RowBounds[row].x, character.Size.x), m_RowBounds[row].y, 0f);
			var item = new Rect(0f - character.Extents.x, 0f - (m_RowBounds[row].y - character.Extents.y + character.Center.y), character.Size.x, character.Size.y);
			m_CharactersPerRow[row].Add(character);
			m_Rows[row].Add(item);
		}
		// Drop rows left empty (e.g. every front-row pig defeated) so the remaining rows close up.
		for (var r = m_CharactersPerRow.Count - 1; r >= 0; r--)
		{
			if (m_CharactersPerRow[r].Count == 0)
			{
				m_CharactersPerRow.RemoveAt(r);
				m_Rows.RemoveAt(r);
				m_RowBounds.RemoveAt(r);
			}
		}
		return true;
	}

	private static int CollectExtents(List<CharacterControllerBattleGroundBase> m_Characters, List<List<CharacterControllerBattleGroundBase>> m_CharactersPerRow, List<List<Rect>> m_Rows, float maxDistance, int row, float minOffset, List<Vector3> m_RowBounds)
	{
		for (var i = 0; i < m_Characters.Count; i++)
		{
			var characterControllerBattleGroundBase = m_Characters[i];
			if (m_Rows.Count <= row)
			{
				m_Rows.Add(new List<Rect>());
				m_RowBounds.Add(Vector3.zero);
				m_CharactersPerRow.Add(new List<CharacterControllerBattleGroundBase>());
			}
			if (m_RowBounds[row].y + characterControllerBattleGroundBase.Size.y <= maxDistance)
			{
				m_RowBounds[row] += new Vector3(0f, characterControllerBattleGroundBase.Size.y, 0f);
				m_RowBounds[row] = new Vector3(Mathf.Max(m_RowBounds[row].x, characterControllerBattleGroundBase.Size.x), m_RowBounds[row].y, 0f);
				var item = new Rect(0f - characterControllerBattleGroundBase.Extents.x, 0f - (m_RowBounds[row].y - characterControllerBattleGroundBase.Extents.y + characterControllerBattleGroundBase.Center.y), characterControllerBattleGroundBase.Size.x, characterControllerBattleGroundBase.Size.y);
				DebugLog.Log("Character: " + characterControllerBattleGroundBase.GetModel().CombatantNameId + " " + item.ToString() + " Row: " + row);
				m_CharactersPerRow[row].Add(characterControllerBattleGroundBase);
				m_Rows[row].Add(item);
			}
			else
			{
				row++;
				i--;
			}
		}
		if (m_CharactersPerRow.Count > 2 && m_CharactersPerRow[1].Count > m_CharactersPerRow[2].Count)
		{
			var value = m_CharactersPerRow[1];
			var value2 = m_Rows[1];
			var value3 = m_RowBounds[1];
			m_RowBounds[1] = m_RowBounds[2];
			m_RowBounds[2] = value3;
			m_Rows[1] = m_Rows[2];
			m_Rows[2] = value2;
			m_CharactersPerRow[1] = m_CharactersPerRow[2];
			m_CharactersPerRow[2] = value;
		}
		return row;
	}

	private float NormalizeY(float p, ScaleMgr scaleMgr, float maxDistance)
	{
		return scaleMgr.m_Near_z_Border + (scaleMgr.m_Far_z_Border - scaleMgr.m_Near_z_Border) * p / maxDistance;
	}

	protected void ShiftXPos(bool left, float value, Transform trans)
	{
		if (left)
		{
			trans.Translate(0f - value, 0f, 0f);
		}
		else
		{
			trans.Translate(value, 0f, 0f);
		}
	}

	protected void ShiftYPos(bool left, float value, Transform trans)
	{
		if (left)
		{
			trans.Translate(0f, 0f - value, 0f);
		}
		else
		{
			trans.Translate(0f, value, 0f);
		}
	}

	public virtual void SpawnLootEffects(List<IInventoryItemGameData> pigDefeatedLoot, Vector3 position, Vector3 scale, bool useBonus)
	{
	}

	public virtual IEnumerator SpawnCoin(Vector3 position, Vector3 scale, float delay, bool adv)
	{
		yield break;
	}

	public virtual IEnumerator SpawnExp(Vector3 position, Vector3 scale, float delay, bool adv)
	{
		yield break;
	}

	public virtual IEnumerator SpawnBonus(Vector3 position, Vector3 scale, float delay)
	{
		yield break;
	}

	protected IEnumerator EnterCombatants()
	{
		StartCoroutine(EnterBirds());
		yield return StartCoroutine(EnterPigs());
	}

	public IEnumerator EnterBirds()
	{
		var duration = 0f;
		for (var i = 0; i < m_Model.m_CombatantsByInitiative.Count; i++)
		{
			var cc = m_Model.m_CombatantsByInitiative[i];
			if (cc.CombatantFaction == Faction.Birds && !cc.Entered)
			{
				duration = !cc.StartedHisTurn
					? cc.CombatantView.PlayGoToBasePositionFromStartPosition() 
					: cc.CombatantView.PlayGoToFocusPositionFromStartPosition();
				
				yield return new WaitForSeconds(DIContainerLogic.GetPacingBalancing().PerCombatantEnterDelay);
				cc.Entered = true;

				var bird = cc as BirdCombatant;
				if (bird != null && bird.PassiveSkill != null)
				{
					cc.CombatantView.StartCoroutine(bird.PassiveSkill.DoAction(m_Model, cc, cc));
					cc.IsAttacking = false;
				}

				yield return new WaitForEndOfFrame();
			}
		}
		yield return new WaitForSeconds(duration);
	}

	protected IEnumerator LeaveBirds(bool destroy = true)
	{
		var duration = 0f;
		for (var i = 0; i < m_Model.m_CombatantsByInitiative.Count; i++)
		{
			var cc = m_Model.m_CombatantsByInitiative[i];
			if (cc.CombatantFaction == Faction.Birds)
			{
				cc.Entered = false;
				duration = cc.CombatantView.PlayGoToStartPositionFromBasePosition(destroy);
				yield return new WaitForSeconds(DIContainerLogic.GetPacingBalancing().PerCombatantEnterDelay);
			}
		}
		yield return new WaitForSeconds(duration);
	}

	public IEnumerator EnterPigs(bool useBoss = true, bool usePigs = true, float startDelay = 0f, float speedMultiplier = 1f)
	{
		if (!useBoss && !usePigs)
			yield break;
		
		yield return new WaitForSeconds(startDelay);
		
		for (var i = 0; i < m_Model.m_CombatantsByInitiative.Count; i++)
		{
			var cc = m_Model.m_CombatantsByInitiative[i];
			if (cc.CombatantFaction == Faction.Pigs && 
			    (!(cc is BossCombatant) || useBoss) && 
			    (!(cc is PigCombatant) || usePigs) && 
			    !cc.Entered && 
			    !cc.CombatantView.m_AlreadyPlaced)
			{
				cc.CombatantView.PlayGoToBasePositionFromStartPosition(speedMultiplier);
				yield return new WaitForSeconds(DIContainerLogic.GetPacingBalancing().PerCombatantEnterDelay);
				cc.Entered = true;
			}
		}
	}

	public IEnumerator SpawnPigs()
	{
		for (var i = 0; i < m_Model.m_CombatantsByInitiative.Count; i++)
		{
			var cc = m_Model.m_CombatantsByInitiative[i];
			if (cc.CombatantFaction == Faction.Pigs && !cc.CombatantView.m_AlreadyPlaced)
			{
				cc.CombatantView.transform.position = m_PigCenterPosition.position + cc.CombatantView.CachedUnfocusedPos;
				VisualEffectSetting setting = null;
				var effectName = "PigDefeated_Small";
				if (DIContainerLogic.GetVisualEffectsBalancing().TryGetVisualEffectSetting(effectName, out setting))
				{
					DebugLog.Log("Try to instantiate Pig defeated effect");
					yield return StartCoroutine(InstantiateEffects(cc, setting.VisualEffects[0], setting, new List<ICombatant> { cc }, false));
				}
			}
		}
	}

	public IEnumerator SummonCombatants(List<float> values, Faction combatantFaction, int sourceInitiative, BossAssetController bossController, float enterSpeedMultiplier = 1f)
	{
		var waveBalancing = DIContainerBalancing.Service.GetBalancingData<BattleParticipantTableBalancingData>("environmental_summon_table_" + values[3]);
		var pigList = new List<PigGameData>();
		var summonedList2 = new List<ICombatant>();
		foreach (var entry in waveBalancing.BattleParticipants)
		{
			pigList.Add(new PigGameData(entry.NameId).SetDifficulties(m_Model.GetPlayerLevelForHotSpot(), m_Model.Balancing));
		}
		summonedList2 = DIContainerLogic.GetBattleService().GenerateSummonsWeighted(m_Model.m_CombatantsByInitiative.Where(c => c.CombatantFaction == combatantFaction).ToList(), waveBalancing, m_Model, (int)values[0], DIContainerBalancing.GameConstantsBalancingDataProvider.MaxPigsInBattle);
		sourceInitiative = m_Model.CurrentCombatant.CurrentInitiative;
		foreach (var summon in summonedList2)
		{
			if (!m_Model.m_CombatantsPerFaction.ContainsKey(summon.CombatantFaction))
			{
				m_Model.m_CombatantsPerFaction.Add(summon.CombatantFaction, new List<ICombatant>());
			}
			summon.CurrentInitiative = sourceInitiative + 1;
			m_Model.m_CombatantsPerFaction[summon.CombatantFaction].Add(summon);
			summon.summoningType = SummoningType.Summoned;
		}
		if (bossController == null)
		{
			yield return StartCoroutine(PlaceCharacter(m_PigCenterPosition, Faction.Pigs));
		}
		else
		{
			bossController.PlayPassiveAnim();
			yield return new WaitForSeconds(bossController.m_PassiveAnimationSpawnDelay);
			yield return StartCoroutine(PlaceCharacterBoss(bossController.transform, bossController.m_SpawnOffset, false));
		}
		yield return StartCoroutine(EnterPigs(true, true, 0f, enterSpeedMultiplier));
		foreach (PigCombatant pig in summonedList2)
		{
			if (pig.CombatantView != null && pig.PassiveSkill != null)
			{
				pig.CombatantView.StartCoroutine(pig.PassiveSkill.DoAction(m_Model, pig, pig));
				pig.IsAttacking = false;
			}
		}
		SpawnHealthBars();
	}

	public IEnumerator LeavePigs()
	{
		for (var i = 0; i < m_Model.m_CombatantsByInitiative.Count; i++)
		{
			var cc = m_Model.m_CombatantsByInitiative[i];
			if (cc.CombatantFaction == Faction.Pigs)
			{
				cc.CombatantView.PlayGoToStartPositionFromBasePosition(true);
				yield return new WaitForSeconds(DIContainerLogic.GetPacingBalancing().PerCombatantEnterDelay);
			}
		}
	}

	public virtual void OnCombatantKnockedOut(ICombatant victim)
	{
	}

	public virtual IEnumerator StartCombatantTurnImmeadiatly(ICombatant combatant)
	{
		yield break;
	}

	public virtual void EnterConsumableButton()
	{
	}

	public virtual void LeaveConsumableButton()
	{
	}

	public abstract IEnumerator DoNextStep();

	public bool AnyCharacterIsActingOrInQueue()
	{
		return actingCharacters != null && actingCharacters.Count > 0;
	}

	// Combatant Forge "At the projectile": an effect where a projectile event happened (SkillBattleDataBase.ForgeEvent)
	public void SpawnEffectAt(ICombatant invoker, VisualEffect effect, VisualEffectSetting setting, Vector3 position)
	{
		StartCoroutine(SpawnEffectAtLater(invoker, effect, position));
	}

	private IEnumerator SpawnEffectAtLater(ICombatant invoker, VisualEffect effect, Vector3 position)
	{
		if (effect.DelayInSeconds > 0f)
		{
			yield return new WaitForSeconds(effect.DelayInSeconds);
		}
		if (string.IsNullOrEmpty(effect.PrefabName) || ForgeEffectExtras.IsAfterImages(effect) || ForgeEffectExtras.IsSpriteChange(effect))
		{
			yield break;
		}
		var gameObject = DIContainerInfrastructure.GetBattleEffectAssetProvider().InstantiateObject(effect.PrefabName, m_BattleArea, position, Quaternion.identity);
		if (gameObject == null)
		{
			yield break;
		}
		gameObject.transform.position = position;
		var pigs = invoker != null && invoker.CombatantFaction == Faction.Pigs;
		gameObject.transform.localScale = new Vector3(pigs && !effect.DoNotMirror ? -1f : 1f, 1f, 1f);
		var settings = ForgeEffectExtras.Parse(effect);
		ForgeEffectExtras.ApplyTurn(gameObject, invoker != null ? invoker.CombatantView : null, settings);
		if (settings != null && settings.isText)
		{
			ForgeEffectExtras.ApplyText(gameObject, settings);
		}
	}

	public void InstantiateEffect(ICombatant invoker, VisualEffect effect, VisualEffectSetting setting, List<ICombatant> targets, bool isCurse)
	{
		StartCoroutine(InstantiateEffects(invoker, effect, setting, targets, isCurse));
	}

	private IEnumerator ChangeTimeScale(ICombatant invoker, VisualEffect effect, VisualEffectSetting setting, List<ICombatant> targets = null, bool isCurse = false)
	{
		var elapsedTime2 = 0f;
		var startValue2 = 1f;
		var endValue2 = effect.SlowMotionTimeScale;
		while (elapsedTime2 < effect.InterpolationTime)
		{
			var timePercent2 = elapsedTime2 / effect.InterpolationTime;
			var newScale2 = startValue2 + timePercent2 * (endValue2 - startValue2);
			while (DIContainerInfrastructure.GetCoreStateMgr().m_GameIsPaused)
			{
				yield return new WaitForFixedUpdate();
			}
			DIContainerInfrastructure.TimeScaleMgr.AddTimeScale("slowmotion", newScale2);
			elapsedTime2 += Time.deltaTime / Time.timeScale;
			yield return new WaitForEndOfFrame();
		}
		while (DIContainerInfrastructure.GetCoreStateMgr().m_GameIsPaused)
		{
			yield return new WaitForFixedUpdate();
		}
		Time.timeScale = effect.SlowMotionTimeScale;
		yield return new WaitForSeconds(effect.SlowMotionDuration * Time.timeScale);
		elapsedTime2 = 0f;
		startValue2 = Time.timeScale;
		// Combatant Forge: its own ease back (else the same as the ease in)
		var forgeSlow = ForgeEffectExtras.Parse(effect);
		var easeOut = forgeSlow != null && forgeSlow.easeOut >= 0f ? forgeSlow.easeOut : effect.InterpolationTime;
		endValue2 = 1f;
		while (elapsedTime2 < easeOut)
		{
			var timePercent = elapsedTime2 / easeOut;
			var newScale = startValue2 + timePercent * (endValue2 - startValue2);
			while (DIContainerInfrastructure.GetCoreStateMgr().m_GameIsPaused)
			{
				yield return new WaitForFixedUpdate();
			}
			DIContainerInfrastructure.TimeScaleMgr.AddTimeScale("slowmotion", newScale);
			elapsedTime2 += Time.deltaTime / Time.timeScale;
			yield return new WaitForEndOfFrame();
		}
		while (DIContainerInfrastructure.GetCoreStateMgr().m_GameIsPaused)
		{
			yield return new WaitForEndOfFrame();
		}
		DIContainerInfrastructure.TimeScaleMgr.RemoveTimeScale("slowmotion");
		// Combatant Forge: the skill's effects timed "when slow motion ends"
		if (setting != null && setting.VisualEffects != null)
		{
			foreach (var other in setting.VisualEffects)
			{
				if ((int)other.SpawnTiming == ForgeEffectExtras.TimingSlowMotionEnd && other != effect && (int)other.TargetCombatant != ForgeEffectExtras.TargetProjectile)
				{
					InstantiateEffect(invoker, other, setting, targets ?? new List<ICombatant>(), isCurse);
				}
			}
		}
	}

	public IEnumerator InstantiateEffects(ICombatant invoker, VisualEffect effect, VisualEffectSetting setting, List<ICombatant> targets, bool isCurse)
	{
		if (effect.DelayInSeconds > 0f)
		{
			yield return new WaitForSeconds(effect.DelayInSeconds);
		}
		var targetedCharacters = new List<CharacterControllerBattleGroundBase>();
		switch (effect.TargetCombatant)
		{
		case VisualEffectTargetCombatant.Origin:
			targetedCharacters.Add(invoker.CombatantView);
			break;
		case VisualEffectTargetCombatant.Target:
			if (targets != null)
			{
				for (var j = 0; j < targets.Count; j++)
				{
					var target = targets[j];
					targetedCharacters.Add(target.CombatantView);
				}
			}
			break;
		case VisualEffectTargetCombatant.OriginArea:
			InstantiateEffectOnArea(invoker, effect, setting, invoker.CombatantFaction);
			break;
		case VisualEffectTargetCombatant.TargetArea:
			// A melee attack on an ImmunityToMelee combatant has no targets left
			if (targets.Count > 0)
			{
				InstantiateEffectOnArea(invoker, effect, setting, targets.FirstOrDefault().CombatantFaction);
			}
			break;
		case VisualEffectTargetCombatant.CenterArea:
			InstantiateEffectOnArea(invoker, effect, setting, Faction.None);
			break;
		case VisualEffectTargetCombatant.GlobalCamera:
		{
			// Combatant Forge: a camera shake with its own strength, length, speed and direction
			var forgeShake = ForgeEffectExtras.Parse(effect);
			if (forgeShake != null && forgeShake.shake)
			{
				ForgeCameraShake.Play(forgeShake.shakeStrength, forgeShake.shakeDuration, forgeShake.shakeFreq, forgeShake.shakeDir, forgeShake.shakeFade, UnityEngine.Random.Range(0, 100000));
				yield break;
			}
		}
			PlayEffectOnObject(invoker, effect, setting, m_CameraAnimationRoot);
			yield break;
		case VisualEffectTargetCombatant.GlobalScreen:
			PlayEffectOnObject(invoker, effect, setting, m_ScreenFxRoot);
			yield break;
		case VisualEffectTargetCombatant.SlowMotion:
			StartCoroutine(ChangeTimeScale(invoker, effect, setting, targets, isCurse));
			// Combatant Forge: the skill's effects timed "when slow motion starts"
			if (setting != null && setting.VisualEffects != null)
			{
				foreach (var other in setting.VisualEffects)
				{
					if ((int)other.SpawnTiming == ForgeEffectExtras.TimingSlowMotion && other.TargetCombatant != VisualEffectTargetCombatant.SlowMotion && (int)other.TargetCombatant != ForgeEffectExtras.TargetProjectile)
					{
						InstantiateEffect(invoker, other, setting, targets, isCurse);
					}
				}
			}
			yield break;
		}
		for (var i = 0; i < targetedCharacters.Count; i++)
		{
			var character = targetedCharacters[i];
			if (character == null)
			{
				continue;
			}
			var debuffFound = false;
			foreach (var begd in character.GetModel().CurrrentEffects.Values)
			{
				if (setting.BalancingId == begd.m_EffectIdent)
				{
					debuffFound = true;
				}
			}
			if (!isCurse || debuffFound)
			{
				if (effect.Type == VisualEffectType.Lasting && character.CheckAndContainsVisualEffect(setting.BalancingId))
				{
					UnityEngine.Object.Destroy(t: character.LastingVisualEffects[setting.BalancingId].PlayAnimationOrAnimatorState("End"), obj: character.LastingVisualEffects[setting.BalancingId].gameObject);
					DebugLog.Log("Remove Visual Effect");
					character.LastingVisualEffects.Remove(setting.BalancingId);
				}
				InstantiateEffectOnCharacter(invoker, effect, setting, character);
			}
		}
	}

	private void PlayEffectOnObject(ICombatant invoker, VisualEffect effect, VisualEffectSetting setting, GameObject gameObject)
	{
		if (gameObject.GetComponent<Animation>() != null)
		{
			gameObject.GetComponent<Animation>().Play(effect.PrefabName);
		}
	}

	private void InstantiateEffectOnArea(ICombatant invoker, VisualEffect effect, VisualEffectSetting setting, Faction faction)
	{
		Transform transform;
		switch (faction)
		{
		case Faction.Birds:
			transform = m_BirdCenterPosition;
			break;
		case Faction.Pigs:
			transform = m_PigCenterPosition;
			break;
		default:
			transform = m_BattlegroundCenterPosition;
			break;
		}
		var gameObject = DIContainerInfrastructure.GetBattleEffectAssetProvider().InstantiateObject(!effect.OnHitEffect ? effect.PrefabName : effect.OnHitPrefix + invoker.CombatantMainHandEquipment.BalancingData.HitEffectSuffix, transform, transform.position, Quaternion.identity);
		SetLayerRecusively(gameObject, base.gameObject.layer);
		if (faction == Faction.Pigs && !effect.DoNotMirror)
		{
			gameObject.transform.localScale = new Vector3(-1f, 1f, 1f);
		}
		else
		{
			gameObject.transform.localScale = Vector3.one;
		}
		if (invoker.CombatantView.IsAssetAtWrongSide())
		{
			gameObject.transform.localScale = Vector3.Scale(gameObject.transform.localScale, new Vector3(Mathf.Sign(invoker.CombatantView.transform.lossyScale.x), 1f, 1f));
		}
		gameObject.transform.localRotation = Quaternion.identity;
	}

	private void SetLayerRecusively(GameObject go, int layer)
	{
		go.layer = layer;
		foreach (Transform item in go.transform)
		{
			SetLayerRecusively(item.gameObject, layer);
		}
	}

	private void InstantiateEffectOnCharacter(ICombatant invoker, VisualEffect effect, VisualEffectSetting setting, CharacterControllerBattleGroundBase character)
	{
		// Combatant Forge after-images: copies of the character, no prefab
		if (ForgeEffectExtras.IsAfterImages(effect))
		{
			ForgeEffectExtras.AfterImages(this, character, m_BattleArea, ForgeEffectExtras.Parse(effect));
			return;
		}
		// Combatant Forge sprite change: one of the character's slots shows another picture for a while, no prefab
		if (ForgeEffectExtras.IsSpriteChange(effect))
		{
			ForgeSpriteChange.Play(character, ForgeEffectExtras.Parse(effect));
			return;
		}
		Transform transform;
		switch (effect.TargetAnchor)
		{
		case VisualEffectTargetAnchor.Bottom:
			transform = character.m_AssetController.BodyRoot;
			break;
		case VisualEffectTargetAnchor.Center:
			transform = character.m_AssetController.BodyCenter;
			break;
		case VisualEffectTargetAnchor.MainHand:
			transform = character.m_AssetController.MainHandBone;
			break;
		case VisualEffectTargetAnchor.OffHand:
			transform = character.m_AssetController.OffHandBone;
			break;
		default:
			transform = character.m_AssetController.BodyRoot;
			break;
		}
		// Combatant Forge: a point on one of the combatant's bones instead of the anchor
		var forgeSettings = ForgeEffectExtras.Parse(effect);
		var forgeBone = ForgeEffectExtras.AttachBone(character, forgeSettings);
		if (forgeBone != null)
		{
			transform = forgeBone;
		}
		if (transform == null)
		{
			return;
		}
		GameObject gameObject;
		if (!effect.DoNotParentOnBone)
		{
			var empty = string.Empty;
			empty = !effect.OnHitEffect ? effect.PrefabName : invoker.CombatantMainHandEquipment == null ? effect.PrefabName : effect.OnHitPrefix + invoker.CombatantMainHandEquipment.BalancingData.HitEffectSuffix;
			gameObject = DIContainerInfrastructure.GetBattleEffectAssetProvider().InstantiateObject(empty, transform, transform.position, Quaternion.identity);
			if (gameObject == null)
			{
				return;
			}
			gameObject.transform.localPosition = Vector3.zero;
			if (character.GetModel().CombatantFaction == Faction.Pigs && !effect.DoNotMirror)
			{
				gameObject.transform.localScale = new Vector3(-1f, 1f, 1f);
			}
			else
			{
				gameObject.transform.localScale = Vector3.one;
			}
			if (character.IsAssetAtWrongSide())
			{
				gameObject.transform.localScale = Vector3.Scale(gameObject.transform.localScale, new Vector3(Mathf.Sign(character.transform.lossyScale.x), 1f, 1f));
			}
			// A rig turned around by a skill (RigFacing, King DJ) mirrors effects parented on its bones: undo that so texts
			// read the right way.
			var rigFacing = character.m_AssetController.GetComponent<RigFacing>();
			if (rigFacing != null && rigFacing.Facing < 0f)
			{
				gameObject.transform.localScale = Vector3.Scale(gameObject.transform.localScale, new Vector3(-1f, 1f, 1f));
			}
			gameObject.transform.localRotation = Quaternion.identity;
		}
		else
		{
			gameObject = DIContainerInfrastructure.GetBattleEffectAssetProvider().InstantiateObject(!effect.OnHitEffect ? effect.PrefabName : effect.OnHitPrefix + invoker.CombatantMainHandEquipment.BalancingData.HitEffectSuffix, transform, transform.position, m_BattleArea.rotation);
			if (gameObject == null)
			{
				return;
			}
			if (character.GetModel().CombatantFaction == Faction.Pigs)
			{
				gameObject.transform.localScale = new Vector3(-1f, 1f, 1f);
			}
			else
			{
				gameObject.transform.localScale = Vector3.one;
			}
			gameObject.transform.parent = m_BattleArea;
			if (effect.DoNotMirror)
			{
				gameObject.transform.localScale = Vector3.Scale(gameObject.transform.localScale, new Vector3(Mathf.Sign(gameObject.transform.lossyScale.x), 1f, 1f));
			}
			gameObject.transform.position = transform.position;
		}
		if (effect.UseTargetBoneRotation)
		{
			gameObject.transform.rotation = transform.rotation;
		}
		else
		{
			gameObject.transform.rotation = Quaternion.identity;
		}
		if (effect.UseTargetBoneScale)
		{
			gameObject.transform.localScale = Vector3.Scale(gameObject.transform.localScale, transform.localScale);
		}
		ForgeEffectExtras.PlaceOnBone(gameObject, forgeBone, forgeSettings, !effect.DoNotParentOnBone);
		// Combatant Forge: the effect's own turn, and what it turns with
		ForgeEffectExtras.ApplyTurn(gameObject, character, forgeSettings);
		var componentInChildren = gameObject.GetComponentInChildren<BattleFXController>();
		if (componentInChildren)
		{
			var forgeText = ForgeEffectExtras.Parse(effect);
			if (forgeText != null && forgeText.isText)
			{
				// Combatant Forge text: its own words, colour, outline, size, rotation and arc
				ForgeEffectExtras.ApplyText(gameObject, forgeText);
			}
			else if (effect.HasText)
			{
				componentInChildren.SetText(DIContainerInfrastructure.GetLocaService().Tr(forgeText != null && !string.IsNullOrEmpty(forgeText.word) ? forgeText.word : effect.EffectTextIdent));
			}
			componentInChildren.SetSize(character.GetModel().CharacterModel.CharacterSize, character.GetModel().CharacterModel.Scale);
			if (effect.ShowEffectInvokerIcon)
			{
				BattleEffectGameData value = null;
				if (character.GetModel().CurrrentEffects.TryGetValue(setting.BalancingId, out value))
				{
					componentInChildren.SendParameter("Target_" + value.m_Source.CombatantAssetId);
				}
			}
			if (invoker.CombatantView)
			{
				componentInChildren.SetLineRenderer(invoker.CombatantView.m_AssetController.BodyRoot, character.m_AssetController.BodyRoot);
			}
		}
		// Crit texts: Ground Zero's reads BLAST-OFF!, two on the same hit stack
		PerkHitLabels.OnEffectSpawned(character, gameObject);
		SetLayerRecusively(gameObject, base.gameObject.layer);
		if (effect.Type == VisualEffectType.Lasting)
		{
			if (!character.CheckAndContainsVisualEffect(setting.BalancingId))
			{
				gameObject.PlayAnimationOrAnimatorStateQueued(new List<string> { "Start", "Loop" }, this);
				character.LastingVisualEffects.Add(setting.BalancingId, gameObject);
			}
			else
			{
				DebugLog.Log("Lasting Effect Already Added!");
				character.LastingVisualEffects[setting.BalancingId].PlayAnimationOrAnimatorStateQueued(new List<string> { "Start", "Loop" }, this);
			}
		}
	}

	private IEnumerator PlayBossIntro(string bossName)
	{
		if (bossName == "TinkerBoss")
		{
			yield return StartCoroutine(StartTinkerBossIntro());
		}
		else if (bossName == "KrakenBoss")
		{
			yield return StartCoroutine(StartKrakenBossIntro());
		}
		else if (bossName == "HogriderBoss")
		{
			yield return StartCoroutine(StartHogriderBossIntro());
		}
		yield return new WaitForEndOfFrame();
	}

	private IEnumerator StartTinkerBossIntro()
	{
		var introPig = UnityEngine.Object.Instantiate(m_TinkerBossIntroPig);
		introPig.GetComponentInChildren<CharacterAssetController>().SetModel("pig_minion_stickpig", false, true, true);
		StartCoroutine(EnterBirds());
		introPig.transform.parent = m_correctBossSlot.transform.parent;
		var tree = introPig.GetComponentInChildren<ActionTree>();
		tree.Load(tree.startNode);
		var drones = new List<CharacterAssetController>();
		var array = UnityEngine.Object.FindObjectsOfType<CharacterAssetController>();
		foreach (var cac2 in array)
		{
			if (cac2.transform.name.Contains("PigDrone"))
			{
				drones.Add(cac2);
				cac2.gameObject.SetActive(false);
			}
		}
		StartCoroutine(EnterPigs(true, false, 5.5f));
		Invoke("SurpriseBirds", 7f);
		do
		{
			yield return new WaitForEndOfFrame();
		}
		while (tree.node != null);
		foreach (var cac in drones)
		{
			cac.gameObject.SetActive(true);
		}
		StartCoroutine(EnterPigs(false, true, 0f));
	}

	private void SurpriseBirds()
	{
		foreach (var item in m_Model.m_CombatantsPerFaction[Faction.Birds])
		{
			item.CombatantView.PlaySurprisedAnimation();
		}
	}

	private IEnumerator StartKrakenBossIntro()
	{
		var introPig = UnityEngine.Object.Instantiate(m_KrakenBossIntroPig);
		introPig.GetComponentInChildren<CharacterAssetController>().SetModel("pig_minion_stickpig", false, true, true);
		StartCoroutine(EnterBirds());
		introPig.transform.parent = m_correctBossSlot.transform.parent;
		var tree = introPig.GetComponentInChildren<ActionTree>();
		tree.Load(tree.startNode);
		StartCoroutine(EnterPigs(true, true, 14f));
		Invoke("SurpriseBirds", 16f);
		do
		{
			yield return new WaitForEndOfFrame();
		}
		while (tree.node != null);
	}
	
	private IEnumerator StartHogriderBossIntro()
	{
		StartCoroutine(EnterBirds());
		StartCoroutine(EnterPigs(true, false, 1f));

		yield return new WaitForEndOfFrame();
	}

	public void TriggerIllusionistCopyAttack(float damageFactor, ICombatant combatant)
	{
		m_IllusionistCombatant = combatant;
		m_IllusionistDamageFactor = damageFactor;
	}

	public virtual void DestroyActionTree()
	{
	}
	
	public void TriggerApocalypse()
	{
		if (!m_apocalypseTriggered)
		{
			m_apocalypseTriggered = true;
			StartCoroutine(ApocalypseCoroutine());
		}
	}
	
	private IEnumerator ApocalypseCoroutine()
	{
		foreach (var bird in m_Model.m_CombatantsPerFaction[Faction.Birds])
		{
			bird.CombatantView.m_AllowClick = false;
			bird.CombatantView.m_AllowDrag = false;
		}
		yield return new WaitForSeconds(1f);

		var apocalypseObject = GameObject.Find("BS_01_ApocalypseStarts");
		var tree = apocalypseObject.GetComponentInChildren<ActionTree>();
		tree.Load(tree.startNode);

		yield return new WaitForSeconds(3f);
		
		foreach (var bossPig in Model.m_CombatantsPerFaction[Faction.Pigs].Where(p => p.IsAlive))
		{
			var aniList = new List<string>();
			aniList.Add("Action_Support_1");
			aniList.Add("Idle");

			bossPig.CombatantView.m_AssetController.PlayAnimationsQueued(aniList);

			var warcry = Instantiate(m_WarcryPrefab);
			warcry.transform.parent = bossPig.CombatantView.transform;
			warcry.transform.localPosition = Vector3.zero;
			warcry.transform.localScale = Vector3.one;

			yield return new WaitForSeconds(UnityEngine.Random.Range(0.01f, 0.1f));
		}
		yield return new WaitForSeconds(5f);

		foreach (var bird in Model.m_CombatantsPerFaction[Faction.Birds].Where(b => b.IsAlive))
		{
			bird.CombatantView.m_AssetController.PlaySuprisedAnim(false);
		}
		yield return new WaitForSeconds(1f);

		foreach (var bossPig in Model.m_CombatantsPerFaction[Faction.Pigs].Where(p => p.IsAlive))
		{
			bossPig.CombatantView.m_AssetController.PlayCheerAnim();
			yield return new WaitForSeconds(UnityEngine.Random.Range(0.01f, 0.1f));
		}
		yield return new WaitForSeconds(1f);

		foreach (var bird in Model.m_CombatantsPerFaction[Faction.Birds].Where(b => b.IsAlive))
		{
			bird.CombatantView.m_AssetController.PlayRageAnim(false);
		}
		
		foreach (var bird in m_Model.m_CombatantsPerFaction[Faction.Birds])
		{
			bird.CombatantView.m_AllowClick = true;
			bird.CombatantView.m_AllowDrag = true;
		}

		DIContainerLogic.GetBattleService().ReplaceEnvironmentalEffect(Faction.Birds, "env_hogrider_apocalypse", m_Model, m_BattleUI);

		foreach (var pig in m_Model.m_CombatantsPerFaction[Faction.Pigs])
		{
			pig.CurrrentEffects.Remove("Apocalypse");
		}
	}
}
