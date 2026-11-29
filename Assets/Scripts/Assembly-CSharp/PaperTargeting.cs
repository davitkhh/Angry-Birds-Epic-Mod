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
// strips (SkillBlind, so colour, ammo tag / bar and rage bar come along), squeezed to fit the name and opened out to
// the strip's full length while hovered. A red X above them closes them (so does clicking the bird again). While a
// bird chooses, the other birds' rings are hidden and its own ring pulses. Clicking a paper selects it (squeezed, blue
// highlight, the other papers fade until hovered); clicking it again or the X clears that; another paper takes over.
// A selected move puts the reticle (4 wedges, TargetReticle_Wedge) over every target it may be used on, in the rings'
// blue; those targets' rings stay hidden. Hovering a reticle spreads and spins it faster in the colour the ring would
// take (red attack, green support), with the selection glow and the health preview as with a drag; targets the move
// is sure to affect as well spread and recolour too (no glow). Clicking a target gives the move, as a drag release.
// The rage paper has no targets: clicking it (when usable) empties the chili into the bird's rage like a drop.
//
// Potions (ConsumableBattleButtonController) and the rage chili (RageMeterController) still drag as before, but a
// click selects them (they grow a little; the chili plays its pick-up sound): reticles go over the birds they may go
// to, a click there uses them. Clicking them again, dragging them, or closing the potions bar drops the selection.
//
// Only one of these is open at a time. Clicks on combatants arrive through CharacterControllerBattleGround
// (OnCombatantClicked); clicks on the papers and the X are read here from the pointer (screen rects), and a press
// that started on them never reaches a combatant. King DJ's Fog Machine is not handled specially yet.
public class PaperTargeting : MonoBehaviour
{
	private enum Mode
	{
		None,
		Bird,
		Consumable,
		Rage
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

		public UISprite Outline;

		public UISprite Tint;

		public bool Usable;
	}

	private class Reticle
	{
		public CharacterControllerBattleGroundBase Target;

		public Transform Root;

		public Transform Spin;

		public UITexture[] Wedges;

		public float Gap = GapIdle;

		public float Speed = SpinIdle;

		public float Angle;
	}

	// rings' colours (CharacterControlHUD prefab: neutral, attack, support)
	public static readonly Color NeutralColor = new Color(0.2f, 0.72156864f, 0.99607843f, 1f);

	public static readonly Color AttackColor = new Color(0.9019608f, 0f, 0f, 1f);

	public static readonly Color SupportColor = new Color(0.42776775f, 0.8627451f, 0f, 1f);

	private static readonly Color SelectedOutlineColor = new Color(0.25f, 0.7f, 1f, 1f);

	private static readonly Color SelectedTintColor = new Color(0.45f, 0.8f, 1f, 0.4f);

	private const int PanelDepth = 30;

	private const float PaperPadLeft = 16f;

	private const float PaperPadRight = 18f;

	private const float PaperSpacing = 52f;

	private const float PaperGapFromBird = 20f;

	private const float WidthSharpness = 14f;

	private const float FadedAlpha = 0.55f;

	private const float UnusableAlpha = 0.5f;

	private const int OutlineGrow = 4;

	private const int CloseSize = 46;

	private const float RingPulse = 0.18f;

	private const float RingPulseSpeed = 5f;

	private const int WedgeSize = 40;

	private const float GapIdle = 12f;

	private const float GapHover = 28f;

	private const float SpinIdle = 70f;

	private const float SpinHover = 320f;

	private const int ReticleDepth = 60;

	private const int OverNothing = -1;

	private const int OverClose = -2;

	private static PaperTargeting s_Instance;

	private BattleMgrBase m_Battle;

	private Mode m_Mode;

	private CharacterControllerBattleGround m_Bird;

	private ConsumableBattleButtonController m_Consumable;

	private RageMeterController m_Rage;

	private int m_Selected = -1;

	private GameObject m_Root;

	private UIPanel m_Panel;

	private Camera m_UiCamera;

	private readonly List<Paper> m_Papers = new List<Paper>();

	private UITexture m_Close;

