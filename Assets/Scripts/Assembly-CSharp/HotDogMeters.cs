using System.Collections.Generic;
using System.Linq;
using ABH.GameDatas;
using ABH.GameDatas.Battle;
using ABH.GameDatas.Interfaces;
using ABH.Shared.Generic;
using UnityEngine;

// Infinite Hot Dog trinket (Trinkets.HotDog). Every one of the player's birds carrying it gets its own hot dog
// meter in battle, worked like the rage chili (RageMeterController):
// - Sits left of the chili (first carrier nearest), the bird's head (GenericElements "Target_<bird>") on top.
// - Fills (NGUI horizontal fill over a see-through glass hot dog, as the chili's Fill over its Body) by the ammo its
//   bird uses up (Ammo.Spent): full at AmmoToFill. A full meter shows HotDogMeter_Ready (the chili's starburst in
//   sausage red / blue / green / yellow) behind it. Where the chili jumps up and tilts on filling up, the hot dog
//   stretches out sideways and tilts the other way (TiltDegrees).
// - A full meter is dragged onto any of the player's birds (not on a full-health or knocked-out one) and heals it by
//   HealPercent of its max health, at any point the player could act (a bird waits for input; nobody acting). It costs
//   no turn. The health bars preview the heal while hovering (HealthPreviewDirector.ShowHeal).
// - After IdleSeconds without a tap, a copy of each meter appears under its bird (below the health bar) until the next tap.
// Not in PvP (trinkets only work on the player's own birds outside PvP, like the gold tooth).
// Built at run time: HotDogMeters.Attach from BattleUIStateMgr.SetBattleMgr, Enter/Leave with the chili.
// Art: ArtSource/HotDog/hot_dog.py -> Resources/UI/HotDogMeter_*.png.
public class HotDogMeters : MonoBehaviour
{
	public const int AmmoToFill = 10;

	public const float HealPercent = 30f;

	public const float IdleSeconds = 3.5f;

	// Textures are drawn at 2x this size (hot_dog.py W/H, READY_SIZE)
	private const float MeterWidth = 124f;

	private const float MeterHeight = 72f;

	private const float ReadyWidth = 168f;

	private const float ReadyHeight = 126f;

	// Shown size: 0.8 = ~99x58, smaller than the chili (146x78 at 0.9)
	private const float MeterScale = 0.8f;

	// Under the birds the copies are a bit smaller still
	private const float GhostScale = 0.7f;

	// Layout next to the chili (UI px, from the chili's centre)
	private const float ChiliHalfWidth = 66f;

	private const float ChiliGap = 6f;

	private const float MeterSpacing = 6f;

	private const float MeterSlotWidth = 100f;

	private const float IconSize = 34f;

	private const float IconY = 34f;

	// Below the health bar's centre (UI px)
	private const float UnderBirdOffset = 40f;

	// Tilt when it fills up. The chili's RageOMeter_Ready_Start turns +30 (z); the hot dog turns the other way.
	private const float TiltDegrees = -30f;

	private const float FillTime = 1f;

	private const float GainPulseTime = 0.25f;

	private const float ReadyStartTime = 0.5f;

	private const float ReadyLoopTime = 2f;

	private const float SlideHiddenY = -250f;

	private const int GhostPanelDepth = 29;

	private const int DragPanelDepth = 45;

	private const string VisualEffectIdent = "Consumable_Health";

	private class Meter
	{
		public ICombatant Bird;

		public int Spent;

		public float FillFrom;

		public float FillTo;

		public float FillStart = -10f;

		public float GainStart = -10f;

		// Time it became full; < 0 while not full
		public float ReadyStart = -1f;

		// It was picked up and is being dragged
		public bool PickedUp;

		public Transform Slot;

		public Transform Anim;

		public Transform Glow;

		public UITexture Ready;

		public UITexture Fill;

		public UISprite Icon;

		public Transform Ghost;

		public Transform GhostAnim;

		public UITexture GhostFill;

		public Transform GhostGlow;

		public UITexture GhostReady;

		public bool Full
		{
			get
			{
				return Spent >= AmmoToFill;
			}
		}

		public float ShownFill
		{
			get
			{
				var t = Mathf.Clamp01((Time.time - FillStart) / FillTime);
				return Mathf.Lerp(FillFrom, FillTo, t);
			}
		}
	}

	public static HotDogMeters Current;

	private BattleMgrBase m_Battle;

	private BattleUIStateMgr m_Ui;

	private readonly List<Meter> m_Meters = new List<Meter>();

	private bool m_Built;

	private GameObject m_Root;

	private Transform m_Slide;

	private GameObject m_GhostRoot;

	private GameObject m_DragRoot;

	private Camera m_UiCamera;

	private Texture2D m_GlassTexture;

	private Texture2D m_FillTexture;

	private Texture2D m_ReadyTexture;

	// Enter / leave slide (RageOMeter_Enter's curve)
	private bool m_Entered;

