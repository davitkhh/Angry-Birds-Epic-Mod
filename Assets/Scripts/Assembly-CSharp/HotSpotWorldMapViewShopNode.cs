using System.Collections;
using System.Collections.Generic;
using System.Linq;
using ABH.Shared.BalancingData;
using ABH.Shared.Generic;
using ABH.Shared.Models.Generic;
using SmoothMoves;
using UnityEngine;

public class HotSpotWorldMapViewShopNode : HotSpotWorldMapViewBase
{
	public ShopMenuType m_ShopMenuType;

	[SerializeField]
	private Vector3 m_bubbleOffset = Vector3.zero;

	public GameObject m_UpdateIndikator;

	private GameObject m_Bubble;

	public GameObject m_SoldOutIndicator;

	[SerializeField]
	private GameObject[] m_activateObjects;

	// Merchant only: McCool at the stall plays this once each time he comes fully on screen while the update indicator shows.
	private const string MerchantUpdateAnimation = "Action_Support";

	// Action_Support fires this trigger, but the stall rig's sound list (minion sounds) had no entry for it.
	private const string MerchantSupportTrigger = "PlaySound_Support";

	private const string MerchantSupportSound = "Character_Minion_Support";

	private BoneAnimation m_StallMerchant;

	private Renderer m_StallMerchantRenderer;

	private bool m_StallMerchantSearched;

	private bool m_StallMerchantReacted;

	// McCool reacts (Action_Support) / workshops play AnnounceUpdate only the first time the player sees a fresh update: saved with the profile under
	// "stall_cheered:<hotspot>" so reloading the world map doesn't replay it, and cleared once the indicator goes away
	// (CheckForNewMarker) so the next update gets its own cheer.
	private const string StallCheeredKeyPrefix = "stall_cheered:";

	private string StallCheeredKey
	{
		get { return StallCheeredKeyPrefix + base.Model.BalancingData.NameId; }
	}

	private bool HasStallMerchantCheered()
	{
		var player = DIContainerInfrastructure.GetCurrentPlayer();
		return player != null && player.Data != null && player.Data.EquippedSkins != null && player.Data.EquippedSkins.ContainsKey(StallCheeredKey);
	}

	private void SetStallMerchantCheered(bool cheered)
	{
		var player = DIContainerInfrastructure.GetCurrentPlayer();
		if (player == null || player.Data == null)
		{
			return;
		}
		if (!cheered)
		{
			if (player.Data.EquippedSkins != null)
			{
				player.Data.EquippedSkins.Remove(StallCheeredKey);
			}
			return;
		}
		if (player.Data.EquippedSkins == null)
		{
			player.Data.EquippedSkins = new Dictionary<string, string>();
		}
		player.Data.EquippedSkins[StallCheeredKey] = "1";
	}

	public override void ActivateAsset(bool activate)
	{
		var activateObjects = m_activateObjects;
		foreach (var gameObject in activateObjects)
		{
			gameObject.SetActive(true);
		}
		// McCool has left his stall (McCoolDeparture): his stall pig stays hidden, the stall and shop stay.
		if (HasMcCoolLeft())
		{
			foreach (var gameObject in activateObjects.Where(o => o != null && o.GetComponentInChildren<BoneAnimation>(true) != null))
			{
				gameObject.SetActive(false);
			}
		}
	}

	private bool HasMcCoolLeft()
	{
		return base.Model != null && MerchantStall.IsMcCoolMerchant(this) && McCoolDeparture.HasLeft();
	}

	public override bool IsCompleted()
	{
		return base.Model.Data.UnlockState == HotspotUnlockState.Resolved;
	}

