using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using SmoothMoves;
using UnityEngine;

// Fake arena battle for a still shot (Assets/Scenes/9_Showcase/FakeArena_RedRage.unity, built by FakeArenaRageSceneBuilder):
// enemy Chuck, Bomb and Matilda (top to bottom) plus their banner on the pig side, and Red on the bird side doing his
// rage (Heroic Strike) jump at the banner. Nothing here needs game data: rigs come straight from Resources and wear the
// starter gear the way CharacterAssetController.SetEquipment swaps it (bird_*_start inventories).
// Press Play, then pick the moment in the inspector: Rage Frame = where Red is in his clip, Jump Progress = how far
// along his jump to the banner he is (or let the jump follow the frame, as in battle). The skill's visual effects
// (VisualEffectSetting "HeroicStrike" in Root.unity) are replayed at the same moment. Values set in play mode are kept
// when play mode ends (FakeArenaRageSceneEditor).
// The frame is applied in one step, no replaying from the start: pose = AnimationState.time + Sample, textures = every
// texture trigger of the clip up to the frame fired again in order (through SmoothMoves' own trigger code, so the gear
// swaps hold).
public class FakeArenaRageScene : MonoBehaviour
{
	public const string RageClip = "Action_Rage";

	// Battle: the Movement trigger in Action_Rage starts a linear CHMotionTween this long (PacingBalancing in Root.unity).
	public const float JumpDuration = 0.2f;

	public enum EffectTiming
	{
		Start = 0,
		Movement = 1,
		Impact = 2
	}

	public enum EffectAnchor
	{
		Bottom = 0,
		Center = 1,
		MainHand = 2,
		OffHand = 3
	}

	// One VisualEffect of the skill's VisualEffectSetting: spawned at Timing + Delay on Red (or the banner) at the anchor.
	[Serializable]
	public class RageEffect
	{
		public string PrefabName;

		public EffectTiming Timing;

		public float DelayInSeconds;

		public EffectAnchor Anchor = EffectAnchor.Center;

		[Tooltip("On the banner (the target) instead of Red.")]
		public bool OnTarget;

		[Tooltip("Turns with the bone (battle: UseTargetBoneRotation). Off: upright when it spawns, then carried by the bone.")]
		public bool UseBoneRotation;

		[Tooltip("Battle: UseTargetBoneScale.")]
		public bool UseBoneScale;

		[Tooltip("Left where the bone was when it spawned instead of following it (battle: DoNotParentOnBone).")]
		public bool DoNotParentOnBone;

		public bool Show = true;
	}

	[Header("Slots (move these to rearrange)")]
	public Transform m_RedSlot;

	public Transform m_ChuckSlot;

	public Transform m_BombSlot;

	public Transform m_MatildaSlot;

	public Transform m_BannerSlot;

	[Header("Red's rage moment")]
	[Tooltip("Red's clip (Action_Rage in battle).")]
	public string m_RedClip = RageClip;

	[Tooltip("Frame of Red's clip he is frozen on.")]
	public float m_RageFrame = 10f;

	[Tooltip("On: the jump position comes from the frame, like in battle (Movement trigger + 0.2 s tween). Off: Jump Progress sets it.")]
	public bool m_JumpFollowsAnimation;

	[Range(0f, 1f)]
	[Tooltip("0 = Red's slot, 1 = where he lands in front of the banner.")]
	public float m_JumpProgress = 0.5f;

	[Tooltip("Play the rage live in a loop (jump follows the animation) instead of freezing on Rage Frame.")]
	public bool m_PlayLive;

	[Header("Enemy team")]
	[Tooltip("Chuck's clip.")]
	public string m_ChuckClip = "BannerModePreview";

	[Tooltip("On: Chuck loops his clip. Off: he holds Chuck Frame.")]
	public bool m_ChuckLoop = true;

	public float m_ChuckFrame;

	[Tooltip("Bomb's clip.")]
	public string m_BombClip = "BannerModePreview";

	[Tooltip("On: Bomb loops her clip. Off: she holds Bomb Frame.")]
	public bool m_BombLoop = true;

	public float m_BombFrame;

	[Tooltip("Matilda's clip.")]
	public string m_MatildaClip = "BannerModePreview";

	[Tooltip("On: Matilda loops her clip. Off: she holds Matilda Frame.")]
	public bool m_MatildaLoop = true;

	public float m_MatildaFrame;

	[Tooltip("Off freezes the enemy birds' and banner's animations.")]
	public bool m_AnimateOthers = true;

	[Header("Enemy banner")]
	public string m_BannerFlag = "Banner_Flag_Wood_01";

	public Color m_BannerFlagColor = new Color(0.784f, 0.094f, 0.094f, 1f);

	public string m_BannerTip = "Banner_Tip_Diamond_06";

	public string m_BannerEmblem = "Banner_Emblem_MockingEmblem";

	[Header("Heroic Strike effects")]
	public bool m_ShowEffects = true;

	[Tooltip("On: the effects are at Red's frame, like in battle. Off: Effects Frame sets their moment on its own.")]
	public bool m_EffectsFollowFrame = true;

	[Tooltip("Frame of Red's clip the effects are shown at (spawn times and ages), separate from his pose.")]
	public float m_EffectsFrame;

	// Root.unity VisualEffectSetting "HeroicStrike"; the hit is OnHitPrefix SkillFX_Hit_Single + the starter sword's
	// HitEffectSuffix _Melee_Strike.
	// Not shown: ScreenFX_Rage (screen overlay), Camera_Shake_Massive and the slow motion entry.
	public List<RageEffect> m_Effects = DefaultEffects();

	// Bumped when DefaultEffects changes; an older saved list is replaced.
	private const int EffectsVersion = 2;

	[HideInInspector]
	public int m_EffectsVersion;

