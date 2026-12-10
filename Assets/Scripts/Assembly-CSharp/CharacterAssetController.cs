using System.Collections;
using System.Collections.Generic;
using System.Linq;
using ABH.GameDatas;
using ABH.GameDatas.Interfaces;
using ABH.Shared.BalancingData;
using ABH.Shared.Generic;
using SmoothMoves;
using UnityEngine;

public class CharacterAssetController : AssetControllerWithBoneAnimationBase
{
	protected ICharacter Model;

	// Boss rigs made by BossRigBuilder (event bosses, Kraken tentacles) play through the BoneAnimation, whose Animation is
	// on a child; the old Mecanim/legacy bosses through the root's Animator/Animation. A clip the rig doesn't have (Tinker
	// has no Reaction) is skipped like the Animator did.
	protected float PlayClip(string clipName)
	{
		if (HasNoBoneAnimation)
		{
			return base.gameObject.PlayAnimationOrAnimatorState(clipName);
		}
		if (FindClipName(clipName) == null)
		{
			return 0f;
		}
		PlayAnimation(clipName);
		return GetAnimationLength(clipName);
	}

	protected float ClipLength(string clipName)
	{
		if (HasNoBoneAnimation)
		{
			return base.gameObject.GetAnimationOrAnimatorStateLength(clipName);
		}
		return FindClipName(clipName) != null ? GetAnimationLength(clipName) : 0f;
	}

	protected void StopClips(List<string> clipNames)
	{
		if (HasNoBoneAnimation)
		{
			base.gameObject.StopAnimationOrAnimatorState(clipNames, this);
			return;
		}
		foreach (var clipName in clipNames)
		{
			if (FindClipName(clipName) != null)
			{
				StopAnimation(clipName);
			}
		}
	}

	public ICharacter CharacterModel
	{
		get { return Model; }
	}

	public Transform MainHandBone;

	public Transform OffHandBone;

	public Transform HeadGearBone;

	public Transform BodyCenter;

	public Transform BodyRoot;

	public Vector3 HealthBarPosition;

	public Vector3 CombatTextPosition;

	public Vector3 BubblePosition;

	public Vector3 ColliderSize;

	public Vector3 ColliderOffset;

	public Vector2 MinMaxTimeForBlink = new Vector2(2f, 4f);

	public float OffsetFromEnemyX = 100f;

	public bool m_IsWorldMap = true;

	public bool m_IsIllusion;

	protected string TextureName = string.Empty;

	protected bool m_EquipmentSetOnce;

	public List<string> m_LoadingAtlasNames = new List<string>();

	private bool m_ShowEquipment = true;

	public bool m_IsLite;

	public AssetFaction m_AssetFaction;

	public virtual void SetModel(ICharacter model, bool isWorldMap, bool showEquipment = true, bool useScaleController = true, bool lightWeighted = false, bool showItems = true)
	{
		// Rigs are pooled: drop items carried for a previous owner (see ShowHandItem).
		RemoveCarriedHandItems();
		var components = GetComponents<Behaviour>();
		foreach (var behaviour in components)
		{
			behaviour.enabled = true;
		}
		m_IsLite = lightWeighted;
		m_ShowEquipment = showEquipment;
		Model = model;
		RegisterEventHandler();
		m_IsWorldMap = isWorldMap;
		if (base.transform.parent)
		{
			base.gameObject.layer = base.transform.parent.gameObject.layer;
		}
		if (!useScaleController)
		{
			base.gameObject.GetComponent<ScaleController>().enabled = false;
			base.transform.localScale = Vector3.one;
		}
		else
		{
			var component = base.gameObject.GetComponent<ScaleController>();
			if (component)
			{
				component.enabled = true;
			}
		}
		SetEquipment(!m_ShowEquipment, showItems);
		PlayAnimation("Idle");
		CancelInvoke();
		if (HasAnimation("Blink"))
		{
			Invoke("PlayBlinkAnimation", Random.Range(MinMaxTimeForBlink.x, MinMaxTimeForBlink.y));
		}
	}

	protected virtual void PlayBlinkAnimation()
	{
		if (IsPlayingAnimation("Idle") && !IsPlayingAnimation("Stunned"))
		{
			PlayAnimation("Blink");
		}
		Invoke("PlayBlinkAnimation", Random.Range(MinMaxTimeForBlink.x, MinMaxTimeForBlink.y));
	}

	protected virtual void InventoryGameData_InventoryOfTypeChanged(InventoryItemType type, IInventoryItemGameData item)
	{
		if (base.gameObject == null)
		{
			DeregisterEventHandler();
		}
		else if (base.gameObject.activeInHierarchy)
		{
			switch (type)
			{
			case InventoryItemType.Class:
			case InventoryItemType.Skin:
				SetEquipment(!m_ShowEquipment, true);
				break;
			case InventoryItemType.MainHandEquipment:
				SetEquipment(!m_ShowEquipment, true);
				break;
			case InventoryItemType.OffHandEquipment:
				SetEquipment(!m_ShowEquipment, true);
				break;
			case InventoryItemType.Resources:
			case InventoryItemType.Ingredients:
			case InventoryItemType.Consumable:
			case InventoryItemType.Premium:
			case InventoryItemType.Story:
			case InventoryItemType.PlayerToken:
			case InventoryItemType.Points:
			case InventoryItemType.PlayerStats:
			case InventoryItemType.CraftingRecipes:
			case InventoryItemType.EventBattleItem:
			case InventoryItemType.EventCollectible:
			case InventoryItemType.Mastery:
			case InventoryItemType.BannerTip:
			case InventoryItemType.Banner:
			case InventoryItemType.BannerEmblem:
			case InventoryItemType.EventCampaignItem:
			case InventoryItemType.EventBossItem:
			case InventoryItemType.CollectionComponent:
			case InventoryItemType.Trophy:
				break;
			}
		}
	}

	protected void OnDestroy()
	{
		DeregisterEventHandler();
	}

	private void OnDisable()
	{
		// Disabling stops coroutines, so a pending mourn-sound watch can't clean up itself.
		ListenForMournTrigger(false);
		m_MournSoundRoutine = null;
		DeregisterEventHandler();
	}

	// Pigs whose off-hand (front and back) stays visible in world map / battle preparation previews, where pigs normally
	// hide their hands.
	private static readonly HashSet<string> s_OffHandOnWorldMap = new HashSet<string> { "pig_forge_king_dj" };

	private static bool ShowsOffHandOnWorldMap(ICharacter model)
	{
		var pig = model as PigGameData;
		return pig != null && pig.BalancingData != null && s_OffHandOnWorldMap.Contains(pig.BalancingData.NameId) && pig.OffHandItem != null;
	}