	private void Update()
	{
		if (!m_UpdateIndikator || base.Model == null)
		{
			AnnounceDiag(!m_UpdateIndikator ? "no m_UpdateIndikator" : "no Model");
			return;
		}
		// Wait until the loading screen's black overlay has fully left the world map (startup loader included).
		var coreStateMgr = DIContainerInfrastructure.GetCoreStateMgr();
		if (coreStateMgr != null && coreStateMgr.SceneLoadingMgr != null && coreStateMgr.SceneLoadingMgr.IsLoading(true))
		{
			AnnounceDiag("waiting for loading screen");
			return;
		}
		if (FindStallMerchant())
		{
			UpdateStallMerchant();
		}
		else
		{
			UpdateHotspotAnnouncement();
		}
	}

	private void UpdateStallMerchant()
	{
		if (!m_StallMerchant.gameObject.activeInHierarchy)
		{
			return;
		}
		var react = m_UpdateIndikator.activeInHierarchy && IsFullyOnScreen(m_StallMerchantRenderer);
		if (react && !m_StallMerchantReacted && !HasStallMerchantCheered())
		{
			SetStallMerchantCheered(true);
			var legacy = m_StallMerchant.GetComponent<Animation>();
			if (legacy != null && legacy.GetClip(MerchantUpdateAnimation) != null)
			{
				m_StallMerchant.Play(MerchantUpdateAnimation);
				m_StallMerchant.PlayQueued("Idle");
			}
		}
		m_StallMerchantReacted = react;
	}

	// Workshops (WorkshopHotspot rig): play <prefix>AnnounceUpdate (or plain AnnounceUpdate) under the same rule as McCool's cheer: once per fresh
	// update indicator, when the hotspot art is fully on screen, saved across world map loads.
	private void UpdateHotspotAnnouncement()
	{
		var anim = HotspotAnimation;
		if (anim == null || !anim.gameObject.activeInHierarchy)
		{
			AnnounceDiag(anim == null ? "no Animation (prefix '" + AnimationPrefix + "')" : "rig inactive");
			return;
		}
		var clip = AnimationPrefix + HotspotUpdateAnimationSuffix;
		if (anim[clip] == null)
		{
			clip = HotspotUpdateAnimationSuffix;
		}
		if (anim[clip] == null)
		{
			AnnounceDiag("no clip " + AnimationPrefix + HotspotUpdateAnimationSuffix + " on " + anim.name);
			return;
		}
		// Don't cut into the unlock pop; announce once it has finished.
		if (anim[AnimationPrefix + "SetActive"] != null && anim.IsPlaying(AnimationPrefix + "SetActive"))
		{
			AnnounceDiag("waiting for SetActive");
			return;
		}
		if (m_HotspotRenderer == null)
		{
			m_HotspotRenderer = anim.GetComponent<Renderer>();
		}
		if (TestAnnounceEveryLoad)
		{
			// TEMPORARY test mode: once per world map load, indicator or not, ignoring the saved key.
			if (!m_TestAnnounced)
			{
				AnnounceDiag(m_HotspotRenderer == null ? "no Renderer on " + anim.name : "not fully on screen, bounds " + m_HotspotRenderer.bounds + " enabled " + m_HotspotRenderer.enabled);
			}
			if (!m_TestAnnounced && m_HotspotRenderer != null && IsFullyOnScreen(m_HotspotRenderer))
			{
				m_TestAnnounced = true;
				var testIdle = CurrentIdleClip(anim);
				var played = anim.Play(clip);
				AnnounceDiag("PLAYED " + clip + " -> " + played + ", length " + anim[clip].length);
				StartCoroutine(TraceAnnounce(anim, clip));
				if (anim[testIdle] != null)
				{
					PlayQueuedAtClipSpeed(anim, testIdle);
				}
			}
			return;
		}
		var react = m_UpdateIndikator.activeInHierarchy && m_HotspotRenderer != null && IsFullyOnScreen(m_HotspotRenderer);
		if (react && !m_StallMerchantReacted && !HasStallMerchantCheered())
		{
			SetStallMerchantCheered(true);
			var idle = CurrentIdleClip(anim);
			anim.Play(clip);
			if (anim[idle] != null)
			{
				PlayQueuedAtClipSpeed(anim, idle);
			}
		}
		m_StallMerchantReacted = react;
	}

