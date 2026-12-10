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

public class BattleMgr : BattleMgrBase
{
	public List<SceneryPerWaveSetting> m_ScenePerWaveSettings = new List<SceneryPerWaveSetting>();

	protected int m_WaveSceneryRepeatCount;

	protected int m_SceneryIndex;

	public int m_CombatantId;

	public CHMotionTween m_BattleCameraTween;

	public Transform m_StorySequencesRoot;

	protected ExecuteBattleActionTree[] m_ActionTrees;

	[SerializeField]
	protected List<ActionTreeWithTrigger> m_OptionalActionTrees;

	[SerializeField]
	protected ActionTree m_GenericStartActionTree;

	[SerializeField]
	protected ActionTree m_GenericEndActionTree;

	protected ActionTree m_SpecificEndActionTree;

	[SerializeField]
	protected CharacterControlHUD m_ControlHUDPrefab;

	[SerializeField]
	protected GlowController m_GlowPrefab;

	[SerializeField]
	protected GameObject m_CharacterInteractionBlockedPrefab;

	protected Dictionary<string, int> m_PreCachedCharacterAssets = new Dictionary<string, int>();

	protected Dictionary<string, bool> m_LoadedLevels = new Dictionary<string, bool>();

	protected int m_LastStepTurn;

	protected bool m_isInitialized;

	protected bool m_NewTurnStart;

	protected bool m_wp8_battlePaused;

	protected bool m_CoinFlipLoaded;

	[method: MethodImpl(32)]
	public event Action<ICombatant> CurrentCombatantsTurnEnded;

	protected virtual void OnApplicationPause(bool paused)
	{
		if (!paused)
		{
			OnApplicationResumed();
		}
	}

	protected virtual void OnApplicationResumed()
	{
		if (m_BattlePaused != null && m_isInitialized && !m_BattleMainLoopDone && m_InterfaceCamera.gameObject.activeInHierarchy && (base.IsPausePossible || m_BattleUI.CanCloseConsumable) && DIContainerInfrastructure.GetCurrentPlayer().GetCurrentWorldProgress() > 1)
		{
			m_BattlePaused.Enter();
		}
	}
	
	public void Update()
	{
		if (m_isInitialized)
		{
			ABH.GameDatas.Battle.Skills.ClockworkPlanner.Tick(this);
			ABH.GameDatas.Battle.Skills.DictateAllyMove.Tick(this);
		}
		if (m_wp8_battlePaused)
		{
			m_wp8_battlePaused = false;
			if (m_BattlePaused != null && !m_BattlePaused.IsVisible && m_isInitialized && !m_BattleMainLoopDone && m_InterfaceCamera.gameObject.activeInHierarchy && (base.IsPausePossible || m_BattleUI.CanCloseConsumable))
			{
				m_BattlePaused.Enter();
			}
		}
	}

	public bool IsLastWave()
	{
		return base.Model.Balancing.BattleParticipantsIds.Count == base.Model.CurrentWaveIndex;
	}

	protected virtual void Awake()
	{
		if (ClientInfo.CurrentBattleStartGameData == null)
		{
			DebugLog.Warn(GetType(), "Awake aborted due to insufficient data. If you are in a test scene this message can be ignored.");
			return;
		}
		m_Model = DIContainerLogic.GetBattleService().GenerateBattle(ClientInfo.CurrentBattleStartGameData);
		ClientInfo.CurrentBattleGameData = m_Model;
		// A bird unlock tutorial runs on top of the world map (BirdUnlockSequence loaded this scene additively).
		if (BirdUnlockSequence.Active != null && BirdUnlockSequence.IsUnlockBattle(m_Model.Balancing.NameId))
		{
			m_BirdUnlock = BirdUnlockSequence.Active;
			m_BirdUnlock.PrepareBattleScene(this);
		}
		// Bacon Draft runs on the ranked arena's battle data; its tutorials (keyed by battle name) are not for it.
		if (!m_Model.IsBaconDraft)
		{
			DIContainerInfrastructure.TutorialMgr.ShowTutorialGuideIfNecessary("entered_battle", m_Model.Balancing.NameId);
		}
		if (m_BirdUnlock != null)
		{
			m_SceneryCamera = m_BirdUnlock.BattleCamera;
			m_InterfaceCamera = DIContainerInfrastructure.GetCoreStateMgr().m_InterfaceCamera;
		}
		else
		{
			m_SceneryCamera = Camera.allCameras.FirstOrDefault(c => c.CompareTag("SceneryCamera"));
			DIContainerInfrastructure.GetCoreStateMgr().m_SceneryAudioListener = base.transform.GetComponentInChildren<AudioListener>();
			DIContainerInfrastructure.GetCoreStateMgr().m_AllowSalesPopup = true;
			m_InterfaceCamera = Camera.allCameras.FirstOrDefault(c => !c.CompareTag("SceneryCamera"));
		}
		m_HasConsumables = m_BirdUnlock == null && DIContainerLogic.InventoryService.CheckForItem(base.Model.m_ControllerInventory, "story_cauldron");
		m_SceneryCamera.transparencySortMode = TransparencySortMode.Orthographic;
		m_CurrentControlHUD = UnityEngine.Object.Instantiate(m_ControlHUDPrefab);
		m_CurrentControlHUD.gameObject.SetActive(false);
		m_CurrentControlHUD.transform.parent = m_BattleArea;
		m_CurrentGlow = UnityEngine.Object.Instantiate(m_GlowPrefab);
		m_CurrentGlow.transform.parent = m_BattleArea;
		m_CurrentConsumableControlHUDRoot = new GameObject("ConsumableControlHUDRoot");
		m_CurrentConsumableControlHUDRoot.transform.parent = m_BattleArea;
		DebugLog.Log("Autobattle active in Client Config: " + DIContainerConfig.GetClientConfig().UseAutoBattle);
		DebugLog.Log("Autobattle unlocked: " + (DIContainerLogic.InventoryService.GetItemValue(m_Model.m_ControllerInventory, "unlock_autobattle") > 0));
		m_isAutoBattleUnlocked = DIContainerConfig.GetClientConfig().UseAutoBattle && DIContainerLogic.InventoryService.GetItemValue(m_Model.m_ControllerInventory, "unlock_autobattle") > 0;
		if (DIContainerLogic.GetBattleService().BeginBattle(ClientInfo.CurrentBattleStartGameData, base.Model) == null)
		{
			DebugLog.Error("Error on Battle start!");
			ClientInfo.CurrentBattleStartGameData = null;
			DIContainerInfrastructure.GetCoreStateMgr().ReturnFromBattle();
		}
		for (var i = 0; i < m_Model.Balancing.BattleParticipantsIds.Count; i++)
		{
			var balancingData = DIContainerBalancing.Service.GetBalancingData<BattleParticipantTableBalancingData>(m_Model.Balancing.BattleParticipantsIds[i]);
			if (m_Model.m_ChronicleCaveBattle && balancingData == null)
			{
				balancingData = DIContainerBalancing.Service.GetBalancingData<ChronicleCaveBattleParticipantTableBalancingData>(m_Model.Balancing.BattleParticipantsIds[i]);
			}
			for (var j = 0; j < balancingData.BattleParticipants.Count; j++)
			{
				var battleParticipantTableEntry = balancingData.BattleParticipants[j];
				if (battleParticipantTableEntry.NameId.StartsWith("pig_"))
				{
					var balancingData2 = DIContainerBalancing.Service.GetBalancingData<PigBalancingData>(battleParticipantTableEntry.NameId);
					if (!m_PreCachedCharacterAssets.ContainsKey(balancingData2.AssetId))
					{
						m_PreCachedCharacterAssets.Add(balancingData2.AssetId, 1);
					}
				}
				else if (battleParticipantTableEntry.NameId.StartsWith("boss_"))
				{
					var balancingData3 = DIContainerBalancing.Service.GetBalancingData<BossBalancingData>(battleParticipantTableEntry.NameId);
					if (!m_PreCachedCharacterAssets.ContainsKey(balancingData3.AssetId))
					{
						m_PreCachedCharacterAssets.Add(balancingData3.AssetId, 1);
					}
				}
				else if (SwapCrystalConfig.IsCrystalEntry(battleParticipantTableEntry.NameId))
				{
					// Pigs can swap into a type the wave doesn't list.
					var crystal = SwapCrystalConfig.Get(battleParticipantTableEntry.NameId);
					foreach (var pigNameId in crystal != null ? crystal.PigNameIds : new string[0])
					{
						var pig = DIContainerBalancing.Service.GetBalancingData<PigBalancingData>(pigNameId);
						if (pig != null && !m_PreCachedCharacterAssets.ContainsKey(pig.AssetId))
						{
							m_PreCachedCharacterAssets.Add(pig.AssetId, 1);
						}
					}
				}
			}
			DIContainerInfrastructure.GetCurrentPlayer().m_LastBattle = base.Model.Balancing.NameId;
			if (!m_Model.IsBaconDraft)
			{
				DIContainerInfrastructure.TutorialMgr.ShowTutorialGuideIfNecessary("entered_battle_wave", m_Model.CurrentWaveIndex.ToString());
			}
		}
		foreach (var key in m_PreCachedCharacterAssets.Keys)
		{
			DIContainerInfrastructure.GetCharacterAssetProvider(false).PreCacheObject(key);
		}
		if (!string.IsNullOrEmpty(m_Model.Balancing.SoundAssetId))
		{
			DIContainerInfrastructure.AudioManager.PlayMusic(m_Model.Balancing.SoundAssetId);
		}
		DIContainerInfrastructure.GetCoreStateMgr().m_IsWithinPvP = base.Model.IsPvP;
	}