	protected virtual void SetEquipment(bool isWorldMap, bool showItems)
	{
		if (base.HasNoBoneAnimation)
		{
			return;
		}
		HideGearBonesUnderTwins();
		if (isWorldMap && Model is BirdGameData)
		{
			if (WorldMapGear.AppliesTo(this))
			{
				SetWorldMapToggledGear();
			}
			else
			{
				SetBirdHeadgear();
				HideGearBone("MainHand");
				HideGearBone("OffHand");
			}
		}
		else if (Model is PigGameData)
		{
			// Pig clips hide the shadow while the pig hops; keep it on the ground instead.
			AirborneShadow.Attach(this);
			// Spring drones bounce on a simulated spring instead of hovering.
			SpringDrone.Attach(this, Model);
			if (isWorldMap)
			{
				if (HeadGearBone && HeadGearBone.name.EndsWith("_A"))
				{
					SetEquipmentItem(Model.ClassItem, "Headgear_A", string.Empty);
					SetEquipmentItem(Model.ClassItem, "Headgear_Back_A", "_Back");
					if (m_BoneAnimation.GetBoneTransform("MainHand_A") != null)
					{
						m_BoneAnimation.HideBone("MainHand_A", true);
					}
					if (m_BoneAnimation.GetBoneTransform("OffHand_A") != null)
					{
						m_BoneAnimation.HideBone("OffHand_A", true);
					}
					SetEquipmentItem(Model.ClassItem, "Headgear_B", string.Empty);
					SetEquipmentItem(Model.ClassItem, "Headgear_Back_B", "_Back");
					if (m_BoneAnimation.GetBoneTransform("MainHand_B") != null)
					{
						m_BoneAnimation.HideBone("MainHand_B", true);
					}
					if (m_BoneAnimation.GetBoneTransform("OffHand_B") != null)
					{
						m_BoneAnimation.HideBone("OffHand_B", true);
					}
					SetEquipmentItem(Model.ClassItem, "Headgear_C", string.Empty);
					SetEquipmentItem(Model.ClassItem, "Headgear_Back_C", "_Back");
					if (m_BoneAnimation.GetBoneTransform("MainHand_C") != null)
					{
						m_BoneAnimation.HideBone("MainHand_C", true);
					}
					if (m_BoneAnimation.GetBoneTransform("OffHand_C") != null)
					{
						m_BoneAnimation.HideBone("OffHand_C", true);
					}
				}
				else
				{
					SetEquipmentItem(Model.ClassItem, "Headgear", string.Empty);
					SetEquipmentItem(Model.ClassItem, "Headgear_Back", "_Back");
					SetVariantTextures(Model.ClassItem);
					if (m_BoneAnimation.GetBoneTransform("MainHand") != null)
					{
						HideGearBone("MainHand");
					}
					if (ShowsOffHandOnWorldMap(Model))
					{
						// Part of the pig's look (King DJ's turntable front and the cannon on his back): kept in the
						// world map / battle preparation previews.
						SetEquipmentItem(Model.OffHandItem, "OffHand", string.Empty);
						if (m_BoneAnimation.GetBoneTransform("OffHand_Back") != null)
						{
							SetEquipmentItem(Model.OffHandItem, "OffHand_Back", "_Back");
						}
					}
					else if (m_BoneAnimation.GetBoneTransform("OffHand") != null)
					{
						HideGearBone("OffHand");
					}
				}
			}
			else if (HeadGearBone && HeadGearBone.name.EndsWith("_A"))
			{
				SetEquipmentItem(Model.ClassItem, "Headgear_A", string.Empty);
				SetEquipmentItem(Model.ClassItem, "Headgear_Back_A", "_Back");
				if (showItems)
				{
					SetEquipmentItem(Model.MainHandItem, "MainHand_A", string.Empty);
					SetEquipmentItem(Model.OffHandItem, "OffHand_A", string.Empty);
					if (m_BoneAnimation.GetBoneTransform("OffHand_Back_A") != null)
					{
						SetEquipmentItem(Model.OffHandItem, "OffHand_Back_A", "_Back");
					}
					SetEquipmentItem(Model.MainHandItem, "MainHand_B", string.Empty);
					SetEquipmentItem(Model.OffHandItem, "OffHand_B", string.Empty);
					if (m_BoneAnimation.GetBoneTransform("OffHand_Back_B") != null)
					{
						SetEquipmentItem(Model.OffHandItem, "OffHand_Back_B", "_Back");
					}
					SetEquipmentItem(Model.MainHandItem, "MainHand_C", string.Empty);
					SetEquipmentItem(Model.OffHandItem, "OffHand_C", string.Empty);
					if (m_BoneAnimation.GetBoneTransform("OffHand_Back_C") != null)
					{
						SetEquipmentItem(Model.OffHandItem, "OffHand_Back_C", "_Back");
					}
				}
				else
				{
					if (m_BoneAnimation.GetBoneTransform("MainHand") != null)
					{
						HideGearBone("MainHand");
					}
					if (m_BoneAnimation.GetBoneTransform("OffHand") != null)
					{
						HideGearBone("OffHand");
					}
				}
				SetEquipmentItem(Model.ClassItem, "Headgear_B", string.Empty);
				SetEquipmentItem(Model.ClassItem, "Headgear_Back_B", "_Back");
				SetEquipmentItem(Model.ClassItem, "Headgear_C", string.Empty);
				SetEquipmentItem(Model.ClassItem, "Headgear_Back_C", "_Back");
			}
			else
			{
				if ((Model as PigGameData).ClassSkin != null && Model.ClassItem.BalancingData.NameId == (Model as PigGameData).ClassSkin.BalancingData.OriginalClass)
				{
					SetEquipmentItem((Model as PigGameData).ClassSkin, "Headgear", string.Empty);
					SetEquipmentItem((Model as PigGameData).ClassSkin, "Headgear_Back", "_Back");
					SetVariantTextures((Model as PigGameData).ClassSkin);
				}
				else
				{
					SetEquipmentItem(Model.ClassItem, "Headgear", string.Empty);
					SetEquipmentItem(Model.ClassItem, "Headgear_Back", "_Back");
					SetVariantTextures(Model.ClassItem);
				}
				if (showItems)
				{
					SetEquipmentItem(Model.MainHandItem, "MainHand", string.Empty);
					SetEquipmentItem(Model.OffHandItem, "OffHand", string.Empty);
					if (m_BoneAnimation.GetBoneTransform("OffHand_Back") != null)
					{
						SetEquipmentItem(Model.OffHandItem, "OffHand_Back", "_Back");
					}
					if (m_BoneAnimation.GetBoneTransform("MainHand_Arrow") != null)
					{
						SetEquipmentItem(Model.MainHandItem, "MainHand_Arrow", "_Arrow");
					}
				}
				else
				{
					if (m_BoneAnimation.GetBoneTransform("MainHand") != null)
					{
						HideGearBone("MainHand");
					}
					if (m_BoneAnimation.GetBoneTransform("OffHand") != null)
					{
						HideGearBone("OffHand");
					}
				}
			}
		}
		else
		{
			SetBirdHeadgear();
			if (showItems)
			{
				SetEquipmentItem(Model.MainHandItem, "MainHand", string.Empty);
				SetEquipmentItem(Model.OffHandItem, "OffHand", string.Empty);
				if (m_BoneAnimation.GetBoneTransform("MainHand_Arrow") != null)
				{
					SetEquipmentItem(Model.MainHandItem, "MainHand_Arrow", "_Arrow");
				}
			}
			else
			{
				HideGearBone("MainHand");
				HideGearBone("OffHand");
			}
		}
		if (Model is PigGameData)
		{
			SetForgeFeatures(Model.ClassItem);
		}
		// Gold tooth trinkets: Beak_X -> Beak_XGold<N> (GoldTeethVisual.cs)
		GoldTeethVisual.Apply(this);
		m_EquipmentSetOnce = true;
	}