	public static List<RageEffect> DefaultEffects()
	{
		return new List<RageEffect>
		{
			new RageEffect { PrefabName = "SkillFX_Generic_Aura_Rage", Timing = EffectTiming.Start, Anchor = EffectAnchor.Center },
			new RageEffect { PrefabName = "SkillFX_Generic_BodyAirflow_Strong", Timing = EffectTiming.Movement, Anchor = EffectAnchor.Center },
			new RageEffect { PrefabName = "SkillFX_WeaponEffect_Focus_Medium", Timing = EffectTiming.Movement, DelayInSeconds = 0.1f, Anchor = EffectAnchor.MainHand, UseBoneRotation = true, UseBoneScale = true },
			new RageEffect { PrefabName = "SkillFX_WeaponEffect_Strike_Medium", Timing = EffectTiming.Movement, DelayInSeconds = 0.2f, Anchor = EffectAnchor.MainHand },
			new RageEffect { PrefabName = "SkillFX_Hit_Single_Melee_Strike", Timing = EffectTiming.Impact, Anchor = EffectAnchor.Center, OnTarget = true },
			new RageEffect { PrefabName = "SkillFX_Hit_Heavy", Timing = EffectTiming.Impact, Anchor = EffectAnchor.Bottom, OnTarget = true },
			new RageEffect { PrefabName = "SkillFX_GroundImpact_Dust_Large", Timing = EffectTiming.Impact, Anchor = EffectAnchor.Bottom, OnTarget = true, DoNotParentOnBone = true },
			new RageEffect { PrefabName = "SkillFX_GroundImpact_SandBlast_Strong", Timing = EffectTiming.Impact, DelayInSeconds = 0.1f, Anchor = EffectAnchor.Bottom, DoNotParentOnBone = true },
			new RageEffect { PrefabName = "SkillFX_Hit_Impact_Top", Timing = EffectTiming.Impact, Anchor = EffectAnchor.Center, OnTarget = true }
		};
	}

	private void UpgradeEffects()
	{
		if (m_EffectsVersion < EffectsVersion)
		{
			m_Effects = DefaultEffects();
			m_EffectsVersion = EffectsVersion;
		}
	}

	private void OnValidate()
	{
		UpgradeEffects();
	}

	// Filled in play mode (the inspector shows them); kept so the slider and clip lists work in edit mode too.
	[HideInInspector]
	public int m_RageFrameCount;

	[HideInInspector]
	public float m_RageFps;

	// The effects' timeline: Red's clip, or Action_Rage when his clip has no Movement trigger (its timings are used then).
	[HideInInspector]
	public int m_EffectsFrameCount;

	[HideInInspector]
	public float m_EffectsFps = 24f;

	[HideInInspector]
	public float m_MovementFrame = -1f;

	[HideInInspector]
	public float m_ImpactFrame = -1f;

	[HideInInspector]
	public string[] m_RedClipNames = new string[0];

	[HideInInspector]
	public int m_ChuckFrameCount;

	[HideInInspector]
	public int m_BombFrameCount;

	[HideInInspector]
	public int m_MatildaFrameCount;

	[HideInInspector]
	public string[] m_ChuckClipNames = new string[0];

	[HideInInspector]
	public string[] m_BombClipNames = new string[0];

	[HideInInspector]
	public string[] m_MatildaClipNames = new string[0];

	private const string BirdPath = "Prefabs/4_Characters/1_Birds/";

	private const string BannerPath = "Prefabs/4_Characters/6_Banner/";

	private const string EffectPath = "Prefabs/5_Skills/";

	// VisualEffectsBalancing in Root.unity: EffectSizeFactorMedium (Red) / Large (banner); BattleFXController.SetSize.
	private const float RedEffectSize = 0.85f;

	private const float BannerEffectSize = 1f;

	private class Other
	{
		public string Label;

		public BoneAnimation Bones;

		public string ShownClip;

		public AnimationStateSM State;

		public int ClipIndex = -1;

		public float Fps = 24f;

		public int FrameCount;

		public readonly List<int> TriggerFrames = new List<int>();

		public int AppliedTriggers = -1;

		public float AppliedFrame = -1f;

		public bool ShownLoop = true;
	}

	private class Anchors
	{
		public Transform Bottom;

		public Transform Center;

		public Transform MainHand;

		public Transform OffHand;

		public Transform Get(EffectAnchor anchor)
		{
			switch (anchor)
			{
			case EffectAnchor.Center:
				return Center ?? Bottom;
			case EffectAnchor.MainHand:
				return MainHand ?? Center ?? Bottom;
			case EffectAnchor.OffHand:
				return OffHand ?? Center ?? Bottom;
			default:
				return Bottom;
			}
		}
	}

	private class EffectInstance
	{
		public RageEffect Definition;

		public string BuiltFor;

		public GameObject Root;

		public float Life;

		public Transform Anchor;

		public float Size = 1f;

		public bool Failed;

		public readonly List<Animation> Animations = new List<Animation>();

		public readonly List<ParticleSystem> Particles = new List<ParticleSystem>();

		public readonly List<KeyValuePair<TrailRenderer, LineRenderer>> Trails = new List<KeyValuePair<TrailRenderer, LineRenderer>>();
	}

	private Transform m_RedHolder;

	private BoneAnimation m_RedBones;

	private Transform m_RedRig;

	private readonly Anchors m_RedAnchors = new Anchors();

	private readonly Anchors m_BannerAnchors = new Anchors();

	private float m_RedOffsetFromEnemyX = 100f;

	private float m_BannerOffsetFromEnemyX;

	private float m_RedBaseScaleX = 1f;

	private readonly List<Other> m_Others = new List<Other>();

	private Animator m_BannerAnimator;

	private bool m_ShownAnimateOthers = true;

	private string m_ShownRedClip;

	private int m_RedClipIndex = -1;

	private AnimationStateSM m_RedState;

	// Distinct trigger frames of Red's clip, ascending, and how many of them are applied now.
	private readonly List<int> m_TriggerFrames = new List<int>();

	private int m_AppliedTriggerCount = -1;

	private float m_AppliedFrame = -1f;

	private bool m_EffectsDirty = true;

	private readonly List<EffectInstance> m_EffectInstances = new List<EffectInstance>();

