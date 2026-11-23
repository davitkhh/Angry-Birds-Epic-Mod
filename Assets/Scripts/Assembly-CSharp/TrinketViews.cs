using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

// Trinket slot decorations in the bird manager list (icon texture, carrier bird heads) and the "Take From?" bubble.
// Plain NGUI built at runtime; inputs are plain values so the editor preview (TrinketPreview) can drive them too.
public static class TrinketSlotView
{
	private const string IconName = "TrinketIcon";

	private const string CarriersName = "TrinketCarriers";

	// Bird heads above the slot button (178 high, centred on the slot).
	public static float CarrierY = 104f;

	public static int CarrierSize = 46;

	public static float CarrierStep = 40f;

	// Hides the slot's atlas icon and shows the trinket texture in its place (same size and depth).
	public static void SetIcon(UISprite iconSprite, Texture2D texture)
	{
		if (iconSprite == null)
		{
			return;
		}
		var parent = iconSprite.transform.parent;
		var existing = parent.Find(IconName);
		var icon = existing != null ? existing.GetComponent<UITexture>() : null;
		if (icon == null)
		{
			var go = new GameObject(IconName);
			go.layer = iconSprite.gameObject.layer;
			go.transform.parent = parent;
			go.transform.localPosition = iconSprite.transform.localPosition;
			go.transform.localRotation = Quaternion.identity;
			go.transform.localScale = Vector3.one;
			icon = go.AddComponent<UITexture>();
			icon.depth = iconSprite.depth;
		}
		icon.width = Mathf.Max(iconSprite.width, 120);
		icon.height = Mathf.Max(iconSprite.height, 120);
		icon.mainTexture = texture;
		icon.gameObject.SetActive(texture != null);
		iconSprite.enabled = texture == null;
	}

	public static UITexture GetIcon(UISprite iconSprite)
	{
		var existing = iconSprite != null ? iconSprite.transform.parent.Find(IconName) : null;
		return existing != null ? existing.GetComponent<UITexture>() : null;
	}

	public static void ClearIcon(UISprite iconSprite)
	{
		if (iconSprite == null)
		{
			return;
		}
		var existing = iconSprite.transform.parent.Find(IconName);
		if (existing != null)
		{
			UnityEngine.Object.Destroy(existing.gameObject);
		}
		iconSprite.enabled = true;
	}

	// One head per bird carrying a copy of this trinket, side by side, centred above the slot.
	public static void SetCarriers(Transform slotRoot, UIAtlas atlas, IList<string> sprites, int depth)
	{
		if (slotRoot == null)
		{
			return;
		}
		var existing = slotRoot.Find(CarriersName);
		if (existing != null)
		{
			existing.parent = null;
			if (Application.isPlaying)
			{
				UnityEngine.Object.Destroy(existing.gameObject);
			}
			else
			{
				UnityEngine.Object.DestroyImmediate(existing.gameObject);
			}
		}
		if (atlas == null || sprites == null || sprites.Count == 0)
		{
			return;
		}
		var row = new GameObject(CarriersName);
		row.layer = slotRoot.gameObject.layer;
		row.transform.parent = slotRoot;
		row.transform.localPosition = new Vector3(0f, CarrierY, -3f);
		row.transform.localRotation = Quaternion.identity;
		row.transform.localScale = Vector3.one;
		for (var i = 0; i < sprites.Count; i++)
		{
			var go = new GameObject("Bird_" + i);
			go.layer = row.layer;
			go.transform.parent = row.transform;
			go.transform.localPosition = new Vector3((i - (sprites.Count - 1) / 2f) * CarrierStep, 0f, 0f);
			go.transform.localRotation = Quaternion.identity;
			go.transform.localScale = Vector3.one;
			var sprite = go.AddComponent<UISprite>();
			sprite.atlas = atlas;
			sprite.spriteName = sprites[i];
			sprite.width = CarrierSize;
			sprite.height = CarrierSize;
			// later heads in front, so the row overlaps a little like a stack
			sprite.depth = depth + i;
		}
	}
}