	// Re-applies the gear (WorldMapGear calls this when the world-map gear toggles change).
	public void RefreshEquipment()
	{
		if (Model != null)
		{
			SetEquipment(!m_ShowEquipment, true);
		}
	}

	// A world-map bird wearing only the pieces switched on in the options strip (WorldMapGear).
	private void SetWorldMapToggledGear()
	{
		if (WorldMapGear.Shows(WorldMapGear.Part.Headgear))
		{
			SetBirdHeadgear();
		}
		else
		{
			HideGearBoneIfPresent("Headgear");
			HideGearBoneIfPresent("Headgear_Back");
		}
		if (WorldMapGear.Shows(WorldMapGear.Part.MainHand))
		{
			SetEquipmentItem(Model.MainHandItem, "MainHand", string.Empty);
			if (m_BoneAnimation.GetBoneTransform("MainHand_Arrow") != null)
			{
				SetEquipmentItem(Model.MainHandItem, "MainHand_Arrow", "_Arrow");
			}
		}
		else
		{
			HideGearBone("MainHand");
			HideGearBoneIfPresent("MainHand_Arrow");
		}
		if (WorldMapGear.Shows(WorldMapGear.Part.OffHand))
		{
			SetEquipmentItem(Model.OffHandItem, "OffHand", string.Empty);
			if (m_BoneAnimation.GetBoneTransform("OffHand_Back") != null)
			{
				SetEquipmentItem(Model.OffHandItem, "OffHand_Back", "_Back");
			}
		}
		else
		{
			HideGearBone("OffHand");
			HideGearBoneIfPresent("OffHand_Back");
		}
	}

	private void HideGearBoneIfPresent(string boneName)
	{
		if (m_BoneAnimation.GetBoneTransform(boneName) != null)
		{
			HideGearBone(boneName);
		}
	}

	private void SetBirdHeadgear()
	{
		if (Model is BirdGameData && (Model as BirdGameData).ClassSkin != null && Model.ClassItem != null && Model.ClassItem.BalancingData.NameId == (Model as BirdGameData).ClassSkin.BalancingData.OriginalClass)
		{
			SetEquipmentItem((Model as BirdGameData).ClassSkin, "Headgear", string.Empty);
			SetEquipmentItem((Model as BirdGameData).ClassSkin, "Headgear_Back", "_Back");
		}
		else
		{
			SetEquipmentItem(Model.ClassItem, "Headgear", string.Empty);
			SetEquipmentItem(Model.ClassItem, "Headgear_Back", "_Back");
		}
	}

	protected virtual void SetEquipmentItem(IInventoryItemGameData itemGameData, string boneName, string suffix = "")
	{
		if (base.HasNoBoneAnimation)
		{
			return;
		}
		var twin = GearBodyTwin(boneName);
		if (twin != null)
		{
			SetEquipmentItem(itemGameData, twin, suffix);
		}
		var animationBone = m_BoneAnimation.mBoneSource.FirstOrDefault(b => b.boneName == boneName);
		if (animationBone == null)
		{
			return;
		}
		var boneIndex = animationBone.boneNodeIndex;
		var triggerFrame = m_BoneAnimation.triggerFrames.FirstOrDefault(f => f.GetTriggerFrameBone(boneIndex) != null && !string.IsNullOrEmpty(f.GetTriggerFrameBone(boneIndex).originalTextureGUID));
		if (triggerFrame == null)
		{
			DebugLog.Error("Original Texture is never set!");
			return;
		}
		var triggerFrameBone = triggerFrame.GetTriggerFrameBone(boneIndex);
		m_BoneTextures.Remove(boneName);
		if (itemGameData == null || string.IsNullOrEmpty(itemGameData.ItemAssetName))
		{
			m_BoneAnimation.HideBone(boneName, true);
			m_BoneItems.Remove(boneName);
			ScytheBells.Refresh(this);
			FuseSpark.Refresh(this);
			return;
		}
		var itemAssetName = GetHeadgearPlacement(itemGameData.ItemAssetName.Replace("_Ancient", string.Empty));
		var textureName = ForgePick(itemAssetName, suffix);
		if (!SwapBoneToTexture(boneName, triggerFrameBone.originalTextureGUID, textureName))
		{
			m_BoneAnimation.HideBone(boneName, true);
		}
		else
		{
			m_BoneTextures[boneName] = textureName;
		}
		if (m_BoneTextures.ContainsKey(boneName) && itemGameData.ItemBalancing != null)
		{
			m_BoneItems[boneName] = itemGameData.ItemBalancing.NameId;
		}
		else
		{
			m_BoneItems.Remove(boneName);
		}
		// Bells hanging off the gear (the belled Dark Cupid scythe, Forge bells layers).
		ScytheBells.Refresh(this);
		// Animated spark on a lit fuse (grilled corn dynamite).
		FuseSpark.Refresh(this);
	}

	// The texture each bone was last given by its equipment or the Forge (HelmetBeams finds the helmet worn this way).
	private readonly Dictionary<string, string> m_BoneTextures = new Dictionary<string, string>();

	public string ShownTexture(string boneName)
	{
		string texture;
		return m_BoneTextures.TryGetValue(boneName, out texture) ? texture : null;
	}

	// The item (EquipmentBalancingData NameId) each gear bone was last dressed in (ScytheBells finds belled items this way).
	private readonly Dictionary<string, string> m_BoneItems = new Dictionary<string, string>();

	public string ShownItem(string boneName)
	{
		string item;
		return m_BoneItems.TryGetValue(boneName, out item) ? item : null;
	}

	// Body-parented twins of the gear bones. PigPirate's and MinionPig's Action_Attack_3 hide the gear bones and draw
	// the gear on these instead (no other clip gives them a texture), so they wear and hide whatever their gear bone does.
	private static readonly Dictionary<string, string> GearBodyTwins = new Dictionary<string, string>
	{
		{ "Headgear", "HeadgearBody" },
		{ "Headgear_Back", "HeadgearBody_Back" },
		{ "MainHand", "MainHandBody" },
		{ "OffHand", "OffHandBody" }
	};

	private string GearBodyTwin(string boneName)
	{
		string twin;
		return GearBodyTwins.TryGetValue(boneName, out twin) && m_BoneAnimation.mBoneSource.Any(b => b.boneName == twin) ? twin : null;
	}