	private float m_SlideStart = -10f;

	private bool m_Leaving;

	private float m_LastTap;

	private bool m_GhostsShown;

	private float m_GhostShownAt;

	// Drag
	private Meter m_Dragged;

	private Transform m_DragCopy;

	private float m_DragShownAt;

	private CharacterControllerBattleGroundBase m_OverCharacter;

	private Transform m_OverTransform;

	private GlowController m_Glow;

	private Transform m_ReturnFrom;

	private float m_ReturnStart = -10f;

	private Vector3 m_ReturnStartPos;

	private Transform m_UsedCopy;

	private float m_UsedStart = -10f;

	// ---- set-up ----

	public static void Attach(BattleUIStateMgr ui, BattleMgrBase battle)
	{
		if (ui == null || battle == null)
		{
			return;
		}
		var old = ui.GetComponent<HotDogMeters>();
		if (old != null)
		{
			old.Teardown();
			Destroy(old);
		}
		var meters = ui.gameObject.AddComponent<HotDogMeters>();
		meters.m_Ui = ui;
		meters.m_Battle = battle;
		Current = meters;
	}

	public static void EnterCurrent()
	{
		if (Current != null)
		{
			Current.Enter();
		}
	}

	public static void LeaveCurrent()
	{
		if (Current != null)
		{
			Current.Leave();
		}
	}

	private void OnEnable()
	{
		Ammo.Spent -= OnAmmoSpent;
		Ammo.Spent += OnAmmoSpent;
	}

	private void OnDisable()
	{
		Ammo.Spent -= OnAmmoSpent;
	}

	private void OnDestroy()
	{
		Ammo.Spent -= OnAmmoSpent;
		Teardown();
		if (Current == this)
		{
			Current = null;
		}
	}

	private void Teardown()
	{
		foreach (var go in new[] { m_Root, m_GhostRoot, m_DragRoot })
		{
			if (go != null)
			{
				Destroy(go);
			}
		}
		m_Root = null;
		m_GhostRoot = null;
		m_DragRoot = null;
		m_Meters.Clear();
		m_Built = false;
	}

	// The player's own birds in this battle that carry the hot dog, in party order
	private List<ICombatant> Carriers()
	{
		var result = new List<ICombatant>();
		var player = DIContainerInfrastructure.GetCurrentPlayer();
		var model = m_Battle != null ? m_Battle.Model : null;
		if (player == null || player.Birds == null || model == null || model.IsPvP)
		{
			return result;
		}
		List<ICombatant> birds;
		if (!model.m_CombatantsPerFaction.TryGetValue(Faction.Birds, out birds) || birds == null)
		{
			return result;
		}
		foreach (var bird in player.Birds)
		{
			if (bird == null || Trinkets.EquippedCount(bird, Trinkets.HotDog) <= 0)
			{
				continue;
			}
			var combatant = birds.FirstOrDefault(c => c != null && c.CharacterModel == bird);
			if (combatant != null && !result.Contains(combatant))
			{
				result.Add(combatant);
			}
		}
		return result;
	}

	private void Build()
	{
		if (m_Built || m_Battle == null || m_Ui == null || m_Ui.m_RageMeter == null)
		{
			return;
		}
		var carriers = Carriers();
		m_Built = true;
		if (carriers.Count == 0)
		{
			return;
		}
		m_GlassTexture = Resources.Load<Texture2D>("UI/HotDogMeter_Glass");
		m_FillTexture = Resources.Load<Texture2D>("UI/HotDogMeter_Fill");
		m_ReadyTexture = Resources.Load<Texture2D>("UI/HotDogMeter_Ready");
		var rage = m_Ui.m_RageMeter.transform;
		var layer = rage.gameObject.layer;
		m_Root = new GameObject("HotDogMeters");
		m_Root.layer = layer;
		m_Root.transform.parent = rage.parent;
		m_Root.transform.localPosition = rage.localPosition;
		m_Root.transform.localRotation = Quaternion.identity;
		m_Root.transform.localScale = Vector3.one;
		var parentPanel = NGUITools.FindInParents<UIPanel>(rage.gameObject);
		var panel = m_Root.AddComponent<UIPanel>();
		panel.depth = parentPanel != null ? parentPanel.depth + 1 : 5;
		m_Slide = NewChild(m_Root.transform, "Animation", new Vector3(0f, SlideHiddenY, 0f));
		m_UiCamera = NGUITools.FindCameraForLayer(layer) ?? m_Battle.m_InterfaceCamera;
		m_GhostRoot = NewPanelRoot("HotDogMeterGhosts", GhostPanelDepth, layer);
		m_DragRoot = NewPanelRoot("HotDogMeterDrag", DragPanelDepth, layer);
		var atlas = FindIconAtlas(carriers.Select(c => "Target_" + c.CombatantAssetId).FirstOrDefault());
		for (var i = 0; i < carriers.Count; i++)
		{
			var x = -(ChiliHalfWidth + ChiliGap + MeterSlotWidth * 0.5f) - i * (MeterSlotWidth + MeterSpacing);
			m_Meters.Add(BuildMeter(carriers[i], x, atlas, layer));
		}
		m_LastTap = Time.realtimeSinceStartup;
	}