	protected virtual IEnumerator Start()
	{
		DIContainerInfrastructure.BackButtonMgr.RegisterBlockReason("battle_init");
		m_LoadedLevels.Add("Menu_Battleground", false);
		DIContainerInfrastructure.GetCoreStateMgr().SceneLoadingMgr.AddUILevel("Menu_Battleground", OnWindowMenuBattlegroundLoaded);
		yield return new WaitForEndOfFrame();
		// Bird unlock tutorials can't be paused; their pause popup would flash up while it loads over the world map.
		if (m_BirdUnlock == null)
		{
			m_LoadedLevels.Add("Popup_BattlePaused", false);
			DIContainerInfrastructure.GetCoreStateMgr().SceneLoadingMgr.AddUILevel("Popup_BattlePaused", OnPopupBattlePausedLoaded);
		}
		yield return new WaitForEndOfFrame();
		DIContainerInfrastructure.AdService.AddPlacement("LevelStartInterstitial");
		while (m_LoadedLevels.Values.Count(e => !e) > 0)
		{
			yield return new WaitForEndOfFrame();
		}
		DIContainerInfrastructure.GetCoreStateMgr().m_GenericUI.DeRegisterBar(0u);
		yield return new WaitForEndOfFrame();
		DIContainerInfrastructure.GetCoreStateMgr().m_GenericUI.IsInBattle = true;
		var text = "";
		if (Application.platform == RuntimePlatform.Android)
		{
			text = SystemInfo.operatingSystem.Substring(SystemInfo.operatingSystem.IndexOf("API-") + 4);
			if (text.Contains("("))
			{
				text = text.Substring(0, text.IndexOf("(") - 1);
			}
		}
		if (m_BirdUnlock != null)
		{
		}
		else if (Application.platform != RuntimePlatform.Android || Convert.ToInt32(text) < 22)
		{
			if (DIContainerInfrastructure.AdService.ShowAd("LevelStartInterstitial"))
			{
				DIContainerInfrastructure.AdService.MutedGameSoundForPlacement("LevelStartInterstitial");
				while (DIContainerInfrastructure.GetCoreStateMgr().m_AllInputBlocked)
				{
					yield return new WaitForEndOfFrame();
				}
			}
		}
		else
		{
			DebugLog.Warn("To force game-interrupting AD, you require Android 5.1 or older otherwise we cannot play music");
		}
		m_BattleUI.SetBattleMgr(this);
		if (m_BattlePaused != null)
		{
			m_BattlePaused.SetBattleMgr(this);
		}
		DeRegisterEventHandlers();
		RegisterEventHandlers();
		if (m_StorySequencesRoot)
		{
			m_ActionTrees = m_StorySequencesRoot.GetComponentsInChildren<ExecuteBattleActionTree>();
		}
		else
		{
			m_ActionTrees = new ExecuteBattleActionTree[0];
		}
		DebugLog.Log(GetType(), "Start: Battle started!");
		if (m_Model == null)
		{
			yield break;
		}
		IInventoryItemGameData data;
		if (DIContainerLogic.InventoryService.TryGetItemGameData(m_Model.m_ControllerInventory, "gold", out data))
		{
			m_Model.m_CoinsAtBattleStart = data.ItemValue;
		}
		StartOnSecondSceneryForDuel();
		var tree = m_BirdUnlock != null ? null : GetActionTreeForBattle(m_Model.CurrentWaveIndex, false, true);
		if (m_BirdUnlock != null)
		{
			// The bird drifts in from the unlock popup and the first wave walks in (no start tree).
			yield return StartCoroutine(m_BirdUnlock.RunBattleIntro(this));
		}
		else if (tree != null)
		{
			if (tree.m_ExecuteBeforeWave)
			{
				if (tree.m_BlockBattleExecution)
				{
					yield return StartCoroutine(ExecuteActionTree(tree));
				}
				else
				{
					StartCoroutine(ExecuteActionTree(tree));
				}
			}
		}
		else if (m_GenericStartActionTree)
		{
			if (!base.Model.IsPvP)
			{
				yield return StartCoroutine(ExecuteActionTree(m_GenericStartActionTree));
			}
			else
			{
				StartCoroutine(ExecuteActionTree(m_GenericStartActionTree));
			}
		}
		DebugLog.Log(GetType(), "Start: Setting up initial positions for combatants");
		if (BaconDraft.IsActive(m_Model))
		{
			// Bacon Draft: the draft makes the teams, which then walk in (BaconDraftDirector).
			yield return StartCoroutine(BaconDraftDirector.For(this).RunDraft());
		}
		else if (m_BirdUnlock == null)
		{
			yield return StartCoroutine(SetupInitialPositions());
		}
		if (IsIntroBattle(m_Model))
		{
			// Red's rig loses its shadow in some clips (Hit, Action_Attack_1); give him one that can't drop out.
			foreach (var bird in m_Model.m_CombatantsPerFaction[Faction.Birds].Where(b => b.CombatantNameId == "bird_red_cinematic" && b.CombatantView != null))
			{
				SteadyShadow.Attach(bird.CombatantView.m_AssetController);
			}
		}
		for (var j = 0; j < 11; j++)
		{
			m_CharacterInteractionBlockedItems.Add(UnityEngine.Object.Instantiate(m_CharacterInteractionBlockedPrefab));
		}
		foreach (var item in m_CharacterInteractionBlockedItems)
		{
			item.SetActive(false);
			item.transform.parent = m_BattleArea;
		}
		if (base.Model.IsPvP)
		{
			DebugLog.Log(GetType(), "Start: Coinflipping");
			DIContainerInfrastructure.GetCoreStateMgr().SceneLoadingMgr.AddLevel("Popup_CoinFlip", true, false, delegate
			{
				m_CoinFlipLoaded = true;
			});
			yield return new WaitForSeconds(DIContainerLogic.GetPacingBalancing().DelayBeforePvPCoinflip);
			var coinflipGameObject = GameObject.Find("1_CoinFlip");
			while (!m_CoinFlipLoaded)
			{
				yield return new WaitForEndOfFrame();
			}
			if (m_Model.m_BirdTurnCheated)
			{
				yield return new WaitForSeconds(coinflipGameObject.PlayAnimationOrAnimatorState("CoinFlip_Blue_Set_05_PlayerWins"));
			}
			else if (m_Model.m_PigTurnCheated)
			{
				yield return new WaitForSeconds(coinflipGameObject.PlayAnimationOrAnimatorState("CoinFlip_Blue_Set_05_OpponentWins"));
			}
			else
			{
				yield return new WaitForSeconds(coinflipGameObject.PlayAnimationOrAnimatorState(m_Model.m_PigsStartTurn ? "CoinFlip_OpponentWins" : "CoinFlip_PlayerWins"));
			}
			UnityEngine.Object.Destroy(coinflipGameObject.transform.parent.gameObject);
		}
		StartCoroutine(m_BattleUI.Enter());
		DIContainerLogic.GetBattleService().AddPassiveEffects(m_Model);
		if (DIContainerInfrastructure.GetCurrentPlayer().GetCurrentWorldProgress() == 1)
		{
			DebugLog.Log(GetType(), "Start: First battle -> no pause allowed!");
			m_BattleUI.m_PauseButton.gameObject.SetActive(false);
			DIContainerInfrastructure.BackButtonMgr.RegisterBlockReason("first_battle");
		}
		base.IsPausePossible = true;
		DIContainerInfrastructure.BackButtonMgr.DeRegisterBlockReason("battle_init");
		if (m_BirdUnlock == null)
		{
			DIContainerInfrastructure.GetCoreStateMgr().m_WindowRoot.Leave();
			DIContainerInfrastructure.GetCoreStateMgr().m_PopupRoot.Leave();
		}
		yield return new WaitForSeconds(0.5f);
		m_isInitialized = true;
		DebugLog.Log(GetType(), "Start: Init complete");
		for (var i = 0; i < m_Model.m_CombatantsByInitiative.Count; i++)
		{
			var combatant = m_Model.m_CombatantsByInitiative[i];
			DIContainerLogic.GetBattleService().ApplyEffectsOnTriggerType(0f, EffectTriggerType.Instant, combatant, null);
		}
		StartCoroutine("DoNextStep");
	}

	protected void OnPopupBattlePausedLoaded()
	{
		m_BattlePaused = UnityEngine.Object.FindObjectOfType(typeof(BattlePausedPopup)) as BattlePausedPopup;
		m_LoadedLevels["Popup_BattlePaused"] = true;
	}

	protected void OnWindowMenuBattlegroundLoaded()
	{
		m_BattleUI = UnityEngine.Object.FindObjectOfType(typeof(BattleUIStateMgr)) as BattleUIStateMgr;
		m_LoadedLevels["Menu_Battleground"] = true;
	}

	protected IEnumerator EnterXPBar()
	{
		DIContainerInfrastructure.GetCoreStateMgr().m_GenericUI.m_XPBarController.Enter();
		yield return new WaitForSeconds(DIContainerInfrastructure.GetCoreStateMgr().m_GenericUI.m_XPBarController.GetEnterDuration());
	}

	protected IEnumerator LeaveXPBar()
	{
		yield return new WaitForSeconds(DIContainerInfrastructure.GetCoreStateMgr().m_GenericUI.m_XPBarController.Leave());
	}

	protected IEnumerator LeaveCoinBar()
	{
		yield return new WaitForSeconds(DIContainerInfrastructure.GetCoreStateMgr().m_GenericUI.LeaveAllBars());
	}

	protected virtual void OnDisable()
	{
		DIContainerInfrastructure.AdService.HideAd("LevelStartInterstitial");
		if (DIContainerInfrastructure.GetCoreStateMgr().m_ByGoToWorldMap && m_BirdUnlock == null)
		{
			DIContainerInfrastructure.GetCoreStateMgr().m_GenericUI.StopCoinUpdates();
			DIContainerInfrastructure.GetCoreStateMgr().m_ByGoToWorldMap = false;
		}
		DIContainerInfrastructure.GetCoreStateMgr().UnloadUnusedAssets();
		DeRegisterEventHandlers();
	}

	protected void RegisterEventHandlers()
	{
		DeRegisterEventHandlers();
		DIContainerInfrastructure.GetCurrentPlayer().CharacterLevelChanged += BattleMgr_CharacterLevelChanged;
		if (m_Model != null)
		{
			m_Model.InitiativeChanged += m_Model_InitiativeChanged;
			m_Model.RageIncreased += OnRageMeterIncrease;
			m_Model.RageDecreasedByOpponent += m_BattleUI.m_RageMeter.OnRageDecreasedByOpponent;
			m_Model.RageUsed += m_BattleUI.m_RageMeter.OnRageUsed;
			m_Model.RageUsed += OnRageUsed;
			m_Model.WaveDone += m_Model_WaveDone;
			m_Model.SummonCombatant += m_Summon_Combatants;
		}
	}

	protected virtual void BattleMgr_CharacterLevelChanged(int level)
	{
		m_Model.OnControllerLevelUp(level);
	}

	protected void OnRageMeterIncrease(float arg1, ICombatant arg2, bool arg3, SkillBattleDataBase arg4)
	{
		m_BattleUI.m_RageMeter.m_Changing = true;
		m_BattleUI.m_RageMeter.OnRageMeterIncreased(arg1, arg2, arg3, arg4, m_BattleSetup.transform.position);
	}

	protected void OnRageUsed(float value, ICombatant source)
	{
		for (var i = 0; i < m_OptionalActionTrees.Count; i++)
		{
			var actionTreeWithTrigger = m_OptionalActionTrees[i];
			if (actionTreeWithTrigger.TriggerName == "RageUsed" && actionTreeWithTrigger.TriggeredActionTree != null)
			{
				StartCoroutine(ExecuteActionTree(actionTreeWithTrigger.TriggeredActionTree));
			}
		}
	}

	// Per-turn effects worth pausing for at turn start (DoTs, heals...). Summon timers (e.g. the guards'
	// Bird Catcher call) tick every turn without showing anything - the summon itself runs later with its
	// own pacing - so they don't add the TimeForFocusInituativeAndDOTS wait.
	private static bool IsVisiblePerTurnEffect(ABH.Shared.Models.Generic.BattleEffect effect)
	{
		return effect.EffectTrigger == EffectTriggerType.OnDealDamagePerTurn && effect.EffectType != BattleEffectType.SummonCombatant && effect.EffectType != BattleEffectType.SummonCombatantHealthGated;
	}

	// Walk-in speed for summons when several are queued on the same turn, so the queue doesn't drag on.
	private const float QueuedSummonEnterSpeedMultiplier = 2f;

	private int m_QueuedSummonCount;

	// Read when the queued summons run (not when queued), so every summon in a multi-summon turn -
	// including the first and the last - walks in at the same speed.
	private float QueuedSummonEnterSpeed
	{
		get
		{
			return m_QueuedSummonCount > 1 ? QueuedSummonEnterSpeedMultiplier : 1f;
		}
	}

	protected void m_Summon_Combatants(List<float> values, Faction faction, int init, BossAssetController bossController)
	{
		// Queue behind any summon already pending this turn instead of overwriting it, so several
		// summoners triggering on the same turn each get their summon.
		m_QueuedSummonCount++;
		var previousSummon = m_CurrentSummonAction;
		if (previousSummon == null)
		{
			m_CurrentSummonAction = () => SummonCombatants(values, faction, init, bossController, QueuedSummonEnterSpeed);
			return;
		}
		m_CurrentSummonAction = () => SummonCombatantsAfter(previousSummon, values, faction, init, bossController);
	}

	// Bacon Draft: a passive's timed summon (SummonCombatant effect) joins the summoner's side as draft pigs, the way
	// summon skills do (BaconDraftDirector.Summon). It is queued like any summon and runs when its side's turn starts.
	public void QueueBaconDraftSummon(ICombatant source, List<float> values)
	{
		BattleParticipantTableBalancingData table;
		if (source == null || values == null || values.Count < 4 || !DIContainerBalancing.Service.TryGetBalancingData<BattleParticipantTableBalancingData>("environmental_summon_table_" + values[3], out table))
		{
			return;
		}
		var amount = Mathf.Max(1, (int)values[0]);
		Func<IEnumerator> summon = () => BaconDraftSummon(source, table, amount);
		var previousSummon = m_CurrentSummonAction;
		m_QueuedSummonCount++;
		m_CurrentSummonAction = previousSummon == null ? summon : () => ChainSummons(previousSummon, summon);
	}

	private IEnumerator BaconDraftSummon(ICombatant source, BattleParticipantTableBalancingData table, int amount)
	{
		if (!source.IsAlive || source.IsKnockedOut || source.CombatantView == null)
		{
			yield break;
		}
		yield return StartCoroutine(BaconDraftDirector.For(this).Summon(source, table, amount));
	}

	private IEnumerator ChainSummons(Func<IEnumerator> first, Func<IEnumerator> second)
	{
		yield return StartCoroutine(first());
		yield return StartCoroutine(second());
	}

	private IEnumerator SummonCombatantsAfter(Func<IEnumerator> previousSummon, List<float> values, Faction faction, int init, BossAssetController bossController)
	{
		yield return StartCoroutine(previousSummon());
		yield return StartCoroutine(SummonCombatants(values, faction, init, bossController, QueuedSummonEnterSpeed));
	}

	protected virtual void m_Model_WaveDone(int obj)
	{
		StartCoroutine(SetupNextWave());
	}

	public override void OnCombatantKnockedOut(ICombatant victim)
	{
		for (var i = 0; i < m_OptionalActionTrees.Count; i++)
		{
			var actionTreeWithTrigger = m_OptionalActionTrees[i];
			if (actionTreeWithTrigger.TriggerName == "KnockedOut" && actionTreeWithTrigger.TriggeredActionTree != null && !victim.IsBanner)
			{
				StartCoroutine(ExecuteActionTree(actionTreeWithTrigger.TriggeredActionTree));
			}
		}
	}