	private const string HotspotUpdateAnimationSuffix = "AnnounceUpdate";

	// The idle to return to after the announce: whichever one was playing, else the one the hotspot's state calls for.
	private string CurrentIdleClip(Animation anim)
	{
		foreach (var idle in new[] { AnimationPrefix + "Idle_Active", AnimationPrefix + "Idle_Inactive" })
		{
			if (anim[idle] != null && anim.IsPlaying(idle))
			{
				return idle;
			}
		}
		return AnimationPrefix + (IsCompleted() ? "Idle_Active" : "Idle_Inactive");
	}

	// TEMPORARY: set to false (or delete this and the test block above) once the workshop announce is tested.
	private const bool TestAnnounceEveryLoad = true;

	private bool m_TestAnnounced;

	private string m_LastAnnounceDiag;

	// TEMPORARY diagnostics: samples the rig for 2 seconds after the announce starts.
	private IEnumerator TraceAnnounce(Animation anim, string clip)
	{
		var chimney = anim.transform.Find("Root/Chimney");
		var bones = anim.GetComponent<BoneAnimation>();
		for (var i = 0; i < 10; i++)
		{
			var state = anim[clip];
			var playing = string.Join(",", anim.Cast<AnimationState>().Where(s => anim.IsPlaying(s.name)).Select(s => s.name + "@" + s.time.ToString("0.0") + "x" + s.speed + " w" + s.weight.ToString("0.00")).ToArray());
			Debug.Log("[Announce] " + name + " t+" + (i * 0.2f).ToString("0.0") + ": animEnabled " + anim.enabled + " bonesEnabled " + (bones != null && bones.enabled) + " playing [" + playing + "] clip time " + state.time.ToString("0.0") + " speed " + state.speed + " enabled " + state.enabled + " chimneyScale " + (chimney != null ? chimney.localScale.ToString() : "NO CHIMNEY") + " visible " + (m_HotspotRenderer != null && m_HotspotRenderer.isVisible) + " cull " + anim.cullingType + " timeScale " + Time.timeScale);
			yield return new WaitForSecondsRealtime(0.2f);
		}
	}

	// TEMPORARY diagnostics: logs "[Announce] <hotspot>: <reason>" whenever the blocking reason changes.
	private void AnnounceDiag(string reason)
	{
		if (!TestAnnounceEveryLoad || reason == m_LastAnnounceDiag || (base.Model != null && IsMerchantShop()))
		{
			return;
		}
		m_LastAnnounceDiag = reason;
		Debug.Log("[Announce] " + name + ": " + reason);
	}

	private Renderer m_HotspotRenderer;

	// The stall's MerchantPig is one of the objects the merchant switches on when it unlocks.
	private bool FindStallMerchant()
	{
		if (!m_StallMerchantSearched && base.Model != null)
		{
			m_StallMerchantSearched = true;
			if (IsMerchantShop() && m_activateObjects != null)
			{
				m_StallMerchant = m_activateObjects.Where(o => o != null).Select(o => o.GetComponentInChildren<BoneAnimation>(true)).FirstOrDefault(b => b != null);
				m_StallMerchantRenderer = m_StallMerchant != null ? m_StallMerchant.GetComponent<Renderer>() : null;
				var sounds = m_StallMerchant != null ? m_StallMerchant.GetComponent<TriggerSoundByBoneAnimation>() : null;
				if (sounds != null && !sounds.m_SoundTriggerPairs.Any(p => p.TriggerId == MerchantSupportTrigger))
				{
					sounds.m_SoundTriggerPairs.Add(new SoundTriggerPair { TriggerId = MerchantSupportTrigger, SoundId = MerchantSupportSound });
				}
			}
		}
		return m_StallMerchant != null;
	}

	public override void HandleMouseButtonUp(bool directMove = false)
	{
		base.HandleMouseButtonUp(true);
	}

	public override void SynchBalancing()
	{
		base.SynchBalancing();
		m_active = false;
	}