	private Meter BuildMeter(ICombatant bird, float x, UIAtlas atlas, int layer)
	{
		var meter = new Meter { Bird = bird };
		meter.Slot = NewChild(m_Slide, "HotDog_" + bird.CombatantNameId, new Vector3(x, 0f, 0f));
		var collider = meter.Slot.gameObject.AddComponent<BoxCollider>();
		collider.size = new Vector3(MeterWidth * MeterScale, MeterHeight * MeterScale + IconSize * 0.5f, 1f);
		collider.center = new Vector3(0f, IconSize * 0.25f, 0f);
		var trigger = meter.Slot.gameObject.AddComponent<UIDragTrigger>();
		trigger.onPress += OnPress;
		trigger.onDrag += OnDrag;
		trigger.onRelease += OnRelease;
		BuildLook(meter.Slot, MeterScale, out meter.Anim, out meter.Fill, out meter.Glow, out meter.Ready);
		meter.Fill.fillAmount = 0f;
		if (atlas != null)
		{
			var iconGo = NewChild(meter.Slot, "BirdIcon", new Vector3(0f, IconY, -2f));
			meter.Icon = iconGo.gameObject.AddComponent<UISprite>();
			meter.Icon.atlas = atlas;
			meter.Icon.spriteName = "Target_" + bird.CombatantAssetId;
			meter.Icon.depth = 4;
			meter.Icon.MakePixelPerfect();
			var size = Mathf.Max(1, Mathf.Max(meter.Icon.width, meter.Icon.height));
			meter.Icon.width = Mathf.RoundToInt(meter.Icon.width * IconSize / size);
			meter.Icon.height = Mathf.RoundToInt(meter.Icon.height * IconSize / size);
		}
		// the copy shown under the bird while the screen is left alone
		meter.Ghost = NewChild(m_GhostRoot.transform, "HotDog_" + bird.CombatantNameId, Vector3.zero);
		UITexture ghostFill;
		BuildLook(meter.Ghost, GhostScale, out meter.GhostAnim, out ghostFill, out meter.GhostGlow, out meter.GhostReady);
		meter.GhostFill = ghostFill;
		meter.Ghost.gameObject.SetActive(false);
		SetLayer(meter.Slot.gameObject, layer);
		SetLayer(meter.Ghost.gameObject, layer);
		return meter;
	}

	// Glow (backdrop) behind Animation (glass + fill), all under parent, scaled
	private void BuildLook(Transform parent, float scale, out Transform anim, out UITexture fill, out Transform glow, out UITexture ready)
	{
		glow = NewChild(parent, "Glow", new Vector3(0f, 0f, 1f));
		glow.localScale = new Vector3(0.001f, 0.001f, 1f);
		ready = NewTexture(glow, "Ready", m_ReadyTexture, ReadyWidth * scale, ReadyHeight * scale, 0);
		var look = NewChild(parent, "Look", Vector3.zero);
		look.localScale = new Vector3(scale, scale, 1f);
		anim = NewChild(look, "Animation", Vector3.zero);
		NewTexture(anim, "Glass", m_GlassTexture, MeterWidth, MeterHeight, 1);
		fill = NewTexture(anim, "Fill", m_FillTexture, MeterWidth, MeterHeight, 2);
		fill.type = UIBasicSprite.Type.Filled;
		fill.fillDirection = UIBasicSprite.FillDirection.Horizontal;
		fill.invert = false;
		fill.fillAmount = 0f;
	}

	private GameObject NewPanelRoot(string name, int depth, int layer)
	{
		var uiRoot = NGUITools.FindInParents<UIRoot>(m_Ui.gameObject);
		if (uiRoot == null && UIRoot.list.Count > 0)
		{
			uiRoot = UIRoot.list[0];
		}
		var go = new GameObject(name);
		go.layer = layer;
		if (uiRoot != null)
		{
			go.transform.parent = uiRoot.transform;
		}
		go.transform.localPosition = Vector3.zero;
		go.transform.localRotation = Quaternion.identity;
		go.transform.localScale = Vector3.one;
		go.AddComponent<UIPanel>().depth = depth;
		return go;
	}

	private static Transform NewChild(Transform parent, string name, Vector3 localPosition)
	{
		var go = new GameObject(name);
		go.layer = parent.gameObject.layer;
		go.transform.parent = parent;
		go.transform.localPosition = localPosition;
		go.transform.localRotation = Quaternion.identity;
		go.transform.localScale = Vector3.one;
		return go.transform;
	}