	protected virtual IEnumerator SetupNextWave()
	{
		DIContainerInfrastructure.BackButtonMgr.DeRegisterBlockReason("battle_end");
		DIContainerInfrastructure.BackButtonMgr.RegisterBlockReason("battle_wave_change");
		m_LockControlHUDs = true;
		WaveClearedInterlude interlude;
		if (m_WaveClearedInterludes.TryGetValue(m_Model.CurrentWaveIndex - 1, out interlude))
		{
			m_WaveClearedInterludes.Remove(m_Model.CurrentWaveIndex - 1);
		}
		// The intro: the last wave's turn banner leaves with its own animation before the cutscene bars come in.
		var introAllyDown = IsIntroBossWave(m_Model) && m_Model.m_CombatantsPerFaction[Faction.Birds].Any(b => b.IsKnockedOut);
		if (IsIntroBossWave(m_Model))
		{
			m_BattleUI.HideTurnIndicator();
		}
		yield return new WaitForSeconds(DIContainerLogic.GetPacingBalancing().TimeFromAttackPosToBasePosInSec);
		if (interlude != null && interlude.BeforeCheer != null)
		{
			yield return StartCoroutine(interlude.BeforeCheer());
		}
		for (var i = m_Model.m_CombatantsByInitiative.Count - 1; i >= 0; i--)
		{
			var c2 = m_Model.m_CombatantsByInitiative[i];
			if (c2.CombatantFaction == Faction.Birds)
			{
				// A knocked out bird stays down (the intro's birds stay on the field knocked out); in the intro the bird still
				// standing is shocked instead of cheering.
				if (!c2.IsKnockedOut)
				{
					if (introAllyDown)
					{
						StartCoroutine(SurprisedAtKnockedOutAlly(c2));
					}
					else
					{
						c2.CombatantView.PlayCheerCharacter();
					}
				}
				c2.CombatantView.ActivateControlHUD(false);
			}
		}
		var duringCheer = interlude != null && interlude.DuringCheer != null ? StartCoroutine(interlude.DuringCheer()) : null;
		yield return new WaitForSeconds(DIContainerLogic.GetPacingBalancing().BaseBattleEndDelay);
		if (duringCheer != null)
		{
			yield return duringCheer;
		}
		var birdsLeaveInterlude = interlude != null ? interlude.DuringBirdsLeave : null;
		m_WaveSceneryRepeatCount++;
		if (m_ScenePerWaveSettings.Count == 0 || m_ScenePerWaveSettings[m_SceneryIndex].RepeatCount >= m_WaveSceneryRepeatCount || m_ScenePerWaveSettings[m_SceneryIndex].SceneryRoot == null)
		{
			yield return new WaitForSeconds(DIContainerLogic.GetPacingBalancing().BaseBattleEndDelay * 0.5f);
			m_BattleUI.UpdateProgressBar();
		}
		else
		{
			var currentSceneryWaveSetting = m_ScenePerWaveSettings[m_SceneryIndex];
			var scenerySwitch = false;
			if (m_ScenePerWaveSettings[m_SceneryIndex].RepeatCount != -1 && m_ScenePerWaveSettings[m_SceneryIndex].RepeatCount < m_WaveSceneryRepeatCount)
			{
				m_SceneryIndex++;
				currentSceneryWaveSetting = m_ScenePerWaveSettings[m_SceneryIndex];
				scenerySwitch = true;
				m_WaveSceneryRepeatCount = 0;
			}
			var m_LocalPositions = new Stack<Vector3>();
			m_BattleSetup.position = currentSceneryWaveSetting.SceneryRoot.position;
			DIContainerInfrastructure.TutorialMgr.ShowTutorialGuideIfNecessary("entered_battle_wave", m_Model.CurrentWaveIndex.ToString());
			switch (currentSceneryWaveSetting.SwitchModeToNextWaveBattleground)
			{
			case SceneSwitchMode.None:
				yield return new WaitForSeconds(DIContainerLogic.GetPacingBalancing().BaseBattleEndDelay);
				m_BattleUI.UpdateProgressBar();
				break;
			case SceneSwitchMode.ActionTreeInOut:
				yield return new WaitForSeconds(DIContainerLogic.GetPacingBalancing().BaseBattleEndDelay * 0.5f);
				if (currentSceneryWaveSetting.OutBattleActionTree)
				{
					yield return StartCoroutine(ExecuteActionTree(currentSceneryWaveSetting.OutBattleActionTree));
				}
				m_BattleUI.UpdateProgressBar();
				if (currentSceneryWaveSetting.InBattleActionTree)
				{
					yield return StartCoroutine(ExecuteActionTree(currentSceneryWaveSetting.InBattleActionTree));
				}
				break;
			case SceneSwitchMode.WalkRight:
			{
				var duration3 = DIContainerLogic.GetPacingBalancing().ScenerySwitchTimeWalk;
				if (scenerySwitch)
				{
					for (var j = m_Model.m_CombatantsByInitiative.Count - 1; j >= 0; j--)
					{
						var c6 = m_Model.m_CombatantsByInitiative[j];
						if (c6.CombatantFaction == Faction.Birds)
						{
							c6.CombatantView.PlayGoToPosition(Vector3.Scale(m_BattleAreaPositioning.position - m_BattleArea.position, new Vector3(1f, 0f, 0f)), duration3, true);
						}
					}
				}
				m_BattleCameraTween.m_StartTransform = m_BattleCameraTween.transform;
				m_BattleCameraTween.m_EndOffset = m_BattleSetup.transform.position - m_BattleCameraTween.transform.position;
				m_BattleCameraTween.m_DurationInSeconds = duration3;
				m_BattleCameraTween.Play();
				yield return new WaitForSeconds(duration3 * 0.5f);
				m_BattleUI.UpdateProgressBar();
				yield return new WaitForSeconds(duration3 * 0.5f);
				break;
			}
			case SceneSwitchMode.RunRight:
			{
				var duration3 = DIContainerLogic.GetPacingBalancing().ScenerySwitchTimeRun;
				if (scenerySwitch)
				{
					for (var m = m_Model.m_CombatantsByInitiative.Count - 1; m >= 0; m--)
					{
						var c5 = m_Model.m_CombatantsByInitiative[m];
						if (c5.CombatantFaction == Faction.Birds)
						{
							c5.CombatantView.PlayGoToPosition(Vector3.Scale(m_BattleAreaPositioning.position - m_BattleArea.position, new Vector3(1f, 0f, 0f)), duration3, true);
						}
					}
				}
				m_BattleCameraTween.m_StartTransform = m_BattleCameraTween.transform;
				m_BattleCameraTween.m_EndOffset = m_BattleSetup.transform.position - m_BattleCameraTween.transform.position;
				m_BattleCameraTween.m_DurationInSeconds = duration3;
				m_BattleCameraTween.Play();
				yield return new WaitForSeconds(duration3 * 0.5f);
				m_BattleUI.UpdateProgressBar();
				yield return new WaitForSeconds(duration3 * 0.5f);
				break;
			}
			case SceneSwitchMode.Up:
			case SceneSwitchMode.Down:
			{
				var duringBirdsLeave = birdsLeaveInterlude != null ? StartCoroutine(birdsLeaveInterlude()) : null;
				birdsLeaveInterlude = null;
				yield return StartCoroutine(LeaveBirds(false));
				if (duringBirdsLeave != null)
				{
					yield return duringBirdsLeave;
				}
				var duration3 = DIContainerLogic.GetPacingBalancing().ScenerySwitchTimeWalk;
				m_BattleArea.position = m_BattleAreaPositioning.position;
				m_BattleCameraTween.m_StartTransform = m_BattleCameraTween.transform;
				m_BattleCameraTween.m_EndOffset = m_BattleSetup.transform.position - m_BattleCameraTween.transform.position;
				m_BattleCameraTween.m_DurationInSeconds = duration3;
				m_BattleCameraTween.Play();
				yield return new WaitForSeconds(duration3 * 0.5f);
				m_BattleUI.UpdateProgressBar();
				yield return new WaitForSeconds(duration3 * 0.5f);
				yield return StartCoroutine(EnterBirds());
				break;
			}
			default:
				yield return new WaitForSeconds(DIContainerLogic.GetPacingBalancing().BaseBattleEndDelay);
				m_BattleUI.UpdateProgressBar();
				break;
			}
		}
		// The birds didn't walk off (no floor change): play it now.
		if (birdsLeaveInterlude != null)
		{
			yield return StartCoroutine(birdsLeaveInterlude());
		}
		for (var l = m_Model.m_CombatantsByInitiative.Count - 1; l >= 0; l--)
		{
			var c4 = m_Model.m_CombatantsByInitiative[l];
			if (c4.CombatantFaction == Faction.Birds)
			{
				c4.CombatantView.transform.parent = m_BattleAreaPositioning;
			}
		}
		m_BattleArea.position = m_BattleAreaPositioning.position;
		for (var k = m_Model.m_CombatantsByInitiative.Count - 1; k >= 0; k--)
		{
			var c3 = m_Model.m_CombatantsByInitiative[k];
			if (c3.CombatantFaction == Faction.Birds)
			{
				c3.CombatantView.transform.parent = m_BattleArea;
			}
		}
		yield return StartCoroutine(PlaceCharacter(m_PigCenterPosition, Faction.Pigs));
		SwapCrystalDirector.For(this).OnWavePigsPlaced();
		if (m_BirdUnlock != null)
		{
			m_BirdUnlock.NotifyWavePigsPlaced(this);
		}
		if (IsIntroBossWave(m_Model))
		{
			// Porky and Wiz Pig make their cutscene entrances (MoveByClip nodes in the wave's tree, which run in this same
			// frame) and land on their slots: put them on the slots and skip the battle's walk-in.
			foreach (var pig in m_Model.m_CombatantsPerFaction[Faction.Pigs].Where(c => c.CombatantView != null))
			{
				pig.CombatantView.transform.localPosition -= pig.CombatantView.m_InitialStartPosOffset;
				pig.Entered = true;
			}
			AttachIntroGroundShadows();
			// A bird knocked out in wave 0 stays down through the cutscene (no rage).
			var introTree = GetActionTreeForBattle(m_Model.CurrentWaveIndex, true, true);
			if (introTree != null)
			{
				BindKnockedOutBirdsToNothing(introTree.Tree);
			}
		}
		var summedEnterDelay = (float)m_Model.m_CombatantsByInitiative.Count(c => c.CombatantFaction == Faction.Pigs) * DIContainerLogic.GetPacingBalancing().PerCombatantEnterDelay + DIContainerLogic.GetPacingBalancing().BaseBattleEnterDelay;
		if (base.Model.Balancing.EnvironmentalStartWave == base.Model.CurrentWaveIndex + 1)
		{
			var skillEffectId = string.Empty;
			if (base.Model.Balancing.EnvironmentalEffects != null && base.Model.Balancing.EnvironmentalEffects.TryGetValue(Faction.Birds, out skillEffectId))
			{
				var effect = new SkillGameData(skillEffectId);
				if (effect.Balancing.SkillTemplateType == "AddPrincePorky")
				{
					yield return StartCoroutine(effect.GenerateSkillBattleData().DoAction(base.Model, base.Model.m_CombatantsPerFaction[Faction.Birds][0], base.Model.m_CombatantsPerFaction[Faction.Birds][0]));
					base.Model.m_CombatantsPerFaction[Faction.Birds][0].IsAttacking = false;
				}
			}
		}
		var tree = GetActionTreeForBattle(m_Model.CurrentWaveIndex, true, true);
		if (tree != null)
		{
			if (!tree.m_LetPigsWaitForEnter)
			{
				yield return StartCoroutine(EnterPigs());
			}
			if (tree.m_ExecuteBeforeWave)
			{
				// The intro's cutscene before its boss wave plays without the birds' health bars.
				var introCutscene = IsIntroBossWave(m_Model) && tree.m_BlockBattleExecution;
				if (introCutscene)
				{
					HideBattleOverlays(m_Model.m_CombatantsPerFaction.Values.SelectMany(f => f).ToList());
				}
				if (tree.m_BlockBattleExecution)
				{
					yield return StartCoroutine(ExecuteActionTree(tree));
				}
				else
				{
					StartCoroutine(ExecuteActionTree(tree));
				}
				if (introCutscene)
				{
					ShowHealthBars(m_Model.m_CombatantsPerFaction.Values.SelectMany(f => f).ToList());
				}
			}
			if (tree.m_LetPigsWaitForEnter)
			{
				yield return StartCoroutine(EnterPigs());
			}
		}
		else
		{
			yield return StartCoroutine(EnterPigs());
		}
		// The intro's boss wave pigs are already on their slots after its cutscene: no walk-in to wait for.
		var introPigsPlaced = IsIntroBossWave(m_Model);
		yield return new WaitForSeconds(introPigsPlaced ? 0f : summedEnterDelay);
		foreach (var combatant in m_Model.m_CombatantsByInitiative.Where(c => c.CombatantFaction == Faction.Pigs))
		{
			combatant.CombatantView.SpawnHealthBar();
		}
		yield return new WaitForSeconds(introPigsPlaced ? 0f : DIContainerLogic.GetPacingBalancing().AfterEnterBattleGroundDelay - summedEnterDelay);
		DIContainerLogic.GetBattleService().AddPassiveEffects(base.Model);
		foreach (var bird in base.Model.m_CombatantsByInitiative.Where(c => c.CombatantFaction == Faction.Birds))
		{
			if (bird.StartedHisTurn)
			{
				bird.RaiseTurnStarted(m_Model.m_CurrentTurn);
			}
			bird.ActedThisTurn = false;
			bird.UsedConsumable = false;
		}
		if (m_BirdUnlock != null)
		{
			// The wave's scripted part (the last wave: the pigs make the bird mad), then the bird goes first.
			yield return StartCoroutine(m_BirdUnlock.OnWaveReady(this));
			m_Model.m_CombatantsNotActed.Clear();
			m_Model.m_CombatantsOutOfInitiativeOrder.Clear();
			m_Model.CurrentCombatant = null;
		}
		if (IsIntroBossWave(m_Model))
		{
			// The birds open the fight against Porky and Wiz Pig: drop what is left of the turn the last wave ended in, so
			// the next step starts a new turn in initiative order (birds before pigs).
			m_Model.m_CombatantsNotActed.Clear();
			m_Model.m_CombatantsOutOfInitiativeOrder.Clear();
			m_Model.CurrentCombatant = null;
		}
		m_LockControlHUDs = false;
		m_Ended = false;
		DIContainerInfrastructure.BackButtonMgr.DeRegisterBlockReason("battle_wave_change");
		DIContainerInfrastructure.BackButtonMgr.DeRegisterBlockReason("battle_init");
		yield return new WaitForSeconds(0.75f);
		while (!PlacedCharactersAtLeastOnce)
		{
			yield return new WaitForEndOfFrame();
		}
		StartCoroutine("DoNextStep");
	}

	protected virtual void m_Model_InitiativeChanged()
	{
		for (var num = m_Model.m_CombatantsByInitiative.Count - 1; num >= 0; num--)
		{
			var combatant = m_Model.m_CombatantsByInitiative[num];
			if (combatant.CombatantView != null)
			{
				combatant.CombatantView.UpdateInitiative();
			}
		}
	}