	private Transform m_EffectStaging;

	private static MethodInfo s_FireTrigger;

	// False after scripts reload during play mode: the rigs' animation handles and the effect bookkeeping are gone then.
	[NonSerialized]
	private bool m_Started;

	[NonSerialized]
	private bool m_WarnedReload;

	// Red's frame this frame: effect code poses him at other moments and puts him back here.
	private float m_ShownRedFrame;

	private Vector3 m_AppliedEffectsKey = new Vector3(-1f, -1f, -1f);

	public bool IsReady
	{
		get { return m_RedBones != null && m_RedState != null; }
	}

	// Seconds into Red's clip at the current frame.
	private float RageTime
	{
		get { return m_RageFps > 0f ? m_RageFrame / m_RageFps : 0f; }
	}

	// Battle gear: Headgear(+_Back) = class item, MainHand, OffHand (bird_*_start inventories, EquipmentBalancingData asset names).
	private static List<KeyValuePair<string, string>> StarterGear(string headgear, string mainHand, string offHand)
	{
		return new List<KeyValuePair<string, string>>
		{
			new KeyValuePair<string, string>("Headgear", headgear),
			new KeyValuePair<string, string>("Headgear_Back", headgear + "_Back"),
			new KeyValuePair<string, string>("MainHand", mainHand),
			new KeyValuePair<string, string>("OffHand", offHand),
			new KeyValuePair<string, string>("MainHand_Arrow", mainHand + "_Arrow")
		};
	}

	// Scripts reloaded in play mode: say so once and stop, instead of failing every frame.
	private bool Alive()
	{
		if (m_Started)
		{
			return true;
		}
		if (!m_WarnedReload)
		{
			m_WarnedReload = true;
			Debug.LogWarning("[FakeArenaRageScene] scripts were reloaded during play mode; stop and press Play again");
		}
		return false;
	}

	private void Start()
	{
		m_Started = true;
		UpgradeEffects();
		var staging = new GameObject("EffectStaging");
		staging.SetActive(false);
		staging.transform.SetParent(transform, false);
		m_EffectStaging = staging.transform;
		m_ChuckClipNames = SpawnOther("Chuck", "YellowBird", m_ChuckSlot, StarterGear("Headgear_Mage", "MainHand_Staff_01", "OffHand_Book_01"));
		m_BombClipNames = SpawnOther("Bomb", "BlackBird", m_BombSlot, StarterGear("Headgear_Pirate", "MainHand_PunchingGlove_01", "OffHand_Map_01"));
		m_MatildaClipNames = SpawnOther("Matilda", "WhiteBird", m_MatildaSlot, StarterGear("Headgear_Cleric", "MainHand_Harp_01", "OffHand_Bag_01"));
		SpawnBanner();
		var red = SpawnBird("Red", "RedBird", m_RedSlot, false, StarterGear("Headgear_Knight", "MainHand_Sword_01", "OffHand_Shield_01"), m_RedAnchors);
		if (red != null)
		{
			m_RedHolder = red.transform.parent;
			m_RedRig = red.transform;
			m_RedBones = red;
			m_RedClipNames = ClipNames(red);

			// Nothing else may drive Red's clip: the frame is set by hand every frame.
			red.playAutomatically = false;
		}
	}

	private string[] SpawnOther(string label, string prefabName, Transform slot, List<KeyValuePair<string, string>> gear)
	{
		var bones = SpawnBird(label, prefabName, slot, true, gear, null);
		if (bones == null)
		{
			return new string[0];
		}
		m_Others.Add(new Other { Label = label, Bones = bones });
		return ClipNames(bones);
	}

	private static string[] ClipNames(BoneAnimation bones)
	{
		var names = new List<string>();
		for (var i = 0; i < bones.GetClipCount(); i++)
		{
			var name = bones.GetAnimationClipName(i);
			if (!string.IsNullOrEmpty(name))
			{
				names.Add(name);
			}
		}
		return names.ToArray();
	}

	private BoneAnimation SpawnBird(string label, string prefabName, Transform slot, bool enemy, List<KeyValuePair<string, string>> gear, Anchors anchors)
	{
		var prefab = Resources.Load<GameObject>(BirdPath + prefabName);
		if (prefab == null || slot == null)
		{
			Debug.LogWarning("[FakeArenaRageScene] missing " + (prefab == null ? "prefab " + prefabName : "slot for " + label));
			return null;
		}
		var holder = new GameObject(label).transform;
		holder.SetParent(slot, false);
		// Enemy birds face left (the battle flips the controller of the second faction's birds).
		holder.localScale = new Vector3(enemy ? -1f : 1f, 1f, 1f);
		var rig = Instantiate(prefab, holder.position, Quaternion.identity, holder);
		rig.name = prefabName;
		var asset = rig.GetComponent<CharacterAssetController>();
		if (asset != null)
		{
			if (label == "Red")
			{
				m_RedOffsetFromEnemyX = asset.OffsetFromEnemyX;
			}
			if (anchors != null)
			{
				anchors.Bottom = asset.BodyRoot;
				anchors.Center = asset.BodyCenter;
				anchors.MainHand = asset.MainHandBone;
				anchors.OffHand = asset.OffHandBone;
			}
		}
		var bones = rig.GetComponent<BoneAnimation>();
		StripScripts(rig);
		if (bones != null)
		{
			// Like battle equipment: right after Instantiate (rig Awake done), before the rig's Start.
			foreach (var swap in gear)
			{
				SwapBone(bones, swap.Key, swap.Value);
			}
		}
		var scaler = rig.GetComponent<ScaleController>();
		if (label == "Red" && scaler != null)
		{
			m_RedBaseScaleX = Mathf.Abs(scaler.m_BaseScale.x);
		}
		SetLayer(holder.gameObject, LayerMask.NameToLayer("Scenery"));
		return bones;
	}

