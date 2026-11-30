using System;
using System.Collections.Generic;
using System.Linq;
using ABH.GameDatas.Battle;
using ABH.GameDatas.Interfaces;
using ABH.Shared.Generic;
using UnityEngine;

// The Papers targeting style (TargetingStyle.Papers).
//
// Bird moves: clicking a bird that can act opens its moves as papers to its right: copies of its tap-and-hold name
// strips (SkillBlind, so colour, name, ammo tag / bar and rage bar come along), drawn in the tap-and-hold paper's shape
// and texture (Resources/UI/PaperStrip, tinted with the strip's colour), squeezed to fit the name and opened out to
// the strip's full length while hovered. The X of the game's close button (Resources/UI/PaperTargeting_Close) above them closes them
// (so does clicking the bird again). The papers stay where they opened (they don't follow the bird's animations).
// While a bird chooses, the other birds' rings are hidden and its own ring pulses. Clicking a paper selects it
// (squeezed, a pulsing blue underlay behind it, the other papers fade until hovered); clicking it again or the X clears that; another
// paper takes over. A selected move puts a reticle at every target it may be used on: 4 3D wedges built like the
// rings' dashes (CharacterControlHUD.BuildWedgeMesh) in the rings' blue; those targets' rings stay hidden. Hovering a
// target is like dragging the ring onto it: selection glow and health preview, and its reticle spreads and spins
// faster in the colour the ring would take (red attack, green support); targets the move is sure to affect as well
// spread and recolour too (no glow). Clicking a target gives the move, as a drag release does.
// The rage paper has no targets: clicking it (when usable) empties the chili into the bird's rage like a drop.
//
// Potions (ConsumableBattleButtonController) and the rage chili (RageMeterController) still drag as before, but a
// click selects them (they grow a little; the chili plays its pick-up sound): reticles go to the birds they may go to,
// hovering one previews like a drag, a click there uses them. Clicking them again, dragging them, or closing the potions
// bar drops the selection.
//
// Only one of these is open at a time. Clicks on combatants arrive through CharacterControllerBattleGround
// (OnCombatantClicked); clicks on the papers and the X are read here from the pointer (screen rects), and a press
// that started on them never reaches a combatant. Everything is hidden and paused while a combatant is tap-and-held.
// King DJ's Fog Machine is not handled specially yet.
public class PaperTargeting : MonoBehaviour
{
	private enum Mode
	{
		None,
		Bird,
		Consumable,
		Rage,
		// Drag style: the move was dropped on a target, the papers above it pick which of several moves to use
		DragPick
	}

	// A paper-shaped strip: left cap, stretched middle and right cap of Resources/UI/PaperStrip, optionally cut off at
	// clip (strip x) for the filled part of an ammo / rage bar.
	private class PaperShape
	{
		private readonly UITexture[] m_Parts = new UITexture[3];

		public PaperShape(Transform parent, Texture texture, int depth, string name)
		{
			for (var i = 0; i < 3; i++)
			{
				var go = new GameObject(name + "_" + i);
				go.layer = parent.gameObject.layer;
				go.transform.parent = parent;
				go.transform.localRotation = Quaternion.identity;
				go.transform.localScale = Vector3.one;
				var part = go.AddComponent<UITexture>();
				part.mainTexture = texture;
				part.rawPivot = UIWidget.Pivot.Left;
				part.depth = depth;
				part.enabled = false;
				m_Parts[i] = part;
			}
		}

		public void Set(float left, float y, float width, float height, Color color, float clip, bool visible)
		{
			var texture = m_Parts[0].mainTexture;
			if (texture == null)
			{
				visible = false;
			}
			var texW = texture != null ? (float)texture.width : 1f;
			var texH = texture != null ? (float)texture.height : 1f;
			var k = height / texH;
			var capL = StripCapLeft * k;
			var capR = StripCapRight * k;
			if (capL + capR > width)
			{
				var squeeze = width / (capL + capR);
				capL *= squeeze;
				capR *= squeeze;
			}
			var xs = new[] { 0f, capL, width - capR, width };
			var us = new[] { 0f, StripCapLeft / texW, 1f - StripCapRight / texW, 1f };
			for (var i = 0; i < 3; i++)
			{
				var part = m_Parts[i];
				var x0 = xs[i];
				var x1 = Mathf.Min(xs[i + 1], clip);
				if (!visible || x1 - x0 < 1f)
				{
					part.enabled = false;
					continue;
				}
				var u0 = us[i];
				var u1 = us[i] + (us[i + 1] - us[i]) * (x1 - x0) / Mathf.Max(0.01f, xs[i + 1] - xs[i]);
				part.enabled = true;
				part.cachedTransform.localPosition = new Vector3(Mathf.Floor(left + x0), y, 0f);
				part.width = Mathf.Max(2, Mathf.CeilToInt(x1 - x0) + 1);
				part.height = Mathf.Max(2, Mathf.RoundToInt(height));
				part.uvRect = new Rect(u0, 0f, u1 - u0, 1f);
				part.color = color;
			}
		}
	}

	private class Paper
	{
		public int Slot;

		public SkillBattleDataBase Skill;

		public Transform Root;

		public UIPanel Panel;

		public UISprite Plate;

		public UILabel Label;

		public Transform Header;

		public Transform Tag;

		public float TagFullX;

		public float PlateLeft;

		public int FullWidth;

		public int CompactWidth;

		public float Width;

		public PaperShape Base;

		public readonly List<UISprite> Fills = new List<UISprite>();

		public readonly List<PaperShape> FillShapes = new List<PaperShape>();

		public PaperShape Outline;


		public bool Usable;
	}

	private class Reticle
	{
		public CharacterControllerBattleGroundBase Target;

		public GameObject Root;

		public Transform Content;

		public Transform Spin;

		public Transform[] Wedges;

		public Material Material;

		public float Gap = GapIdle;

		// how fast the wedges are moving out (the spring that makes them overshoot)
		public float GapVelocity;

		public float Speed = SpinIdle;

		public float Angle;

		// where it sits: over the target's body, followed every frame
		public Vector3 BodyWorld;
	}

	// rings' colours (CharacterControlHUD prefab: neutral, attack, support)
	public static readonly Color NeutralColor = new Color(0.2f, 0.72156864f, 0.99607843f, 1f);

	public static readonly Color AttackColor = new Color(0.9019608f, 0f, 0f, 1f);

	public static readonly Color SupportColor = new Color(0.42776775f, 0.8627451f, 0f, 1f);

	private static readonly Color SelectedOutlineColor = new Color(0.25f, 0.7f, 1f, 1f);


	// PaperStrip.png (ArtSource/TargetingStyleIcons/make_papers_icon.py): cap widths in texels, and the grey the
	// paper's own colour was mapped to (tints are brightened by its inverse so the strip keeps the move's colour)
	private const float StripCapLeft = 48f;

	private const float StripCapRight = 40f;

	private const float StripWhite = 0.9f;

	// the paper is drawn a little taller than the plate so its torn edge shows
	private const float StripExtraHeight = 6f;

	private const int PanelDepth = 30;

	private const float PaperPadLeft = 18f;

	private const float PaperPadRight = 22f;

	private const float PaperSpacing = 54f;

	private const float PaperGapFromBird = 20f;

	private const float WidthSharpness = 14f;

	private const float FadedAlpha = 0.55f;

	private const float UnusableAlpha = 0.5f;

	// the blue underlay behind a selected paper grows and shrinks between these (strip px past each edge)
	private const float OutlineGrowMin = 3f;

	private const float OutlineGrowMax = 10f;

	private const float OutlinePulseSpeed = 4f;

	// a hovered paper opens out to this times its squeezed length (at most the strip's full length)
	private const float HoverWidthFactor = 1.5f;

	private const int CloseSize = 50;

	private const float RingPulse = 0.18f;

	private const float RingPulseSpeed = 2f;