	// SmoothMoves builds ignore a bone's per-clip "visible" flag, so a clip that draws the gear on the twins (Attack_3)
	// would draw it on the gear bones too. In every clip where a twin shows a texture, its gear bones' trigger frames
	// become HideTexture: the twin takes the gear bone's place for that clip. Other clips are untouched. The trigger
	// frames belong to this instance's BoneAnimation, so the prefab isn't changed. Idempotent; re-run after texture swaps.
	private void HideGearBonesUnderTwins()
	{
		if (m_BoneAnimation == null)
		{
			return;
		}
		foreach (var twinName in GearBodyTwins.Values.Where(t => !t.EndsWith("_Back")).Distinct())
		{
			var twin = m_BoneAnimation.mBoneSource.FirstOrDefault(b => b.boneName == twinName);
			if (twin == null)
			{
				continue;
			}
			var clips = new HashSet<int>(m_BoneAnimation.triggerFrames.Where(f =>
			{
				var bone = f.GetTriggerFrameBone(twin.boneNodeIndex);
				return bone != null && !string.IsNullOrEmpty(bone.textureGUID) && bone.triggerEventTypes.Contains(TriggerFrameBone.TRIGGER_EVENT_TYPE.ChangeTexture);
			}).Select(f => f.clipIndex));
			if (clips.Count == 0)
			{
				continue;
			}
			var gearNodes = GearBodyTwins.Where(p => p.Value == twinName || p.Value == twinName + "_Back")
				.Select(p => m_BoneAnimation.mBoneSource.FirstOrDefault(b => b.boneName == p.Key)).Where(b => b != null).Select(b => b.boneNodeIndex).ToList();
			foreach (var frame in m_BoneAnimation.triggerFrames.Where(f => clips.Contains(f.clipIndex)))
			{
				foreach (var node in gearNodes)
				{
					var bone = frame.GetTriggerFrameBone(node);
					if (bone != null)
					{
						bone.triggerEventTypes.Clear();
						bone.triggerEventTypes.Add(TriggerFrameBone.TRIGGER_EVENT_TYPE.HideTexture);
					}
				}
			}
		}
	}

	private void HideGearBone(string boneName)
	{
		m_BoneAnimation.HideBone(boneName, true);
		var twin = GearBodyTwin(boneName);
		if (twin != null)
		{
			m_BoneAnimation.HideBone(twin, true);
		}
	}

	// Headgear drawn in several placements on the head; each character picks one once (weights in percent) and wears
	// texture <asset>_<n> (plus <asset>_<n>_Back when that placement has one).
	private static readonly Dictionary<string, int[]> RandomPlacementHeadgear = new Dictionary<string, int[]>
	{
		{ "Headgear_PirateBucket", new[] { 30, 30, 30, 10 } }
	};

	private int m_HeadgearPlacement = -1;

	// Combatant Forge random slots: a slot with several pictures is baked as <asset><suffix>, <asset>__Pick2<suffix>,
	// <asset>__Pick3<suffix>... Each character picks one once per asset (the front and back of an item pick alike); a
	// half with fewer pictures than the pick keeps its first.
	private readonly Dictionary<string, int> m_ForgePicks = new Dictionary<string, int>();

	private string ForgePick(string assetName, string suffix)
	{
		if (m_BoneAnimation == null || !assetName.StartsWith(ForgeAssetPrefix))
		{
			return assetName + suffix;
		}
		int pick;
		if (!m_ForgePicks.TryGetValue(assetName, out pick))
		{
			var count = 1;
			while (HasTexture(assetName + "__Pick" + (count + 1) + suffix))
			{
				count++;
			}
			if (count == 1)
			{
				return assetName + suffix;
			}
			pick = UnityEngine.Random.Range(1, count + 1);
			m_ForgePicks[assetName] = pick;
		}
		var picked = assetName + "__Pick" + pick + suffix;
		return pick > 1 && HasTexture(picked) ? picked : assetName + suffix;
	}

	// Combatant Forge sprite changes (ForgeSpriteChange): the bones that draw a Forge slot: the bone of that name, its
	// _A/_B/_C bones and its Body twin.
	public List<string> ForgeSlotBones(string slot)
	{
		var list = new List<string>();
		if (m_BoneAnimation == null || string.IsNullOrEmpty(slot))
		{
			return list;
		}
		foreach (var b in m_BoneAnimation.mBoneSource)
		{
			var n = b.boneName;
			if (n == slot || n == slot + "_A" || n == slot + "_B" || n == slot + "_C")
			{
				list.Add(n);
			}
		}
		var twin = GearBodyTwin(slot);
		if (twin != null && !list.Contains(twin))
		{
			list.Add(twin);
		}
		return list;
	}

	// The texture a sprite change shows on this bone instead of its usual <stem>[__Pick<n>]<suffix>: the art layer
	// baked as <stem>__Swap_<uid><suffix> (publish.bake_slot), or null when this rig has none.
	public string ForgeSwapTexture(string boneName, string uid)
	{
		var usual = ShownTexture(boneName);
		if (m_BoneAnimation == null || string.IsNullOrEmpty(usual) || string.IsNullOrEmpty(uid))
		{
			return null;
		}
		var plain = usual;
		var pick = plain.IndexOf("__Pick", System.StringComparison.Ordinal);
		if (pick >= 0)
		{
			var end = pick + 6;
			while (end < plain.Length && char.IsDigit(plain[end]))
			{
				end++;
			}
			plain = plain.Substring(0, pick) + plain.Substring(end);
		}
		foreach (var suffix in new[] { "_Back", "_Arrow", string.Empty })
		{
			if (!plain.EndsWith(suffix))
			{
				continue;
			}
			var name = plain.Substring(0, plain.Length - suffix.Length) + "__Swap_" + uid + suffix;
			if (HasTexture(name))
			{
				return name;
			}
		}
		return null;
	}

	// Shows textureName on every texture of the bone, or (null) its usual texture again: all of a feature bone's
	// textures, as SetForgeFeatures swaps them, or a gear bone's first, as SetEquipmentItem does.
	public void ForgeShowTexture(string boneName, string textureName)
	{
		var target = textureName ?? ShownTexture(boneName);
		var bone = m_BoneAnimation == null ? null : m_BoneAnimation.mBoneSource.FirstOrDefault(b => b.boneName == boneName);
		if (bone == null || string.IsNullOrEmpty(target))
		{
			return;
		}
		var atlases = m_BoneAnimation.textureAtlases.Where(a => a != null).ToList();
		var newAtlas = atlases.FirstOrDefault(a => a.textureNames.Contains(target));
		if (newAtlas == null)
		{
			return;
		}
		var guids = m_BoneAnimation.triggerFrames.Select(f => f.GetTriggerFrameBone(bone.boneNodeIndex)).Where(b => b != null && !string.IsNullOrEmpty(b.originalTextureGUID)).Select(b => b.originalTextureGUID).Distinct().ToList();
		if (textureName == null && !m_ForgeSwappedBones.Contains(boneName))
		{
			guids = guids.Take(1).ToList();
		}
		m_BoneAnimation.RestoreBoneTexture(boneName);
		foreach (var guid in guids)
		{
			var originalAtlas = atlases.FirstOrDefault(a => a.GetTextureIndex(guid) != -1);
			if (originalAtlas != null)
			{
				m_BoneAnimation.SwapBoneTexture(boneName, originalAtlas.name, originalAtlas.textureNames[originalAtlas.GetTextureIndex(guid)], newAtlas.name, target);
			}
		}
		HideGearBonesUnderTwins();
	}

	public void ForgeHideBone(string boneName, bool hide)
	{
		if (m_BoneAnimation != null)
		{
			m_BoneAnimation.HideBone(boneName, hide);
		}
	}

	private bool HasTexture(string textureName)
	{
		return m_BoneAnimation.textureAtlases.Any(a => a != null && a.textureNames.Contains(textureName));
	}

	// Whether any of the rig's atlases has this texture (BaseballGlove looks for a main hand's _Clenched twin).
	public bool HasRigTexture(string textureName)
	{
		return m_BoneAnimation != null && HasTexture(textureName);
	}