	public override void Initialize()
	{
		if (m_SoldOutIndicator)
		{
			m_SoldOutIndicator.SetActive(false);
		}
		if (!base.Model.IsActive())
		{
			return;
		}
		var flag = DIContainerLogic.RequirementService.CheckGenericRequirements(DIContainerInfrastructure.GetCurrentPlayer(), base.Model.BalancingData.EnterRequirements);
		if (m_ShopMenuType == ShopMenuType.Dojo)
		{
			var ts = DIContainerInfrastructure.GetCurrentPlayer().Data.LastClassSwitchTime + (uint)DIContainerBalancing.GameConstantsBalancingDataProvider.TimeForNextClassUpgrade;
			if (DIContainerLogic.GetTimingService().IsAfter(DIContainerLogic.GetTimingService().GetDateTimeFromTimestamp(ts)))
			{
				m_UpdateIndikator.SetActive(true);
			}
		}
		else if (flag)
		{
			CheckForNewMarker();
		}
	}

	public void CheckForNewMarker()
	{
		ShopBalancingData balancing = null;
		var list = new List<BasicShopOfferBalancingData>();
		if (DIContainerBalancing.Service.TryGetBalancingData<ShopBalancingData>(base.Model.BalancingData.HotspotContents.Keys.FirstOrDefault(), out balancing))
		{
			list = DIContainerLogic.GetShopService().GetShopOffers(DIContainerInfrastructure.GetCurrentPlayer(), base.Model.BalancingData.HotspotContents.Keys.FirstOrDefault());
		}
		var flag = false;
		var showUpdate = false;
		var onlyLimitedStock = IsMerchantShop();
		if (onlyLimitedStock)
		{
			MerchantStock.Sync(DIContainerInfrastructure.GetCurrentPlayer(), list);
			// The shield upgrade pair slot counts as both halves' current offers
			list = MerchantShieldUpgrades.ExpandPairs(DIContainerInfrastructure.GetCurrentPlayer(), list);
		}
		if (m_ShopMenuType != ShopMenuType.Dojo)
		{
			foreach (var item in list)
			{
				if (DIContainerLogic.GetShopService().IsOfferShowable(DIContainerInfrastructure.GetCurrentPlayer(), item) && DIContainerLogic.GetShopService().IsOfferBuyableIgnoreCost(DIContainerInfrastructure.GetCurrentPlayer(), item))
				{
					flag = true;
					if (!onlyLimitedStock || IsLimitedStockOffer(item))
					{
						showUpdate = true;
						break;
					}
				}
			}
		}
		if (onlyLimitedStock)
		{
			// Restocking offers are only ever sold out until their next restock, so the merchant never counts as finished
			// while McCool is still there to restock.
			flag |= !McCoolDeparture.HasLeft() && list.Any(MerchantStock.IsRestockable);
			showUpdate |= MerchantStock.HasRestockNotice(DIContainerInfrastructure.GetCurrentPlayer(), list);
		}
		if (m_UpdateIndikator)
		{
			m_UpdateIndikator.SetActive(showUpdate);
		}
		if (!showUpdate)
		{
			SetStallMerchantCheered(false);
		}
		if (m_SoldOutIndicator)
		{
			m_SoldOutIndicator.SetActive(!flag);
		}
	}

	// Merchants flag one-time offers while they are in stock, and restocking offers only when a restock refilled a sold-out offer.
	private bool IsMerchantShop()
	{
		var shopId = base.Model.BalancingData.HotspotContents.Keys.FirstOrDefault();
		return shopId != null && shopId.StartsWith("merchant_");
	}

	// Limited offers can only be bought X times: they grant a counter item that a NotHaveItem requirement checks.
	private static bool IsLimitedStockOffer(BasicShopOfferBalancingData offer)
	{
		if (MerchantStock.IsRestockable(offer))
		{
			return false;
		}
		return (offer.BuyRequirements != null && offer.BuyRequirements.Any(r => r.RequirementType == RequirementType.NotHaveItem)) || (offer.ShowRequirements != null && offer.ShowRequirements.Any(r => r.RequirementType == RequirementType.NotHaveItem));
	}