	// Everything except the SmoothMoves rig and the depth scaler: the asset controllers expect a combatant model.
	private static void StripScripts(GameObject rig)
	{
		foreach (var behaviour in rig.GetComponentsInChildren<MonoBehaviour>(true))
		{
			if (behaviour is BoneAnimation || behaviour is ScaleController)
			{
				continue;
			}
			DestroyImmediate(behaviour);
		}
	}

	private static void SetLayer(GameObject root, int layer)
	{
		if (layer < 0)
		{
			return;
		}
		foreach (var child in root.GetComponentsInChildren<Transform>(true))
		{
			child.gameObject.layer = layer;
		}
	}

	// CharacterAssetController.SetEquipmentItem: swap the bone's original texture for the item's from whichever rig atlas
	// has it; hide the bone when none does (a class without a _Back part, a weapon without an arrow).
	private static void SwapBone(BoneAnimation bones, string boneName, string textureName)
	{
		var bone = bones.mBoneSource.FirstOrDefault(b => b.boneName == boneName);
		if (bone == null)
		{
			return;
		}
		var frame = bones.triggerFrames.FirstOrDefault(f => f.GetTriggerFrameBone(bone.boneNodeIndex) != null && !string.IsNullOrEmpty(f.GetTriggerFrameBone(bone.boneNodeIndex).originalTextureGUID));
		if (frame == null)
		{
			return;
		}
		var originalGuid = frame.GetTriggerFrameBone(bone.boneNodeIndex).originalTextureGUID;
		var target = bones.textureAtlases.FirstOrDefault(a => a != null && a.textureNames.Contains(textureName));
		var original = bones.textureAtlases.FirstOrDefault(a => a != null && a.GetTextureIndex(originalGuid) != -1);
		if (target == null || original == null)
		{
			bones.HideBone(boneName, true);
			return;
		}
		bones.HideBone(boneName, false);
		bones.SwapBoneTexture(boneName, original.name, original.textureNames[original.GetTextureIndex(originalGuid)], target.name, textureName);
	}

	// BannerAssetController.SetModel without the banner model: tip, flag (tinted), emblem on the flag, the flag's base.
	private void SpawnBanner()
	{
		var prefab = Resources.Load<GameObject>(BannerPath + "Banner");
		if (prefab == null || m_BannerSlot == null)
		{
			Debug.LogWarning("[FakeArenaRageScene] missing banner prefab or slot");
			return;
		}
		var holder = new GameObject("Banner").transform;
		holder.SetParent(m_BannerSlot, false);
		var banner = Instantiate(prefab, holder.position, Quaternion.identity, holder);
		banner.name = "Banner";
		var controller = banner.GetComponent<BannerAssetController>();
		if (controller != null)
		{
			m_BannerOffsetFromEnemyX = controller.OffsetFromEnemyX;
			m_BannerAnchors.Bottom = controller.BodyRoot;
			m_BannerAnchors.Center = controller.BodyCenter;
			m_BannerAnchors.MainHand = controller.MainHandBone;
			m_BannerAnchors.OffHand = controller.OffHandBone;
			var tip = SpawnPart("1_Tips/" + m_BannerTip, controller.m_BannerTipRoot);
			var flag = SpawnPart("2_Flags/" + m_BannerFlag, controller.m_BannerFlagRoot);
			var flagController = flag != null ? flag.GetComponent<BannerFlagAssetController>() : null;
			if (flagController != null)
			{
				flag.name = "Banner_Flag";
				var emblem = SpawnPart("3_Emblems/" + m_BannerEmblem, flagController.m_BannerEmblemRoot);
				if (emblem != null)
				{
					emblem.name = "Banner_Emblem";
					var emblemController = emblem.GetComponent<BannerEmblemAssetController>();
					if (emblemController != null)
					{
						// Every emblem item's ColorVector is (1, 0, 0), applied like this in battle.
						emblemController.SetColors(Color.red);
					}
				}
				SpawnPart("4_Bases/" + flagController.m_BannerBaseAssetName, controller.m_BannerBaseRoot);
				flagController.SetColors(m_BannerFlagColor);
			}
			if (tip == null)
			{
				Debug.LogWarning("[FakeArenaRageScene] no banner tip " + m_BannerTip);
			}
		}
		m_BannerAnimator = banner.GetComponent<Animator>();
		if (m_BannerAnimator != null)
		{
			var animatorController = Resources.Load<RuntimeAnimatorController>("Content/4_Characters/8_Base/6_Banner/Banner");
			if (animatorController != null)
			{
				m_BannerAnimator.runtimeAnimatorController = Instantiate(animatorController);
			}
		}
		foreach (var behaviour in banner.GetComponentsInChildren<MonoBehaviour>(true))
		{
			if (behaviour is CharacterAssetController || behaviour is BannerPartAssetController)
			{
				DestroyImmediate(behaviour);
			}
		}
		SetLayer(holder.gameObject, LayerMask.NameToLayer("Scenery"));
	}

	private static GameObject SpawnPart(string path, Transform parent)
	{
		var prefab = parent != null ? Resources.Load<GameObject>(BannerPath + path) : null;
		if (prefab == null)
		{
			return null;
		}
		var part = Instantiate(prefab, parent.position, Quaternion.identity, parent);
		part.transform.localScale = Vector3.one;
		return part;
	}