	private string GetHeadgearPlacement(string itemAssetName)
	{
		int[] weights;
		if (!RandomPlacementHeadgear.TryGetValue(itemAssetName, out weights))
		{
			return itemAssetName;
		}
		if (m_HeadgearPlacement < 0 || m_HeadgearPlacement >= weights.Length)
		{
			var roll = UnityEngine.Random.Range(0, weights.Sum());
			m_HeadgearPlacement = 0;
			while (roll >= weights[m_HeadgearPlacement])
			{
				roll -= weights[m_HeadgearPlacement];
				m_HeadgearPlacement++;
			}
		}
		return itemAssetName + "_" + (m_HeadgearPlacement + 1);
	}

	// Swaps boneName's original texture for textureName from whichever of the rig's atlases has it.
	// Returns false (and changes nothing) when no atlas has it.
	private bool SwapBoneToTexture(string boneName, string originalTextureGUID, string textureName)
	{
		TextureAtlas textureAtlas = null;
		var textureAtlases = m_BoneAnimation.textureAtlases;
		foreach (var textureAtlas2 in textureAtlases)
		{
			if (textureAtlas2 == null)
			{
				Debug.LogError(GetType() + ": There is a null value referenced as a texture atlas on a BoneAnimation script!", base.gameObject);
			}
			else if (textureAtlas2.textureNames.Contains(textureName))
			{
				textureAtlas = textureAtlas2;
				TextureName = textureAtlas.name;
			}
		}
		if (textureAtlas == null)
		{
			return false;
		}
		var num = -1;
		TextureAtlas textureAtlas3 = null;
		var textureAtlases2 = m_BoneAnimation.textureAtlases;
		foreach (var textureAtlas4 in textureAtlases2)
		{
			num = textureAtlas4.GetTextureIndex(originalTextureGUID);
			if (num != -1)
			{
				textureAtlas3 = textureAtlas4;
				break;
			}
		}
		// The bone's own texture is in none of the rig's atlases (PigPirate's HeadgearBody_Back placeholder is a missing
		// texture): nothing to swap from, so the caller hides the bone. Throwing here used to abort a whole wave's placement.
		if (textureAtlas3 == null)
		{
			DebugLog.Warn(GetType(), "SwapBoneToTexture: " + boneName + "'s original texture is in no atlas of " + base.gameObject.name + "; hiding it");
			return false;
		}
		m_BoneAnimation.HideBone(boneName, false);
		if (m_EquipmentSetOnce)
		{
			m_BoneAnimation.RestoreBoneTexture(boneName);
		}
		m_BoneAnimation.SwapBoneTexture(boneName, textureAtlas3.name, textureAtlas3.textureNames[num], TextureName, textureName);
		HideGearBonesUnderTwins();
		return true;
	}

	private readonly List<string> m_PirateSwappedBones = new List<string>();

	// The texture variant a headgear selects. Pirate-aligned pigs (a pirate hat) get "Pirate". A Forge class item
	// (Forge_<lowercase id>[_<Suffix>]) names its variant in its last segment, e.g. Forge_x_Regular -> "Regular".
	private static string VariantSuffix(string headgearName)
	{
		if (headgearName.Contains("Pirate") || headgearName.Contains("RedBeard"))
		{
			return "Pirate";
		}
		if (headgearName.StartsWith(ForgeAssetPrefix))
		{
			var tail = headgearName.Substring(headgearName.LastIndexOf('_') + 1);
			if (tail.Length > 0 && char.IsUpper(tail[0]))
			{
				return tail;
			}
		}
		return null;
	}

	// Pigs whose headgear selects a variant (see VariantSuffix) swap every texture X their bones use for the rig's
	// "X<Suffix>" texture, when one of the rig's atlases has it: BodyPirate (MoustachePig, PigBrute), Mouth_KOPirate
	// etc. (PigBrute), BodyRegular (PigPirate). A bone like Mouth changes texture per animation, so each of its
	// textures is swapped on its own.
	private void SetVariantTextures(IInventoryItemGameData headgear)
	{
		if (base.HasNoBoneAnimation)
		{
			return;
		}
		foreach (var swappedBone in m_PirateSwappedBones)
		{
			m_BoneAnimation.RestoreBoneTexture(swappedBone);
		}
		m_PirateSwappedBones.Clear();
		var headgearName = headgear == null || string.IsNullOrEmpty(headgear.ItemAssetName) ? string.Empty : headgear.ItemAssetName;
		var suffix = VariantSuffix(headgearName);
		if (suffix == null)
		{
			return;
		}
		var atlases = m_BoneAnimation.textureAtlases.Where(a => a != null).ToList();
		foreach (var bone in m_BoneAnimation.mBoneSource)
		{
			var originalGUIDs = m_BoneAnimation.triggerFrames.Select(f => f.GetTriggerFrameBone(bone.boneNodeIndex)).Where(b => b != null && !string.IsNullOrEmpty(b.originalTextureGUID)).Select(b => b.originalTextureGUID).Distinct();
			foreach (var guid in originalGUIDs)
			{
				var originalAtlas = atlases.FirstOrDefault(a => a.GetTextureIndex(guid) != -1);
				if (originalAtlas == null)
				{
					continue;
				}
				var originalName = originalAtlas.textureNames[originalAtlas.GetTextureIndex(guid)];
				var variantAtlas = atlases.FirstOrDefault(a => a.textureNames.Contains(originalName + suffix));
				if (variantAtlas == null)
				{
					continue;
				}
				m_BoneAnimation.SwapBoneTexture(bone.boneName, originalAtlas.name, originalName, variantAtlas.name, originalName + suffix);
				if (!m_PirateSwappedBones.Contains(bone.boneName))
				{
					m_PirateSwappedBones.Add(bone.boneName);
				}
			}
		}
	}

	private const string ForgeAssetPrefix = "Forge_";

	private readonly List<string> m_ForgeSwappedBones = new List<string>();