	protected void DeRegisterEventHandlers()
	{
		DIContainerInfrastructure.GetCurrentPlayer().CharacterLevelChanged -= BattleMgr_CharacterLevelChanged;
		if (m_Model != null)
		{
			m_Model.InitiativeChanged -= m_Model_InitiativeChanged;
			m_Model.RageIncreased -= OnRageMeterIncrease;
			if (m_BattleUI != null && m_BattleUI.m_RageMeter != null)
			{
				m_Model.RageDecreasedByOpponent -= m_BattleUI.m_RageMeter.OnRageDecreasedByOpponent;
				m_Model.RageUsed -= m_BattleUI.m_RageMeter.OnRageUsed;
			}
			m_Model.WaveDone -= m_Model_WaveDone;
			m_Model.SummonCombatant -= m_Summon_Combatants;
		}
	}

	public override void SpawnLootEffects(List<IInventoryItemGameData> pigDefeatedLoot, Vector3 position, Vector3 scale, bool useBonus)
	{
		for (var i = 0; i < pigDefeatedLoot.Count; i++)
		{
			var inventoryItemGameData = pigDefeatedLoot[i];
			if (inventoryItemGameData.ItemBalancing.NameId == "experience")
			{
				StartCoroutine(SpawnExperienceCo(position, scale, inventoryItemGameData, useBonus));
			}
			if (inventoryItemGameData.ItemBalancing.NameId == "gold")
			{
				DIContainerInfrastructure.GetCoreStateMgr().m_GenericUI.EnterPlayerStatControllerInBattle(GenericUIStateMgr.PlayerStatsType.Snoutlings, m_BattleUI);
				for (var j = 0; j < inventoryItemGameData.ItemValue; j++)
				{
					var adv = useBonus && j % 2 == 0;
					StartCoroutine(SpawnCoin(position, scale, UnityEngine.Random.Range(0.1f, 0.5f), adv));
				}
			}
			if (inventoryItemGameData.ItemBalancing.NameId == "lucky_coin")
			{
				DIContainerInfrastructure.GetCoreStateMgr().m_GenericUI.EnterPlayerStatControllerInBattle(GenericUIStateMgr.PlayerStatsType.LuckyCoins, m_BattleUI);
				for (var k = 0; k < inventoryItemGameData.ItemValue; k++)
				{
					StartCoroutine(SpawnLuckyCoin(position, scale, UnityEngine.Random.Range(0.1f, 0.5f)));
				}
			}
			if (inventoryItemGameData.ItemValue > 0 && inventoryItemGameData.ItemBalancing.NameId == "mastery_current")
			{
				DIContainerInfrastructure.GetCoreStateMgr().m_GenericUI.m_XPBarController.Enter();
				StartCoroutine(SpawnMasteryBadge(position, scale, UnityEngine.Random.Range(0.1f, 0.5f), useBonus));
			}
		}
	}

	protected IEnumerator SpawnExperienceCo(Vector3 position, Vector3 scale, IInventoryItemGameData item, bool useBonus)
	{
		DIContainerInfrastructure.GetCoreStateMgr().m_GenericUI.m_XPBarController.Enter();
		var xps = item.ItemValue;
		if (xps >= 2)
		{
			xps /= 2;
		}
		for (var i = 0; i < xps; i++)
		{
			StartCoroutine(SpawnExp(adv: useBonus && i % 2 == 0, position: position, scale: scale, delay: UnityEngine.Random.Range(0.1f, 0.5f)));
		}
		yield return new WaitForSeconds(0.8f);
	}

	protected IEnumerator SpawnLuckyCoin(Vector3 position, Vector3 scale, float delay)
	{
		yield return new WaitForSeconds(delay);
		var randomInCircle = UnityEngine.Random.insideUnitCircle * 10f;
		var spawnPos = new Vector3(randomInCircle.x, randomInCircle.y, 0f);
		var coin = DIContainerInfrastructure.GetBattleEffectAssetProvider().InstantiateObject(DIContainerLogic.GetVisualEffectsBalancing().LuckyCoinsEffect, m_BattleArea, position, Quaternion.identity);
		coin.transform.position = position;
		coin.transform.parent = m_BattleArea;
		coin.transform.localPosition += spawnPos;
		yield return new WaitForSeconds(coin.GetComponent<BattleLootVisualization>().MoveTime * 1.5f);
		var coinTween = coin.GetComponent<CHMotionTween>();
		coinTween.m_StartTransform = coin.transform;
		coinTween.m_EndTransform = DIContainerInfrastructure.GetCoreStateMgr().m_GenericUI.m_PlayerStatsController[1].m_StatBar.GoldCoinDisplay;
		coinTween.m_EndOffset = m_BattleSetup.transform.position;
		coinTween.m_DurationInSeconds = DIContainerInfrastructure.GetCoreStateMgr().m_GenericUI.m_PlayerStatsController[1].m_StatBar.GetEnterDuration();
		coinTween.Play();
		yield return new WaitForSeconds(coinTween.MovementDuration);
		UnityEngine.Object.Destroy(coin);
		yield return new WaitForSeconds(DIContainerInfrastructure.GetCoreStateMgr().m_GenericUI.UpdateLuckyCoinsBar());
	}

	protected IEnumerator SpawnMasteryBadge(Vector3 position, Vector3 scale, float delay, bool adv)
	{
		yield return new WaitForSeconds(delay);
		var randomInCircle = UnityEngine.Random.insideUnitCircle * 10f;
		var spawnPos = new Vector3(randomInCircle.x, randomInCircle.y, 0f);
		var masteryEffect = DIContainerLogic.GetVisualEffectsBalancing().MasteryEffect;
		if (adv)
		{
			masteryEffect += "_Adv";
		}
		var badge = DIContainerInfrastructure.GetBattleEffectAssetProvider().InstantiateObject(masteryEffect, m_BattleArea, position, Quaternion.identity);
		badge.transform.position = position;
		badge.transform.parent = m_BattleArea;
		badge.transform.localPosition += spawnPos;
		yield return new WaitForSeconds(badge.GetComponent<BattleLootVisualization>().MoveTime * 1.5f);
		var badgeTween = badge.GetComponent<CHMotionTween>();
		badgeTween.m_StartTransform = badge.transform;
		badgeTween.m_EndTransform = DIContainerInfrastructure.GetCoreStateMgr().m_GenericUI.m_XPBarController.LevelDisplay;
		badgeTween.m_EndOffset = m_BattleSetup.transform.position;
		badgeTween.m_DurationInSeconds = DIContainerInfrastructure.GetCoreStateMgr().m_GenericUI.m_XPBarController.GetEnterDuration();
		badgeTween.Play();
		yield return new WaitForSeconds(badgeTween.MovementDuration);
		UnityEngine.Object.Destroy(badge);
	}

	public override IEnumerator SpawnCoin(Vector3 position, Vector3 scale, float delay, bool adv)
	{
		yield return new WaitForSeconds(delay);
		var randomInCircle = UnityEngine.Random.insideUnitCircle * 10f;
		var spawnPos = new Vector3(randomInCircle.x, randomInCircle.y, 0f);
		var coinEffect = DIContainerLogic.GetVisualEffectsBalancing().CoinsEffect;
		if (adv)
		{
			coinEffect += "_Adv";
		}
		var coin = DIContainerInfrastructure.GetBattleEffectAssetProvider().InstantiateObject(coinEffect, m_BattleArea, position, Quaternion.identity);
		coin.transform.position = position;
		coin.transform.parent = m_BattleArea;
		coin.transform.localPosition += spawnPos;
		yield return new WaitForSeconds(coin.GetComponent<BattleLootVisualization>().MoveTime * 1.5f);
		var genericUI = DIContainerInfrastructure.GetCoreStateMgr().m_GenericUI;
		var coinTween = coin.GetComponent<CHMotionTween>();
		coinTween.m_StartTransform = coin.transform;
		coinTween.m_EndTransform = genericUI.m_PlayerStatsController[0].m_StatBar.GoldCoinDisplay;
		coinTween.m_EndOffset = m_BattleSetup.transform.position;
		coinTween.m_DurationInSeconds = genericUI.m_PlayerStatsController[0].m_StatBar.GetEnterDuration();
		coinTween.Play();
		yield return new WaitForSeconds(coinTween.MovementDuration);
		UnityEngine.Object.Destroy(coin);
		yield return new WaitForSeconds(genericUI.UpdateCoinsBar(true));
	}

	public override IEnumerator SpawnExp(Vector3 position, Vector3 scale, float delay, bool adv)
	{
		yield return new WaitForSeconds(delay);
		var randomInCircle = UnityEngine.Random.insideUnitCircle * 10f;
		var spawnPos = new Vector3(randomInCircle.x, randomInCircle.y, 0f);
		var xpEffect = DIContainerLogic.GetVisualEffectsBalancing().ExpEffect;
		if (adv)
		{
			xpEffect += "_Adv";
		}
		var xp = DIContainerInfrastructure.GetBattleEffectAssetProvider().InstantiateObject(xpEffect, m_BattleArea, position, Quaternion.identity);
		xp.transform.position = position;
		xp.transform.parent = m_BattleArea;
		xp.transform.localPosition += spawnPos;
		yield return new WaitForSeconds(xp.GetComponent<BattleLootVisualization>().MoveTime * 1.5f);
		var xpTween = xp.GetComponent<CHMotionTween>();
		xpTween.m_StartTransform = xp.transform;
		xpTween.m_EndTransform = DIContainerInfrastructure.GetCoreStateMgr().m_GenericUI.m_XPBarController.LevelDisplay;
		xpTween.m_EndOffset = m_BattleSetup.transform.position;
		xpTween.m_DurationInSeconds = DIContainerInfrastructure.GetCoreStateMgr().m_GenericUI.m_XPBarController.GetEnterDuration();
		xpTween.Play();
		yield return new WaitForSeconds(xpTween.MovementDuration);
		UnityEngine.Object.Destroy(xp);
		yield return new WaitForSeconds(DIContainerInfrastructure.GetCoreStateMgr().m_GenericUI.m_XPBarController.UpdateAnim());
	}

	public override IEnumerator SpawnBonus(Vector3 position, Vector3 scale, float delay)
	{
		yield return new WaitForSeconds(delay);
		var randomInCircle = UnityEngine.Random.insideUnitCircle * 10f;
		var spawnPos = new Vector3(randomInCircle.x, randomInCircle.y, 0f);
		var bonus = DIContainerInfrastructure.GetBattleEffectAssetProvider().InstantiateObject(DIContainerLogic.GetVisualEffectsBalancing().BonusEffect, m_BattleArea, position, Quaternion.identity);
		bonus.transform.position = position;
		bonus.transform.parent = m_BattleArea;
		bonus.transform.localPosition += spawnPos;
		yield return new WaitForSeconds(0.5f);
		UnityEngine.Object.Destroy(bonus);
		yield return new WaitForSeconds(DIContainerInfrastructure.GetCoreStateMgr().m_GenericUI.m_XPBarController.UpdateAnim());
	}

	public override void EnterConsumableButton()
	{
	}

	public override void LeaveConsumableButton()
	{
	}

	public void AutoBattleSelectRageSkillWithFallback()
	{
		if (!base.Model.IsRageFull(Faction.Birds) || base.Model.m_CombatantsPerFaction[Faction.Birds].Any(b => b is BirdCombatant && (b as BirdCombatant).UseRage))
		{
			return;
		}
		var list = base.Model.m_CombatantsPerFaction[Faction.Birds].Where(b => b.AutoBattleReadyForRage() && !ABH.GameDatas.Battle.Skills.AttackAndForceMoveOrder.IsRageBlocked(base.Model, b)).ToList();
		if (list == null || list.Count == 0)
		{
			list = base.Model.m_CombatantsPerFaction[Faction.Birds].Where(b => b.CurrentHealth > 0f && b.IsRageAvailiable && !ABH.GameDatas.Battle.Skills.AttackAndForceMoveOrder.IsRageBlocked(base.Model, b)).ToList();
			if (list != null && list.Count > 0)
			{
				(list[0] as BirdCombatant).UseRage = true;
			}
		}
		else
		{
			var num = Mathf.RoundToInt(UnityEngine.Random.Range(0f, list.Count - 1));
			if (num < list.Count && list[num] is BirdCombatant)
			{
				(list[num] as BirdCombatant).UseRage = true;
			}
		}
	}

	public void AutoBattleSelectRageSkill()
	{
		if (!base.Model.IsRageFull(Faction.Birds) || base.Model.m_CombatantsPerFaction[Faction.Birds].Any(b => b is BirdCombatant && (b as BirdCombatant).UseRage))
		{
			return;
		}
		var list = base.Model.m_CombatantsPerFaction[Faction.Birds].Where(b => b.AutoBattleReadyForRage() && !ABH.GameDatas.Battle.Skills.AttackAndForceMoveOrder.IsRageBlocked(base.Model, b)).ToList();
		if (list != null && list.Count != 0)
		{
			var num = Mathf.RoundToInt(UnityEngine.Random.Range(0f, list.Count - 1));
			if (num < list.Count && list[num] is BirdCombatant)
			{
				(list[num] as BirdCombatant).UseRage = true;
			}
		}
	}

	public bool AutoBattleDoRage()
	{
		if (!IsLastWave() && !base.Model.m_CombatantsPerFaction[Faction.Pigs].Any(p => p.CurrentHealth / p.ModifiedHealth > 0.5f))
		{
			return false;
		}
		return true;
	}