	// Starts Red's clip (stopped at its first frame) and reads its frame count, fps and Movement / Impact trigger frames.
	// A clip without a Movement trigger keeps Action_Rage's jump timing.
	private void StartRedClip()
	{
		m_ShownRedClip = m_RedClip;
		var clipName = m_RedBones.AnimationClipExists(m_RedClip) ? m_RedClip : RageClip;
		if (clipName != m_RedClip)
		{
			Debug.LogWarning("[FakeArenaRageScene] Red has no clip " + m_RedClip + ", showing " + RageClip);
		}
		m_RedClipIndex = m_RedBones.GetAnimationClipIndex(clipName);
		m_RedBones.Stop();
		m_RedBones.Play(clipName);
		m_RedState = m_RedBones[clipName];
		if (m_RedState == null)
		{
			Debug.LogWarning("[FakeArenaRageScene] Red has no " + clipName);
			return;
		}
		m_RedState.wrapMode = WrapMode.ClampForever;
		m_RedState.speed = 0f;
		m_RageFps = m_RedState.fps > 0f ? m_RedState.fps : 24f;
		m_RageFrameCount = Mathf.RoundToInt(m_RedState.length * m_RageFps);
		var frames = m_RedBones.triggerFrames.Where(f => f.clipIndex == m_RedClipIndex).ToList();
		m_TriggerFrames.Clear();
		m_TriggerFrames.AddRange(frames.Select(f => f.frame).Distinct().OrderBy(f => f));
		var movement = TagFrame(frames, "Movement");
		var impact = TagFrame(frames, "Impact");
		m_EffectsFps = m_RageFps;
		m_EffectsFrameCount = m_RageFrameCount;
		if (movement < 0f && clipName != RageClip)
		{
			var rageIndex = m_RedBones.GetAnimationClipIndex(RageClip);
			var rageFrames = m_RedBones.triggerFrames.Where(f => f.clipIndex == rageIndex).ToList();
			movement = TagFrame(rageFrames, "Movement");
			impact = TagFrame(rageFrames, "Impact");
			var rage = m_RedBones[RageClip];
			if (rage != null)
			{
				m_EffectsFps = rage.fps > 0f ? rage.fps : 24f;
				m_EffectsFrameCount = Mathf.RoundToInt(rage.length * m_EffectsFps);
			}
		}
		m_MovementFrame = movement;
		m_ImpactFrame = impact;
		m_RageFrame = Mathf.Clamp(m_RageFrame, 0f, m_RageFrameCount);
		m_AppliedTriggerCount = -1;
		m_AppliedFrame = -1f;
		m_EffectsDirty = true;
	}

	private static float TagFrame(List<TriggerFrame> frames, string tag)
	{
		var hits = frames.Where(f => f.triggerFrameBones.Any(b => b.userTriggerTag == tag)).Select(f => f.frame).ToList();
		return hits.Count > 0 ? hits.Min() : -1f;
	}

	private void Update()
	{
		if (!Alive())
		{
			return;
		}
		if (m_RedBones == null)
		{
			return;
		}
		if (m_ShownRedClip != m_RedClip)
		{
			StartRedClip();
		}
		UpdateOthers();
		if (!IsReady)
		{
			return;
		}
		if (m_PlayLive)
		{
			m_RageFrame += Time.deltaTime * m_RageFps;
			// Half a second on the last frame, then again from the start.
			if (m_RageFrame > m_RageFrameCount + 0.5f * m_RageFps)
			{
				m_RageFrame = 0f;
			}
		}
	}

	private void UpdateOthers()
	{
		var animateChanged = m_AnimateOthers != m_ShownAnimateOthers;
		m_ShownAnimateOthers = m_AnimateOthers;
		foreach (var other in m_Others)
		{
			var wanted = OtherClip(other);
			var loop = OtherLoop(other);
			if (wanted != other.ShownClip)
			{
				other.ShownClip = wanted;
				var clipName = other.Bones.AnimationClipExists(wanted) ? wanted : "Idle";
				if (clipName != wanted)
				{
					Debug.LogWarning("[FakeArenaRageScene] " + other.Label + " has no clip " + wanted + ", showing Idle");
				}
				other.Bones.Stop();
				other.Bones.Play(clipName);
				other.State = other.Bones[clipName];
				other.ClipIndex = other.Bones.GetAnimationClipIndex(clipName);
				other.TriggerFrames.Clear();
				other.TriggerFrames.AddRange(other.Bones.triggerFrames.Where(f => f.clipIndex == other.ClipIndex).Select(f => f.frame).Distinct().OrderBy(f => f));
				other.AppliedTriggers = -1;
				other.AppliedFrame = -1f;
				if (other.State != null)
				{
					other.Fps = other.State.fps > 0f ? other.State.fps : 24f;
					other.FrameCount = Mathf.RoundToInt(other.State.length * other.Fps);
					other.State.wrapMode = WrapMode.Loop;
					other.State.speed = loop && m_AnimateOthers ? 1f : 0f;
				}
				SetOtherFrameCount(other, other.FrameCount);
				other.ShownLoop = loop;
			}
			else if (other.State != null && (animateChanged || loop != other.ShownLoop))
			{
				if (loop && !other.ShownLoop)
				{
					// Carry on looping from the frame it held.
					other.State.time = Mathf.Clamp(OtherFrame(other), 0f, other.FrameCount) / other.Fps;
					other.AppliedTriggers = -1;
					other.AppliedFrame = -1f;
				}
				other.ShownLoop = loop;
				other.State.speed = loop && m_AnimateOthers ? 1f : 0f;
			}
		}
		if (animateChanged && m_BannerAnimator != null)
		{
			m_BannerAnimator.speed = m_AnimateOthers ? 1f : 0f;
		}
	}

	private string OtherClip(Other other)
	{
		return other.Label == "Chuck" ? m_ChuckClip : other.Label == "Bomb" ? m_BombClip : m_MatildaClip;
	}

	private bool OtherLoop(Other other)
	{
		return other.Label == "Chuck" ? m_ChuckLoop : other.Label == "Bomb" ? m_BombLoop : m_MatildaLoop;
	}

	private float OtherFrame(Other other)
	{
		return other.Label == "Chuck" ? m_ChuckFrame : other.Label == "Bomb" ? m_BombFrame : m_MatildaFrame;
	}

	private void SetOtherFrameCount(Other other, int count)
	{
		if (other.Label == "Chuck")
		{
			m_ChuckFrameCount = count;
		}
		else if (other.Label == "Bomb")
		{
			m_BombFrameCount = count;
		}
		else
		{
			m_MatildaFrameCount = count;
		}
	}