	// Combatant Forge (Tools/CombatantForge): a forged combatant's class item is called Forge_<id>. Its atlas holds
	// Forge_<id>__<Bone> textures for non-equipment bones (Snout, Eye_Left, Mouth...), each replacing every texture of
	// that bone. Rigs with _A/_B/_C bones use the name without the suffix for all three.
	private void SetForgeFeatures(IInventoryItemGameData classItem)
	{
		if (base.HasNoBoneAnimation)
		{
			return;
		}
		foreach (var swappedBone in m_ForgeSwappedBones)
		{
			m_BoneAnimation.RestoreBoneTexture(swappedBone);
			m_BoneTextures.Remove(swappedBone);
		}
		m_ForgeSwappedBones.Clear();
		var assetName = classItem == null || string.IsNullOrEmpty(classItem.ItemAssetName) ? string.Empty : classItem.ItemAssetName;
		// bones that turn around another point than their origin (the Forge's slot "Rotation pivot")
		ForgeBonePivots.Apply(m_BoneAnimation, assetName.StartsWith(ForgeAssetPrefix) ? assetName : null);
		if (!assetName.StartsWith(ForgeAssetPrefix))
		{
			return;
		}
		var atlases = m_BoneAnimation.textureAtlases.Where(a => a != null).ToList();
		foreach (var bone in m_BoneAnimation.mBoneSource)
		{
			var boneKey = bone.boneName;
			if (boneKey.EndsWith("_A") || boneKey.EndsWith("_B") || boneKey.EndsWith("_C"))
			{
				boneKey = boneKey.Substring(0, boneKey.Length - 2);
			}
			var forgeName = ForgePick(assetName + "__" + boneKey, string.Empty);
			var forgeAtlas = atlases.FirstOrDefault(a => a.textureNames.Contains(forgeName));
			if (forgeAtlas == null)
			{
				continue;
			}
			// Drops a pirate swap on this bone: the forged texture replaces all of the bone's textures anyway.
			m_BoneAnimation.RestoreBoneTexture(bone.boneName);
			var originalGUIDs = m_BoneAnimation.triggerFrames.Select(f => f.GetTriggerFrameBone(bone.boneNodeIndex)).Where(b => b != null && !string.IsNullOrEmpty(b.originalTextureGUID)).Select(b => b.originalTextureGUID).Distinct();
			foreach (var guid in originalGUIDs)
			{
				var originalAtlas = atlases.FirstOrDefault(a => a.GetTextureIndex(guid) != -1);
				if (originalAtlas == null)
				{
					continue;
				}
				m_BoneAnimation.SwapBoneTexture(bone.boneName, originalAtlas.name, originalAtlas.textureNames[originalAtlas.GetTextureIndex(guid)], forgeAtlas.name, forgeName);
			}
			m_ForgeSwappedBones.Add(bone.boneName);
			m_BoneTextures[bone.boneName] = forgeName;
		}
		ScytheBells.Refresh(this);
		FuseSpark.Refresh(this);
	}

	private readonly List<GameObject> m_CarriedHandItems = new List<GameObject>();

	// Shows or hides the main/off hand item (cutscenes; the world map hides hand items). itemOwner's item is
	// shown instead of our own when given. If this rig's atlases lack that texture (world map low-res rigs),
	// the item is carried as a quad built from the owner's atlas and pinned to the hand bone.
	public void ShowHandItem(InventoryItemType slot, bool show, CharacterAssetController itemOwner = null, float depthBehind = -1f, float turn = 0f)
	{
		var boneName = slot == InventoryItemType.MainHandEquipment ? "MainHand" : "OffHand";
		if (base.HasNoBoneAnimation || m_BoneAnimation == null || m_BoneAnimation.GetBoneTransform(boneName) == null)
		{
			return;
		}
		RemoveCarriedHandItems(boneName);
		var owner = itemOwner ?? this;
		var item = owner.Model == null ? null : slot == InventoryItemType.MainHandEquipment ? owner.Model.MainHandItem : owner.Model.OffHandItem;
		if (!show || item == null || string.IsNullOrEmpty(item.ItemAssetName))
		{
			HideGearBone(boneName);
			return;
		}
		var textureName = item.ItemAssetName.Replace("_Ancient", string.Empty);
		if (m_BoneAnimation.textureAtlases.Any(a => a != null && a.textureNames.Contains(textureName)))
		{
			SetEquipmentItem(item, boneName, string.Empty);
			return;
		}
		var atlas = owner.m_BoneAnimation == null ? null : owner.m_BoneAnimation.textureAtlases.FirstOrDefault(a => a != null && a.textureNames.Contains(textureName));
		if (atlas == null)
		{
			DebugLog.Warn(GetType(), "ShowHandItem: no atlas has " + textureName);
			HideGearBone(boneName);
			return;
		}
		HideGearBone(boneName);
		var hand = m_BoneAnimation.GetBoneTransform(boneName);
		var visual = hand.Find(boneName + "_Sprite") ?? hand;
		var carried = new GameObject("Carried_" + boneName + "_" + textureName);
		carried.transform.SetParent(visual, false);
		// Slightly towards the camera by default, so the item draws over the carrier's body.
		carried.transform.position = visual.position + new Vector3(0f, 0f, depthBehind);
		carried.transform.localRotation = Quaternion.Euler(0f, 0f, turn);
		var sprite = carried.AddComponent<CHMeshSprite>();
		sprite.m_AtlasType = AtlasTypes.SmoothMoves;
		sprite.m_SmoothMovesAtlas = atlas;
		sprite.m_SpriteName = textureName;
		sprite.UpdateSprite(true, true);
		UnityHelper.SetLayerRecusively(carried, base.gameObject.layer);
		m_CarriedHandItems.Add(carried);
	}

	private void RemoveCarriedHandItems(string boneName = null)
	{
		for (var i = m_CarriedHandItems.Count - 1; i >= 0; i--)
		{
			var carried = m_CarriedHandItems[i];
			if (carried == null || boneName == null || carried.name.StartsWith("Carried_" + boneName + "_"))
			{
				if (carried != null)
				{
					Object.Destroy(carried);
				}
				m_CarriedHandItems.RemoveAt(i);
			}
		}
	}

	// Combatant Forge: the rig's clip whose name hashes to this value (ForgeSkillAnimation.Hash), or null.
	public string FindClipByHash(int hash)
	{
		if (base.HasNoBoneAnimation || m_BoneAnimation == null)
		{
			return null;
		}
		var clips = m_BoneAnimation.GetComponent<Animation>();
		if (clips == null)
		{
			return null;
		}
		foreach (AnimationState state in clips)
		{
			if (ForgeSkillAnimation.Hash(state.name) == hash)
			{
				return state.name;
			}
		}
		return null;
	}

	// SmoothMoves' clip indexer logs an error for unknown names; the rig's legacy Animation lookup is silent.
	public bool HasClipSilently(string animationName)
	{
		if (base.HasNoBoneAnimation || m_BoneAnimation == null)
		{
			return true;
		}
		var clips = m_BoneAnimation.GetComponent<Animation>();
		return clips == null || clips[animationName] != null;
	}

	protected virtual void RegisterEventHandler()
	{
		DeregisterEventHandler();
		if (Model != null && Model.InventoryGameData != null)
		{
			Model.InventoryGameData.InventoryOfTypeChanged += InventoryGameData_InventoryOfTypeChanged;
		}
	}

	protected virtual void DeregisterEventHandler()
	{
		if (Model != null && Model.InventoryGameData != null)
		{
			Model.InventoryGameData.InventoryOfTypeChanged -= InventoryGameData_InventoryOfTypeChanged;
		}
	}

	public virtual void PlayDefeatAnim()
	{
		if (Model.CharacterFaction == Faction.Pigs)
		{
			base.gameObject.StopAnimationOrAnimatorState(new List<string> { "Idle", "Hit", "Affected", "Cheer" }, this);
		}
		else
		{
			base.gameObject.StopAnimationOrAnimatorState(new List<string> { "Idle", "Hit", "Cheer" }, this);
		}
		PlayAnimation("Defeated");
		// King DJ's crown and headphones fall off as heavy objects instead of floating away like PigMage's hat.
		var pig = Model as PigGameData;
		if (pig != null && pig.BalancingData != null && pig.BalancingData.NameId == "pig_forge_king_dj")
		{
			KingDJHeadgearDrop.Begin(this);
		}
	}

	public virtual void PlayKnockoutAnim()
	{
		PlayAnimation("KnockedOut");
	}

	public virtual IEnumerator PlayDefeatAnimation()
	{
		yield return PlayAnimationAndWaitForFinish("Defeated");
	}