	public override IEnumerator DoNextStep()
	{
		while (!DIContainerInfrastructure.GetCoreStateMgr().m_InterfaceCamera.gameObject.activeInHierarchy)
		{
			yield return new WaitForEndOfFrame();
		}
		var elapsed = 0f;
		while (m_blocked && elapsed < DIContainerLogic.GetPacingBalancing().FallBackTimeWaitForBlockedMainLoop)
		{
			elapsed += Time.deltaTime;
			yield return new WaitForEndOfFrame();
		}
		List<BirdCommand> aiTurn = null;
		if (WaveEnded)
		{
			DebugLog.Log(GetType(), "DoNextStep: Wave Ended!");
			WaveEnded = false;
			base.Model.CurrentCombatant = null;
			actingCharacters.Clear();
			yield break;
		}
		if (!m_NewTurnStart)
		{
			m_NewTurnStart = true;
			foreach (var character in base.Model.m_CombatantsByInitiative.Where(c => c.CombatantFaction == Faction.Pigs).ToList())
			{
				character.ActedThisTurn = false;
			}
		}
		// Bacon Draft: a side with nobody standing gets its fallen pigs back from its deck right away.
		if (BaconDraft.IsActive(m_Model))
		{
			yield return StartCoroutine(BaconDraftDirector.For(this).ReplaceIfWipedOut());
		}
		m_LastStepTurn = base.Model.m_CurrentTurn;
		DIContainerLogic.GetBattleService().UpdateCurrentCombatant(base.Model);
		if (m_LastStepTurn != base.Model.m_CurrentTurn)
		{
			m_NewTurnStart = false;
			if (BaconDraft.IsActive(m_Model))
			{
				// A knocked out hero ally's revive moves on (only that: the arena's version also re-applies every passive).
				yield return StartCoroutine(BaconDraftDirector.For(this).ReviveTick(Faction.Birds));
			}
			else if (m_Model.IsPvP)
			{
				yield return StartCoroutine(DoKnockedOutOnesTurnForFaction(base.Model.m_CombatantsPerFaction[Faction.Birds].Where(c => c.IsKnockedOut).ToList()));
			}
			if (!m_Model.IsPvP)
			{
				yield return StartCoroutine(DoKnockedOutTurns());
			}
		}
		var notActedBirds = base.Model.m_CombatantsByInitiative.Where(c => c.CombatantFaction == Faction.Birds && !c.ActedThisTurn).ToList();
		if (base.Model.CurrentCombatant.CombatantFaction == Faction.Birds)
		{
			// The combo moves the pigs played this turn go off together (ComboMoveDirector).
			var pigCombos = ComboMoveDirector.For(this);
			if (pigCombos.HasPending(Faction.Pigs))
			{
				yield return StartCoroutine(pigCombos.Resolve(Faction.Pigs));
				if (pigCombos.LastResolveActed)
				{
					yield return StartCoroutine(CheckForStageProgressOrBattleEnd());
					if (WaveEnded)
					{
						WaveEnded = false;
						base.Model.CurrentCombatant = null;
						actingCharacters.Clear();
						yield break;
					}
				}
			}
			// Swap crystals placed after every pig act at the end of the pigs' turn.
			yield return StartCoroutine(SwapCrystalDirector.For(this).TakeCrystalTurns(null));
			var pigsCopy2 = base.Model.m_CombatantsByInitiative.Where(c => c.CombatantFaction == Faction.Pigs).ToList();
			for (var i = 0; i < pigsCopy2.Count; i++)
			{
				DIContainerLogic.GetBattleService().ApplyEffectsOnTriggerType(base.Model.m_CurrentTurn, EffectTriggerType.OnHealPerTurn, pigsCopy2[i], null);
			}
			DebugLog.Log(GetType(), "DoNextTurn: Start Birds Turn!");
			if (base.Model.m_CurrentTurn == 1)
			{
				m_BattleUI.ShowTurnIndicator(Faction.None, Faction.Birds);
				DIContainerLogic.GetPvpObjectivesService().RoundOver();
			}
			else
			{
				m_BattleUI.ShowTurnIndicator(Faction.Pigs, Faction.Birds);
				DIContainerLogic.GetPvpObjectivesService().RoundOver();
			}
			if (base.Model.IsPvP && !BaconDraft.IsActive(m_Model) && DIContainerInfrastructure.GetCurrentPlayer().Data.PvPTutorialDisplayState == 1 && base.Model.m_CurrentTurn > 0)
			{
				StartCoroutine(m_BattleUI.HideAndShowPvPTip(3));
			}
			// Bacon Draft: the player replaces pigs that fell since their last turn, from their deck.
			if (BaconDraft.IsActive(m_Model) && !base.Model.m_PigsStartTurn)
			{
				yield return StartCoroutine(BaconDraftDirector.For(this).ReplaceFallen(Faction.Birds));
				notActedBirds = base.Model.m_CombatantsByInitiative.Where(c => c.CombatantFaction == Faction.Birds && !c.ActedThisTurn).ToList();
				BaconDraftDirector.For(this).BeginTurn(Faction.Birds);
			}
			m_BirdTurnStarted = true;
			for (var j = 0; j < base.Model.m_CombatantsPerFaction[Faction.Birds].Count; j++)
			{
				var bird = base.Model.m_CombatantsPerFaction[Faction.Birds][j];
				if (bird.CombatantView != null) bird.CombatantView.ToggleReviveme(true);
			}
			var waitTimeBirds = 0f;
			var birdsCopy = base.Model.m_CombatantsByInitiative.Where(c => c.CombatantFaction == Faction.Birds).ToList();
			foreach (var bannerCombatant in base.Model.m_CombatantsByInitiative.Where(c => c.IsBanner))
			{
				bannerCombatant.ActedThisTurn = true;
			}
			for (var k = 0; k < birdsCopy.Count; k++)
			{
				var character2 = birdsCopy[k];
				character2.ActedThisTurn = false;
				character2.CombatantView.m_CommandGiven = false;
				DIContainerLogic.GetBattleService().ApplyEffectsOnTriggerType(base.Model.m_CurrentTurn, EffectTriggerType.OnDealDamagePerTurn, character2, null);
				DIContainerLogic.GetBattleService().HealCurrentTurn(character2, m_Model);
				DIContainerLogic.GetBattleService().DealDamageFromCurrentTurn(character2, m_Model, null);
				character2.RaiseTurnStarted(base.Model.m_CurrentTurn);
			}
			for (var l = 0; l < birdsCopy.Count; l++)
			{
				if (birdsCopy[l].CurrrentEffects.Values.Any(e => e.m_Effects.Any(IsVisiblePerTurnEffect)))
				{
					waitTimeBirds = DIContainerLogic.GetPacingBalancing().TimeForFocusInituativeAndDOTS;
					break;
				}
			}
			yield return new WaitForSeconds(waitTimeBirds);
			m_Model.RaiseBirdsTurnStarted(base.Model.m_CurrentTurn);
			yield return StartCoroutine(CheckForStageProgressOrBattleEnd());
			// Bacon Draft: timed summons of the player's pigs (an Ironclad's Bird Catcher) arrive as their turn starts.
			if (BaconDraft.IsActive(m_Model) && m_CurrentSummonAction != null)
			{
				yield return StartCoroutine(m_CurrentSummonAction());
				m_CurrentSummonAction = null;
				m_QueuedSummonCount = 0;
			}
			if (m_HasRevived)
			{
				notActedBirds = base.Model.m_CombatantsByInitiative.Where(c => c.CombatantFaction == Faction.Birds && !c.ActedThisTurn).ToList();
				m_HasRevived = false;
			}
			// Porky's Duel: the bird he knocked back and Porky go first, then the rest of the cast (the duel bird has acted).
			var duel = DuelDirector.Find(this);
			if (duel != null && duel.IsActive && !base.Model.m_PigsStartTurn)
			{
				yield return StartCoroutine(duel.RunDuelRound());
				if (WaveEnded)
				{
					WaveEnded = false;
					base.Model.CurrentCombatant = null;
					foreach (var bird4 in base.Model.m_CombatantsByInitiative.Where(c => c.CombatantFaction == Faction.Birds))
					{
						bird4.ActedThisTurn = false;
					}
					actingCharacters.Clear();
					yield break;
				}
				duel.IsolateMainGroup();
			}
			for (var m = 0; m < notActedBirds.Count; m++)
			{
				var character3 = notActedBirds[m];
				if (base.Model.m_PigsStartTurn || (duel != null && duel.SitsOutTurn(character3)))
				{
					character3.ActedThisTurn = true;
				}
				else if (character3.IsAlive && !character3.ActedThisTurn)
				{
					if (character3.CombatantView.m_CounterAttack)
					{
						yield return StartCoroutine(character3.CombatantView.CounterAttack());
					}
					StartCoroutine(StartCombatantTurn(character3));
				}
				if (m < notActedBirds.Count - 1)
				{
					DIContainerLogic.GetBattleService().UpdateCurrentCombatant(base.Model);
				}
			}
			base.IsConsumableUsePossible = !base.AutoBattle;
			DebugLog.Log(GetType(), "DoNextTurn: Birds Turn!");
			if (m_Model.CurrentCombatant != null && m_Model.CurrentCombatant.CombatantFaction == Faction.Birds && AutoBattleDoRage())
			{
				AutoBattleSelectRageSkillWithFallback();
			}
			base.IsPausePossible = true;
			while (base.Model.m_CombatantsByInitiative.Where(c => c.CombatantFaction == Faction.Birds && !c.ActedThisTurn).ToList().Count > 0)
			{
				yield return new WaitForEndOfFrame();
				if (m_ForcedCheckProgress)
				{
					m_ForcedCheckProgress = false;
					yield return new WaitForSeconds(1f);
					yield return StartCoroutine(CheckForStageProgressOrBattleEnd());
					DIContainerLogic.GetBattleService().ReSetCurrentInitiative(m_Model);
				}
				if (!WaveEnded)
				{
					continue;
				}
				DebugLog.Log(GetType(), "DoNextTurn: Wave Ended!");
				WaveEnded = false;
				base.Model.CurrentCombatant = null;
				foreach (var bird2 in base.Model.m_CombatantsByInitiative.Where(c => c.CombatantFaction == Faction.Birds))
				{
					bird2.ActedThisTurn = false;
				}
				actingCharacters.Clear();
				yield break;
			}
			if (duel != null)
			{
				duel.EndIsolation();
			}
			var birdsCopy2 = base.Model.m_CombatantsByInitiative.Where(c => c.CombatantFaction == Faction.Birds).ToList();
			for (var i3 = 0; i3 < birdsCopy2.Count; i3++)
			{
				DIContainerLogic.GetBattleService().ApplyEffectsOnTriggerType(base.Model.m_CurrentTurn, EffectTriggerType.OnHealPerTurn, birdsCopy2[i3], null);
			}
			base.IsConsumableUsePossible = false;
			if (m_BirdTurnStarted && !base.Model.m_PigsStartTurn)
			{
				m_BirdTurnStarted = false;
				m_BattleUI.LeaveSingleRevivePopup();
				for (var i2 = 0; i2 < base.Model.m_CombatantsPerFaction[Faction.Birds].Count; i2++)
				{
					var bird3 = base.Model.m_CombatantsPerFaction[Faction.Birds][i2];
					if (bird3.CombatantView != null) bird3.CombatantView.ToggleReviveme(false);
				}
				foreach (var character4 in base.Model.m_CombatantsByInitiative.Where(c => c.CombatantFaction == Faction.Birds))
				{
					// The duel bird is already back on its spot in the duel area.
					if (character4.CombatantView != null && character4.IsParticipating && !DuelDirector.IsDuelist(this, character4))
					{
						character4.CombatantView.PlayGoToBasePosition();
					}
				}
				yield return new WaitForSeconds(DIContainerLogic.GetPacingBalancing().TimeFromFocusPosToBasePosInSec);
			}
			// The combo moves the birds played this turn go off together (ComboMoveDirector).
			var birdCombos = ComboMoveDirector.For(this);
			if (birdCombos.HasPending(Faction.Birds))
			{
				yield return StartCoroutine(birdCombos.Resolve(Faction.Birds));
				if (birdCombos.LastResolveActed)
				{
					yield return StartCoroutine(CheckForStageProgressOrBattleEnd());
					if (WaveEnded)
					{
						WaveEnded = false;
						base.Model.CurrentCombatant = null;
						actingCharacters.Clear();
						yield break;
					}
				}
			}
			// Turn counting stars: the birds' turn ends here (not when the pigs got to start the round)
			if (!base.Model.m_PigsStartTurn)
			{
				BattleStars.OnBirdsTurnEnded(base.Model);
			}
			base.Model.m_PigsStartTurn = false;
			DebugLog.Log(GetType(), "DoNextTurn: Pigs Turn started");
			if (base.Model.IsPvP && !BaconDraft.IsActive(m_Model))
			{
				yield return StartCoroutine(DoKnockedOutOnesTurnForFaction(base.Model.m_CombatantsPerFaction[Faction.Pigs].Where(c => c.IsKnockedOut).ToList()));
				aiTurn = DIContainerLogic.GetBattleService().m_PvpIntelligence.CalculateTurn(base.Model);
			}
			LogCharactersByInitiative();
			DIContainerLogic.GetPvpObjectivesService().RoundOver();
			m_BattleUI.ShowTurnIndicator(Faction.Birds, Faction.Pigs);
			if (base.Model.IsPvP && !BaconDraft.IsActive(m_Model) && DIContainerInfrastructure.GetCurrentPlayer().Data.PvPTutorialDisplayState == 1)
			{
				StartCoroutine(m_BattleUI.HideAndShowPvPTip(2));
			}
			// Bacon Draft: the opponent replaces its fallen pigs from its deck.
			if (BaconDraft.IsActive(m_Model))
			{
				yield return StartCoroutine(BaconDraftDirector.For(this).ReviveTick(Faction.Pigs));
				yield return StartCoroutine(BaconDraftDirector.For(this).ReplaceFallen(Faction.Pigs));
				// Only MovesPerTurn of the opponent's combatants act this turn.
				BaconDraftDirector.For(this).BeginTurn(Faction.Pigs);
			}
			var waitTime = 0f;
			var pigsCopy = base.Model.m_CombatantsByInitiative.Where(c => c.CombatantFaction == Faction.Pigs).ToList();
			for (var n = 0; n < pigsCopy.Count; n++)
			{
				var combatant2 = pigsCopy[n];
				// Porky had his already, before his duel turn.
				if (duel != null && duel.AlreadyTickedThisTurn(combatant2))
				{
					continue;
				}
				DIContainerLogic.GetBattleService().ApplyEffectsOnTriggerType(base.Model.m_CurrentTurn, EffectTriggerType.OnDealDamagePerTurn, combatant2, null);
				DIContainerLogic.GetBattleService().HealCurrentTurn(combatant2, m_Model);
				DIContainerLogic.GetBattleService().DealDamageFromCurrentTurn(combatant2, m_Model, null);
				combatant2.RaiseTurnStarted(base.Model.m_CurrentTurn);
			}
			foreach (var combatant in base.Model.m_CombatantsByInitiative.Where(c => c.CombatantFaction == Faction.Pigs))
			{
				if (combatant is PigCombatant && combatant.CurrrentEffects.Values.Any(e => e.m_Effects.Any(IsVisiblePerTurnEffect)))
				{
					waitTime = DIContainerLogic.GetPacingBalancing().TimeForFocusInituativeAndDOTS;
					break;
				}
			}
			yield return new WaitForSeconds(waitTime);
			m_Model.RaisePigsTurnStarted(base.Model.m_CurrentTurn);
			yield return StartCoroutine(CheckForStageProgressOrBattleEnd());
			if (m_CurrentSummonAction != null)
			{
				yield return StartCoroutine(m_CurrentSummonAction());
				m_CurrentSummonAction = null;
				m_QueuedSummonCount = 0;
			}
			StartCoroutine("DoNextStep");
		}
		else
		{
			if (base.Model.CurrentCombatant.CombatantFaction == Faction.Pigs)
			{
				// Swap crystals placed before this pig act first.
				yield return StartCoroutine(SwapCrystalDirector.For(this).TakeCrystalTurns(base.Model.CurrentCombatant));
			}
			// Porky's Duel: a pig only reaches its own side, and sits out when that side has no birds left.
			var duel = DuelDirector.Find(this);
			if (duel == null || !duel.SitsOutTurn(base.Model.CurrentCombatant))
			{
				if (duel != null)
				{
					duel.IsolateFor(base.Model.CurrentCombatant);
				}
				yield return StartCoroutine(StartCombatantTurn(base.Model.CurrentCombatant));
				// Looked up again: the Duel itself may have just added it.
				duel = DuelDirector.Find(this);
				if (duel != null)
				{
					duel.EndIsolation();
					// Right after the knockback the knocked back bird has its turn.
					yield return StartCoroutine(duel.AfterPigTurn());
				}
			}
			StartCoroutine("DoNextStep");
		}
	}