	// A bird that holds a frame: pose and texture keys set like Red's, in this frame.
	private void HoldOthers()
	{
		foreach (var other in m_Others)
		{
			if (other.State == null || OtherLoop(other))
			{
				continue;
			}
			var frame = Mathf.Clamp(OtherFrame(other), 0f, other.FrameCount);
			other.State.enabled = true;
			other.State.weight = 1f;
			other.State.speed = 0f;
			other.State.time = frame / other.Fps;
			other.Bones.Sample();
			if (!Mathf.Approximately(frame, other.AppliedFrame))
			{
				FireTextureKeys(other.Bones, other.ClipIndex, other.TriggerFrames, frame, ref other.AppliedTriggers);
				other.AppliedFrame = frame;
			}
		}
	}

	// After the animation update: pose, textures, position and effects for the frame, all in this one frame.
	private void LateUpdate()
	{
		if (!Alive())
		{
			return;
		}
		HoldOthers();
		if (!IsReady || m_RedSlot == null || m_BannerSlot == null)
		{
			return;
		}
		m_RageFrame = Mathf.Clamp(m_RageFrame, 0f, m_PlayLive ? m_RageFrameCount + m_RageFps : m_RageFrameCount);
		var frame = Mathf.Min(m_RageFrame, m_RageFrameCount);
		var frameChanged = !Mathf.Approximately(frame, m_AppliedFrame);
		PoseRed(frame);
		if (m_PlayLive || m_JumpFollowsAnimation)
		{
			m_JumpProgress = JumpProgressAtFrame(frame);
		}
		if (frameChanged)
		{
			FireTextureKeys(m_RedBones, m_RedClipIndex, m_TriggerFrames, frame, ref m_AppliedTriggerCount);
			m_AppliedFrame = frame;
		}
		m_ShownRedFrame = frame;
		var effectsFrame = frame;
		if (m_PlayLive || m_EffectsFollowFrame)
		{
			m_EffectsFrame = frame;
		}
		else
		{
			m_EffectsFrame = Mathf.Clamp(m_EffectsFrame, 0f, m_EffectsFrameCount);
			effectsFrame = m_EffectsFrame;
		}
		// Red's pose and position matter too: effects left on the ground were placed from his bones.
		var effectsKey = new Vector3(effectsFrame, frame, m_JumpProgress);
		var effectsChanged = effectsKey != m_AppliedEffectsKey;
		m_AppliedEffectsKey = effectsKey;
		UpdateEffects(effectsFrame, effectsChanged);
	}


	private void PoseRed(float frame)
	{
		m_RedState.enabled = true;
		m_RedState.weight = 1f;
		m_RedState.speed = 0f;
		m_RedState.time = frame / m_RageFps;
		m_RedBones.Sample();
		var progress = m_PlayLive || m_JumpFollowsAnimation ? JumpProgressAtFrame(frame) : m_JumpProgress;
		m_RedHolder.position = Vector3.LerpUnclamped(JumpStart, JumpEnd, progress);
	}

	// The clip's texture keys up to the frame, fired again from the first (only when that set changes, so a held frame
	// costs nothing).
	private static void FireTextureKeys(BoneAnimation bones, int clipIndex, List<int> keys, float frame, ref int applied)
	{
		var count = 0;
		while (count < keys.Count && keys[count] <= frame + 0.001f)
		{
			count++;
		}
		if (count == applied)
		{
			return;
		}
		applied = count;
		if (s_FireTrigger == null)
		{
			s_FireTrigger = typeof(BoneAnimation).GetMethod("AnimationEventTrigger", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, new[] { typeof(TriggerFrame) }, null);
		}
		for (var i = 0; i < count; i++)
		{
			var key = keys[i];
			foreach (var trigger in bones.triggerFrames)
			{
				if (trigger.clipIndex != clipIndex || trigger.frame != key)
				{
					continue;
				}
				if (s_FireTrigger != null)
				{
					s_FireTrigger.Invoke(bones, new object[] { trigger });
				}
				else
				{
					bones.ForceAnimationEvent(clipIndex, key);
					break;
				}
			}
		}
	}

	// How far along the jump Red is at this frame in battle: the tween starts on the Movement trigger and lasts 0.2 s.
	public float JumpProgressAtFrame(float frame)
	{
		if (m_MovementFrame < 0f || m_RageFps <= 0f)
		{
			return 0f;
		}
		return Mathf.Clamp01((frame - m_MovementFrame) / m_RageFps / JumpDuration);
	}

	public Vector3 JumpStart
	{
		get { return m_RedSlot.position; }
	}

	// PlayGoToAttackPosition for a bird hitting an unsheltered target: the target's position plus
	// (-(own OffsetFromEnemyX + target's) * rig x scale, 0, OffsetFromEnemyZ -10). The rig scale is the one at the start.
	public Vector3 JumpEnd
	{
		get
		{
			var scale = m_RedBaseScaleX;
			if (ScaleMgr.Instance != null)
			{
				scale *= ScaleMgr.Instance.GetScaleFactor(JumpStart.z);
			}
			else if (m_RedRig != null)
			{
				scale = Mathf.Abs(m_RedRig.localScale.x);
			}
			return m_BannerSlot.position + new Vector3(-(m_RedOffsetFromEnemyX + m_BannerOffsetFromEnemyX) * scale, 0f, -10f);
		}
	}

	// Clip seconds the effect spawns at (battle: Start with the clip, Movement / Impact on those triggers, plus its delay).
	private float SpawnTime(RageEffect effect)
	{
		float frame;
		switch (effect.Timing)
		{
		case EffectTiming.Movement:
			frame = m_MovementFrame;
			break;
		case EffectTiming.Impact:
			frame = m_ImpactFrame;
			break;
		default:
			frame = 0f;
			break;
		}
		return frame < 0f ? -1f : frame / m_EffectsFps + Mathf.Max(0f, effect.DelayInSeconds);
	}