	private readonly List<Reticle> m_Reticles = new List<Reticle>();

	private int m_Over = OverNothing;

	private int m_Pressed = OverNothing;

	private bool m_PressOnMenu;

	private CharacterControllerBattleGroundBase m_Hovered;

	private readonly HashSet<CharacterControllerBattleGroundBase> m_AlsoAffected = new HashSet<CharacterControllerBattleGroundBase>();

	private bool m_PreviewShown;

	private bool m_GlowShown;

	private float m_GlowHideAt = -1f;

	private readonly HashSet<CharacterControlHUD> m_HiddenRings = new HashSet<CharacterControlHUD>();

	private CharacterControlHUD m_PulsingRing;

	private Vector3 m_PulsingRingScale;

	// ---- entry points ----

	// A combatant was clicked; true when the Papers style handled it (the caller then skips its own click).
	public static bool OnCombatantClicked(CharacterControllerBattleGround combatant)
	{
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
		if (m_PressOnMenu || IsMenuLocked())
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
			used = m_Bird != null && m_Bird.CommandPaperMove(target);
			break;
		case Mode.Consumable:
			HealthPreviewDirector.Clear();
			m_PreviewShown = false;
			used = m_Consumable != null && m_Consumable.UseOn(target);
			break;
		case Mode.Rage:
			used = m_Rage != null && m_Rage.UseRageOn(target.GetModel());
			// the rage's preview was committed
			m_PreviewShown = false;
			break;
		}
		if (used)
		{
			if (m_Mode == Mode.Bird)
			{
				// committed by CommandPaperMove
				m_PreviewShown = false;
			}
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
		BuildPapers();
		var ring = bird.GetControlHUD();
		if (ring != null)
		{
			m_PulsingRing = ring;
			m_PulsingRingScale = ring.transform.localScale;
		}
	}

	private void Close()
	{
		foreach (var paper in m_Papers)
		{
			if (paper.Root != null)
			{
				Destroy(paper.Root.gameObject);
			}
		}
		m_Papers.Clear();
		if (m_Close != null)
		{
			Destroy(m_Close.gameObject);
			m_Close = null;
		}
		foreach (var reticle in m_Reticles)
		{
			if (reticle.Root != null)
			{
				Destroy(reticle.Root.gameObject);
			}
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
		m_Bird = null;
		m_Consumable = null;
		m_Rage = null;
		m_Selected = -1;
		m_Over = OverNothing;
		m_Pressed = OverNothing;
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
		}
		return false;
	}