	// reticle wedges in the ring marker's units (the ring's dashes sit about 62 from its centre)
	private const float WedgeLength = 20f;

	private const float WedgeOuterHalf = 11f;

	private const float WedgeInnerHalf = 5f;

	private const float GapIdle = 24f;

	private const float GapHover = 42f;

	// Reticles stand upright over their targets, facing the camera with their top tipped back this far so the
	// walls show (3D like the rings), and pulled this share of the way towards the camera so they draw over the target.
	private const float ReticleTilt = 10f;

	private const float ReticleTowardsCamera = 0.1f;

	// Every reticle is this big on screen whatever its target (resting wedges' outer ends from the centre, in UI px of
	// the 720-high UI)
	private const float ReticleScreenRadius = 36f;

	// Spreading out on hover is a spring that overshoots before it settles (stiffness, damping: underdamped);
	// coming back in is a plain ease.
	private const float GapSpringStiffness = 420f;

	private const float GapSpringDamping = 14f;

	private const float SpinIdle = 70f;

	private const float SpinHover = 320f;

	private const int OverNothing = -1;

	private const int OverClose = -2;

	private static PaperTargeting s_Instance;

	private static Mesh s_WedgeMesh;

	private BattleMgrBase m_Battle;

	private Mode m_Mode;

	private CharacterControllerBattleGround m_Bird;

	private ConsumableBattleButtonController m_Consumable;

	private RageMeterController m_Rage;

	private int m_Selected = -1;

	private GameObject m_Root;

	private UIPanel m_Panel;

	private Camera m_UiCamera;

	private Texture2D m_StripTexture;

	// the strip's silhouette in flat white, for the selected paper's plain blue underlay
	private Texture2D m_StripSolidTexture;

	private readonly List<Paper> m_Papers = new List<Paper>();

	// The papers and the X live under m_Menu, which plays the tap-and-hold overlay's own clips (InfoOverlay_Enter /
	// _Leave scale its child "Animation" from a point and back); a closing menu shrinks away on its own.
	private Transform m_Menu;

	private Transform m_MenuContent;

	private float m_MenuOpenedAt;

	private const float MenuFallbackDuration = 0.125f;

	// Clean copies of the tap-and-hold skill blinds, taken at battle set-up (Prepare) so the papers never copy a blind
	// mid-animation or still showing another combatant
	private Transform m_Prototypes;

	private readonly List<SkillBlind> m_PrototypeBlinds = new List<SkillBlind>();

	private Vector3 m_PaperAnchorWorld;

	// DragPick: the target the move was dropped on, and the moves offered
	private CharacterControllerBattleGroundBase m_PickTarget;

	private List<KeyValuePair<int, SkillBattleDataBase>> m_PickMoves;

	// how far above the target's head the stack of papers starts (UI px)
	private const float PickGapAboveTarget = 16f;

	private UITexture m_Close;

	private readonly List<Reticle> m_Reticles = new List<Reticle>();

	private int m_Over = OverNothing;

	private int m_Pressed = OverNothing;

	private bool m_PressOnMenu;

	private bool m_Frozen;

	private CharacterControllerBattleGroundBase m_Hovered;

	private readonly HashSet<CharacterControllerBattleGroundBase> m_AlsoAffected = new HashSet<CharacterControllerBattleGroundBase>();

	private bool m_PreviewShown;

	private bool m_GlowShown;

	private float m_GlowHideAt = -1f;

	private readonly HashSet<CharacterControlHUD> m_HiddenRings = new HashSet<CharacterControlHUD>();

	private CharacterControlHUD m_PulsingRing;

	private Vector3 m_PulsingRingScale;

	// when the ring's pulse / the selected paper's underlay pulse started (each starts from the resting size)
	private float m_PulseStart;

	private float m_SelectedAt;

	// ---- entry points ----

	// A combatant was clicked; true when the Papers style handled it (the caller then skips its own click).
	public static bool OnCombatantClicked(CharacterControllerBattleGround combatant)
	{
		if (IsPickingMove)
		{
			return true;
		}
		if (!TargetingStyle.UsesPapers || combatant == null || combatant.m_BattleMgr == null)
		{
			return false;
		}
		For(combatant.m_BattleMgr).HandleCombatantClick(combatant);
		return true;
	}

	public static void ToggleConsumable(ConsumableBattleButtonController button)
	{
		if (button == null || button.BattleMgr == null || !TargetingStyle.UsesPapers)
		{
			return;
		}
		var pt = For(button.BattleMgr);
		if (pt.m_Mode == Mode.Consumable && pt.m_Consumable == button)
		{
			pt.Close();
			return;
		}
		pt.Close();
		pt.m_Mode = Mode.Consumable;
		pt.m_Consumable = button;
		button.SetClickSelected(true);
		// the bar's background button closes it on any click: off while a target is to be clicked
		SetConsumableBackground(pt.m_Battle, false);
	}

	private static void SetConsumableBackground(BattleMgrBase battle, bool active)
	{
		if (battle != null && battle.m_BattleUI != null && battle.m_BattleUI.m_ConsumableBar != null && battle.m_BattleUI.ConsumableBarOpen)
		{
			battle.m_BattleUI.m_ConsumableBar.SetBackgroundButtonActive(active);
		}
	}

	public static void CancelConsumable(ConsumableBattleButtonController button)
	{
		if (s_Instance != null && s_Instance.m_Mode == Mode.Consumable && s_Instance.m_Consumable == button)
		{
			s_Instance.Close();
		}
	}

	public static void ToggleRage(RageMeterController rage)
	{
		if (rage == null || rage.BattleMgr == null || !TargetingStyle.UsesPapers)
		{
			return;
		}
		var pt = For(rage.BattleMgr);
		if (pt.m_Mode == Mode.Rage)
		{
			pt.Close();
			return;
		}
		if (!rage.IsRageReady)
		{
			return;
		}
		pt.Close();
		pt.m_Mode = Mode.Rage;
		pt.m_Rage = rage;
		rage.SetClickSelected(true);
	}

	public static void CancelRage()
	{
		if (s_Instance != null && s_Instance.m_Mode == Mode.Rage)
		{
			s_Instance.Close();
		}
	}

	// Battle set-up (BattleUIStateMgr.SetBattleMgr): snapshot the tap-and-hold blinds while their overlay is hidden.
	public static void Prepare(BattleMgrBase battle)
	{
		if (battle == null)
		{
			return;
		}
		try
		{
			For(battle).EnsurePrototypes();
		}
		catch (Exception e)
		{
			Debug.LogWarning("[PaperTargeting] Prepare: " + e.Message);
		}
	}

	// Drag style (CharacterControllerBattleGround.HandleReleaseOnTarget): a move dropped on target that the combatant
	// has several of (a Bacon Draft pig's attacks): their papers stack up above the target with an X on top. A paper
	// gives that move on target at once; the X cancels the whole selection. True when the papers are up.
	public static bool OfferMoves(CharacterControllerBattleGround actor, CharacterControllerBattleGroundBase target, List<SkillBattleDataBase> moves, int slot)
	{
		if (actor == null || target == null || moves == null || moves.Count < 2 || actor.m_BattleMgr == null)
		{
			return false;
		}
		var pt = For(actor.m_BattleMgr);
		pt.Close();
		pt.m_Mode = Mode.DragPick;
		pt.m_Bird = actor;
		pt.m_PickTarget = target;
		pt.m_PickMoves = moves.Select(m => new KeyValuePair<int, SkillBattleDataBase>(slot, m)).ToList();
		pt.EnsureRoot();
		// over the target's head
		var collider = target.m_BoxCollider;
		var body = target.m_AssetController != null ? target.m_AssetController.BodyCenter.position : target.transform.position;
		pt.m_PaperAnchorWorld = collider != null ? new Vector3(body.x, collider.bounds.max.y, body.z) : body;
		pt.BuildPapers();
		return true;
	}