	protected void LogCharactersByInitiative()
	{
		var text = "[Initiative] Characters by Initiative: ";
		foreach (var item in base.Model.m_CombatantsByInitiative)
		{
			var text2 = text;
			text = text2 + item.CombatantNameId + " Init: " + item.CurrentInitiative + "; ";
		}
		DebugLog.Log(GetType(), text);
	}

	public override IEnumerator StartCombatantTurnImmeadiatly(ICombatant combatant)
	{
		while (CounterIsRunning())
		{
			yield return new WaitForEndOfFrame();
		}
		combatant.StartedHisTurn = false;
		combatant.ActedThisTurn = false;
		var copyQueue = new Queue<string>();
		if (actingCharacters.Contains(combatant.CombatantNameId))
		{
			foreach (var actingCharacter in actingCharacters)
			{
				if (actingCharacter != combatant.CombatantNameId)
				{
					copyQueue.Enqueue(actingCharacter);
				}
			}
		}
		actingCharacters = copyQueue;
		yield return StartCoroutine(StartCombatantTurn(combatant));
	}

	// For DuelDirector, which runs the duel's turns itself.
	public IEnumerator RunCombatantTurn(ICombatant combatant)
	{
		return StartCombatantTurn(combatant);
	}

	public int SceneryIndex
	{
		get
		{
			return m_SceneryIndex;
		}
	}

	// Porky's Duel knocks a bird back to the previous battleground. A battle whose first wave has a Duel pig starts on the
	// second scenery (when it's to the right of the first) so the duel has somewhere to go.
	protected void StartOnSecondSceneryForDuel()
	{
		if (m_SceneryIndex != 0 || m_ScenePerWaveSettings.Count < 2 || m_ScenePerWaveSettings[0].SceneryRoot == null || m_ScenePerWaveSettings[1].SceneryRoot == null || m_BattleCameraTween == null)
		{
			return;
		}
		List<ICombatant> pigs;
		if (!m_Model.m_CombatantsPerFaction.TryGetValue(Faction.Pigs, out pigs) || !pigs.Any(p => p.GetSkills().Any(s => s != null && ABH.GameDatas.Battle.Skills.DuelKnockback.IsDuelSkill(s.Model))))
		{
			return;
		}
		var delta = m_ScenePerWaveSettings[1].SceneryRoot.position - m_ScenePerWaveSettings[0].SceneryRoot.position;
		if (Mathf.Abs(delta.y) > 1f || delta.x < 1f)
		{
			return;
		}
		m_SceneryIndex = 1;
		m_WaveSceneryRepeatCount = 0;
		m_BattleSetup.position += delta;
		m_BattleCameraTween.transform.position += delta;
		m_BattleArea.position = m_BattleAreaPositioning.position;
	}

	protected IEnumerator StartCombatantTurn(ICombatant combatant)
	{
		if (combatant.StartedHisTurn)
		{
			yield break;
		}
		if (combatant.AiCombos != null)
		{
			DebugLog.Log(GetType(), "Start Turn Combatant: " + combatant.CombatantName + " No Combos: " + combatant.AiCombos.Count);
		}
		else
		{
			DebugLog.Log(GetType(), "Start Turn Combatant: " + combatant.CombatantName + " No Combos: null");
		}
		if (!combatant.IsAlive)
		{
			DIContainerLogic.GetBattleService().RemoveCombatantFromBattle(base.Model, combatant);
		}
		else
		{
			combatant.StartedHisTurn = true;
			if (combatant is BirdCombatant)
			{
				combatant.UsedConsumable = false;
			}
			DIContainerLogic.GetBattleService().ApplyEffectsOnTriggerType(0f, EffectTriggerType.FirstTriggerBeforeTurn, combatant, null);
			if (DIContainerLogic.GetBattleService().ApplyEffectsOnTriggerType(0f, EffectTriggerType.BeforeStartOfTurn, combatant, null) > 0f)
			{
				if (combatant.CombatantFaction == Faction.Birds && base.Model.IsPvP)
				{
					combatant.CombatantView.PlayGoToFocusPosition();
				}
				yield return new WaitForSeconds(DIContainerLogic.GetPacingBalancing().TimeFromAttackPosToBasePosInSec);
			}
			else
			{
				yield return StartCoroutine(combatant.CombatantView.DoTurn(base.Model.m_CurrentTurn));
				// Clockwork: the next move is planned (and its cog shown) as soon as this one is done.
				ABH.GameDatas.Battle.Skills.ClockworkPlanner.OnTurnDone(base.Model, combatant);
				var j = base.Model.m_CombatantsByInitiative.Count - 1;
				while (j >= 0 && base.Model.m_CombatantsByInitiative.Count > j)
				{
					var character = base.Model.m_CombatantsByInitiative[j];
					if (character.CombatantView && character.CombatantView.m_CounterAttack)
					{
						if (character.IsAlive && combatant.IsAlive)
						{
							yield return StartCoroutine(character.CombatantView.CounterAttack());
						}
						else
						{
							character.CombatantView.m_CounterAttack = false;
							character.DamageModifier = 1f;
						}
					}
					j--;
				}
				if (combatant.ExtraTurns > 0)
				{
					DebugLog.Log(GetType(), "Extra turn triggered!");
					combatant.ExtraTurns = Mathf.Max(0, combatant.ExtraTurns - 1);
					if (!combatant.IsStunned && combatant.IsParticipating && !IsBattleEnded())
					{
						base.IsConsumableUsePossible = true;
						yield return StartCoroutine(StartCombatantTurnImmeadiatly(combatant));
					}
				}
			}
		}
		DebugLog.Log(GetType(), "StartCombatantTurn: Set combatant turn ended: " + combatant.CombatantNameId);
		if (this.CurrentCombatantsTurnEnded != null)
		{
			this.CurrentCombatantsTurnEnded(combatant);
		}
		yield return StartCoroutine(CheckForStageProgressOrBattleEnd());
		DebugLog.Log(GetType(), "StartCombatantTurn: Set combatant has acted: " + combatant.CombatantNameId);
		combatant.RaiseSkillTriggered(combatant, combatant.AttackTarget);
		var factionMembers = base.Model.m_CombatantsByInitiative.Where(c => c.CombatantFaction == combatant.CombatantFaction).ToList();
		if (factionMembers.All(c => c.ActedThisTurn))
		{
			for (var i = 0; i < factionMembers.Count; i++)
			{
				var bird = factionMembers[i];
				DIContainerLogic.GetBattleService().ApplyEffectsOnTriggerType((float)bird.CombatantFaction, EffectTriggerType.OnEndOfTurn, bird, bird);
			}
			if (combatant.CombatantFaction == Faction.Birds)
			{
				base.Model.m_PigDamageTakenLastTurn = base.Model.m_AllBirdDamageInCurrentTurn;
			}
			base.Model.m_AllBirdDamageInCurrentTurn = 0f;
		}
		combatant.StartedHisTurn = false;
		if (DIContainerInfrastructure.GetCoreStateMgr().IsShopLoading() || DIContainerInfrastructure.GetCoreStateMgr().IsShopOpen())
		{
			DIContainerInfrastructure.GetCoreStateMgr().LeaveShop();
		}
		if (m_BattleUI.m_ConsumableBar.entered)
		{
			m_BattleUI.m_ConsumableBar.Leave();
		}
	}

	protected IEnumerator DefeatKnockedOutCharacters()
	{
		var knockedOutOnes = base.Model.m_CombatantsPerFaction[Faction.Pigs].Where(c => c.IsKnockedOut).ToList();
		DebugLog.Log(GetType(), "DefeatKnockedOutCharacters: Knocked Out Ones: " + knockedOutOnes.Count);
		yield return new WaitForSeconds(1.5f);
		foreach (var combatant in knockedOutOnes)
		{
			combatant.RaiseCombatantDefeated();
			combatant.IsKnockedOut = false;
			yield return new WaitForSeconds(0.75f);
		}
	}

	protected IEnumerator DoKnockedOutTurns()
	{
		var knockedOutOnes = base.Model.m_CombatantsPerFaction[Faction.Pigs].Where(c => c.IsKnockedOut).ToList();
		if (base.Model.IsPvP)
		{
			knockedOutOnes.AddRange(base.Model.m_CombatantsPerFaction[Faction.Birds].Where(c => c.IsKnockedOut && !c.IsBanner).ToList());
		}
		yield return StartCoroutine(DoKnockedOutOnesTurnForFaction(knockedOutOnes));
	}

	protected IEnumerator DoKnockedOutOnesTurnForFaction(List<ICombatant> knockedOutOnes)
	{
		DebugLog.Log("Knocked Out Ones: " + knockedOutOnes.Count);
		foreach (var combatant in knockedOutOnes)
		{
			if (combatant.CombatantView == null)
			{
				continue;
			}
			DIContainerLogic.GetBattleService().ApplyEffectsOnTriggerType(0f, EffectTriggerType.OnCharge, combatant, combatant);
			combatant.RaiseTurnStarted(base.Model.m_CurrentTurn);
			if (combatant.KnockedOutSkill != null)
			{
				if (combatant.CombatantView.m_AssetController)
				{
					combatant.CombatantView.m_AssetController.m_BoneAnimation.UnregisterUserTriggerDelegate(combatant.KnockedOutSkill.BoneAnimationUserTrigger);
					combatant.CombatantView.m_AssetController.m_BoneAnimation.RegisterUserTriggerDelegate(combatant.KnockedOutSkill.BoneAnimationUserTrigger);
				}
				combatant.AttackTarget = combatant;
				yield return StartCoroutine(combatant.KnockedOutSkill.DoAction(m_Model, combatant, combatant.AttackTarget));
				combatant.IsAttacking = false;
				if (combatant.CombatantView.m_AssetController)
				{
					combatant.CombatantView.m_AssetController.m_BoneAnimation.UnregisterUserTriggerDelegate(combatant.KnockedOutSkill.BoneAnimationUserTrigger);
				}
			}
		}
		var newOrder = (from c in m_Model.m_CombatantsPerFaction[Faction.Pigs]
			where c.IsParticipating
			orderby c.CombatantView.m_StartPositionY descending
			select c).ToList();
		DIContainerLogic.GetBattleService().ReplaceInitiative(base.Model, newOrder, Faction.Pigs);
		DIContainerLogic.GetBattleService().ReSetCurrentInitiative(base.Model);
		DIContainerLogic.GetBattleService().AddPassiveEffects(m_Model);
	}