	private bool IsMenuLocked()
	{
		return m_Battle == null || m_Battle.m_LockControlHUDs || Time.timeScale < 0.01f;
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

	private SkillBlind GetTemplateBlind(int index)
	{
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
		var model = m_Bird.GetModel();
		var slot = 0;
		for (var i = 0; i < 3; i++)
		{
			var skill = model.GetSkill(i);
			if (skill == null)
			{
				continue;
			}
			var paper = BuildPaper(skill, i, slot);
			if (paper != null)
			{
				m_Papers.Add(paper);
				slot++;
			}
		}
		var closeGo = new GameObject("PaperClose");
		closeGo.layer = m_Root.layer;
		closeGo.transform.parent = m_Root.transform;
		closeGo.transform.localScale = Vector3.one;
		closeGo.transform.localRotation = Quaternion.identity;
		m_Close = closeGo.AddComponent<UITexture>();
		m_Close.mainTexture = Resources.Load<Texture2D>("UI/PaperTargeting_Close");
		m_Close.width = CloseSize;
		m_Close.height = CloseSize;
		m_Close.depth = 5;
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
		root.parent = m_Root.transform;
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
		HideUnlessHeader(blind.DescriptionLabel != null ? blind.DescriptionLabel.gameObject : null, header);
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
		paper.Tag = header.Find(AmmoUI.SkillTagName);
		var tagWidth = 0f;
		if (paper.Tag != null)
		{
			paper.TagFullX = paper.Tag.localPosition.x;
			var bounds = NGUIMath.CalculateRelativeWidgetBounds(header, paper.Tag);
			tagWidth = bounds.size.x + 8f;
		}
		paper.CompactWidth = Mathf.Min(paper.FullWidth, Mathf.CeilToInt(PaperPadLeft + label.printedSize.x + PaperPadRight + tagWidth));
		paper.Width = paper.CompactWidth;
		paper.Outline = AddPlateSprite(header, plate, "PaperSelectedOutline", SelectedOutlineColor, plate.depth - 1, OutlineGrow);
		paper.Tint = AddPlateSprite(header, plate, "PaperSelectedTint", SelectedTintColor, plate.depth + 5, 0);
		ApplyWidth(paper);
		return paper;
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

	private static UISprite AddPlateSprite(Transform header, UISprite plate, string name, Color color, int depth, int grow)
	{
		var go = new GameObject(name);
		go.layer = header.gameObject.layer;
		go.transform.parent = header;
		go.transform.localRotation = Quaternion.identity;
		go.transform.localScale = Vector3.one;
		var sprite = go.AddComponent<UISprite>();
		sprite.atlas = plate.atlas;
		sprite.spriteName = plate.spriteName;
		sprite.type = plate.type;
		sprite.rawPivot = UIWidget.Pivot.Left;
		sprite.color = color;
		sprite.depth = depth;
		sprite.height = plate.height + 2 * grow;
		var pos = plate.cachedTransform.localPosition;
		go.transform.localPosition = new Vector3(pos.x - grow, pos.y, pos.z + 0.5f);
		sprite.enabled = false;
		return sprite;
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
		paper.Outline.width = w + 2 * OutlineGrow;
		paper.Tint.width = w;
	}

	private bool IsPaperUsable(Paper paper)
	{
		var model = m_Bird.GetModel();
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
		var collider = m_Bird.m_BoxCollider;
		var body = m_Bird.m_AssetController != null ? m_Bird.m_AssetController.BodyCenter.position : m_Bird.transform.position;
		var rightWorld = collider != null ? new Vector3(collider.bounds.max.x, body.y, body.z) : body;
		var anchor = WorldToUi(rightWorld) + new Vector3(PaperGapFromBird, 0f, 0f);
		var top = anchor.y + (m_Papers.Count - 1) * 0.5f * PaperSpacing;
		for (var i = 0; i < m_Papers.Count; i++)
		{
			var paper = m_Papers[i];
			paper.Usable = IsPaperUsable(paper);
			paper.Root.localPosition = new Vector3(anchor.x, top - i * PaperSpacing, 0f);
			var hovered = m_Over == i;
			var selected = m_Selected == i;
			var target = hovered && !selected ? paper.FullWidth : paper.CompactWidth;
			paper.Width = Mathf.Lerp(paper.Width, target, 1f - Mathf.Exp(-WidthSharpness * dt));
			if (Mathf.Abs(paper.Width - target) < 0.5f)
			{
				paper.Width = target;
			}
			ApplyWidth(paper);
			paper.Outline.enabled = selected;
			paper.Tint.enabled = selected;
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
		if (m_Mode != Mode.Bird || m_UiCamera == null)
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
				if (m_Reticles[i].Root != null)
				{
					Destroy(m_Reticles[i].Root.gameObject);
				}
				m_Reticles.RemoveAt(i);
			}
		}
		foreach (var target in targets)
		{
			if (m_Reticles.Any(r => r.Target == target))
			{
				continue;
			}
			m_Reticles.Add(BuildReticle(target));
		}
	}

	private Reticle BuildReticle(CharacterControllerBattleGroundBase target)
	{
		EnsureRoot();
		var root = new GameObject("Reticle").transform;
		root.gameObject.layer = m_Root.layer;
		root.parent = m_Root.transform;
		root.localRotation = Quaternion.identity;
		var size = 1f;
		var model = target.GetModel();
		if (model != null && model.CharacterModel != null)
		{
			switch (model.CharacterModel.CharacterSize)
			{
			case CharacterSizeType.Boss:
				size = 1.6f;
				break;
			case CharacterSizeType.Large:
				size = 1.3f;
				break;
			}
		}
		root.localScale = Vector3.one * size;
		var spin = new GameObject("Spin").transform;
		spin.gameObject.layer = m_Root.layer;
		spin.parent = root;
		spin.localPosition = Vector3.zero;
		spin.localRotation = Quaternion.identity;
		spin.localScale = Vector3.one;
		var texture = Resources.Load<Texture2D>("UI/TargetReticle_Wedge");
		var reticle = new Reticle { Target = target, Root = root, Spin = spin, Wedges = new UITexture[4] };
		for (var k = 0; k < 4; k++)
		{
			var go = new GameObject("Wedge_" + k);
			go.layer = m_Root.layer;
			go.transform.parent = spin;
			go.transform.localScale = Vector3.one;
			var wedge = go.AddComponent<UITexture>();
			wedge.mainTexture = texture;
			wedge.width = WedgeSize;
			wedge.height = WedgeSize;
			wedge.depth = ReticleDepth;
			wedge.color = NeutralColor;
			reticle.Wedges[k] = wedge;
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
			var active = reticle.Target == m_Hovered || m_AlsoAffected.Contains(reticle.Target);
			var k = 1f - Mathf.Exp(-10f * dt);
			reticle.Gap = Mathf.Lerp(reticle.Gap, active ? GapHover : GapIdle, k);
			reticle.Speed = Mathf.Lerp(reticle.Speed, active ? SpinHover : SpinIdle, 1f - Mathf.Exp(-6f * dt));
			reticle.Angle = (reticle.Angle + reticle.Speed * dt) % 360f;
			var body = reticle.Target.m_AssetController != null ? reticle.Target.m_AssetController.BodyCenter.position : reticle.Target.transform.position;
			reticle.Root.localPosition = WorldToUi(body);
			reticle.Spin.localRotation = Quaternion.Euler(0f, 0f, -reticle.Angle);
			for (var w = 0; w < 4; w++)
			{
				var angle = 45f + 90f * w;
				var rad = angle * Mathf.Deg2Rad;
				var wedge = reticle.Wedges[w];
				// the texture's narrow end points along +x: turned to point at the centre
				wedge.cachedTransform.localPosition = new Vector3(Mathf.Cos(rad), Mathf.Sin(rad), 0f) * (reticle.Gap + WedgeSize * 0.5f);
				wedge.cachedTransform.localRotation = Quaternion.Euler(0f, 0f, angle + 180f);
				wedge.color = active ? hoverColor : NeutralColor;
			}
		}
	}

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
			var view = hit.transform.GetComponent<CharacterControllerBattleGroundBase>();
			if (view != null && m_Reticles.Any(r => r.Target == view))
			{
				return view;
			}
		}
		return null;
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
		if (m_Mode == Mode.Bird)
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