public class TrinketTakePopup : MonoBehaviour
{
	public const string Title = "Take From?";

	public static Color BodyColor = new Color(0.30f, 0.58f, 0.62f, 1f);

	public static Color TextColor = Color.white;

	public static Color TextOutlineColor = new Color(0.06f, 0.08f, 0.09f, 1f);

	private const int IconSize = 66;

	private const float IconStep = 80f;

	private const int FontSize = 36;

	private const float PadX = 30f;

	private const float PadTop = 14f;

	private const float LabelHeight = 42f;

	private const float LabelGap = 4f;

	private const float PadBottom = 16f;

	// Toaster's sliced borders (88 left/right) set the narrowest body.
	private const float MinBodyWidth = 180f;

	// Toaster_Tail: 54 x 70, tip pointing left; turned to point down it is 70 wide, 54 high.
	private const float TailHeight = 54f;

	private const float TailOverlap = 10f;

	private const float ScreenMargin = 12f;

	private const float PopDuration = 0.12f;

	public static TrinketTakePopup Current { get; private set; }

	private Action<int> m_OnPick;

	private Action m_OnClosed;

	private Transform m_Content;

	private float m_Age;

	private bool m_Closing;

	public bool IsOpen
	{
		get { return this != null && !m_Closing; }
	}

	// windowRoot: parent outside any clipped panel. anchor: the slot (bubble tail points at its top, anchorTop above its
	// centre). sprites: one bird head per pickable bird; onPick gets its index.
	public static TrinketTakePopup Open(Transform windowRoot, Transform anchor, float anchorTop, UIAtlas atlas, UILabel fontTemplate, IList<string> sprites, Action<int> onPick, Action onClosed)
	{
		CloseCurrent();
		var root = new GameObject("TrinketTakePopup");
		root.layer = anchor.gameObject.layer;
		root.transform.parent = windowRoot;
		root.transform.localRotation = Quaternion.identity;
		root.transform.localScale = Vector3.one;
		root.transform.localPosition = Vector3.zero;
		var panel = root.AddComponent<UIPanel>();
		var maxDepth = 0;
		foreach (var other in windowRoot.GetComponentsInChildren<UIPanel>(true))
		{
			if (other != panel)
			{
				maxDepth = Mathf.Max(maxDepth, other.depth);
			}
		}
		panel.depth = maxDepth + 20;
		var popup = root.AddComponent<TrinketTakePopup>();
		popup.m_OnPick = onPick;
		popup.m_OnClosed = onClosed;
		popup.Build(windowRoot, anchor, anchorTop, atlas, fontTemplate, sprites);
		Current = popup;
		return popup;
	}

	public static void CloseCurrent()
	{
		if (Current != null)
		{
			Current.Close();
		}
		Current = null;
	}