	// The pick-a-move papers are up: no new drags or clicks on combatants meanwhile (the X cancels)
	public static bool IsPickingMove
	{
		get
		{
			return s_Instance != null && s_Instance.m_Mode == Mode.DragPick;
		}
	}

	public static void CloseAll()
	{
		if (s_Instance != null)
		{
			s_Instance.Close();
		}
	}

	private static PaperTargeting For(BattleMgrBase battle)
	{
		if (s_Instance != null && s_Instance.m_Battle == battle)
		{
			return s_Instance;
		}
		if (s_Instance != null)
		{
			s_Instance.Close();
		}
		s_Instance = battle.gameObject.GetComponent<PaperTargeting>() ?? battle.gameObject.AddComponent<PaperTargeting>();
		s_Instance.m_Battle = battle;
		return s_Instance;
	}

	private void OnDestroy()
	{
		Close();
		if (m_Root != null)
		{
			Destroy(m_Root);
		}
		if (s_Instance == this)
		{
			s_Instance = null;
		}
	}

	// ---- clicks on combatants ----

	private void HandleCombatantClick(CharacterControllerBattleGround combatant)
	{
		if (m_PressOnMenu || m_Frozen || IsMenuLocked())
		{
			return;
		}
		if (m_Reticles.Any(r => r.Target == combatant))
		{
			UseOn(combatant);
			return;
		}
		if (combatant.CanTakePaperCommand())
		{
			if (m_Mode == Mode.Bird && m_Bird == combatant)
			{
				Close();
			}
			else
			{
				OpenBird(combatant);
			}
		}
	}

	private void UseOn(CharacterControllerBattleGroundBase target)
	{
		var used = false;
		switch (m_Mode)
		{
		case Mode.Bird:
			// commits the preview itself
			used = m_Bird != null && m_Bird.CommandPaperMove(target);
			break;
		case Mode.Consumable:
			used = m_Consumable != null && m_Consumable.UseOn(target);
			if (used && m_PreviewShown)
			{
				HealthPreviewDirector.Commit();
			}
			break;
		case Mode.Rage:
			// commits the preview itself
			used = m_Rage != null && m_Rage.UseRageOn(target.GetModel());
			break;
		}
		if (used)
		{
			m_PreviewShown = false;
			Close();
		}
	}

	// ---- open / close ----

	private void OpenBird(CharacterControllerBattleGround bird)
	{
		Close();
		m_Mode = Mode.Bird;
		m_Bird = bird;
		m_Selected = -1;
		EnsureRoot();
		// where the papers open, fixed for as long as they are open (the bird's animations don't move them)
		var collider = bird.m_BoxCollider;
		var body = bird.m_AssetController != null ? bird.m_AssetController.BodyCenter.position : bird.transform.position;
		m_PaperAnchorWorld = collider != null ? new Vector3(collider.bounds.max.x, body.y, body.z) : body;
		BuildPapers();
		var ring = bird.GetControlHUD();
		if (ring != null)
		{
			m_PulsingRing = ring;
			m_PulsingRingScale = ring.transform.localScale;
			m_PulseStart = Time.unscaledTime;
		}
	}

	private void Close()
	{
		CloseMenu();
		foreach (var reticle in m_Reticles)
		{
			DestroyReticle(reticle);
		}
		m_Reticles.Clear();
		SetHovered(null);
		if (m_PreviewShown)
		{
			HealthPreviewDirector.Clear();
			m_PreviewShown = false;
		}
		if (m_PulsingRing != null)
		{
			m_PulsingRing.transform.localScale = m_PulsingRingScale;
		}
		m_PulsingRing = null;
		RestoreRings(null);
		if (m_Consumable != null)
		{
			m_Consumable.SetClickSelected(false);
			SetConsumableBackground(m_Battle, true);
		}
		if (m_Rage != null)
		{
			m_Rage.SetClickSelected(false);
		}
		m_Mode = Mode.None;
		m_PickTarget = null;
		m_PickMoves = null;
		m_Bird = null;
		m_Consumable = null;
		m_Rage = null;
		m_Selected = -1;
		m_Over = OverNothing;
		m_Pressed = OverNothing;
		m_Frozen = false;
	}

	// The papers and X shrink away like a tap-and-hold overlay leaving, then go
	private void CloseMenu()
	{
		m_Papers.Clear();
		m_Close = null;
		if (m_Menu == null)
		{
			return;
		}
		var menu = m_Menu.gameObject;
		m_Menu = null;
		m_MenuContent = null;
		var anim = menu.GetComponent<Animation>();
		if (anim != null && anim["InfoOverlay_Leave"] != null && menu.activeInHierarchy)
		{
			anim.Play("InfoOverlay_Leave");
			Destroy(menu, anim["InfoOverlay_Leave"].length);
		}
		else
		{
			Destroy(menu);
		}
	}

	private bool StillValid()
	{
		if (!TargetingStyle.UsesPapers || m_Battle == null || m_Battle.IsBattleEnded())
		{
			return false;
		}
		switch (m_Mode)
		{
		case Mode.Bird:
			return m_Bird != null && m_Bird.CanTakePaperCommand();
		case Mode.Consumable:
			return m_Consumable != null && m_Consumable.gameObject.activeInHierarchy && m_Battle.m_BattleUI != null && m_Battle.m_BattleUI.ConsumableBarOpen;
		case Mode.Rage:
			return m_Rage != null && m_Rage.IsRageReady;
		case Mode.DragPick:
			return m_Bird != null && m_Bird.CanTakePaperCommand() && m_PickTarget != null && m_PickTarget.GetModel() != null && m_PickTarget.GetModel().IsParticipating;
		}
		return false;
	}

	private bool IsMenuLocked()
	{
		return m_Battle == null || m_Battle.m_LockControlHUDs || Time.timeScale < 0.01f;
	}

	// a combatant's tap-and-hold info is up
	private bool AnyTapping()
	{
		foreach (var combatant in m_Battle.Model.m_CombatantsByInitiative)
		{
			var view = combatant != null ? combatant.CombatantView as CharacterControllerBattleGround : null;
			if (view != null && view.m_IsTapping)
			{
				return true;
			}
		}
		return false;
	}

	// ---- UI root ----

	private void EnsureRoot()
	{
		if (m_Root != null)
		{
			return;
		}
		var ui = m_Battle.m_BattleUI;
		var uiRoot = ui != null ? NGUITools.FindInParents<UIRoot>(ui.gameObject) : null;
		if (uiRoot == null && UIRoot.list.Count > 0)
		{
			uiRoot = UIRoot.list[0];
		}
		m_Root = new GameObject("PaperTargeting");
		m_Root.layer = ui != null ? ui.gameObject.layer : (uiRoot != null ? uiRoot.gameObject.layer : 0);
		if (uiRoot != null)
		{
			m_Root.transform.parent = uiRoot.transform;
		}
		m_Root.transform.localPosition = Vector3.zero;
		m_Root.transform.localRotation = Quaternion.identity;
		m_Root.transform.localScale = Vector3.one;
		m_Panel = m_Root.AddComponent<UIPanel>();
		m_Panel.depth = PanelDepth;
		m_UiCamera = NGUITools.FindCameraForLayer(m_Root.layer) ?? m_Battle.m_InterfaceCamera;
		m_StripTexture = Resources.Load<Texture2D>("UI/PaperStrip");
		m_StripSolidTexture = Resources.Load<Texture2D>("UI/PaperStripSolid") ?? m_StripTexture;
	}

	private Camera SceneryCamera()
	{
		return BirdUnlockSequence.SceneryCamera() ?? m_Battle.m_SceneryCamera;
	}

	private Vector3 WorldToUi(Vector3 world)
	{
		var cam = SceneryCamera();
		if (cam == null || m_UiCamera == null)
		{
			return Vector3.zero;
		}
		var screen = cam.WorldToScreenPoint(world);
		var ui = m_UiCamera.ScreenToWorldPoint(new Vector3(screen.x, screen.y, 0f));
		var local = m_Root.transform.InverseTransformPoint(ui);
		local.z = 0f;
		return local;
	}