	private static UITexture NewTexture(Transform parent, string name, Texture2D texture, float width, float height, int depth)
	{
		var t = NewChild(parent, name, Vector3.zero).gameObject.AddComponent<UITexture>();
		t.mainTexture = texture;
		t.width = Mathf.RoundToInt(width);
		t.height = Mathf.RoundToInt(height);
		t.depth = depth;
		return t;
	}

	private static void SetLayer(GameObject go, int layer)
	{
		foreach (var t in go.GetComponentsInChildren<Transform>(true))
		{
			t.gameObject.layer = layer;
		}
	}

	private static UIAtlas FindIconAtlas(string sprite)
	{
		if (string.IsNullOrEmpty(sprite))
		{
			return null;
		}
		UIAtlas any = null;
		foreach (var atlas in Resources.FindObjectsOfTypeAll<UIAtlas>())
		{
			if (atlas == null || atlas.GetSprite(sprite) == null)
			{
				continue;
			}
			if (atlas.name == "GenericElements")
			{
				return atlas;
			}
			any = any ?? atlas;
		}
		return any;
	}

	// ---- enter / leave ----

	private void Enter()
	{
		Build();
		if (m_Root == null)
		{
			return;
		}
		m_Entered = true;
		m_Leaving = false;
		m_SlideStart = Time.time;
		m_LastTap = Time.realtimeSinceStartup;
	}

	private void Leave()
	{
		if (m_Root == null || !m_Entered)
		{
			return;
		}
		CancelDrag();
		m_Entered = false;
		m_Leaving = true;
		m_SlideStart = Time.time;
		HideGhosts();
	}

	private static readonly float[] EnterTimes = { 0f, 0.125f, 0.25f, 0.41666f };

	private static readonly float[] EnterY = { -200f, 20f, -10f, 0f };

	private static readonly float[] LeaveTimes = { 0f, 0.1f, 0.25f };

	private static readonly float[] LeaveY = { 0f, 20f, SlideHiddenY };

	private void UpdateSlide()
	{
		if (m_Slide == null)
		{
			return;
		}
		var t = Time.time - m_SlideStart;
		float y;
		if (m_Leaving)
		{
			y = Sample(t, LeaveTimes, LeaveY);
		}
		else if (m_Entered)
		{
			y = Sample(t, EnterTimes, EnterY);
		}
		else
		{
			y = SlideHiddenY;
		}
		m_Slide.localPosition = new Vector3(0f, y, 0f);
	}

	// ---- filling ----

	private Meter Find(ICombatant combatant)
	{
		return combatant == null ? null : m_Meters.FirstOrDefault(m => m.Bird == combatant);
	}

	private void OnAmmoSpent(ICombatant combatant, int amount)
	{
		var meter = Find(combatant);
		if (meter == null || meter.Full || amount <= 0)
		{
			return;
		}
		var before = meter.Spent;
		meter.Spent = Mathf.Min(AmmoToFill, meter.Spent + amount);
		if (meter.Spent == before)
		{
			return;
		}
		meter.FillFrom = meter.ShownFill;
		meter.FillTo = meter.Spent / (float)AmmoToFill;
		meter.FillStart = Time.time;
		meter.GainStart = Time.time;
		if (meter.Full)
		{
			// Ready_Start plays once the fill has arrived
			meter.ReadyStart = Time.time + FillTime;
		}
	}

	private void ResetMeter(Meter meter)
	{
		meter.Spent = 0;
		meter.FillFrom = 0f;
		meter.FillTo = 0f;
		meter.FillStart = -10f;
		meter.GainStart = -10f;
		meter.ReadyStart = -1f;
		meter.PickedUp = false;
	}

	// ---- per frame ----

	private void Update()
	{
		if (!m_Built && m_Entered)
		{
			Build();
		}
		if (m_Root == null)
		{
			return;
		}
		UpdateSlide();
		foreach (var meter in m_Meters)
		{
			UpdateMeter(meter);
		}
		UpdateDragCopies();
		UpdateIdle();
	}

	private void LateUpdate()
	{
		if (m_GhostsShown)
		{
			foreach (var meter in m_Meters)
			{
				PlaceGhost(meter);
			}
		}
	}

	private static readonly float[] GainTimes = { 0f, 0.083f, 0.167f, 0.25f };

	// RageOMeter_RageGained squashes the chili up (y); the hot dog's pulse goes sideways
	private static readonly Vector3[] GainScale = { Vector3.one, new Vector3(1f, 1.11f, 1f), new Vector3(1.22f, 0.94f, 1f), Vector3.one };

	private static readonly float[] StartTimes = { 0f, 0.083f, 0.208f, 0.333f, 0.5f };

	// RageOMeter_Ready_Start: the chili jumps 50 up at 1.2x; the hot dog stays put and stretches out sideways
	private static readonly Vector3[] StartScale = { Vector3.one, new Vector3(1.42f, 0.9f, 1f), new Vector3(1.42f, 0.9f, 1f), new Vector3(0.92f, 1.06f, 1f), Vector3.one };