	private void Build(Transform windowRoot, Transform anchor, float anchorTop, UIAtlas atlas, UILabel fontTemplate, IList<string> sprites)
	{
		var layer = gameObject.layer;
		// Full-screen catcher behind the bubble: any tap outside closes it.
		var blocker = NewChild(transform, "Blocker", Vector3.zero, layer).AddComponent<UIWidget>();
		blocker.width = 8000;
		blocker.height = 8000;
		blocker.depth = 0;
		AddButton(blocker.gameObject, new Vector3(8000f, 8000f, 1f), Close);

		m_Content = NewChild(transform, "Content", Vector3.zero, layer).transform;

		var label = NewChild(m_Content, "Title", Vector3.zero, layer).AddComponent<UILabel>();
		if (fontTemplate != null)
		{
			label.bitmapFont = fontTemplate.bitmapFont;
			if (fontTemplate.bitmapFont == null)
			{
				label.trueTypeFont = fontTemplate.trueTypeFont;
			}
		}
		label.fontSize = FontSize;
		label.overflowMethod = UILabel.Overflow.ResizeFreely;
		label.effectStyle = UILabel.Effect.Outline;
		label.effectColor = TextOutlineColor;
		label.effectDistance = new Vector2(2f, 2f);
		label.color = TextColor;
		label.pivot = UIWidget.Pivot.Center;
		label.text = Title;
		label.depth = 4;
		var labelWidth = label.printedSize.x > 1f ? label.printedSize.x : Title.Length * FontSize * 0.55f;

		var count = sprites != null ? sprites.Count : 0;
		var bodyWidth = Mathf.Max(MinBodyWidth, labelWidth + 2f * PadX, count * IconStep + 2f * (PadX - (IconStep - IconSize) / 2f));
		var bodyHeight = PadTop + LabelHeight + LabelGap + IconSize + PadBottom;

		var body = NewChild(m_Content, "Body", Vector3.zero, layer).AddComponent<UISprite>();
		body.atlas = atlas;
		body.spriteName = "Toaster";
		body.type = UIBasicSprite.Type.Sliced;
		body.width = Mathf.RoundToInt(bodyWidth);
		body.height = Mathf.RoundToInt(bodyHeight);
		body.color = BodyColor;
		body.depth = 1;

		label.transform.localPosition = new Vector3(0f, bodyHeight / 2f - PadTop - LabelHeight / 2f, -1f);

		var iconsY = -bodyHeight / 2f + PadBottom + IconSize / 2f;
		for (var i = 0; i < count; i++)
		{
			var index = i;
			var icon = NewChild(m_Content, "Bird_" + i, new Vector3((i - (count - 1) / 2f) * IconStep, iconsY, -2f), layer).AddComponent<UISprite>();
			icon.atlas = atlas;
			icon.spriteName = sprites[i];
			icon.width = IconSize;
			icon.height = IconSize;
			icon.depth = 5;
			AddButton(icon.gameObject, new Vector3(IconStep, IconStep, 1f), () => Pick(index));
		}

		// Place the bubble above the slot, nudged sideways to stay on screen; the tail keeps pointing at the slot.
		var slot = windowRoot.InverseTransformPoint(anchor.position);
		var centre = new Vector3(slot.x, slot.y + anchorTop + TailHeight - TailOverlap + bodyHeight / 2f, slot.z - 10f);
		var camera = NGUITools.FindCameraForLayer(layer);
		if (camera != null)
		{
			var left = windowRoot.InverseTransformPoint(camera.ViewportToWorldPoint(new Vector3(0f, 0.5f, 0f))).x;
			var right = windowRoot.InverseTransformPoint(camera.ViewportToWorldPoint(new Vector3(1f, 0.5f, 0f))).x;
			var half = bodyWidth / 2f + ScreenMargin;
			if (right - left > 2f * half)
			{
				centre.x = Mathf.Clamp(centre.x, left + half, right - half);
			}
		}
		m_Content.localPosition = centre;
		var tailX = Mathf.Clamp(slot.x - centre.x, -bodyWidth / 2f + 50f, bodyWidth / 2f - 50f);
		var tail = NewChild(m_Content, "Tail", new Vector3(tailX, -bodyHeight / 2f - TailHeight / 2f + TailOverlap, -1f), layer).AddComponent<UISprite>();
		tail.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
		tail.atlas = atlas;
		tail.spriteName = "Toaster_Tail";
		tail.width = 54;
		tail.height = 70;
		tail.color = BodyColor;
		tail.depth = 2;
		// small pop-in (the whole bubble scales up about its centre)
		SetPop(Application.isPlaying ? 0f : 1f);
	}

	private void SetPop(float t)
	{
		var s = Mathf.Lerp(0.6f, 1f, 1f - (1f - t) * (1f - t));
		m_Content.localScale = new Vector3(s, s, 1f);
	}