	public override void ShowContentView()
	{
		Requirement firstFailedReq = null;
		if (!DIContainerLogic.WorldMapService.CanTravelToHotspot(DIContainerInfrastructure.GetCurrentPlayer(), base.Model, out firstFailedReq))
		{
			if (firstFailedReq.RequirementType == RequirementType.HaveItem)
			{
				var inventoryItemGameData = DIContainerLogic.InventoryService.GenerateNewInventoryItemGameData(1, 1, firstFailedReq.NameId, (int)firstFailedReq.Value);
				UIAtlas atlas = null;
				if (DIContainerInfrastructure.GetGenericIconAtlasAssetProvider().ContainsAsset(inventoryItemGameData.ItemIconAtlasName))
				{
					var gameObject = DIContainerInfrastructure.GetGenericIconAtlasAssetProvider().GetObject(inventoryItemGameData.ItemIconAtlasName) as GameObject;
					atlas = gameObject.GetComponent<UIAtlas>();
				}
				if (!m_Bubble)
				{
					m_Bubble = DIContainerInfrastructure.LocationStateMgr.GetEmoteBubble(inventoryItemGameData.ItemAssetName, m_bubbleOffset, base.transform, atlas);
				}
			}
			return;
		}
		base.ShowContentView();
		// Merchant hotspots are serialized as Workshop; route them to the merchant layout instead of the anvil one.
		switch (IsMerchantShop() ? ShopMenuType.Merchant : m_ShopMenuType)
		{
		case ShopMenuType.Workshop:
			DIContainerInfrastructure.LocationStateMgr.ShowWorkshopScreen(base.Model.BalancingData.HotspotContents.Keys.FirstOrDefault(), this);
			break;
		case ShopMenuType.Witchhut:
			DIContainerInfrastructure.LocationStateMgr.ShowWitchHutScreen(base.Model.BalancingData.HotspotContents.Keys.FirstOrDefault(), this);
			break;
		case ShopMenuType.Trainer:
			DIContainerInfrastructure.LocationStateMgr.ShowTrainerScreen(base.Model.BalancingData.HotspotContents.Keys.FirstOrDefault(), this);
			break;
		case ShopMenuType.Dojo:
			DIContainerInfrastructure.LocationStateMgr.ShowDojoScreen(base.Model.BalancingData.HotspotContents.Keys.FirstOrDefault(), this);
			break;
		case ShopMenuType.Merchant:
			DIContainerInfrastructure.LocationStateMgr.ShowMerchantScreen(base.Model.BalancingData.HotspotContents.Keys.FirstOrDefault(), this);
			break;
		}
	}

	public override IEnumerator ActivateFollowUpStagesAsync(HotSpotWorldMapViewBase parentHotSpot, HotSpotWorldMapViewBase activateTo, bool instant = false)
	{
		var wasHidden = base.Model.Data.UnlockState < HotspotUnlockState.Resolved;
		yield return StartCoroutine(base.ActivateFollowUpStagesAsync(parentHotSpot, activateTo, instant));
		// Resource nodes after a merchant appear as soon as it is unlocked, even if the base walk stopped here.
		if (base.Model.Data.UnlockState >= HotspotUnlockState.Active)
		{
			foreach (var resource in m_outgoingHotSpots.OfType<HotSpotWorldMapViewResource>())
			{
				if (resource != parentHotSpot && resource.Model != null && resource.Model.Data.UnlockState <= HotspotUnlockState.Hidden)
				{
					yield return StartCoroutine(resource.ActivateFollowUpStagesAsync(this, activateTo, instant));
				}
			}
		}
		if (wasHidden && base.Model.Data.UnlockState == HotspotUnlockState.Resolved)
		{
			PlayActiveAnimation();
			CheckForNewMarker();
		}
		else if (base.Model.Data.UnlockState == HotspotUnlockState.Resolved)
		{
			PlayActiveIdleAnimation();
		}
	}
}