	protected ExecuteBattleActionTree GetActionTreeForBattle(int wave, bool won, bool before)
	{
		var actionTrees = m_ActionTrees;
		foreach (var executeBattleActionTree in actionTrees)
		{
			if (executeBattleActionTree.ShouldExecute(m_Model.Balancing.NameId, wave, won, before))
			{
				return executeBattleActionTree;
			}
		}
		return null;
	}

	public override void DestroyActionTree()
	{
		var actionTreeForBattle = GetActionTreeForBattle(m_Model.CurrentWaveIndex, true, false);
		if (actionTreeForBattle != null)
		{
			UnityEngine.Object.Destroy(actionTreeForBattle.gameObject);
		}
	}

	protected IEnumerator ExecuteActionTree(ExecuteBattleActionTree tree)
	{
		tree.StartActionTree();
		do
		{
			yield return null;
		}
		while (!tree.IsDone());
	}

	protected IEnumerator ExecuteActionTree(ActionTree tree)
	{
		if (DIContainerInfrastructure.GetCoreStateMgr().m_DisableStorySequences)
		{
			tree.isFinished = true;
			yield break;
		}
		DebugLog.Log(GetType(), "ExecuteActionTree: START ACTION TREE " + base.gameObject.name);
		tree.Load(tree.startNode);
		do
		{
			yield return null;
		}
		while (tree.node != null);
	}

	protected IEnumerator CheckForStageProgressOrBattleEnd()
	{
		while (m_ScriptedSequenceLocks > 0)
		{
			yield return null;
		}
		if (m_Ended)
		{
			yield break;
		}
		var winningFaction = DIContainerLogic.GetBattleService().EvaluateVictoryCondition(base.Model);
		if (winningFaction != Faction.None)
		{
			base.IsPausePossible = false;
			base.IsConsumableUsePossible = false;
			DIContainerInfrastructure.BackButtonMgr.RegisterBlockReason("battle_end");
			DIContainerInfrastructure.BackButtonMgr.DeRegisterBlockReason("first_battle");
			m_Ended = true;
			if (base.Model.IsPvP && !BaconDraft.IsActive(m_Model) && DIContainerInfrastructure.GetCurrentPlayer().Data.PvPTutorialDisplayState == 1)
			{
				m_BattleUI.HidePvpTutorial();
			}
			// Porky's Duel ends with the battle or wave: everyone back together before the end sequence.
			var duel = DuelDirector.Find(this);
			if (duel != null)
			{
				yield return StartCoroutine(duel.Dissolve());
			}
			// Bacon Draft: every card turns face up, the winners cheer and the losers mourn (the cards' pigs too).
			if (BaconDraft.IsActive(m_Model))
			{
				yield return StartCoroutine(BaconDraftDirector.For(this).RunEnding(winningFaction));
			}
		}
		switch (winningFaction)
		{
		case Faction.Pigs:
		{
			DebugLog.Log(GetType(), "CheckForStageProgressOrBattleEnd: Battle All Birds are defeated!");
			base.AutoBattle = false;
			if (m_BirdUnlock != null)
			{
				yield return StartCoroutine(m_BirdUnlock.RunAbort(this));
				WaveEnded = true;
				yield break;
			}
			// The intro's scripted loss carries straight on into the raid.
			var minTime = IsIntroBossWave(m_Model) ? 1f : 2.5f;
			DIContainerInfrastructure.BackButtonMgr.DeRegisterBlockReason("battle_end");

			yield return new WaitForSeconds(minTime);
			if (IsIntroBossWave(m_Model))
			{
				// Scripted loss: no revive offer, no lost result. The raid cutscene plays and the intro carries on.
				yield return StartCoroutine(HandleIntroBattleLost());
				WaveEnded = true;
				yield break;
			}
			if (IsIntroBattle(m_Model))
			{
				// Lost to the first wave: its pigs flee with the raid, and Porky and Wiz Pig's cutscenes play back to back.
				yield return StartCoroutine(HandleIntroFirstWaveLost());
				WaveEnded = true;
				yield break;
			}
			if (!BaconDraft.IsActive(m_Model))
			{
				yield return StartCoroutine("ShowRevivePopUp");
			}
			
			DIContainerInfrastructure.BackButtonMgr.RegisterBlockReason("battle_end");
			if (m_HasRevived)
			{
				WaveEnded = false;
				m_Model.CurrentCombatant = null;
				foreach (var combatant in base.Model.m_CombatantsByInitiative.Where(c => c.CombatantFaction == Faction.Birds))
				{
					combatant.ActedThisTurn = false;
					combatant.StartedHisTurn = false;
				}
				DIContainerInfrastructure.BackButtonMgr.DeRegisterBlockReason("battle_end");
				RestartDoNextStepCoroutine();
				yield break;
			}
			
			DIContainerInfrastructure.GetCoreStateMgr().m_GenericUI.IsInBattle = true;
			DIContainerLogic.GetBattleService().FinishBattlePlayerLost(base.Model);
			var tree = GetActionTreeForBattle(m_Model.CurrentWaveIndex, false, false);
			if (tree != null)
			{
				yield return StartCoroutine(ExecuteActionTree(tree));
			}
			else
			{
				DetermineOutro();
				yield return StartCoroutine(ExecuteActionTree(m_SpecificEndActionTree));
			}
			if (base.Model.m_BattleEndData.m_WinnerFaction == Faction.Birds)
			{
				yield return StartCoroutine(HandlePigsWonWithBirdsResult());
			}
			else
			{
				yield return StartCoroutine(HandlePigsWon());
			}
			WaveEnded = true;
			yield break;
		}
		case Faction.Birds:
		{
			DebugLog.Log(GetType(), "CheckForStageProgressOrBattleEnd: Battle All Pigs are defeated!");
			var tree = GetActionTreeForBattle(m_Model.CurrentWaveIndex, true, false);
			// Bacon Draft: the losing side stays on the field, mourning.
			var baconDraft = BaconDraft.IsActive(m_Model);
			if (!baconDraft)
			{
				yield return StartCoroutine(DefeatKnockedOutCharacters());
			}
			var remaningPigs = baconDraft ? new List<ICombatant>() : m_Model.m_CombatantsByInitiative.Where(c => c.IsParticipating && c.CombatantFaction == Faction.Pigs).ToList();
			if (!DIContainerLogic.GetBattleService().HandleNextWaveOrFinishBattle(base.Model, base.Model.CurrentWaveIndex + 1))
			{
				var hasRemainingPig = false;
				for (var j = 0; j < remaningPigs.Count; j++)
				{
					var remainingPig = remaningPigs[j];
					remainingPig.KnockOutOnDefeat = false;
					remainingPig.CurrentHealth = 0f;
					hasRemainingPig = true;
				}
				if (hasRemainingPig)
				{
					yield return StartCoroutine(DefeatKnockedOutCharacters());
				}
				for (var i = 0; i < m_Model.m_CombatantsByInitiative.Count; i++)
				{
					var combatant2 = m_Model.m_CombatantsByInitiative[i];
					combatant2.ActedThisTurn = true;
					combatant2.StartedHisTurn = false;
				}
				if (tree != null)
				{
					yield return StartCoroutine(ExecuteActionTree(tree));
				}
				WaveEnded = true;
				yield break;
			}
			if (m_BirdUnlock != null)
			{
				// No results: the bird celebrates and the unlock popup closes over the world map.
				yield return StartCoroutine(m_BirdUnlock.RunOutro(this));
				WaveEnded = true;
				yield break;
			}
			if (tree != null)
			{
				if (tree.m_BlockBattleExecution)
				{
					yield return StartCoroutine(ExecuteActionTree(tree));
				}
				else
				{
					StartCoroutine(ExecuteActionTree(tree));
				}
			}
			else if (m_SpecificEndActionTree)
			{
				DetermineOutro();
				yield return StartCoroutine(ExecuteActionTree(m_SpecificEndActionTree));
			}
			yield return StartCoroutine(HandleBirdsWon());
			WaveEnded = true;
			yield break;
		}
		case Faction.None:
			DebugLog.Log(GetType(), "CheckForStageProgressOrBattleEnd: winning faction none");
			break;
		default:
			if (base.Model.m_CurrentTurn > 100)
			{
				DebugLog.Log(GetType(), "CheckForStageProgressOrBattleEnd: Eternal battle: Turns > 100");
				DIContainerLogic.GetBattleService().FinishBattlePlayerLost(base.Model);
				WaveEnded = true;
				yield break;
			}
			break;
		}
		WaveEnded = false;
	}
	
	protected void DetermineOutro()
	{
		var genericEndActionTree = m_GenericEndActionTree;
		m_SpecificEndActionTree = genericEndActionTree;
	}

	protected void RestartDoNextStepCoroutine()
	{
		StopCoroutine("DoNextStep");
		DebugLog.Log(GetType(), "RestartDoNextStepCoroutine: Reseting Do Next Step");
		StartCoroutine("DoNextStep");
	}

	public void UpdateBattleProgressBar()
	{
		m_BattleUI.UpdateProgressBar();
	}

	protected IEnumerator ShowRevivePopUp()
	{
		if (!base.Model.m_CombatantsPerFaction[Faction.Birds].FirstOrDefault().IsKnockedOut && !m_Model.IsPvP)
		{
			yield break;
		}
		if (m_BirdTurnStarted)
		{
			foreach (var bird in base.Model.m_CombatantsPerFaction[Faction.Birds])
			{
				if (bird.CombatantView != null) bird.CombatantView.ToggleReviveme(false);
			}
		}
		m_ShowRevivePopup = true;
		m_BattleUI.EnterReviveButton();
		m_ShowRevivePopupTimeLeft = DIContainerLogic.GetPacingBalancing().RevivePopupShowTime;
		while ((m_ShowRevivePopup && m_ShowRevivePopupTimeLeft > 0f) || DIContainerInfrastructure.GetCoreStateMgr().IsShopOpen())
		{
			while (DIContainerInfrastructure.GetCoreStateMgr().IsShopOpen())
			{
				m_BattleUI.PauseReviveTimer(true);
				yield return new WaitForEndOfFrame();
				if (!DIContainerInfrastructure.GetCoreStateMgr().IsShopOpen())
				{
					m_ShowRevivePopupTimeLeft = DIContainerLogic.GetPacingBalancing().RevivePopupShowTime;
					m_BattleUI.PauseReviveTimer(false);
					m_BattleUI.InstantResetRevivePopup();
				}
			}
			m_ShowRevivePopupTimeLeft -= Time.deltaTime;
			yield return new WaitForEndOfFrame();
		}
		m_BattleUI.LeaveReviveButton();
		m_ShowRevivePopup = false;
	}

	protected virtual void LeaveBattleMainLoop()
	{
		DeRegisterEventHandlers();
		StopCoroutine("DoNextStep");
		m_BattleMainLoopDone = true;
		m_BattleUI.HideTurnIndicator();
		foreach (var item in base.Model.m_CombatantsByInitiative)
		{
			item.CombatantView.DeregisterEventHandler();
		}
	}

	public static bool IsIntroBattle(BattleGameData model)
	{
		return model != null && model.Balancing.NameId == "battle_000";
	}

	// The intro battle's second wave (Prince Porky and Wiz Pig), which the birds lose by design.
	public static bool IsIntroBossWave(BattleGameData model)
	{
		return IsIntroBattle(model) && model.CurrentWaveIndex == 1;
	}

	// Makes the tree's FindObject nodes for knocked out birds bind to an empty object, so the tree's animations on them
	// do nothing (they stay down).
	private void BindKnockedOutBirdsToNothing(ActionTree tree)
	{
		GameObject nothing = null;
		foreach (var bird in m_Model.m_CombatantsPerFaction[Faction.Birds].Where(b => b.IsKnockedOut))
		{
			var find = tree.nodes.FirstOrDefault(n => n.type == NodeType.FindObject && n.text == bird.CombatantNameId);
			if (find == null)
			{
				continue;
			}
			if (nothing == null)
			{
				nothing = new GameObject("KnockedOutBird_NoAnimations");
				nothing.transform.SetParent(tree.transform, false);
			}
			tree.SetRuntimeObject(find.secondaryText, nothing);
		}
	}

	// Brings back the health bars HideBattleOverlays hid (SpawnHealthBar leaves an existing, hidden bar hidden).
	private static void ShowHealthBars(IEnumerable<ICombatant> combatants)
	{
		foreach (var combatant in combatants.Where(c => c.CombatantView != null))
		{
			foreach (var bar in combatant.CombatantView.GetComponentsInChildren<CharacterHealthBar>(true))
			{
				bar.gameObject.SetActive(true);
			}
		}
	}

	private static void HideBattleOverlays(IEnumerable<ICombatant> combatants)
	{
		foreach (var combatant in combatants.Where(c => c.CombatantView != null))
		{
			combatant.CombatantView.ToggleReviveme(false);
			foreach (var bar in combatant.CombatantView.GetComponentsInChildren<CharacterHealthBar>())
			{
				bar.gameObject.SetActive(false);
			}
		}
	}