	private void Update()
	{
		if (m_Content == null || m_Age >= PopDuration)
		{
			return;
		}
		m_Age += Time.unscaledDeltaTime;
		SetPop(Mathf.Clamp01(m_Age / PopDuration));
	}

	private void Pick(int index)
	{
		if (m_Closing)
		{
			return;
		}
		var pick = m_OnPick;
		m_OnPick = null;
		Close();
		if (pick != null)
		{
			pick(index);
		}
	}

	public void Close()
	{
		if (m_Closing)
		{
			return;
		}
		m_Closing = true;
		if (Current == this)
		{
			Current = null;
		}
		var closed = m_OnClosed;
		m_OnClosed = null;
		if (gameObject != null)
		{
			Destroy(gameObject);
		}
		if (closed != null)
		{
			closed();
		}
	}

	private static GameObject NewChild(Transform parent, string name, Vector3 localPosition, int layer)
	{
		var go = new GameObject(name);
		go.layer = layer;
		go.transform.parent = parent;
		go.transform.localPosition = localPosition;
		go.transform.localRotation = Quaternion.identity;
		go.transform.localScale = Vector3.one;
		return go;
	}

	private static void AddButton(GameObject go, Vector3 size, Action onClick)
	{
		var collider = go.AddComponent<BoxCollider>();
		collider.size = size;
		var trigger = go.AddComponent<UIInputTrigger>();
		trigger.Clicked += onClick;
	}
}

// Paper bar at the bottom of the Trinkets tab: the selected trinket's name plus Equip / Put Away buttons.
// Built from a copy of the equipment info bar (paper, name label, square Scrap button), so it shares its place and its
// enter/change animations.
public class TrinketInfoBar : MonoBehaviour
{
	public static Vector3 EquipOffset = new Vector3(-142f, 0f, 0f);

	private const int IconSize = 96;

	private static readonly Color DisabledIcon = new Color(0.45f, 0.45f, 0.45f, 1f);

	private UILabel m_Name;

	private UILabel m_Count;

	private UITexture m_CountIcon;

	private const int CountIconSize = 64;

	private Button m_Equip;

	private Button m_PutAway;

	public Transform EquipButton
	{
		get { return m_Equip.Root; }
	}

	// Half the square button's height: where the "Take From?" bubble tail starts.
	public float EquipButtonTop
	{
		get { return m_Equip.Body != null ? m_Equip.Body.height / 2f : 67f; }
	}

	private class Button
	{
		public Transform Root;

		public UISprite Body;

		public UISprite Icon;

		public Collider Collider;

		public void SetEnabled(bool enabled)
		{
			if (Body != null)
			{
				Body.spriteName = enabled ? "Button_Square_Large" : "Button_Square_Large_D";
			}
			if (Icon != null)
			{
				Icon.color = enabled ? Color.white : DisabledIcon;
			}
			if (Collider != null)
			{
				Collider.enabled = enabled;
			}
		}
	}