	private void UpdateEffects(float frame, bool frameChanged)
	{
		var time = frame / m_EffectsFps;
		var definitionsChanged = m_EffectsDirty || m_EffectInstances.Count != m_Effects.Count;
		for (var i = 0; !definitionsChanged && i < m_Effects.Count; i++)
		{
			definitionsChanged = m_EffectInstances[i].Definition != m_Effects[i] || m_EffectInstances[i].BuiltFor != Signature(m_Effects[i]);
		}
		if (definitionsChanged)
		{
			foreach (var instance in m_EffectInstances)
			{
				if (instance.Root != null)
				{
					Destroy(instance.Root);
				}
			}
			m_EffectInstances.Clear();
			foreach (var effect in m_Effects)
			{
				m_EffectInstances.Add(new EffectInstance { Definition = effect, BuiltFor = Signature(effect) });
			}
			m_EffectsDirty = false;
			frameChanged = true;
		}
		var trailsToRedo = new List<EffectInstance>();
		foreach (var instance in m_EffectInstances)
		{
			var effect = instance.Definition;
			var spawn = SpawnTime(effect);
			var age = time - spawn;
			var visible = m_ShowEffects && effect != null && effect.Show && spawn >= 0f && age >= 0f && (instance.Root == null || age <= instance.Life);
			if (visible && instance.Root == null && (instance.Failed || !Build(instance)))
			{
				visible = false;
			}
			if (instance.Root == null)
			{
				continue;
			}
			visible &= age <= instance.Life;
			if (instance.Root.activeSelf != visible)
			{
				instance.Root.SetActive(visible);
				frameChanged = true;
			}
			if (!visible || !frameChanged && !m_PlayLive)
			{
				continue;
			}
			Place(instance, spawn, time);
			foreach (var animation in instance.Animations)
			{
				SampleEffectAnimation(animation, age);
			}
			foreach (var particles in instance.Particles)
			{
				particles.Simulate(age, false, true, false);
				particles.Pause(false);
			}
			if (instance.Trails.Count > 0)
			{
				trailsToRedo.Add(instance);
			}
		}
		if (trailsToRedo.Count > 0)
		{
			RedrawTrails(trailsToRedo, time);
		}
	}

	private static string Signature(RageEffect effect)
	{
		return effect == null ? string.Empty : effect.PrefabName + "|" + effect.Anchor + "|" + effect.OnTarget + "|" + effect.DoNotParentOnBone + "|" + effect.UseBoneRotation + "|" + effect.UseBoneScale + "|" + effect.Timing + "|" + effect.DelayInSeconds + "|" + effect.Show;
	}

	private static void SampleEffectAnimation(Animation animation, float age)
	{
		var clip = animation.clip;
		if (clip == null)
		{
			return;
		}
		var state = animation[clip.name];
		if (state == null)
		{
			return;
		}
		state.wrapMode = WrapMode.ClampForever;
		state.enabled = true;
		state.weight = 1f;
		state.speed = 0f;
		state.time = Mathf.Min(age, clip.length);
		animation.Sample();
	}

	// BattleMgrBase.InstantiateEffectOnCharacter: on the anchor bone, mirrored on the pig side, sized like
	// BattleFXController.SetSize. Built inside an inactive holder so the prefab's own scripts never start (they would
	// destroy it on a timer, and BattleFXController destroys its object when disabled).
	private bool Build(EffectInstance instance)
	{
		var effect = instance.Definition;
		if (effect == null || string.IsNullOrEmpty(effect.PrefabName))
		{
			return false;
		}
		var prefab = LoadEffect(effect.PrefabName);
		var anchor = (effect.OnTarget ? m_BannerAnchors : m_RedAnchors).Get(effect.Anchor);
		if (prefab == null || anchor == null)
		{
			Debug.LogWarning("[FakeArenaRageScene] " + (prefab == null ? "no effect prefab " + effect.PrefabName : "no anchor for " + effect.PrefabName));
			instance.Failed = true;
			return false;
		}
		var root = Instantiate(prefab, m_EffectStaging);
		root.name = prefab.name;
		var fx = root.GetComponentInChildren<BattleFXController>(true);
		var size = effect.OnTarget ? BannerEffectSize : RedEffectSize;
		// Battle: BattleFXController destroys the effect after m_DestroyTime; without one it lasts as long as its animation.
		var life = fx != null ? fx.m_DestroyTime : 0f;
		var timed = life > 0f;
		if (fx != null)
		{
			if (fx.m_DisableScale)
			{
				size = 1f;
			}
			else
			{
				foreach (var ignore in fx.m_IgnoreScaleTransforms)
				{
					if (ignore != null)
					{
						ignore.localScale /= size;
					}
				}
			}
		}
		foreach (var behaviour in root.GetComponentsInChildren<MonoBehaviour>(true))
		{
			DestroyImmediate(behaviour);
		}
		foreach (var animation in root.GetComponentsInChildren<Animation>(true))
		{
			animation.playAutomatically = false;
			instance.Animations.Add(animation);
			if (animation.clip != null && !timed)
			{
				life = Mathf.Max(life, animation.clip.length);
			}
		}
		foreach (var particles in root.GetComponentsInChildren<ParticleSystem>(true))
		{
			var main = particles.main;
			main.playOnAwake = false;
			instance.Particles.Add(particles);
			if (!timed)
			{
				life = Mathf.Max(life, main.duration + main.startLifetime.constantMax);
			}
		}
		foreach (var trail in root.GetComponentsInChildren<TrailRenderer>(true))
		{
			instance.Trails.Add(new KeyValuePair<TrailRenderer, LineRenderer>(trail, LineForTrail(trail)));
		}
		instance.Life = life > 0f ? life : 1f;
		root.SetActive(false);
		instance.Anchor = anchor;
		instance.Size = size;
		root.transform.SetParent(effect.DoNotParentOnBone ? transform : anchor, false);
		SetLayer(root, LayerMask.NameToLayer("Scenery"));
		instance.Root = root;
		return true;
	}