	private Rect ScreenRect(UIWidget widget)
	{
		var corners = widget.worldCorners;
		var a = m_UiCamera.WorldToScreenPoint(corners[0]);
		var b = m_UiCamera.WorldToScreenPoint(corners[2]);
		return Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y));
	}

	// ---- papers ----

	private CharacterOverlay GetCharacterOverlay()
	{
		var core = DIContainerInfrastructure.GetCoreStateMgr();
		return core != null && core.m_InfoOverlays != null ? core.m_InfoOverlays.m_CharacterOverlay : null;
	}

	private void EnsurePrototypes()
	{
		m_PrototypeBlinds.RemoveAll(b => b == null);
		if (m_PrototypeBlinds.Count > 0)
		{
			return;
		}
		var overlay = GetCharacterOverlay();
		if (overlay == null)
		{
			return;
		}
		if (m_Prototypes == null)
		{
			// kept on the battle manager (the UI root may not be known yet at set-up); copies are made into the UI later
			var go = new GameObject("PaperPrototypes");
			go.transform.SetParent(transform, false);
			// inactive: the copies don't run or draw
			go.SetActive(false);
			m_Prototypes = go.transform;
		}
		foreach (var blind in overlay.GetComponentsInChildren<SkillBlind>(true).Where(b => b.Plate != null && b.NameLabel != null).OrderByDescending(b => b.transform.localPosition.y))
		{
			var copy = Instantiate(blind.gameObject, m_Prototypes, false);
			copy.name = blind.name;
			var copyBlind = copy.GetComponent<SkillBlind>();
			// nothing left over from whoever the overlay last showed
			AmmoUI.ClearSkillPlate(copyBlind.Plate.cachedTransform.parent);
			m_PrototypeBlinds.Add(copyBlind);
		}
	}

	private SkillBlind GetTemplateBlind(int index)
	{
		EnsurePrototypes();
		if (m_PrototypeBlinds.Count > 0)
		{
			return m_PrototypeBlinds[Mathf.Min(index, m_PrototypeBlinds.Count - 1)];
		}
		var overlays = DIContainerInfrastructure.GetCoreStateMgr() != null ? DIContainerInfrastructure.GetCoreStateMgr().m_InfoOverlays : null;
		if (overlays == null || overlays.m_CharacterOverlay == null)
		{
			return null;
		}
		var blinds = overlays.m_CharacterOverlay.GetComponentsInChildren<SkillBlind>(true).Where(b => b.Plate != null && b.NameLabel != null).OrderByDescending(b => b.transform.localPosition.y).ToList();
		return blinds.Count == 0 ? null : blinds[Mathf.Min(index, blinds.Count - 1)];
	}

	private void BuildPapers()
	{
		var menu = new GameObject("PaperMenu");
		menu.layer = m_Root.layer;
		menu.transform.SetParent(m_Root.transform, false);
		m_Menu = menu.transform;
		var content = new GameObject("Animation");
		content.layer = m_Root.layer;
		content.transform.SetParent(m_Menu, false);
		m_MenuContent = content.transform;
		m_MenuContent.localScale = new Vector3(0.001f, 0.001f, 1f);
		var overlay = GetCharacterOverlay();
		var overlayAnim = overlay != null ? overlay.GetComponent<Animation>() : null;
		var anim = menu.AddComponent<Animation>();
		anim.playAutomatically = false;
		foreach (var clipName in new[] { "InfoOverlay_Enter", "InfoOverlay_Leave" })
		{
			var state = overlayAnim != null ? overlayAnim[clipName] : null;
			if (state != null && state.clip != null)
			{
				anim.AddClip(state.clip, clipName);
			}
		}
		if (anim["InfoOverlay_Enter"] != null)
		{
			anim.Play("InfoOverlay_Enter");
		}
		m_MenuOpenedAt = Time.unscaledTime;
		var model = m_Bird.GetModel();
		var slot = 0;
		foreach (var entry in m_Mode == Mode.DragPick && m_PickMoves != null ? m_PickMoves : PaperMoves(model))
		{
			var paper = BuildPaper(entry.Value, entry.Key, slot);
			if (paper != null)
			{
				m_Papers.Add(paper);
				slot++;
			}
		}
		// the X of the game's close button, without the button (Resources/UI/PaperTargeting_Close)
		var closeGo = new GameObject("PaperClose");
		closeGo.layer = m_Root.layer;
		closeGo.transform.parent = m_MenuContent;
		closeGo.transform.localScale = Vector3.one;
		closeGo.transform.localRotation = Quaternion.identity;
		m_Close = closeGo.AddComponent<UITexture>();
		m_Close.mainTexture = Resources.Load<Texture2D>("UI/PaperTargeting_Close");
		m_Close.width = CloseSize;
		m_Close.height = CloseSize;
		m_Close.depth = 5;
	}

	// The moves a combatant's papers offer, each with its slot (0 attack, 1 support, 2 rage). A Bacon Draft pig on the
	// player's side lists every attack it has (GetSkill(0) is only the one its AI rolled); the picked paper's attack
	// becomes its attack for the turn (ClickItem -> ChooseAttack).
	private static List<KeyValuePair<int, SkillBattleDataBase>> PaperMoves(ICombatant model)
	{
		var moves = new List<KeyValuePair<int, SkillBattleDataBase>>();
		var draftPig = model as BaconDraftPigCombatant;
		if (draftPig != null && draftPig.IsPlayerSide)
		{
			foreach (var attack in draftPig.Attacks)
			{
				moves.Add(new KeyValuePair<int, SkillBattleDataBase>(0, attack));
			}
			if (draftPig.SupportSkill != null)
			{
				moves.Add(new KeyValuePair<int, SkillBattleDataBase>(1, draftPig.SupportSkill));
			}
			return moves;
		}
		for (var i = 0; i < 3; i++)
		{
			var skill = model.GetSkill(i);
			if (skill != null)
			{
				moves.Add(new KeyValuePair<int, SkillBattleDataBase>(i, skill));
			}
		}
		return moves;
	}

	private Paper BuildPaper(SkillBattleDataBase skill, int skillSlot, int index)
	{
		var template = GetTemplateBlind(skillSlot);
		if (template == null)
		{
			return null;
		}
		var root = new GameObject("Paper_" + skillSlot).transform;
		root.gameObject.layer = m_Root.layer;
		root.parent = m_MenuContent;
		root.localPosition = Vector3.zero;
		root.localRotation = Quaternion.identity;
		root.localScale = Vector3.one;
		var panel = root.gameObject.AddComponent<UIPanel>();
		panel.depth = PanelDepth + 1 + index;
		var copy = Instantiate(template.gameObject);
		copy.name = "Strip";
		copy.transform.parent = root;
		copy.transform.localPosition = Vector3.zero;
		copy.transform.localRotation = Quaternion.identity;
		copy.transform.localScale = Vector3.one;
		NGUITools.SetLayer(copy, m_Root.layer);
		copy.SetActive(true);
		var blind = copy.GetComponent<SkillBlind>();
		var plate = blind.Plate;
		var label = blind.NameLabel;
		var header = plate.cachedTransform.parent;
		// The strip is pinned at its left end so it grows / shrinks to the right; the name follows the left end.
		var platePos = plate.cachedTransform.localPosition;
		var left = platePos.x - plate.pivotOffset.x * plate.width;
		plate.rawPivot = UIWidget.Pivot.Left;
		plate.cachedTransform.localPosition = new Vector3(left, platePos.y + (0.5f - plate.pivotOffset.y) * plate.height, platePos.z);
		var labelPos = label.cachedTransform.localPosition;
		label.cachedTransform.localPosition = new Vector3(left + PaperPadLeft, labelPos.y, labelPos.z);
		blind.ShowSkillOverlay(skill, m_Bird.GetModel(), false);
		// only the name strip: no icon, description or charge bar
		HideUnlessHeader(blind.SkillIconRoot, header);
		if (blind.PerkBackgroundRoot != null)
		{
			blind.PerkBackgroundRoot.SetActive(false);
		}
		if (blind.ChargeProgressTemplate != null)
		{
			blind.ChargeProgressTemplate.SetActive(false);
		}
		foreach (Transform child in copy.transform)
		{
			if (child != header)
			{
				child.gameObject.SetActive(false);
			}
		}
		// the strip's left middle at the paper's origin
		var anchor = root.InverseTransformPoint(header.TransformPoint(new Vector3(left, plate.cachedTransform.localPosition.y, 0f)));
		copy.transform.localPosition = new Vector3(-anchor.x, -anchor.y, 0f);
		var paper = new Paper
		{
			Slot = skillSlot,
			Skill = skill,
			Root = root,
			Panel = panel,
			Plate = plate,
			Label = label,
			Header = header,
			PlateLeft = left,
			FullWidth = plate.width
		};
		// The rectangles (plate, ammo / rage fills) keep working for their bars but are drawn as paper instead: they
		// move into a hidden panel (same frame) and PaperShapes copy their colour and extent every frame.
		var hidden = new GameObject("HiddenRectangles");
		hidden.layer = header.gameObject.layer;
		hidden.transform.SetParent(header, false);
		var hiddenPanel = hidden.AddComponent<UIPanel>();
		hiddenPanel.depth = panel.depth;
		hiddenPanel.alpha = 0f;
		plate.cachedTransform.SetParent(hidden.transform, false);
		foreach (var fillName in new[] { "AmmoFill", RagePlateBar.FillName })
		{
			var fill = header.Find(fillName);
			var sprite = fill != null ? fill.GetComponent<UISprite>() : null;
			if (sprite != null)
			{
				fill.SetParent(hidden.transform, false);
				paper.Fills.Add(sprite);
			}
		}
		paper.Outline = new PaperShape(header, m_StripSolidTexture, plate.depth - 4, "PaperOutline");
		paper.Base = new PaperShape(header, m_StripTexture, plate.depth - 3, "PaperBase");
		foreach (var fill in paper.Fills)
		{
			paper.FillShapes.Add(new PaperShape(header, m_StripTexture, plate.depth - 2, "PaperFill"));
		}
		paper.Tag = header.Find(AmmoUI.SkillTagName);
		if (paper.Tag != null)
		{
			paper.TagFullX = paper.Tag.localPosition.x;
		}
		paper.CompactWidth = CompactWidthOf(paper);
		paper.Width = paper.CompactWidth;
		ApplyWidth(paper);
		return paper;
	}

	private static int CompactWidthOf(Paper paper)
	{
		var tagWidth = 0f;
		if (paper.Tag != null && paper.Tag.gameObject.activeInHierarchy)
		{
			tagWidth = NGUIMath.CalculateRelativeWidgetBounds(paper.Tag, paper.Tag).size.x + 8f;
		}
		return Mathf.Min(paper.FullWidth, Mathf.CeilToInt(PaperPadLeft + paper.Label.printedSize.x + PaperPadRight + tagWidth));
	}

	private static void HideUnlessHeader(GameObject go, Transform header)
	{
		if (go == null)
		{
			return;
		}
		// the widget's holder, unless that is the strip itself
		var t = go.transform;
		var target = t.parent != null && t.parent != header && t.parent.parent == header ? t.parent : t;
		target.gameObject.SetActive(false);
	}

	private void ApplyWidth(Paper paper)
	{
		var w = Mathf.Max(4, Mathf.RoundToInt(paper.Width));
		if (paper.Plate.width != w)
		{
			paper.Plate.width = w;
			var bar = paper.Header.GetComponent<AmmoPlateBar>();
			if (bar != null)
			{
				bar.Refresh();
			}
			var dots = paper.Header.GetComponentInChildren<AmmoChargeDots>(true);
			if (dots != null)
			{
				dots.SetPlateWidth(w);
			}
		}
		if (paper.Tag != null)
		{
			var p = paper.Tag.localPosition;
			paper.Tag.localPosition = new Vector3(paper.TagFullX + (w - paper.FullWidth), p.y, p.z);
		}
	}

	private static Color StripTint(Color color)
	{
		return new Color(Mathf.Clamp01(color.r / StripWhite), Mathf.Clamp01(color.g / StripWhite), Mathf.Clamp01(color.b / StripWhite), color.a);
	}

	// the paper shapes follow the (hidden) rectangles
	private void DrawPaper(Paper paper, bool selected, float outlineGrow)
	{
		var plate = paper.Plate;
		var w = plate.width;
		var h = plate.height + StripExtraHeight;
		var y = plate.cachedTransform.localPosition.y;
		paper.Base.Set(paper.PlateLeft, y, w, h, StripTint(plate.color), w, true);
		for (var i = 0; i < paper.Fills.Count; i++)
		{
			var fill = paper.Fills[i];
			var on = fill != null && fill.enabled && fill.gameObject.activeSelf;
			paper.FillShapes[i].Set(paper.PlateLeft, y, w, h, on ? StripTint(fill.color) : Color.clear, on ? fill.width : 0f, on);
		}
		// blue only behind the paper
		paper.Outline.Set(paper.PlateLeft - outlineGrow, y, w + 2f * outlineGrow, h + 2f * outlineGrow, SelectedOutlineColor, float.MaxValue, selected);
	}

	private bool IsPaperUsable(Paper paper)
	{
		var model = m_Bird.GetModel();
		if (m_Mode == Mode.DragPick)
		{
			// the target is already picked: attacks that can't hit it are faded
			return m_PickTarget != null && m_Bird.IsAttackUsableOn(paper.Skill, m_PickTarget.GetModel());
		}
		if (paper.Slot == 2)
		{
			var rage = RageMeter();
			return rage != null && rage.CanUseRageOn(model);
		}
		return Ammo.CanAfford(model, paper.Skill);
	}

	private RageMeterController RageMeter()
	{
		return m_Battle.m_BattleUI != null ? m_Battle.m_BattleUI.m_RageMeter : null;
	}

	private void LayoutPapers(float dt)
	{
		var picking = m_Mode == Mode.DragPick;
		// the menu grows from the papers' left middle beside the bird, or (picking a move) from above the target's head
		m_Menu.localPosition = WorldToUi(m_PaperAnchorWorld) + (picking ? new Vector3(0f, PickGapAboveTarget, 0f) : new Vector3(PaperGapFromBird, 0f, 0f));
		var menuAnim = m_Menu.GetComponent<Animation>();
		if (menuAnim == null || menuAnim["InfoOverlay_Enter"] == null)
		{
			var t = Mathf.Clamp01((Time.unscaledTime - m_MenuOpenedAt) / MenuFallbackDuration);
			m_MenuContent.localScale = new Vector3(Mathf.Max(0.001f, t), Mathf.Max(0.001f, t), 1f);
		}
		var anchor = Vector3.zero;
		var top = anchor.y + (m_Papers.Count - 1) * 0.5f * PaperSpacing;
		if (picking)
		{
			// stacked upwards from the anchor, centred over the target on the widest squeezed paper
			var widest = 0;
			foreach (var p in m_Papers)
			{
				widest = Mathf.Max(widest, p.CompactWidth);
			}
			anchor = new Vector3(-widest * 0.5f, 0f, 0f);
			top = PaperSpacing * 0.5f + (m_Papers.Count - 1) * PaperSpacing;
		}
		for (var i = 0; i < m_Papers.Count; i++)
		{
			var paper = m_Papers[i];
			paper.Usable = IsPaperUsable(paper);
			// the name or ammo tag may change (ammo count): the squeezed length follows
			paper.CompactWidth = CompactWidthOf(paper);
			paper.Root.localPosition = new Vector3(anchor.x, top - i * PaperSpacing, 0f);
			var hovered = m_Over == i;
			var selected = m_Selected == i;
			var target = hovered && !selected ? Mathf.Min(paper.FullWidth, Mathf.CeilToInt(paper.CompactWidth * HoverWidthFactor)) : paper.CompactWidth;
			paper.Width = Mathf.Lerp(paper.Width, target, 1f - Mathf.Exp(-WidthSharpness * dt));
			if (Mathf.Abs(paper.Width - target) < 0.5f)
			{
				paper.Width = target;
			}
			ApplyWidth(paper);
			var pulse = 0.5f - 0.5f * Mathf.Cos((Time.unscaledTime - m_SelectedAt) * OutlinePulseSpeed);
			DrawPaper(paper, selected, Mathf.Lerp(OutlineGrowMin, OutlineGrowMax, pulse));
			var alpha = paper.Usable ? 1f : UnusableAlpha;
			if (m_Selected >= 0 && !selected && !hovered)
			{
				alpha *= FadedAlpha;
			}
			paper.Panel.alpha = alpha;
		}
		if (m_Close != null)
		{
			m_Close.cachedTransform.localPosition = new Vector3(anchor.x + CloseSize * 0.5f, top + PaperSpacing * 0.5f + CloseSize * 0.5f, 0f);
		}
	}

	private int ItemUnderPointer()
	{
		if ((m_Mode != Mode.Bird && m_Mode != Mode.DragPick) || m_UiCamera == null)
		{
			return OverNothing;
		}
		Vector2 pointer = Input.mousePosition;
		if (m_Close != null && ScreenRect(m_Close).Contains(pointer))
		{
			return OverClose;
		}
		for (var i = 0; i < m_Papers.Count; i++)
		{
			// a hovered paper keeps its full length under the pointer
			if (ScreenRect(m_Papers[i].Plate).Contains(pointer))
			{
				return i;
			}
		}
		return OverNothing;
	}

	private void ClickItem(int item)
	{
		if (item == OverClose)
		{
			Close();
			return;
		}
		if (item < 0 || item >= m_Papers.Count)
		{
			return;
		}
		var paper = m_Papers[item];
		if (!paper.Usable)
		{
			return;
		}
		if (m_Mode == Mode.DragPick)
		{
			// the target is already picked: the move goes off at once
			var pickPig = m_Bird.GetModel() as BaconDraftPigCombatant;
			if (pickPig != null && paper.Slot == 0)
			{
				pickPig.ChooseAttack(paper.Skill);
			}
			if (m_Bird.CommandPaperMove(m_PickTarget))
			{
				m_PreviewShown = false;
				Close();
			}
			return;
		}
		if (paper.Slot == 2)
		{
			var rage = RageMeter();
			if (rage != null && rage.UseRageOn(m_Bird.GetModel()))
			{
				m_PreviewShown = false;
				Close();
			}
			return;
		}
		m_Selected = m_Selected == item ? -1 : item;
		m_SelectedAt = Time.unscaledTime;
		// a draft pig's picked attack is the one it uses (targets and the move given follow GetSkill(0))
		var draftPig = m_Bird.GetModel() as BaconDraftPigCombatant;
		if (m_Selected >= 0 && paper.Slot == 0 && draftPig != null)
		{
			draftPig.ChooseAttack(paper.Skill);
		}
	}

	// ---- reticles ----

	private List<CharacterControllerBattleGroundBase> CurrentTargets()
	{
		var result = new List<CharacterControllerBattleGroundBase>();
		if (m_Mode == Mode.Bird && (m_Selected < 0 || m_Selected >= m_Papers.Count || m_Papers[m_Selected].Slot > 1))
		{
			return result;
		}
		foreach (var combatant in m_Battle.Model.m_CombatantsByInitiative)
		{
			var view = combatant != null ? combatant.CombatantView : null;
			if (view == null)
			{
				continue;
			}
			bool ok;
			switch (m_Mode)
			{
			case Mode.Bird:
				ok = m_Bird.IsValidPaperTarget(view, m_Papers[m_Selected].Slot);
				break;
			case Mode.Consumable:
				ok = m_Consumable.CanUseOn(view);
				break;
			case Mode.Rage:
				ok = m_Rage.CanUseRageOn(combatant);
				break;
			default:
				ok = false;
				break;
			}
			if (ok)
			{
				result.Add(view);
			}
		}
		return result;
	}

	private void SyncReticles(List<CharacterControllerBattleGroundBase> targets)
	{
		for (var i = m_Reticles.Count - 1; i >= 0; i--)
		{
			if (!targets.Contains(m_Reticles[i].Target))
			{
				DestroyReticle(m_Reticles[i]);
				m_Reticles.RemoveAt(i);
			}
		}
		foreach (var target in targets)
		{
			if (m_Reticles.Any(r => r.Target == target))
			{
				continue;
			}
			var reticle = BuildReticle(target);
			if (reticle != null)
			{
				m_Reticles.Add(reticle);
			}
		}
	}

	private static void DestroyReticle(Reticle reticle)
	{
		if (reticle.Root != null)
		{
			Destroy(reticle.Root);
		}
		if (reticle.Material != null)
		{
			Destroy(reticle.Material);
		}
	}

	// Any bird's ring HUD: its marker gives the ring's frame (tilt, scale) and its material the ring's look.
	private CharacterControlHUD AnyRingHud()
	{
		if (m_Bird != null && m_Bird.GetControlHUD() != null)
		{
			return m_Bird.GetControlHUD();
		}
		foreach (var combatant in m_Battle.Model.m_CombatantsByInitiative)
		{
			var hud = combatant != null && combatant.CombatantView != null ? combatant.CombatantView.GetControlHUD() : null;
			if (hud != null && hud.Marker != null && hud.BaseMaterial != null)
			{
				return hud;
			}
		}
		return null;
	}

	private Reticle BuildReticle(CharacterControllerBattleGroundBase target)
	{
		var hud = AnyRingHud();
		if (hud == null || hud.Marker == null || hud.BaseMaterial == null)
		{
			return null;
		}
		if (s_WedgeMesh == null)
		{
			s_WedgeMesh = CharacterControlHUD.BuildWedgeMesh(WedgeInnerHalf, WedgeOuterHalf, WedgeLength);
		}
		var marker = hud.Marker;
		var root = new GameObject("PaperReticle");
		root.layer = marker.gameObject.layer;
		// Not under the battle area: its (and the ring marker's) non-uniform scale would squash a reticle turned to face
		// the camera. A uniform scale (the marker's largest axis) to start; PlaceReticle then sizes it on screen.
		root.transform.SetParent(null, false);
		if (m_Battle.gameObject.scene.IsValid() && root.scene != m_Battle.gameObject.scene)
		{
			UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(root, m_Battle.gameObject.scene);
		}
		var markerScale = marker.lossyScale;
		root.transform.localScale = Vector3.one * Mathf.Max(Mathf.Abs(markerScale.x), Mathf.Abs(markerScale.y), Mathf.Abs(markerScale.z));
		var content = new GameObject("Content").transform;
		content.gameObject.layer = root.layer;
		content.SetParent(root.transform, false);
		content.localPosition = CharacterControlHUD.MarkerFaceOffset;
		var spin = new GameObject("Spin").transform;
		spin.gameObject.layer = root.layer;
		spin.SetParent(content, false);
		var material = new Material(hud.BaseMaterial);
		material.name = "PaperReticle";
		material.color = NeutralColor;
		var reticle = new Reticle { Target = target, Root = root, Content = content, Spin = spin, Wedges = new Transform[4], Material = material };
		reticle.BodyWorld = target.m_AssetController != null ? target.m_AssetController.BodyCenter.position : target.transform.position;
		PlaceReticle(reticle);
		for (var k = 0; k < 4; k++)
		{
			var go = new GameObject("Wedge_" + k);
			go.layer = root.layer;
			go.transform.SetParent(spin, false);
			go.AddComponent<MeshFilter>().sharedMesh = s_WedgeMesh;
			go.AddComponent<MeshRenderer>().sharedMaterial = material;
			reticle.Wedges[k] = go.transform;
		}
		return reticle;
	}

	private Color HoverColor()
	{
		switch (m_Mode)
		{
		case Mode.Bird:
			if (m_Selected < 0 || m_Selected >= m_Papers.Count)
			{
				return NeutralColor;
			}
			return m_Papers[m_Selected].Slot == 0 ? AttackColor : SupportColor;
		case Mode.Rage:
		{
			var skill = m_Hovered != null ? m_Hovered.GetModel().GetSkill(2) : null;
			return skill != null && skill.Model.Balancing.TargetType == SkillTargetTypes.Attack ? AttackColor : SupportColor;
		}
		default:
			return SupportColor;
		}
	}

	private GlowState HoverGlow()
	{
		if (m_Mode == Mode.Bird && m_Selected >= 0 && m_Selected < m_Papers.Count)
		{
			return m_Papers[m_Selected].Slot == 0 ? GlowState.Attack : GlowState.Support;
		}
		if (m_Mode == Mode.DragPick && m_PickMoves != null && m_PickMoves.Count > 0)
		{
			return m_PickMoves[0].Key == 0 ? GlowState.Attack : GlowState.Support;
		}
		return GlowState.Neutral;
	}

	private void UpdateReticles(float dt)
	{
		var hoverColor = HoverColor();
		foreach (var reticle in m_Reticles)
		{
			if (reticle.Target == null || reticle.Root == null)
			{
				continue;
			}
			if (!reticle.Root.activeSelf)
			{
				reticle.Root.SetActive(true);
			}
			var active = reticle.Target == m_Hovered || m_AlsoAffected.Contains(reticle.Target);
			if (active)
			{
				// small steps, so a long frame can't make the spring blow up
				var steps = Mathf.Max(1, Mathf.CeilToInt(dt / (1f / 120f)));
				var step = dt / steps;
				for (var n = 0; n < steps; n++)
				{
					reticle.GapVelocity += (GapSpringStiffness * (GapHover - reticle.Gap) - GapSpringDamping * reticle.GapVelocity) * step;
					reticle.Gap += reticle.GapVelocity * step;
				}
			}
			else
			{
				reticle.GapVelocity = 0f;
				reticle.Gap = Mathf.Lerp(reticle.Gap, GapIdle, 1f - Mathf.Exp(-10f * dt));
			}
			reticle.Speed = Mathf.Lerp(reticle.Speed, active ? SpinHover : SpinIdle, 1f - Mathf.Exp(-6f * dt));
			reticle.Angle = (reticle.Angle + reticle.Speed * dt) % 360f;
			// follows the target (walking back from its focus position, in the air mid-cheer, ...)
			reticle.BodyWorld = reticle.Target.m_AssetController != null ? reticle.Target.m_AssetController.BodyCenter.position : reticle.Target.transform.position;
			PlaceReticle(reticle);
			reticle.Spin.localRotation = Quaternion.Euler(0f, reticle.Angle, 0f);
			for (var w = 0; w < 4; w++)
			{
				var angle = 45f + 90f * w;
				var rad = angle * Mathf.Deg2Rad;
				// the wedge's narrow end (local x 0) towards the centre, its wide end outwards along the diagonal
				reticle.Wedges[w].localPosition = new Vector3(Mathf.Cos(rad), 0f, Mathf.Sin(rad)) * reticle.Gap;
				reticle.Wedges[w].localRotation = Quaternion.Euler(0f, -angle, 0f);
			}
			reticle.Material.color = active ? hoverColor : NeutralColor;
		}
	}

	// Upright over the target: the wedges' plane (the marker frame's xz) faces the camera, tipped back by ReticleTilt
	private void PlaceReticle(Reticle reticle)
	{
		var cam = SceneryCamera();
		if (cam == null)
		{
			return;
		}
		var camPos = cam.transform.position;
		reticle.Root.transform.rotation = cam.transform.rotation * Quaternion.Euler(-90f + ReticleTilt, 0f, 0f);
		reticle.Root.transform.position = camPos + (reticle.BodyWorld - camPos) * (1f - ReticleTowardsCamera);
		// the content sits off the root by the marker's face offset; keep the wedges' centre on the body
		reticle.Root.transform.position -= reticle.Content.position - reticle.Root.transform.position;
		// the same size on screen for every target (scaled until the resting reach measures ReticleScreenRadius)
		Vector2 centre = cam.WorldToScreenPoint(reticle.Content.position);
		Vector2 edge = cam.WorldToScreenPoint(reticle.Content.TransformPoint(new Vector3(GapIdle + WedgeLength, 0f, 0f)));
		var measured = Vector2.Distance(centre, edge);
		var wanted = ReticleScreenRadius * Screen.height / 720f;
		if (measured > 0.01f)
		{
			reticle.Root.transform.localScale *= wanted / measured;
		}
	}

	private void HideReticles()
	{
		foreach (var reticle in m_Reticles)
		{
			if (reticle.Root != null && reticle.Root.activeSelf)
			{
				reticle.Root.SetActive(false);
			}
		}
	}

	// The target under the pointer: its body, or the reticle at its feet
	private CharacterControllerBattleGroundBase TargetUnderPointer()
	{
		var cam = SceneryCamera();
		if (cam == null || m_Reticles.Count == 0)
		{
			return null;
		}
		RaycastHit hit;
		if (Physics.Raycast(cam.ScreenPointToRay(Input.mousePosition), out hit, 10000f, (1 << LayerMask.NameToLayer("TutorialScenery")) | (1 << LayerMask.NameToLayer("Scenery"))))
		{
			var view = hit.transform.GetComponent<CharacterControllerBattleGroundBase>() ?? hit.transform.GetComponentInParent<CharacterControllerBattleGroundBase>();
			if (view != null && m_Reticles.Any(r => r.Target == view))
			{
				return view;
			}
		}
		Vector2 pointer = Input.mousePosition;
		CharacterControllerBattleGroundBase best = null;
		var bestDistance = float.MaxValue;
		foreach (var reticle in m_Reticles)
		{
			if (reticle.Content == null)
			{
				continue;
			}
			Vector2 centre = cam.WorldToScreenPoint(reticle.Content.position);
			Vector2 edge = cam.WorldToScreenPoint(reticle.Content.TransformPoint(new Vector3(GapHover + WedgeLength, 0f, 0f)));
			var distance = Vector2.Distance(pointer, centre);
			if (distance <= Vector2.Distance(centre, edge) && distance < bestDistance)
			{
				best = reticle.Target;
				bestDistance = distance;
			}
		}
		return best;
	}

	private void SetHovered(CharacterControllerBattleGroundBase hovered)
	{
		if (hovered == m_Hovered)
		{
			return;
		}
		m_Hovered = hovered;
		m_AlsoAffected.Clear();
		var glow = m_Battle != null ? m_Battle.m_CurrentGlow : null;
		if (hovered == null)
		{
			if (m_GlowShown && glow != null)
			{
				var anim = glow.GetComponent<Animation>();
				if (anim != null && anim["CharacterSelectionGlow_Hide"] != null)
				{
					anim.Play("CharacterSelectionGlow_Hide");
					m_GlowHideAt = Time.unscaledTime + anim["CharacterSelectionGlow_Hide"].length;
				}
				else
				{
					glow.gameObject.SetActive(false);
				}
			}
			m_GlowShown = false;
			return;
		}
		if (glow != null)
		{
			m_GlowHideAt = -1f;
			glow.gameObject.SetActive(true);
			var anim = glow.GetComponent<Animation>();
			if (anim != null)
			{
				anim.Play("CharacterSelectionGlow_Show");
			}
			glow.SetStateColor(HoverGlow());
			m_GlowShown = true;
		}
		// Others the move is sure to affect spread out too
		if (m_Mode == Mode.Bird && m_Selected >= 0)
		{
			try
			{
				var ctx = HealthPreviewCalculator.PredictAll(m_Battle.Model, m_Bird.GetModel(), m_Papers[m_Selected].Skill, hovered.GetModel(), false);
				foreach (var pair in ctx.Forecasts)
				{
					if (pair.Key == null || pair.Key == hovered.GetModel() || pair.Value == null || !pair.Value.Changes.Any(c => c.Guaranteed))
					{
						continue;
					}
					var view = pair.Key.CombatantView;
					if (view != null && m_Reticles.Any(r => r.Target == view))
					{
						m_AlsoAffected.Add(view);
					}
				}
			}
			catch (Exception e)
			{
				Debug.LogWarning("[PaperTargeting] " + e.Message);
			}
		}
		else if (m_Mode == Mode.Consumable && m_Consumable != null && m_Consumable.HealsEveryone)
		{
			foreach (var reticle in m_Reticles)
			{
				if (reticle.Target != hovered)
				{
					m_AlsoAffected.Add(reticle.Target);
				}
			}
		}
	}

	private void PlaceGlow()
	{
		var glow = m_Battle.m_CurrentGlow;
		if (glow == null)
		{
			return;
		}
		if (m_GlowHideAt > 0f && Time.unscaledTime >= m_GlowHideAt)
		{
			m_GlowHideAt = -1f;
			glow.gameObject.SetActive(false);
		}
		if (m_Hovered == null || !m_GlowShown)
		{
			return;
		}
		var size = 1f;
		switch (m_Hovered.GetModel().CharacterModel.CharacterSize)
		{
		case CharacterSizeType.Boss:
			size = DIContainerLogic.GetVisualEffectsBalancing().EffectSizeFactorBoss;
			break;
		case CharacterSizeType.Large:
			size = DIContainerLogic.GetVisualEffectsBalancing().EffectSizeFactorLarge;
			break;
		case CharacterSizeType.Medium:
			size = DIContainerLogic.GetVisualEffectsBalancing().EffectSizeFactorMedium;
			break;
		case CharacterSizeType.Small:
			size = DIContainerLogic.GetVisualEffectsBalancing().EffectSizeFactorSmall;
			break;
		}
		glow.transform.localScale = m_Hovered.transform.localScale * size / m_Hovered.GetModel().CharacterModel.Scale;
		glow.transform.position = m_Hovered.m_AssetController.BodyCenter.position;
	}

	// Hovering a target = a drag held over it: the health bars preview the move (or potion / rage)
	private void UpdatePreview()
	{
		var shown = false;
		if (m_Mode == Mode.DragPick)
		{
			// the hovered paper's move on the picked target
			if (m_Over >= 0 && m_Over < m_Papers.Count && m_PickTarget != null)
			{
				HealthPreviewDirector.Show(m_Battle.Model, m_Bird.GetModel(), m_Papers[m_Over].Skill, m_PickTarget.GetModel(), false);
				shown = true;
			}
		}
		else if (m_Hovered != null)
		{
			switch (m_Mode)
			{
			case Mode.Bird:
				if (m_Selected >= 0)
				{
					HealthPreviewDirector.Show(m_Battle.Model, m_Bird.GetModel(), m_Papers[m_Selected].Skill, m_Hovered.GetModel(), false);
					shown = true;
				}
				break;
			case Mode.Rage:
				m_Rage.PreviewRageFor(m_Hovered.GetModel());
				shown = true;
				break;
			case Mode.Consumable:
			{
				var skill = m_Consumable.PreviewSkill;
				if (skill != null)
				{
					HealthPreviewDirector.Show(m_Battle.Model, m_Hovered.GetModel(), skill, m_Hovered.GetModel(), false);
					shown = true;
				}
				break;
			}
			}
		}
		else if (m_Mode == Mode.Bird && m_Over >= 0 && m_Over < m_Papers.Count && m_Papers[m_Over].Slot == 2 && m_Papers[m_Over].Usable)
		{
			// hovering the rage paper shows what the rage would do
			var rage = RageMeter();
			if (rage != null)
			{
				rage.PreviewRageFor(m_Bird.GetModel());
				shown = true;
			}
		}
		if (shown)
		{
			HealthPreviewDirector.MarkHoverHeld();
		}
		if (!shown && m_PreviewShown)
		{
			HealthPreviewDirector.Clear();
		}
		m_PreviewShown = shown;
	}

	// ---- rings ----

	private void UpdateRings()
	{
		var hide = new HashSet<CharacterControlHUD>();
		foreach (var combatant in m_Battle.Model.m_CombatantsByInitiative)
		{
			var view = combatant != null ? combatant.CombatantView : null;
			var hud = view != null ? view.GetControlHUD() : null;
			if (hud == null)
			{
				continue;
			}
			if ((m_Mode == Mode.Bird && view != m_Bird) || m_Reticles.Any(r => r.Target == view))
			{
				hide.Add(hud);
			}
		}
		foreach (var hud in hide)
		{
			if (hud.gameObject.activeSelf)
			{
				hud.gameObject.SetActive(false);
				m_HiddenRings.Add(hud);
			}
		}
		RestoreRings(hide);
		if (m_PulsingRing != null)
		{
			// starts at its own size and grows first
			m_PulsingRing.transform.localScale = m_PulsingRingScale * (1f + RingPulse * Mathf.Sin((Time.unscaledTime - m_PulseStart) * RingPulseSpeed));
		}
	}

	// Brings back the rings hidden here, except those in keepHidden
	private void RestoreRings(HashSet<CharacterControlHUD> keepHidden)
	{
		foreach (var hud in m_HiddenRings.ToList())
		{
			if (keepHidden != null && keepHidden.Contains(hud))
			{
				continue;
			}
			m_HiddenRings.Remove(hud);
			if (hud == null)
			{
				continue;
			}
			var owner = m_Battle != null ? m_Battle.Model.m_CombatantsByInitiative.FirstOrDefault(c => c != null && c.CombatantView != null && c.CombatantView.GetControlHUD() == hud) : null;
			hud.gameObject.SetActive(owner != null && !owner.ActedThisTurn && owner.IsParticipating);
		}
	}

	// ---- frame ----

	private void Update()
	{
		if (m_Mode == Mode.None)
		{
			m_PressOnMenu = false;
			return;
		}
		if (!StillValid())
		{
			Close();
			return;
		}
		EnsureRoot();
		var dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
		// tap-and-hold info up, controls locked or paused: everything waits out of sight
		m_Frozen = IsMenuLocked() || AnyTapping();
		m_Panel.alpha = m_Frozen ? 0f : 1f;
		if (m_Frozen)
		{
			foreach (var paper in m_Papers)
			{
				paper.Panel.alpha = 0f;
			}
			HideReticles();
			SetHovered(null);
			UpdatePreview();
			PlaceGlow();
			m_Over = OverNothing;
			m_Pressed = OverNothing;
			m_PressOnMenu = false;
			return;
		}
		m_Over = ItemUnderPointer();
		if (Input.GetMouseButtonDown(0))
		{
			m_Pressed = m_Over;
			m_PressOnMenu = m_Over != OverNothing;
		}
		else if (!Input.GetMouseButton(0) && !Input.GetMouseButtonUp(0))
		{
			m_PressOnMenu = false;
		}
		if (Input.GetMouseButtonUp(0))
		{
			var pressed = m_Pressed;
			m_Pressed = OverNothing;
			if (pressed != OverNothing && pressed == m_Over)
			{
				ClickItem(pressed);
				if (m_Mode == Mode.None)
				{
					return;
				}
			}
		}
		if (m_Mode == Mode.Bird || m_Mode == Mode.DragPick)
		{
			LayoutPapers(dt);
		}
		SyncReticles(CurrentTargets());
		// picking a move: the target keeps its selection glow
		SetHovered(m_Mode == Mode.DragPick ? m_PickTarget : (m_Over == OverNothing ? TargetUnderPointer() : null));
		UpdateReticles(dt);
		UpdatePreview();
		PlaceGlow();
		UpdateRings();
	}
}