	// template: the equipment info bar (Info_Equipment). iconAtlas: GenericElements (Check_Large).
	public static TrinketInfoBar Create(GameObject template, UIAtlas iconAtlas, Action onEquip, Action onPutAway)
	{
		// copy it inactive so none of its scripts wake up
		var wasActive = template.activeSelf;
		template.SetActive(false);
		var clone = Instantiate(template, template.transform.parent);
		template.SetActive(wasActive);
		clone.name = "Info_Trinket";
		clone.transform.localPosition = template.transform.localPosition;
		clone.transform.localRotation = template.transform.localRotation;
		clone.transform.localScale = template.transform.localScale;
		foreach (var behaviour in clone.GetComponents<MonoBehaviour>())
		{
			if (!(behaviour is UIRect))
			{
				DestroyImmediate(behaviour);
			}
		}
		Transform scrap = null;
		foreach (Transform child in clone.transform.Cast<Transform>().ToList())
		{
			if (child.name == "Button_Scrap")
			{
				scrap = child;
			}
			else if (child.name != "1_Name" && child.name != "Body" && child.name != "2_PrimaryStat")
			{
				// stats, perk, set bonus, runtime "remove upgrades" button
				child.parent = null;
				DestroyImmediate(child.gameObject);
			}
		}
		var bar = clone.AddComponent<TrinketInfoBar>();
		var nameRoot = clone.transform.Find("1_Name");
		bar.m_Name = nameRoot != null ? nameRoot.GetComponentInChildren<UILabel>(true) : null;
		// copies counter: the primary stat's number, with the trinket's texture in place of the stat icon
		var statRoot = clone.transform.Find("2_PrimaryStat");
		if (statRoot != null)
		{
			bar.m_Count = statRoot.GetComponentInChildren<UILabel>(true);
			var statIcon = statRoot.GetComponentsInChildren<UISprite>(true).FirstOrDefault(sp => sp.name == "Icon");
			if (statIcon != null)
			{
				var go = new GameObject("TrinketIcon");
				go.layer = statIcon.gameObject.layer;
				go.transform.parent = statIcon.transform.parent;
				go.transform.localPosition = statIcon.transform.localPosition;
				go.transform.localRotation = Quaternion.identity;
				go.transform.localScale = Vector3.one;
				bar.m_CountIcon = go.AddComponent<UITexture>();
				bar.m_CountIcon.width = CountIconSize;
				bar.m_CountIcon.height = CountIconSize;
				bar.m_CountIcon.depth = statIcon.depth;
				statIcon.gameObject.SetActive(false);
			}
		}
		if (scrap != null)
		{
			var equipGo = Instantiate(scrap.gameObject, clone.transform);
			equipGo.name = "Button_Equip";
			equipGo.transform.localPosition = scrap.localPosition + EquipOffset;
			equipGo.transform.localRotation = scrap.localRotation;
			equipGo.transform.localScale = scrap.localScale;
			scrap.name = "Button_PutAway";
			bar.m_PutAway = Wire(scrap, null, "PutAwayItem", onPutAway);
			bar.m_Equip = Wire(equipGo.transform, iconAtlas, "Check_Large", onEquip);
		}
		clone.SetActive(false);
		return bar;
	}

	private static Button Wire(Transform root, UIAtlas iconAtlas, string iconSprite, Action onClick)
	{
		var button = new Button { Root = root };
		foreach (var sprite in root.GetComponentsInChildren<UISprite>(true))
		{
			if (sprite.name == "Body")
			{
				button.Body = sprite;
			}
			else if (sprite.name == "Icon")
			{
				button.Icon = sprite;
			}
		}
		if (button.Icon != null)
		{
			if (iconAtlas != null)
			{
				button.Icon.atlas = iconAtlas;
			}
			button.Icon.spriteName = iconSprite;
			var data = button.Icon.atlas != null ? button.Icon.atlas.GetSprite(iconSprite) : null;
			var aspect = data != null && data.height > 0 ? (float)data.width / data.height : 1f;
			button.Icon.width = Mathf.RoundToInt(aspect >= 1f ? IconSize : IconSize * aspect);
			button.Icon.height = Mathf.RoundToInt(aspect >= 1f ? IconSize / aspect : IconSize);
		}
		var trigger = root.GetComponentInChildren<UIInputTrigger>(true);
		if (trigger != null)
		{
			button.Collider = trigger.GetComponent<Collider>();
			if (onClick != null)
			{
				trigger.Clicked += onClick;
			}
		}
		return button;
	}