	private static readonly float[] StartTiltTimes = { 0f, 0.042f, 0.083f, 0.375f, 0.417f, 0.458f, 0.5f };

	private static readonly float[] StartTilt = { 0f, 0.63f, 1f, 1f, 0.82f, 0.41f, 0f };

	private static readonly float[] GlowStartTimes = { 0f, 0.125f, 0.25f, 0.375f, 0.5f };

	private static readonly Vector3[] GlowStartScale = { new Vector3(0.001f, 0.001f, 1f), new Vector3(1.5f, 1f, 1f), new Vector3(1f, 1.3f, 1f), new Vector3(1.1f, 0.85f, 1f), Vector3.one };

	// RageOMeter_Ready_Loop (2 s): a wiggle from 1 s to ~1.67 s (the chili tilts 20/12 degrees and hops 4-6 up)
	private static readonly float[] LoopTimes = { 0f, 1f, 1.042f, 1.167f, 1.25f, 1.333f, 1.417f, 1.5f, 1.583f, 1.667f, 2f };

	private static readonly float[] LoopTilt = { 0f, 0f, 0.13f, 0.67f, 0.4f, 0.67f, 0.4f, 0.67f, 0.4f, 0f, 0f };

	private static readonly float[] LoopStretch = { 1f, 1f, 1.03f, 1.12f, 1.06f, 1.12f, 1.06f, 1.12f, 1.06f, 1f, 1f };

	private static readonly float[] GlowLoopTimes = { 0f, 0.583f, 1.25f, 1.75f, 2f };

	private static readonly float[] GlowLoopAngle = { 0f, -9.6f, 6.9f, 6.25f, 0f };

	private void UpdateMeter(Meter meter)
	{
		if (meter.PickedUp)
		{
			meter.Fill.fillAmount = 0f;
			SetIdlePose(meter.Anim, meter.Glow, meter.Ready);
			return;
		}
		meter.Fill.fillAmount = meter.ShownFill;
		Pose(meter, meter.Anim, meter.Glow, meter.Ready);
		if (meter.Icon != null)
		{
			var alive = meter.Bird.IsParticipating && meter.Bird.IsAlive;
			meter.Icon.color = alive ? Color.white : new Color(0.45f, 0.45f, 0.45f, 1f);
		}
		if (meter.GhostFill != null)
		{
			meter.GhostFill.fillAmount = meter.Fill.fillAmount;
			Pose(meter, meter.GhostAnim, meter.GhostGlow, meter.GhostReady);
		}
	}

	private static void SetIdlePose(Transform anim, Transform glow, UITexture ready)
	{
		anim.localScale = Vector3.one;
		anim.localEulerAngles = Vector3.zero;
		glow.localScale = new Vector3(0.001f, 0.001f, 1f);
		glow.localEulerAngles = Vector3.zero;
		ready.alpha = 0f;
	}

	private static void Pose(Meter meter, Transform anim, Transform glow, UITexture ready)
	{
		var now = Time.time;
		if (meter.Full && meter.ReadyStart >= 0f && now >= meter.ReadyStart)
		{
			var t = now - meter.ReadyStart;
			if (t < ReadyStartTime)
			{
				anim.localScale = Sample(t, StartTimes, StartScale);
				anim.localEulerAngles = new Vector3(0f, 0f, TiltDegrees * Sample(t, StartTiltTimes, StartTilt));
				glow.localScale = Sample(t, GlowStartTimes, GlowStartScale);
				glow.localEulerAngles = Vector3.zero;
				ready.alpha = Mathf.Clamp01(t / 0.125f);
			}
			else
			{
				var loop = (t - ReadyStartTime) % ReadyLoopTime;
				var stretch = Sample(loop, LoopTimes, LoopStretch);
				anim.localScale = new Vector3(stretch, 1f - (stretch - 1f) * 0.4f, 1f);
				anim.localEulerAngles = new Vector3(0f, 0f, TiltDegrees * Sample(loop, LoopTimes, LoopTilt));
				// GlowEffect loop: breathing (1.1, 0.9) <-> (0.9, 1.1) every 1/3 s, a slow sway
				var breathe = Mathf.Cos(loop / 0.6667f * Mathf.PI * 2f) * 0.1f;
				glow.localScale = new Vector3(1f + breathe, 1f - breathe, 1f);
				glow.localEulerAngles = new Vector3(0f, 0f, Sample(loop, GlowLoopTimes, GlowLoopAngle));
				ready.alpha = 1f;
			}
			return;
		}
		SetIdlePose(anim, glow, ready);
		var g = now - meter.GainStart;
		if (g >= 0f && g < GainPulseTime)
		{
			anim.localScale = Sample(g, GainTimes, GainScale);
		}
	}

	private static float Sample(float t, float[] times, float[] values)
	{
		if (t <= times[0])
		{
			return values[0];
		}
		for (var i = 1; i < times.Length; i++)
		{
			if (t <= times[i])
			{
				return Mathf.Lerp(values[i - 1], values[i], Mathf.SmoothStep(0f, 1f, (t - times[i - 1]) / (times[i] - times[i - 1])));
			}
		}
		return values[values.Length - 1];
	}