	public virtual IEnumerator PlayKnockOutAnimation()
	{
		yield return PlayAnimationAndWaitForFinish("KnockedOut");
	}

	public virtual float GetDefeatAnimationLength()
	{
		return GetAnimationLength("Defeated");
	}

	public virtual float GetKnockOutAnimationLength()
	{
		return GetAnimationLength("KnockedOut");
	}

	// Hit_to_Hurt on the hit that drops the combatant into its hurt state comes from the base class's generic X_to_Hurt
	// handling (MarkHurtTransition, set by the battle view).
	// Frame on which an Ironclad (IgnoreDamageIfLower) halved a hit on this combatant: that hit's animation is
	// Hit_Ironclad if the rig has it (PigKnight). Damage and the hit reaction happen in the same frame.
	// The hurt suffixes work on it like on any clip: Hit_Ironclad_Hurt while hurt, Hit_Ironclad_to_Hurt /
	// Hit_Ironclad_Restored on the flip.
	public const string IroncladHitClip = "Hit_Ironclad";

	private int m_IroncladHitFrame = -1;

	public void MarkIroncladHit()
	{
		m_IroncladHitFrame = Time.frameCount;
	}

	// Ironclad's clip family wins unless the plain Hit has a more state-specific clip for this moment (e.g. the rig has
	// Hit_Hurt but no Hit_Ironclad_Hurt, or Hit_to_Hurt but no Ironclad transition), so the hurt look never drops out.
	private bool TakeIroncladHit()
	{
		var marked = m_IroncladHitFrame == Time.frameCount;
		m_IroncladHitFrame = -1;
		if (!marked)
		{
			return false;
		}
		var ironclad = PeekClip(IroncladHitClip);
		if (ironclad == null)
		{
			return false;
		}
		var plain = PeekClip("Hit");
		return plain == null || ClipStateRank(ironclad) >= ClipStateRank(plain);
	}

	// The Hit_Ironclad family clip on screen (base, _Hurt, _to_Hurt or _Restored), or null.
	private string PlayingIroncladClip()
	{
		if (base.HasNoBoneAnimation || m_BoneAnimation == null)
		{
			return null;
		}
		foreach (var suffix in new[] { "", HurtSuffix, ToHurtSuffix, RestoredSuffix })
		{
			var clip = FindClipName(IroncladHitClip + suffix);
			if (clip != null && m_BoneAnimation.IsPlaying(clip))
			{
				return clip;
			}
		}
		return null;
	}

	public virtual void PlayHitAnim()
	{
		var hit = TakeIroncladHit() ? IroncladHitClip : "Hit";
		if (this is BannerAssetController || this is BossAssetController || base.HasNoBoneAnimation || !m_BoneAnimation.IsPlaying("Action_Rage"))
		{
			PlayAnimation(hit);
			PlayAnimationQueued("Idle");
		}
	}
	
	public virtual void PlayHideAnimation()
	{
		base.PlayAnimation("Hide");
	}

	public virtual float GetHitAnimationLength()
	{
		var ironclad = PlayingIroncladClip();
		if (ironclad != null)
		{
			return m_BoneAnimation[ironclad].length;
		}
		return GetAnimationLength("Hit");
	}

	// Rigs without an Affected clip (PigBomb) cheer instead when buffed, healed, charged etc.
	protected string AffectedClipName()
	{
		return HasClipSilently("Affected") ? "Affected" : "Cheer";
	}

	public virtual void PlayAffectedAnim()
	{
		PlayAnimation(AffectedClipName());
		PlayAnimationQueued("Idle");
	}

	public virtual void PlayIdleAnimationQueued()
	{
		PlayAnimationQueued("Idle");
	}

	public virtual float GetAffectedAnimationLength()
	{
		return GetAnimationLength(AffectedClipName());
	}

	public virtual void PlayCheerAnim()
	{
		if (this is BannerAssetController || this is BossAssetController || base.HasNoBoneAnimation || !m_BoneAnimation.IsPlaying("Defeated"))
		{
			PlayAnimation("Cheer");
			PlayAnimationQueued("Idle");
		}
	}

	public virtual float GetCheerAnimationLength()
	{
		return GetAnimationLength("Cheer");
	}

	public virtual void PlayAttackAnim(bool useOffhand)
	{
		PlayAnimation(AttackClipName(useOffhand));
		PlayAnimationQueued("Idle");
	}

	// The attack clip PlayAttackAnim plays (its weapon's animation index)
	public string AttackClipName(bool useOffhand)
	{
		if (Model.MainHandItem == null)
		{
			return "Action_Attack_1";
		}
		return "Action_Attack_" + (!useOffhand ? Model.MainHandItem.BalancingData.AnimationIndex : Model.OffHandItem.BalancingData.AnimationIndex);
	}

	public virtual void PlaySecondaryAttackAnim()
	{
		PlayAnimation("Action_Attack_4");
		PlayAnimationQueued("Idle");
	}

	public virtual void PlayFocusOffHandAnimation()
	{
		PlayAnimation(HasClipSilently("Focus_OffHand") ? "Focus_OffHand" : "Cheer");
		PlayAnimationQueued("Idle");
	}

	public virtual void PlayFocusWeaponAnimation()
	{
		PlayAnimation(HasClipSilently("Focus_MainHand") ? "Focus_MainHand" : "Cheer");
		PlayAnimationQueued("Idle");
	}

	public virtual float GetAttackAnimationLength()
	{
		if (Model.MainHandItem == null)
		{
			return GetAnimationLength("Action_Attack_1");
		}
		return GetAnimationLength("Action_Attack_" + Model.MainHandItem.BalancingData.AnimationIndex);
	}

	public virtual float GetSecondaryAttackAnimationLength()
	{
		return GetAnimationLength("Action_Attack_4");
	}

	public virtual void PlayFailAnim()
	{
		PlayAnimation("Action_Fail");
		PlayAnimationQueued("Idle");
	}

	public virtual float GetFailAnimationLength()
	{
		return GetAnimationLength("Action_Fail");
	}

	public virtual void PlaySupportAnim()
	{
		PlayAnimation("Action_Support");
		PlayAnimationQueued("Idle");
	}

	public virtual float GetSupportAnimationLength()
	{
		return GetAnimationLength("Action_Support");
	}

	public virtual void PlayLaughAnim()
	{
		PlayAnimation("Action_Laugh");
		PlayAnimationQueued("Idle");
	}

	public virtual float GetLaughAnimationLength()
	{
		return GetAnimationLength("Action_Laugh");
	}

	public virtual void PlayRageSkillAnim()
	{
		PlayAnimation("Action_Rage");
		PlayAnimationQueued("Idle");
	}

	public virtual float GetRageSkillAnimationLength()
	{
		return GetAnimationLength("Action_Rage");
	}

	public virtual void PlayRageAnim(bool isStunned)
	{
		PlayAnimation("Rage");
		if (isStunned)
		{
			PlayAnimationQueued("Stunned");
		}
		else
		{
			PlayAnimationQueued("Idle");
		}
	}

	public virtual float GetRageAnimationLength()
	{
		return GetAnimationLength("Rage");
	}