	// carried / max: copies the bird has of this trinket.
	public void Show(string trinketName, Texture2D icon, int carried, int max, bool canEquip, bool canPutAway)
	{
		gameObject.SetActive(true);
		if (m_Name != null)
		{
			m_Name.text = trinketName;
		}
		if (m_Count != null)
		{
			m_Count.text = carried + "/" + max;
		}
		if (m_CountIcon != null)
		{
			m_CountIcon.mainTexture = icon;
			m_CountIcon.gameObject.SetActive(icon != null);
		}
		if (m_Equip != null)
		{
			m_Equip.SetEnabled(canEquip);
		}
		if (m_PutAway != null)
		{
			m_PutAway.SetEnabled(canPutAway);
		}
	}

	public void Hide()
	{
		gameObject.SetActive(false);
	}
}

// A copy of a trinket's icon flying from its slot to the bird (like equipment icons fly to their bone), drawn in its
// own panel so the item list's clipping doesn't cut it off.
public class TrinketFlight : MonoBehaviour
{
	public const float Duration = 0.33f;

	private Transform m_Target;

	private Vector3 m_Start;

	private float m_Time;

	private UITexture m_Texture;

	private Action m_OnArrived;

	public static TrinketFlight Fly(Transform windowRoot, UITexture source, Transform target, Action onArrived)
	{
		if (windowRoot == null || source == null || target == null || source.mainTexture == null)
		{
			if (onArrived != null)
			{
				onArrived();
			}
			return null;
		}
		var go = new GameObject("TrinketFlight");
		go.layer = source.gameObject.layer;
		go.transform.parent = windowRoot;
		go.transform.localRotation = Quaternion.identity;
		go.transform.localScale = Vector3.one;
		go.transform.position = source.transform.position;
		var panel = go.AddComponent<UIPanel>();
		var maxDepth = 0;
		foreach (var other in windowRoot.GetComponentsInChildren<UIPanel>(true))
		{
			if (other != panel)
			{
				maxDepth = Mathf.Max(maxDepth, other.depth);
			}
		}
		panel.depth = maxDepth + 10;
		var iconGo = new GameObject("Icon");
		iconGo.layer = go.layer;
		iconGo.transform.parent = go.transform;
		iconGo.transform.localPosition = Vector3.zero;
		iconGo.transform.localRotation = Quaternion.identity;
		iconGo.transform.localScale = Vector3.one;
		var texture = iconGo.AddComponent<UITexture>();
		texture.mainTexture = source.mainTexture;
		texture.width = source.width;
		texture.height = source.height;
		var flight = go.AddComponent<TrinketFlight>();
		flight.m_Target = target;
		flight.m_Start = go.transform.position;
		flight.m_Texture = texture;
		flight.m_OnArrived = onArrived;
		return flight;
	}

	private void Update()
	{
		m_Time += Time.deltaTime;
		var t = Mathf.Clamp01(m_Time / Duration);
		if (m_Target == null)
		{
			Arrive();
			return;
		}
		var end = m_Target.position;
		// same feel as the equipment tween: x eases out, y eases in, so the icon arcs
		var tx = 1f - (1f - t) * (1f - t);
		var ty = t * t;
		var position = new Vector3(Mathf.Lerp(m_Start.x, end.x, tx), Mathf.Lerp(m_Start.y, end.y, ty), m_Start.z);
		transform.position = position;
		var scale = Mathf.Lerp(1f, 0.55f, t);
		m_Texture.transform.localScale = new Vector3(scale, scale, 1f);
		m_Texture.alpha = t < 0.8f ? 1f : Mathf.Lerp(1f, 0f, (t - 0.8f) / 0.2f);
		if (t >= 1f)
		{
			Arrive();
		}
	}

	private void Arrive()
	{
		var arrived = m_OnArrived;
		m_OnArrived = null;
		Destroy(gameObject);
		if (arrived != null)
		{
			arrived();
		}
	}

	private void OnDestroy()
	{
		// window closed mid-flight: still report it so callers unblock
		if (m_OnArrived != null)
		{
			var arrived = m_OnArrived;
			m_OnArrived = null;
			arrived();
		}
	}
}