	private static Vector3 Sample(float t, float[] times, Vector3[] values)
	{
		if (t <= times[0])
		{
			return values[0];
		}
		for (var i = 1; i < times.Length; i++)
		{
			if (t <= times[i])
			{
				return Vector3.Lerp(values[i - 1], values[i], Mathf.SmoothStep(0f, 1f, (t - times[i - 1]) / (times[i] - times[i - 1])));
			}
		}
		return values[values.Length - 1];
	}

	// ---- copies under the birds ----

	private void UpdateIdle()
	{
		var now = Time.realtimeSinceStartup;
		if (Input.GetMouseButton(0) || Input.GetMouseButton(1) || Input.touchCount > 0 || Input.anyKeyDown)
		{
			m_LastTap = now;
			HideGhosts();
			return;
		}
		if (!m_GhostsShown && m_Entered && !m_Leaving && m_Dragged == null && now - m_LastTap >= IdleSeconds)
		{
			m_GhostsShown = true;
			m_GhostShownAt = Time.time;
			foreach (var meter in m_Meters)
			{
				PlaceGhost(meter);
			}
		}
	}

	private void HideGhosts()
	{
		if (!m_GhostsShown)
		{
			return;
		}
		m_GhostsShown = false;
		foreach (var meter in m_Meters)
		{
			if (meter.Ghost != null)
			{
				meter.Ghost.gameObject.SetActive(false);
			}
		}
	}

	private void PlaceGhost(Meter meter)
	{
		if (meter.Ghost == null)
		{
			return;
		}
		var view = meter.Bird.CombatantView;
		var show = view != null && view.gameObject.activeInHierarchy && meter.Bird.IsParticipating && meter.Bird.IsAlive;
		if (!show)
		{
			meter.Ghost.gameObject.SetActive(false);
			return;
		}
		var bar = view.GetComponentInChildren<CharacterHealthBar>();
		var anchor = bar != null && bar.gameObject.activeInHierarchy ? bar.transform.position : view.transform.position;
		meter.Ghost.localPosition = WorldToUi(anchor, m_GhostRoot.transform) + new Vector3(0f, -UnderBirdOffset, 0f);
		// pops in like the chili's DraggedChili_Show
		var t = Mathf.Clamp01((Time.time - m_GhostShownAt) / 0.2f);
		var pop = t < 0.6f ? Mathf.Lerp(0.2f, 1.1f, t / 0.6f) : Mathf.Lerp(1.1f, 1f, (t - 0.6f) / 0.4f);
		meter.Ghost.localScale = new Vector3(pop, pop, 1f);
		if (!meter.Ghost.gameObject.activeSelf)
		{
			meter.Ghost.gameObject.SetActive(true);
		}
	}

	private Camera SceneryCamera()
	{
		return BirdUnlockSequence.SceneryCamera() ?? m_Battle.m_SceneryCamera;
	}

	private Vector3 WorldToUi(Vector3 world, Transform space)
	{
		var cam = SceneryCamera();
		if (cam == null || m_UiCamera == null)
		{
			return Vector3.zero;
		}
		var screen = cam.WorldToScreenPoint(world);
		var ui = m_UiCamera.ScreenToWorldPoint(new Vector3(screen.x, screen.y, 0f));
		var local = space.InverseTransformPoint(ui);
		local.z = 0f;
		return local;
	}

	// ---- dragging (RageMeterController's chili drag) ----

	private bool CanUseNow()
	{
		var battle = m_Battle;
		if (battle == null || battle.Model == null || battle.m_LockControlHUDs || battle.IsBattleEnded() || battle.WaveEnded || battle.m_BattleMainLoopDone || battle.AnyCharacterIsActingOrInQueue())
		{
			return false;
		}
		if (m_Ui.m_RageMeter != null && m_Ui.m_RageMeter.IsDragging)
		{
			return false;
		}
		List<ICombatant> birds;
		return battle.Model.m_CombatantsPerFaction.TryGetValue(Faction.Birds, out birds) && birds != null && birds.Any(b => b != null && b.CombatantView != null && b.CombatantView.m_IsWaitingForInput);
	}

	public static bool CanHeal(ICombatant combatant)
	{
		return combatant != null && combatant.CombatantFaction == Faction.Birds && combatant.IsParticipating && combatant.IsAlive && combatant.CombatantView != null && combatant.CurrentHealth < combatant.ModifiedHealth;
	}

	public static float HealAmount(ICombatant combatant)
	{
		return combatant.ModifiedHealth * HealPercent / 100f;
	}

	private Meter FindBySlot(GameObject go)
	{
		return m_Meters.FirstOrDefault(m => m.Slot != null && m.Slot.gameObject == go);
	}