	public void PlaySuprisedAnim(bool isStunned)
	{
		PlayAnimation("Surprised");
		if (isStunned)
		{
			PlayAnimationQueued("Stunned");
		}
		else
		{
			PlayAnimationQueued("Idle");
		}
	}

	public float GetSuprisedAnimationLength()
	{
		return GetAnimationLength("Surprised");
	}

	public void SetModel(string characterId, bool isWorldMap, bool showEquipment, bool useScaleController)
	{
		ICharacter model = null;
		BirdBalancingData balancing;
		PigBalancingData balancing2;
		BossBalancingData balancing3;
		if (DIContainerBalancing.Service.TryGetBalancingData<BirdBalancingData>(characterId, out balancing))
		{
			model = new BirdGameData(characterId);
		}
		else if (DIContainerBalancing.Service.TryGetBalancingData<PigBalancingData>(characterId, out balancing2))
		{
			model = new PigGameData(characterId).SetDifficulties(DIContainerInfrastructure.GetCurrentPlayer().Data.Level, null);
		}
		else if (DIContainerBalancing.Service.TryGetBalancingData<BossBalancingData>(characterId, out balancing3))
		{
			model = new BossGameData(characterId).SetDifficulties(DIContainerInfrastructure.GetCurrentPlayer().Data.Level, null);
		}
		SetModel(model, isWorldMap, showEquipment, useScaleController);
	}

	public virtual void PlayMournAnim()
	{
		PlayAnimation("Mourn");
		PlayAnimationQueued("Idle");
		WatchMournSound();
	}

	private const string MournSoundTrigger = "PlaySound_Mourn";

	private Coroutine m_MournSoundRoutine;

	private bool m_MournSoundFired;

	private bool m_MournTriggerListening;

	// Blink is an additive layer-1 clip (the brute's snort) that can animate the bone
	// carrying Mourn's PlaySound_Mourn trigger; while it is still mixed in, SmoothMoves
	// drops that trigger and the mourn plays silently. If that happens, fire the sound
	// ourselves once the snort has finished.
	private void WatchMournSound()
	{
		if (m_MournSoundRoutine != null)
		{
			StopCoroutine(m_MournSoundRoutine);
			m_MournSoundRoutine = null;
		}
		if (base.HasNoBoneAnimation || m_BoneAnimation == null || !base.gameObject.activeInHierarchy || !HasClipSilently("Blink") || !m_BoneAnimation.IsPlaying("Blink"))
		{
			return;
		}
		var sounds = m_BoneAnimation.GetComponent<TriggerSoundByBoneAnimation>();
		if (sounds == null || !sounds.m_SoundTriggerPairs.Any(p => p.TriggerId == MournSoundTrigger))
		{
			return;
		}
		var triggerFrame = FirstMournTriggerFrame();
		if (triggerFrame < 0)
		{
			return;
		}
		m_MournSoundRoutine = StartCoroutine(PlayMournSoundAfterSnort(sounds, triggerFrame));
	}

	private int FirstMournTriggerFrame()
	{
		var clipIndex = ClipIndexOf("Mourn");
		if (clipIndex < 0)
		{
			return -1;
		}
		var frames = m_BoneAnimation.triggerFrames
			.Where(f => f.clipIndex == clipIndex && f.triggerFrameBones.Any(b => b.userTriggerTag == MournSoundTrigger))
			.Select(f => f.frame)
			.ToList();
		return frames.Count == 0 ? -1 : frames.Min();
	}

	// The runtime BoneAnimation keeps its clip list private; triggerFrames reference clips by index into it.
	private int ClipIndexOf(string animationName)
	{
		const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
		var field = m_BoneAnimation.GetType().GetField("mAnimationClips", flags);
		var clips = field != null ? field.GetValue(m_BoneAnimation) as IList : null;
		if (clips == null)
		{
			return -1;
		}
		for (var i = 0; i < clips.Count; i++)
		{
			var clip = clips[i];
			var nameField = clip != null ? clip.GetType().GetField("animationName", flags) : null;
			if (nameField != null && (nameField.GetValue(clip) as string) == animationName)
			{
				return i;
			}
		}
		return -1;
	}

	private IEnumerator PlayMournSoundAfterSnort(TriggerSoundByBoneAnimation sounds, int triggerFrame)
	{
		m_MournSoundFired = false;
		ListenForMournTrigger(true);
		// SmoothMoves AnimationState.time is in frames.
		while (m_BoneAnimation.IsPlaying("Mourn") && (m_BoneAnimation.IsPlaying("Blink") || m_BoneAnimation["Mourn"].time < triggerFrame))
		{
			yield return null;
		}
		// Give the rig's own trigger one evaluation to fire if the snort ended in time.
		yield return null;
		ListenForMournTrigger(false);
		if (!m_MournSoundFired && m_BoneAnimation.IsPlaying("Mourn"))
		{
			sounds.OnTriggerEventFired(new UserTriggerEvent { tag = MournSoundTrigger });
		}
		m_MournSoundRoutine = null;
	}

	private void ListenForMournTrigger(bool listen)
	{
		if (m_BoneAnimation == null || listen == m_MournTriggerListening)
		{
			return;
		}
		if (listen)
		{
			m_BoneAnimation.RegisterUserTriggerDelegate(OnMournUserTrigger);
		}
		else
		{
			m_BoneAnimation.UnregisterUserTriggerDelegate(OnMournUserTrigger);
		}
		m_MournTriggerListening = listen;
	}

	private void OnMournUserTrigger(UserTriggerEvent triggerEvent)
	{
		if (triggerEvent.tag == MournSoundTrigger)
		{
			m_MournSoundFired = true;
		}
	}

	public float GetMournAnimationLength()
	{
		return GetAnimationLength("Mourn");
	}

	public void PlayTauntAnim()
	{
		PlayAnimation("Taunt");
		PlayAnimationQueued("Idle");
	}

	public float GetPlayTauntAnimationLength()
	{
		return GetAnimationLength("Taunt");
	}

	public void PlayIdleAnimation()
	{
		PlayAnimation("Idle");
		CancelInvoke();
		PlayAnimation("Blink");
		Invoke("PlayBlinkAnimation", Random.Range(MinMaxTimeForBlink.x, MinMaxTimeForBlink.y));
	}

	public virtual void PlayStunnedAnimation()
	{
		StopAnimation("Idle");
		CancelInvoke();
		PlayAnimationQueued("Stunned");
	}

	public virtual void PlayAffectedAnimQueued(string returnAnimation = "Idle")
	{
		StopAnimation(returnAnimation);
		PlayAnimationQueued(AffectedClipName());
		PlayAnimationQueued(returnAnimation);
	}

	public void PlayReviveAnim()
	{
		if (Model is BirdGameData || Model.IsPvPBird)
		{
			PlayAnimation("KnockedOutEnd");
		}
		else
		{
			PlayAnimation("Resurrection");
		}
		PlayAnimationQueued("Idle");
	}

	public float GetReviveAnimationLength()
	{
		return GetAnimationLength("Resurrection");
	}

	public void PlayAttentionAnimation()
	{
		PlayAnimation("Action_Attention");
		PlayAnimationQueued("Idle");
	}

	public float GetAttentionAnimationLength()
	{
		return GetAnimationLength("Action_Attention");
	}

	public void StopAnimations()
	{
		m_BoneAnimation.Stop();
	}
}