	// Both birds went down in wave 0. Its remaining pigs laugh and run off left like the raid's swarm, while Porky and
	// Wiz Pig come in: the pre-wave-1 tree plays without its ending (camera out, bars off), then the lost tree carries on
	// from its laugh (its own bars and zoom are already in place). Wave 1 is never fought.
	protected IEnumerator HandleIntroFirstWaveLost()
	{
		LeaveBattleMainLoop();
		yield return new WaitForSeconds(m_BattleUI.TurnIndicatorHideTime);
		HideBattleOverlays(base.Model.m_CombatantsPerFaction.Values.SelectMany(f => f).ToList());
		var fleeing = m_Model.m_CombatantsPerFaction[Faction.Pigs].Where(c => c.IsParticipating && c.CombatantView != null).Select(c => c.CombatantView).ToList();
		foreach (var pig in fleeing)
		{
			StartCoroutine(LaughAndRunOff(pig));
		}
		DIContainerLogic.GetBattleService().HandleNextWaveOrFinishBattle(m_Model, 1);
		yield return StartCoroutine(PlaceCharacter(m_PigCenterPosition, Faction.Pigs));
		foreach (var pig in m_Model.m_CombatantsPerFaction[Faction.Pigs].Where(c => c.CombatantView != null))
		{
			pig.CombatantView.transform.localPosition -= pig.CombatantView.m_InitialStartPosOffset;
			pig.Entered = true;
		}
		AttachIntroGroundShadows();
		var before = GetActionTreeForBattle(1, true, true);
		var after = GetActionTreeForBattle(1, false, false);
		if (before != null && after != null && !DIContainerInfrastructure.GetCoreStateMgr().m_DisableStorySequences)
		{
			BindKnockedOutBirdsToNothing(before.Tree);
			var cameraOut = before.Tree.nodes.LastOrDefault(n => n.type == NodeType.MoveTo && n.refObject != null && n.refObject.name == "1_Camera");
			var cut = cameraOut != null ? before.Tree.nodes.FirstOrDefault(n => n.nodesOut != null && n.nodesOut.Contains(cameraOut.nodeID)) : null;
			var cutOut = cut != null ? cut.nodesOut : null;
			if (cut != null)
			{
				cut.nodesOut = new int[0];
			}
			yield return StartCoroutine(ExecuteActionTree(before));
			if (cut != null)
			{
				cut.nodesOut = cutOut;
			}
			var lostTree = after.Tree;
			foreach (var find in lostTree.nodes.Where(n => n.type == NodeType.FindObject))
			{
				var parent = find.refObject as GameObject;
				var found = parent != null ? FindChildRecursively(parent.transform, find.text) : null;
				if (found != null)
				{
					lostTree.SetRuntimeObject(find.secondaryText, found.gameObject);
				}
			}
			var laugh = lostTree.nodes.FirstOrDefault(n => n.type == NodeType.PlayBoneAnimation && n.objectName == "Porky" && n.text == "Taunt");
			if (laugh != null)
			{
				lostTree.ResumeAt(laugh.nodeID);
				while (lostTree.node != null)
				{
					yield return null;
				}
			}
		}
		FinishIntro();
	}

	// "Laughs" (Taunt, or Cheer for rigs without one), then runs off left at the raid swarm's pace and is gone.
	private IEnumerator LaughAndRunOff(CharacterControllerBattleGroundBase pig)
	{
		var asset = pig.m_AssetController;
		if (asset != null)
		{
			var laugh = asset.HasAnimation("Taunt") ? "Taunt" : "Cheer";
			asset.PlayAnimation(laugh);
			yield return new WaitForSeconds(asset.GetAnimationLength(laugh));
			asset.PlayAnimation("Move_Loop");
		}
		var start = pig.transform.position;
		var end = start - new Vector3(IntroFleeDistance, 0f, 0f);
		var duration = IntroFleeDistance / IntroSwarmSpeed;
		for (var t = 0f; t < duration && pig != null; t += Time.deltaTime)
		{
			pig.transform.position = Vector3.Lerp(start, end, t / duration);
			yield return null;
		}
		if (pig != null)
		{
			pig.gameObject.SetActive(false);
		}
	}

	// The raid's minions run about 343 units a second (MinionPigA_Move); far enough to leave the screen on the left.
	private const float IntroSwarmSpeed = 343f;

	private const float IntroFleeDistance = 2600f;

	private static Transform FindChildRecursively(Transform parent, string name)
	{
		if (parent.name == name)
		{
			return parent;
		}
		for (var i = 0; i < parent.childCount; i++)
		{
			var found = FindChildRecursively(parent.GetChild(i), name);
			if (found != null)
			{
				return found;
			}
		}
		return null;
	}

	// Set when only Red is still standing as wave 0 ends (Chuck is knocked out): the raid's look back at Chuck becomes Rage.
	private bool m_IntroRedAloneAtWaveChange;

	// The bird still standing as wave 0 ends with its ally knocked out: shocked instead of cheering. Red turns to the
	// knocked out Chuck (left) for it and back.
	private IEnumerator SurprisedAtKnockedOutAlly(ICombatant bird)
	{
		var view = bird.CombatantView;
		var asset = view.m_AssetController;
		var isRed = bird.CombatantNameId == "bird_red_cinematic";
		m_IntroRedAloneAtWaveChange = isRed;
		var scale = view.transform.localScale;
		if (isRed)
		{
			view.transform.localScale = new Vector3(0f - Mathf.Abs(scale.x), scale.y, scale.z);
			yield return new WaitForSeconds(0.2f);
		}
		var length = asset != null ? asset.GetAnimationLength("Surprised") : 0f;
		if (asset != null)
		{
			asset.PlayAnimationForTime("Surprised", "Idle", length);
		}
		yield return new WaitForSeconds(length + 0.2f);
		if (isRed && view != null)
		{
			view.transform.localScale = new Vector3(Mathf.Abs(scale.x), scale.y, scale.z);
		}
	}

	// Wiz Pig's own shadow is hidden while he flies; give him one on the ground under his battle slot.
	private void AttachIntroGroundShadows()
	{
		foreach (var pig in m_Model.m_CombatantsPerFaction[Faction.Pigs].Where(c => c.CombatantNameId == "pig_wiz_pig_intro" && c.CombatantView != null))
		{
			GroundShadow.Attach(pig.CombatantView);
		}
	}

	private void FinishIntro()
	{
		DIContainerInfrastructure.BackButtonMgr.DeRegisterBlockReason("battle_end");
		DIContainerInfrastructure.GetCurrentPlayer().Data.CinematricIntroStarted = true;
		DIContainerInfrastructure.GetCurrentPlayer().SavePlayerData();
		DIContainerInfrastructure.GetCoreStateMgr().GotoWorldMap();
	}

	// The intro's second wave can't be won. Losing it plays the battle's lost tree with the combatants as they are (the pigs
	// laugh, Porky sends his pigs to raid the camp, Red gets back up) and carries on to the world map.
	protected IEnumerator HandleIntroBattleLost()
	{
		LeaveBattleMainLoop();
		HideBattleOverlays(base.Model.m_CombatantsPerFaction.Values.SelectMany(f => f).ToList());
		// Porky and Wiz Pig's buffs and the like don't carry into the cutscene.
		foreach (var pig in m_Model.m_CombatantsPerFaction[Faction.Pigs].Where(c => c.CombatantView != null))
		{
			pig.CombatantView.RemoveAllAppliedEffects();
			foreach (var effect in pig.CombatantView.LastingVisualEffects.Values.Where(e => e != null))
			{
				Destroy(effect);
			}
			pig.CombatantView.LastingVisualEffects.Clear();
		}
		yield return new WaitForSeconds(m_BattleUI.TurnIndicatorHideTime);
		var tree = GetActionTreeForBattle(m_Model.CurrentWaveIndex, false, false);
		if (tree != null)
		{
			if (m_IntroRedAloneAtWaveChange)
			{
				// Red already saw Chuck go down in wave 0: instead of looking back at him (the nodes marked
				// IntroRedLookBack), he rages facing right.
				foreach (var node in tree.Tree.nodes.Where(n => n.param != null && n.param.Contains("IntroRedLookBack")))
				{
					if (node.type == NodeType.FaceDirection)
					{
						node.customInt = 1;
					}
					else if (node.type == NodeType.PlayBoneAnimation)
					{
						node.text = "Rage";
					}
				}
			}
			yield return StartCoroutine(ExecuteActionTree(tree));
		}
		FinishIntro();
	}

	protected IEnumerator HandleBirdsWon()
	{
		if (IsIntroBattle(base.Model))
		{
			FinishIntro();
			yield break;
		}
		LeaveBattleMainLoop();
		yield return new WaitForSeconds(DIContainerLogic.GetPacingBalancing().TimeFromAttackPosToBasePosInSec);
		m_BattleUI.UpdateProgressBar();
		if (base.Model.IsPvP)
		{
			DIContainerInfrastructure.AudioManager.PlaySound("Music_ArenaBattleWon");
		}
		else
		{
			DIContainerInfrastructure.AudioManager.PlaySound("music_battle_win");
		}
		for (var i = m_Model.m_CombatantsByInitiative.Count - 1; i >= 0; i--)
		{
			var c = m_Model.m_CombatantsByInitiative[i];
			if (c.CombatantFaction == Faction.Birds)
			{
				c.CombatantView.ShowScore(DIContainerLogic.GetBattleService().GetScoreForBird(c, m_Model));
				c.CombatantView.PlayCheerCharacter();
				c.CombatantView.ActivateControlHUD(false);
			}
		}
		// Bacon Draft: the sides already cheered and mourned (BaconDraftDirector.RunEnding); the result comes sooner.
		if (!BaconDraft.IsActive(m_Model))
		{
			yield return new WaitForSeconds(DIContainerLogic.GetPacingBalancing().ScoreCountTime);
		}
		yield return new WaitForSeconds(BaconDraft.IsActive(m_Model) ? 0.4f : DIContainerLogic.GetPacingBalancing().BaseBattleEndDelay);
		StartCoroutine(LeaveBirds());
		StartCoroutine(LeavePigs());
		StartCoroutine(m_BattleUI.Leave());
		yield return new WaitForSeconds(DIContainerLogic.GetPacingBalancing().BaseBattleEndDelay * 0.25f);
		DIContainerInfrastructure.BackButtonMgr.DeRegisterBlockReason("battle_end");
		DIContainerInfrastructure.BackButtonMgr.DeRegisterAction(0);
		DIContainerInfrastructure.GetCoreStateMgr().GoToBattleResultWon(base.Model.IsPvP);
	}

	protected IEnumerator HandlePigsWonWithBirdsResult()
	{
		LeaveBattleMainLoop();
		yield return new WaitForSeconds(DIContainerLogic.GetPacingBalancing().TimeFromAttackPosToBasePosInSec);
		if (base.Model.IsPvP)
		{
			DIContainerInfrastructure.AudioManager.PlaySound("Music_ArenaBattleLost");
		}
		else
		{
			DIContainerInfrastructure.AudioManager.PlaySound("music_battle_lose");
		}
		for (var i = m_Model.m_CombatantsByInitiative.Count - 1; i >= 0; i--)
		{
			var c = m_Model.m_CombatantsByInitiative[i];
			if (c.CombatantFaction == Faction.Pigs)
			{
				c.CombatantView.PlayCheerCharacter();
			}
		}
		yield return new WaitForSeconds(BaconDraft.IsActive(m_Model) ? 0.4f : DIContainerLogic.GetPacingBalancing().BaseBattleEndDelay);
		StartCoroutine(LeavePigs());
		StartCoroutine(LeaveBirds());
		StartCoroutine(m_BattleUI.Leave());
		yield return new WaitForSeconds(DIContainerLogic.GetPacingBalancing().BaseBattleEndDelay * 0.25f);
		DIContainerInfrastructure.BackButtonMgr.DeRegisterBlockReason("battle_end");
		DIContainerInfrastructure.BackButtonMgr.DeRegisterAction(0);
		DIContainerInfrastructure.GetCoreStateMgr().GoToBattleResultWon(base.Model.IsPvP);
	}

	protected IEnumerator HandlePigsWon()
	{
		LeaveBattleMainLoop();
		yield return new WaitForSeconds(DIContainerLogic.GetPacingBalancing().TimeFromAttackPosToBasePosInSec);
		if (base.Model.IsPvP)
		{
			DIContainerInfrastructure.AudioManager.PlaySound("Music_ArenaBattleLost");
		}
		else
		{
			DIContainerInfrastructure.AudioManager.PlaySound("music_battle_lose");
		}
		for (var i = m_Model.m_CombatantsByInitiative.Count - 1; i >= 0; i--)
		{
			var c = m_Model.m_CombatantsByInitiative[i];
			if (c.CombatantFaction == Faction.Pigs)
			{
				c.CombatantView.PlayCheerCharacter();
			}
		}
		yield return new WaitForSeconds(BaconDraft.IsActive(m_Model) ? 0.4f : DIContainerLogic.GetPacingBalancing().BaseBattleEndDelay);
		StartCoroutine(LeavePigs());
		StartCoroutine(LeaveBirds());
		StartCoroutine(m_BattleUI.Leave());
		yield return new WaitForSeconds(DIContainerLogic.GetPacingBalancing().BaseBattleEndDelay * 0.25f);
		DIContainerInfrastructure.BackButtonMgr.DeRegisterBlockReason("battle_end");
		DIContainerInfrastructure.BackButtonMgr.DeRegisterAction(0);
		DIContainerInfrastructure.GetCoreStateMgr().GoToBattleResultLost(base.Model.IsPvP);
	}

	protected bool AllCleaningUpOfFaction(Faction faction)
	{
		return false;
	}
}