	private void OnPress(GameObject go)
	{
		var meter = FindBySlot(go);
		m_LastTap = Time.realtimeSinceStartup;
		HideGhosts();
		if (meter == null || m_Dragged != null || meter == m_ReturnMeter || !meter.Full || !m_Entered || !CanUseNow())
		{
			return;
		}
		m_Dragged = meter;
		meter.PickedUp = true;
		m_DragCopy = NewChild(m_DragRoot.transform, "DraggedHotDog", Vector3.zero);
		var anim = NewChild(m_DragCopy, "Animation", Vector3.zero);
		NewTexture(anim, "Glass", m_GlassTexture, MeterWidth, MeterHeight, 1);
		NewTexture(anim, "Fill", m_FillTexture, MeterWidth, MeterHeight, 2);
		SetLayer(m_DragCopy.gameObject, m_DragRoot.layer);
		m_DragCopy.position = meter.Anim.position;
		m_DragCopy.localScale = Divide(meter.Anim.lossyScale, m_DragRoot.transform.lossyScale);
		m_DragShownAt = Time.time;
		m_OverCharacter = null;
		m_OverTransform = null;
		// birds the hot dog can't go to get the 'blocked' mark, as for the chili
		var marks = m_Battle.m_CharacterInteractionBlockedItems;
		var blocked = m_Battle.Model.m_CombatantsByInitiative.Where(c => c.CombatantFaction == Faction.Birds && c.IsParticipating && !CanHeal(c)).ToList();
		for (var i = 0; i < blocked.Count && marks != null && i < marks.Count; i++)
		{
			marks[i].SetActive(true);
			marks[i].transform.position = blocked[i].CombatantView.m_AssetController.BodyCenter.position + new Vector3(0f, 0f, -5f);
		}
	}

	private static Vector3 Divide(Vector3 a, Vector3 b)
	{
		return new Vector3(b.x != 0f ? a.x / b.x : a.x, b.y != 0f ? a.y / b.y : a.y, 1f);
	}

	private void OnDrag(GameObject go, Vector2 delta)
	{
		if (m_Dragged == null || m_DragCopy == null || FindBySlot(go) != m_Dragged)
		{
			return;
		}
		if (m_Battle.m_LockControlHUDs)
		{
			return;
		}
		m_Battle.LockDragVisualizationByCode = true;
		var pointer = Input.mousePosition;
		var world = m_Battle.m_InterfaceCamera.ScreenToWorldPoint(pointer);
		m_DragCopy.position = new Vector3(world.x, world.y, m_DragCopy.position.z);
		if (m_Glow == null)
		{
			m_Glow = m_Battle.m_CurrentGlow;
			if (m_Glow != null)
			{
				m_Glow.gameObject.SetActive(false);
			}
		}
		var over = CharacterUnder(pointer);
		var target = over != null && CanHeal(over.GetModel()) ? over : null;
		if (target != m_OverCharacter)
		{
			m_OverCharacter = target;
			if (m_Glow != null)
			{
				if (target == null)
				{
					HideGlow();
				}
				else
				{
					CancelInvoke("DisableGlow");
					m_Glow.gameObject.SetActive(true);
					m_Glow.SetStateColor(GlowState.Neutral);
					m_Glow.GetComponent<Animation>().Play("CharacterSelectionGlow_Show");
				}
			}
		}
		if (target != null)
		{
			PlaceGlow(target);
			HealthPreviewDirector.ShowHeal(m_Battle.Model, target.GetModel(), HealAmount(target.GetModel()));
		}
		else
		{
			HealthPreviewDirector.Clear();
		}
	}

	private CharacterControllerBattleGroundBase CharacterUnder(Vector3 pointer)
	{
		var cam = SceneryCamera();
		if (cam == null)
		{
			return null;
		}
		var layer = !DIContainerInfrastructure.TutorialMgr.IsCurrentlyLocked ? LayerMask.NameToLayer("Scenery") : LayerMask.NameToLayer("TutorialScenery");
		RaycastHit hit;
		if (!Physics.Raycast(cam.ScreenPointToRay(pointer), out hit, 10000f, 1 << layer))
		{
			return null;
		}
		if (hit.transform != m_OverTransform)
		{
			m_OverTransform = hit.transform;
		}
		return hit.transform.GetComponent<CharacterControllerBattleGroundBase>();
	}

	private void PlaceGlow(CharacterControllerBattleGroundBase target)
	{
		if (m_Glow == null)
		{
			return;
		}
		var num = 1f;
		var model = target.GetModel();
		switch (model.CharacterModel.CharacterSize)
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
		m_Glow.transform.localScale = target.transform.localScale * num / model.CharacterModel.Scale;
		m_Glow.transform.position = target.m_AssetController.BodyCenter.position;
	}