	private void UpdatePreview()
	{
		var shown = false;
		if (m_Hovered != null)
		{
			if (m_Mode == Mode.Bird)
			{
				HealthPreviewDirector.Show(m_Battle.Model, m_Bird.GetModel(), m_Papers[m_Selected].Skill, m_Hovered.GetModel(), false);
				shown = true;
			}
			else if (m_Mode == Mode.Rage)
			{
				m_Rage.PreviewRageFor(m_Hovered.GetModel());
				shown = true;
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
			m_PulsingRing.transform.localScale = m_PulsingRingScale * (1f + RingPulse * Mathf.Sin(Time.unscaledTime * RingPulseSpeed));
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
		var locked = IsMenuLocked();
		m_Panel.alpha = locked ? 0f : 1f;
		foreach (var paper in m_Papers)
		{
			paper.Panel.alpha = locked ? 0f : paper.Panel.alpha;
		}
		if (locked)
		{
			SetHovered(null);
			UpdatePreview();
			PlaceGlow();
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
		if (m_Mode == Mode.Bird)
		{
			LayoutPapers(dt);
		}
		SyncReticles(CurrentTargets());
		SetHovered(m_Over == OverNothing ? TargetUnderPointer() : null);
		UpdateReticles(dt);
		UpdatePreview();
		PlaceGlow();
		UpdateRings();
	}
}