	// BattleMgrBase.InstantiateEffectOnCharacter at the moment the effect spawned: on the bone (or left where the bone was),
	// upright unless it takes the bone's rotation, pig side mirrored, scaled by the bone if asked. Red's bone is read with
	// him posed at the spawn moment; the banner's as it is now.
	private void Place(EffectInstance instance, float spawn, float time)
	{
		var effect = instance.Definition;
		var anchor = instance.Anchor;
		var root = instance.Root.transform;
		Vector3 bonePosition;
		Quaternion boneRotation;
		if (!effect.OnTarget && !Mathf.Approximately(spawn, time))
		{
			PoseRed(spawn * m_RageFps);
			bonePosition = anchor.position;
			boneRotation = anchor.rotation;
			PoseRed(m_ShownRedFrame);
		}
		else
		{
			bonePosition = anchor.position;
			boneRotation = anchor.rotation;
		}
		var mirror = effect.OnTarget ? -1f : 1f;
		var scale = new Vector3(mirror * instance.Size, instance.Size, instance.Size);
		if (effect.UseBoneScale)
		{
			scale = Vector3.Scale(scale, anchor.localScale);
		}
		root.localScale = scale;
		var worldRotation = effect.UseBoneRotation ? boneRotation : Quaternion.identity;
		if (effect.DoNotParentOnBone)
		{
			root.position = bonePosition;
			root.rotation = worldRotation;
		}
		else
		{
			root.localPosition = Vector3.zero;
			// Set once in battle and then carried by the bone: the same rotation relative to the bone as at the spawn.
			root.localRotation = Quaternion.Inverse(boneRotation) * worldRotation;
		}
	}

	private static GameObject LoadEffect(string prefabName)
	{
		var direct = Resources.Load<GameObject>(EffectPath + prefabName);
		if (direct != null)
		{
			return direct;
		}
		foreach (var folder in new[] { "1_Generic", "2_WeaponEffects", "3_Charges", "4_Hits", "5_GroundImpacts", "6_Spells", "7_Curses", "8_Blessings", "9_ScreenEffects", "10_PassiveAuras", "11_BannerEffects" })
		{
			var prefab = Resources.Load<GameObject>(EffectPath + folder + "/" + prefabName);
			if (prefab != null)
			{
				return prefab;
			}
		}
		return null;
	}

	// A trail is a history of where its bone was, so a frozen frame draws it as a line instead: same material, width and
	// colours, through the points the trail would hold at this moment.
	private static LineRenderer LineForTrail(TrailRenderer trail)
	{
		var go = new GameObject(trail.name + "_Frozen");
		go.transform.SetParent(trail.transform, false);
		var line = go.AddComponent<LineRenderer>();
		line.useWorldSpace = true;
		line.sharedMaterials = trail.sharedMaterials;
		line.widthCurve = trail.widthCurve;
		line.widthMultiplier = trail.widthMultiplier;
		line.colorGradient = trail.colorGradient;
		line.numCapVertices = trail.numCapVertices;
		line.numCornerVertices = trail.numCornerVertices;
		line.alignment = trail.alignment;
		line.textureMode = trail.textureMode;
		line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
		line.receiveShadows = false;
		line.sortingLayerID = trail.sortingLayerID;
		line.sortingOrder = trail.sortingOrder;
		line.positionCount = 0;
		trail.emitting = false;
		trail.enabled = false;
		return line;
	}

	// Poses Red at earlier moments of the clip (and of the jump) to collect where each trail was, newest point first,
	// then puts him back at the frame.
	private void RedrawTrails(List<EffectInstance> instances, float time)
	{
		const float step = 1f / 60f;
		var points = instances.Select(i => i.Trails.Select(t => new List<Vector3>()).ToList()).ToList();
		var oldest = time;
		foreach (var instance in instances)
		{
			var spawn = SpawnTime(instance.Definition);
			foreach (var pair in instance.Trails)
			{
				oldest = Mathf.Min(oldest, Mathf.Max(spawn, time - pair.Key.time));
			}
		}
		for (var sample = time; sample >= oldest - 0.0001f; sample -= step)
		{
			var at = Mathf.Max(sample, oldest);
			PoseRed(at * m_RageFps);
			for (var i = 0; i < instances.Count; i++)
			{
				var spawn = SpawnTime(instances[i].Definition);
				for (var j = 0; j < instances[i].Trails.Count; j++)
				{
					var trail = instances[i].Trails[j].Key;
					if (at < Mathf.Max(spawn, time - trail.time) - 0.0001f)
					{
						continue;
					}
					var list = points[i][j];
					var position = trail.transform.position;
					if (list.Count == 0 || (list[list.Count - 1] - position).sqrMagnitude > trail.minVertexDistance * trail.minVertexDistance * 0.25f)
					{
						list.Add(position);
					}
				}
			}
		}
		PoseRed(m_ShownRedFrame);
		for (var i = 0; i < instances.Count; i++)
		{
			for (var j = 0; j < instances[i].Trails.Count; j++)
			{
				var line = instances[i].Trails[j].Value;
				var list = points[i][j];
				line.positionCount = list.Count >= 2 ? list.Count : 0;
				if (list.Count >= 2)
				{
					line.SetPositions(list.ToArray());
				}
			}
		}
	}

	private void OnDrawGizmos()
	{
		DrawSlot(m_RedSlot, Color.red);
		DrawSlot(m_ChuckSlot, Color.yellow);
		DrawSlot(m_BombSlot, Color.black);
		DrawSlot(m_MatildaSlot, Color.white);
		DrawSlot(m_BannerSlot, new Color(0.8f, 0.1f, 0.1f));
		if (m_RedSlot != null && m_BannerSlot != null)
		{
			Gizmos.color = new Color(1f, 0.3f, 0.3f, 0.8f);
			var end = Application.isPlaying ? JumpEnd : m_BannerSlot.position + new Vector3(-70f, 0f, -10f);
			Gizmos.DrawLine(m_RedSlot.position, end);
			Gizmos.DrawWireSphere(Vector3.LerpUnclamped(m_RedSlot.position, end, m_JumpProgress), 12f);
		}
	}

	private static void DrawSlot(Transform slot, Color color)
	{
		if (slot == null)
		{
			return;
		}
		Gizmos.color = color;
		Gizmos.DrawWireCube(slot.position + new Vector3(0f, 60f, 0f), new Vector3(120f, 120f, 1f));
	}
}