	private void HideGlow()
	{
		if (m_Glow == null || !m_Glow.gameObject.activeSelf)
		{
			return;
		}
		var animation = m_Glow.GetComponent<Animation>();
		animation.Play("CharacterSelectionGlow_Hide");
		CancelInvoke("DisableGlow");
		Invoke("DisableGlow", animation["CharacterSelectionGlow_Hide"].length);
	}

	private void DisableGlow()
	{
		if (m_Glow != null)
		{
			m_Glow.gameObject.SetActive(false);
		}
	}

	private void OnRelease(GameObject go)
	{
		var meter = m_Dragged;
		if (meter == null || FindBySlot(go) != meter)
		{
			return;
		}
		var pointer = Input.mousePosition;
		var over = CharacterUnder(pointer);
		var target = over != null ? over.GetModel() : null;
		EndDragVisuals();
		if (target != null && CanHeal(target) && CanUseNow())
		{
			HealthPreviewDirector.ShowHeal(m_Battle.Model, target, HealAmount(target));
			HealthPreviewDirector.Commit();
			Heal(target);
			ResetMeter(meter);
			m_UsedCopy = m_DragCopy;
			m_UsedStart = Time.time;
		}
		else
		{
			HealthPreviewDirector.Clear();
			m_ReturnFrom = m_DragCopy;
			m_ReturnStart = Time.time;
			m_ReturnStartPos = m_DragCopy.position;
			m_ReturnMeter = meter;
		}
		m_DragCopy = null;
		m_Dragged = null;
	}

	private Meter m_ReturnMeter;

	private void EndDragVisuals()
	{
		var marks = m_Battle.m_CharacterInteractionBlockedItems;
		if (marks != null)
		{
			foreach (var mark in marks)
			{
				mark.SetActive(false);
			}
		}
		HideGlow();
		m_OverCharacter = null;
		m_OverTransform = null;
		m_Battle.LockDragVisualizationByCode = false;
	}

	// A drag that can't go on (the UI leaves): the hot dog goes straight back
	private void CancelDrag()
	{
		if (m_Dragged == null)
		{
			return;
		}
		EndDragVisuals();
		HealthPreviewDirector.Clear();
		m_Dragged.PickedUp = false;
		m_Dragged.ReadyStart = Time.time;
		if (m_DragCopy != null)
		{
			Destroy(m_DragCopy.gameObject);
		}
		m_DragCopy = null;
		m_Dragged = null;
	}

	private void Heal(ICombatant target)
	{
		var battle = m_Battle.Model;
		target.HealDamage(HealAmount(target), target);
		DIContainerLogic.GetBattleService().HealCurrentTurn(target, battle, true, false, false, false, false, target);
		VisualEffectSetting setting;
		if (DIContainerLogic.GetVisualEffectsBalancing().TryGetVisualEffectSetting(VisualEffectIdent, out setting) && setting != null && setting.VisualEffects != null)
		{
			var targets = new List<ICombatant> { target };
			foreach (var effect in setting.VisualEffects)
			{
				m_Battle.InstantiateEffect(target, effect, setting, targets, false);
			}
		}
	}

	private void UpdateDragCopies()
	{
		// picked up: pops a little bigger (DraggedChili_Show)
		if (m_DragCopy != null)
		{
			var t = Mathf.Clamp01((Time.time - m_DragShownAt) / 0.15f);
			var pop = t < 0.5f ? Mathf.Lerp(1f, 1.15f, t / 0.5f) : Mathf.Lerp(1.15f, 1.05f, (t - 0.5f) / 0.5f);
			m_DragCopy.GetChild(0).localScale = new Vector3(pop, pop, 1f);
		}
		// dropped on nothing: flies back, then the meter is full again
		if (m_ReturnFrom != null)
		{
			var t = Mathf.Clamp01((Time.time - m_ReturnStart) / 0.2f);
			var meter = m_ReturnMeter;
			var to = meter != null ? meter.Anim.position : m_ReturnStartPos;
			m_ReturnFrom.position = Vector3.Lerp(m_ReturnStartPos, new Vector3(to.x, to.y, m_ReturnStartPos.z), Mathf.SmoothStep(0f, 1f, t));
			if (t >= 1f)
			{
				Destroy(m_ReturnFrom.gameObject);
				m_ReturnFrom = null;
				if (meter != null)
				{
					meter.PickedUp = false;
					meter.ReadyStart = Time.time;
				}
				m_ReturnMeter = null;
			}
		}
		// used: swells and fades (DraggedChili_Used)
		if (m_UsedCopy != null)
		{
			var t = Mathf.Clamp01((Time.time - m_UsedStart) / 0.3f);
			var s = Mathf.Lerp(1.05f, 1.5f, t);
			m_UsedCopy.GetChild(0).localScale = new Vector3(s, s, 1f);
			foreach (var widget in m_UsedCopy.GetComponentsInChildren<UIWidget>())
			{
				widget.alpha = 1f - t;
			}
			if (t >= 1f)
			{
				Destroy(m_UsedCopy.gameObject);
				m_UsedCopy = null;
			}
		}
	}
}
