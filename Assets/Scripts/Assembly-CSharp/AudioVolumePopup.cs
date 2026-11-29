using System;
using System.Collections.Generic;
using UnityEngine;

// The music and sound buttons (the old single sound toggle, split; see AudioVolume for what the settings do).
//
//   World-map options strip (Install): the scene's 2_ToggleSoundButton is now the sound button, and a clone of it,
//   2_ToggleMusicButton, sorts just before it as the music button.
//   Battle pause menu (InstallInPauseMenu): the scene's 1_ToggleSoundButton is the sound button; the music button is a
//   clone to its right (HealthBarStyle / TargetingStyle stack their buttons above the sound button).
//
// Tapping either button opens a popup above it: a pill body (tinted like the options strip) with a tail pointing at
// the button, holding a mute toggle (the same round button with the channel's icon) and a volume slider. Only one
// popup is open at a time; it closes on a tap anywhere outside it or its button, when the button goes away (strip
// closed, pause menu left), or when the button is tapped again. The buttons show the channel's "off" icon while it is
// muted or turned all the way down. Dragging the slider of a muted channel unmutes it; unmuting a channel that is
// turned all the way down brings it back to half volume.
//
// Speaker icons: the atlas' Sound_On / Sound_Off (OptionsMgr / BattlePausedPopup m_SoundOnSprite / m_SoundOffSprite).
// Everything else: Resources/UI/Music_*.png, AudioSlider_*.png, AudioPopup_Body.png
// (ArtSource/AudioVolumeIcons/make_icons.py), and the tail Resources/UI/WorldMapGear_Tail.png.
public class AudioVolumePopup : MonoBehaviour
{
	// sorts after "1_DailyQuest" and before "2_ToggleSoundButton" in the strip's grid
	private const string StripMusicButtonName = "2_ToggleMusicButton";

	private const string PauseMusicButtonName = "1b_ToggleMusicButton";

	private const float PauseMenuSpacing = 100f;

	// Popup layout (UI units)
	private const float Cell = 84f;

	private const float BodyHeight = 76f;

	private const float BodyPadding = 12f;

	private const float SliderGap = 24f;

	private const float TrackWidth = 200f;

	private const float TrackHeight = 24f;

	private const float KnobSize = 44f;

	private const float TailSize = 32f;

	private const float ScreenMargin = 8f;

	private const float AnimSeconds = 0.12f;

	private static readonly Color BodyTint = new Color(0f, 0f, 0f, 2f / 3f);

	private static readonly List<AudioVolumePopup> s_All = new List<AudioVolumePopup>();

	private int m_Channel;

	private Transform m_Opener;

	private OptionsMgr m_Options;

	private UIPanel m_Panel;

	private Transform m_Content;

	private Transform m_Body;

	private Transform m_Tail;

	private float m_BodyWidth;

	private AudioVolumeSlider m_Slider;

	private readonly List<ChannelIcon> m_Icons = new List<ChannelIcon>();

	private bool m_Open;

	private float m_Shown;   // 0 = closed .. 1 = open (animation)

	// A button icon showing one channel's on/off state: an atlas sprite (speaker) or a texture (notes).
	private class ChannelIcon
	{
		public int Channel;

		public UISprite Sprite;

		public string OnSprite;

		public string OffSprite;

		public UITexture Texture;

		public void Show()
		{
			var off = AudioVolume.IsSilent(Channel);
			if (Sprite != null)
			{
				Sprite.spriteName = off ? OffSprite : OnSprite;
			}
			if (Texture != null)
			{
				Texture.mainTexture = Resources.Load<Texture2D>(off ? "UI/Music_Off" : "UI/Music_On");
			}
		}
	}

	// --- install -------------------------------------------------------------------------------------------------------

	public static void Install(OptionsMgr options)
	{
		if (options == null || options.m_SoundButton == null || options.m_ButtonGrid == null)
		{
			return;
		}
		try
		{
			var grid = options.m_ButtonGrid.transform;
			if (grid.Find(StripMusicButtonName) != null)
			{
				return;
			}
			var template = options.m_SoundButton.transform.parent;
			var musicButton = CloneButton(template, grid, StripMusicButtonName, template.localPosition);
			if (options.m_Background != null)
			{
				var body = options.m_Background.GetComponent<UISprite>();
				if (body != null)
				{
					body.width += Mathf.RoundToInt(options.m_ButtonGrid.cellWidth);
				}
			}
			options.m_ButtonGrid.Reposition();
			WidenStripClip(options);

			// outside the strip's panel, which clips everything to the strip's height
			var stripPanel = UIPanel.Find(grid);
			var host = stripPanel != null && stripPanel.transform.parent != null ? stripPanel.transform.parent : grid.parent;
			var depth = (stripPanel != null ? stripPanel.depth : 0) + 6;
			var soundIcon = SpriteIcon(AudioVolume.SoundChannel, options.m_SoundButtonIcon, options.m_SoundOnSprite, options.m_SoundOffSprite);
			Create(AudioVolume.SoundChannel, host, depth, template, options.m_SoundButton, soundIcon, options.m_SoundOnSprite, options.m_SoundOffSprite, options);
			Create(AudioVolume.MusicChannel, host, depth, template, musicButton.GetComponentInChildren<UIInputTrigger>(true), MusicIcon(musicButton.transform), options.m_SoundOnSprite, options.m_SoundOffSprite, options);
		}
		catch (Exception ex)
		{
			DebugLog.Error("[AudioVolumePopup] Install failed: " + ex);
		}
	}

	public static void InstallInPauseMenu(BattlePausedPopup pause)
	{
		if (pause == null || pause.m_SoundButton == null)
		{
			return;
		}
		try
		{
			var template = pause.m_SoundButton.transform.parent;
			var parent = template.parent;
			if (parent == null || parent.Find(PauseMusicButtonName) != null)
			{
				return;
			}
			var musicButton = CloneButton(template, parent, PauseMusicButtonName, template.localPosition + new Vector3(PauseMenuSpacing, 0f, 0f));
			var depth = 0;
			foreach (var panel in pause.GetComponentsInChildren<UIPanel>(true))
			{
				depth = Mathf.Max(depth, panel.depth);
			}
			depth += 10;
			var host = pause.transform;
			var soundIcon = SpriteIcon(AudioVolume.SoundChannel, pause.m_SoundButtonIcon, pause.m_SoundOnSprite, pause.m_SoundOffSprite);
			Create(AudioVolume.SoundChannel, host, depth, template, pause.m_SoundButton, soundIcon, pause.m_SoundOnSprite, pause.m_SoundOffSprite, null);
			Create(AudioVolume.MusicChannel, host, depth, template, musicButton.GetComponentInChildren<UIInputTrigger>(true), MusicIcon(musicButton.transform), pause.m_SoundOnSprite, pause.m_SoundOffSprite, null);
		}
		catch (Exception ex)
		{
			DebugLog.Error("[AudioVolumePopup] Pause menu install failed: " + ex);
		}
	}

	// The scenes' sound button icons: what OptionsMgr / BattlePausedPopup show when they (re)enter.
	public static string SoundSpriteName(string onSprite, string offSprite)
	{
		return AudioVolume.IsSilent(AudioVolume.SoundChannel) ? offSprite : onSprite;
	}

	private static void Create(int channel, Transform host, int depth, Transform template, UIInputTrigger opener, ChannelIcon openerIcon, string onSprite, string offSprite, OptionsMgr options)
	{
		if (opener == null)
		{
			return;
		}
		var root = new GameObject(channel == AudioVolume.MusicChannel ? "MusicVolumePopup" : "SoundVolumePopup");
		SetUp(root.transform, host, Vector3.zero);
		var panel = root.AddComponent<UIPanel>();
		panel.depth = depth;
		var popup = root.AddComponent<AudioVolumePopup>();
		popup.m_Channel = channel;
		popup.m_Opener = opener.transform;
		popup.m_Options = options;
		popup.m_Panel = panel;
		if (openerIcon != null)
		{
			popup.m_Icons.Add(openerIcon);
		}
		var content = new GameObject("Content");
		SetUp(content.transform, root.transform, Vector3.zero);
		popup.m_Content = content.transform;
		popup.Build(template, onSprite, offSprite);
		popup.ShowState();
		popup.SetShown(0f);
		opener.Clicked += popup.Toggle;
	}

	private static void SetUp(Transform t, Transform parent, Vector3 localPosition)
	{
		t.gameObject.layer = parent.gameObject.layer;
		t.parent = parent;
		t.localPosition = localPosition;
		t.localRotation = Quaternion.identity;
		t.localScale = Vector3.one;
	}

	private static GameObject CloneButton(Transform template, Transform parent, string name, Vector3 localPosition)
	{
		var clone = Instantiate(template.gameObject, parent);
		clone.name = name;
		clone.transform.localScale = template.localScale;
		clone.transform.localRotation = template.localRotation;
		clone.transform.localPosition = localPosition;
		return clone;
	}

	private static UISprite FindIconSprite(Transform button)
	{
		foreach (var sprite in button.GetComponentsInChildren<UISprite>(true))
		{
			if (sprite.name == "Icon")
			{
				return sprite;
			}
		}
		return null;
	}

	private static ChannelIcon SpriteIcon(int channel, UISprite sprite, string onSprite, string offSprite)
	{
		return sprite == null ? null : new ChannelIcon { Channel = channel, Sprite = sprite, OnSprite = onSprite, OffSprite = offSprite };
	}

	// The cloned button's speaker sprite swapped for a notes texture of the same size.
	private static ChannelIcon MusicIcon(Transform button)
	{
		var sprite = FindIconSprite(button);
		if (sprite == null)
		{
			return null;
		}
		sprite.enabled = false;
		var go = new GameObject("MusicIcon");
		SetUp(go.transform, sprite.transform.parent, sprite.transform.localPosition);
		var texture = go.AddComponent<UITexture>();
		texture.width = sprite.width;
		texture.height = sprite.height;
		texture.depth = sprite.depth;
		return new ChannelIcon { Channel = AudioVolume.MusicChannel, Texture = texture };
	}

	private static UITexture AddTexture(Transform parent, string name, string texture, Vector3 localPosition, float width, float height, int depth)
	{
		var go = new GameObject(name);
		SetUp(go.transform, parent, localPosition);
		var t = go.AddComponent<UITexture>();
		t.mainTexture = Resources.Load<Texture2D>(texture);
		t.width = Mathf.RoundToInt(width);
		t.height = Mathf.RoundToInt(height);
		t.depth = depth;
		return t;
	}

	// The strip's panel clips to a fixed width; with the extra button the last one could fall outside it.
	private static void WidenStripClip(OptionsMgr options)
	{
		var panel = UIPanel.Find(options.m_ButtonGrid.transform);
		if (panel == null || panel.clipping == UIDrawCall.Clipping.None)
		{
			return;
		}
		var right = 0f;
		foreach (Transform child in options.m_ButtonGrid.transform)
		{
			if (child.gameObject.activeSelf)
			{
				right = Mathf.Max(right, panel.transform.InverseTransformPoint(child.position).x + Cell / 2f + 8f);
			}
		}
		var region = panel.baseClipRegion;
		var clipRight = region.x + panel.clipOffset.x + region.z / 2f;
		if (right > clipRight)
		{
			var extra = right - clipRight;
			panel.baseClipRegion = new Vector4(region.x + extra / 2f, region.y, region.z + extra, region.w);
		}
	}

	// --- popup -----------------------------------------------------------------------------------------------------------

	// Content origin = the tail's tip (just above the button); the body sits above it. Built at scale 1 relative to the
	// popup root; the button clone is scaled to the opener's on-screen size.
	private void Build(Transform template, string onSprite, string offSprite)
	{
		var bodyY = TailSize * 0.75f - 1f + BodyHeight / 2f;
		m_BodyWidth = BodyPadding + Cell + SliderGap + TrackWidth + SliderGap + BodyPadding;

		var body = AddTexture(m_Content, "Body", "UI/AudioPopup_Body", new Vector3(0f, bodyY, 0f), m_BodyWidth, BodyHeight, 0);
		body.color = BodyTint;
		m_Body = body.transform;
		// the tail texture's triangle fills its top three quarters, pointing down
		var tail = AddTexture(m_Content, "Tail", "UI/WorldMapGear_Tail", new Vector3(0f, TailSize / 4f, 0f), TailSize, TailSize, 0);
		tail.color = BodyTint;
		m_Tail = tail.transform;

		var left = -m_BodyWidth / 2f;
		var button = CloneButton(template, m_Body, "MuteButton", new Vector3(left + BodyPadding + Cell / 2f, 0f, -1f));
		var templateScale = template.lossyScale.x;
		var ownScale = m_Body.lossyScale.x;
		if (templateScale > 0f && ownScale > 0f)
		{
			button.transform.localScale = Vector3.one * (templateScale / ownScale);
		}
		foreach (var widget in button.GetComponentsInChildren<UIWidget>(true))
		{
			widget.depth += 2;
		}
		var icon = m_Channel == AudioVolume.MusicChannel
			? MusicIcon(button.transform)
			: SpriteIcon(AudioVolume.SoundChannel, FindIconSprite(button.transform), onSprite, offSprite);
		if (icon != null)
		{
			m_Icons.Add(icon);
		}
		var trigger = button.GetComponentInChildren<UIInputTrigger>(true);
		if (trigger != null)
		{
			trigger.Clicked += ToggleMute;
		}

		var sliderX = left + BodyPadding + Cell + SliderGap + TrackWidth / 2f;
		var slider = new GameObject("Slider");
		SetUp(slider.transform, m_Body, new Vector3(sliderX, 0f, -1f));
		var track = AddTexture(slider.transform, "Track", "UI/AudioSlider_Track", Vector3.zero, TrackWidth, TrackHeight, 5);
		var fill = AddTexture(slider.transform, "Fill", "UI/AudioSlider_Fill", new Vector3(-TrackWidth / 2f, 0f, 0f), TrackWidth, TrackHeight, 6);
		fill.pivot = UIWidget.Pivot.Left;
		fill.transform.localPosition = new Vector3(-TrackWidth / 2f, 0f, 0f);
		var knob = AddTexture(slider.transform, "Knob", "UI/AudioSlider_Knob", Vector3.zero, KnobSize, KnobSize, 7);
		var collider = track.gameObject.AddComponent<BoxCollider>();
		collider.size = new Vector3(TrackWidth + KnobSize, KnobSize + 16f, 1f);
		m_Slider = track.gameObject.AddComponent<AudioVolumeSlider>();
		m_Slider.m_Popup = this;
		m_Slider.m_Width = TrackWidth;
		m_Slider.m_Fill = fill;
		m_Slider.m_Knob = knob.transform;
	}

	private void Awake()
	{
		s_All.Add(this);
		AudioVolume.Changed += ShowState;
	}

	private void OnDestroy()
	{
		s_All.Remove(this);
		AudioVolume.Changed -= ShowState;
	}

	private void OnDisable()
	{
		// the pause menu hid (or the scene is going): come back closed
		m_Open = false;
		SetShown(0f);
	}

	private void ShowState()
	{
		foreach (var icon in m_Icons)
		{
			icon.Show();
		}
		if (m_Slider != null)
		{
			m_Slider.Show(AudioVolume.Get(m_Channel));
		}
	}

	private void Toggle()
	{
		SetOpen(!m_Open);
	}

	private void SetOpen(bool open)
	{
		if (open == m_Open)
		{
			return;
		}
		m_Open = open;
		if (open)
		{
			foreach (var other in s_All)
			{
				if (other != this)
				{
					other.SetOpen(false);
				}
			}
			foreach (var gear in FindObjectsOfType<WorldMapGear>())
			{
				gear.Close();
			}
			ShowState();
			Follow();
		}
	}

	private void ToggleMute()
	{
		if (AudioVolume.IsSilent(m_Channel))
		{
			if (AudioVolume.Get(m_Channel) <= 0.001f)
			{
				AudioVolume.Set(m_Channel, 0.5f);
			}
			AudioVolume.SetMuted(m_Channel, false);
		}
		else
		{
			AudioVolume.SetMuted(m_Channel, true);
		}
	}

	// From the slider: dragging (final = false) and letting go (final = true).
	public void OnSliderValue(float value, bool final)
	{
		if (value > 0.001f && AudioVolume.IsMuted(m_Channel))
		{
			AudioVolume.SetMuted(m_Channel, false);
		}
		AudioVolume.Set(m_Channel, value, final);
		if (final && m_Channel == AudioVolume.SoundChannel && !AudioVolume.IsSilent(m_Channel) && DIContainerInfrastructure.AudioManager != null)
		{
			// a sample of the new sound level
			DIContainerInfrastructure.AudioManager.PlaySound("UI_Gen_Button_Released");
		}
	}

	private void LateUpdate()
	{
		if (m_Open)
		{
			var openerGone = m_Opener == null || !m_Opener.gameObject.activeInHierarchy;
			if (openerGone || (m_Options != null && !m_Options.m_Open))
			{
				m_Open = false;
				if (openerGone)
				{
					SetShown(0f);
				}
			}
			else if (Input.GetMouseButtonDown(0) && !IsOwnPress(UICamera.hoveredObject))
			{
				m_Open = false;
			}
		}
		var target = m_Open ? 1f : 0f;
		if (!Mathf.Approximately(m_Shown, target))
		{
			SetShown(Mathf.MoveTowards(m_Shown, target, Time.unscaledDeltaTime / AnimSeconds));
		}
		if (m_Shown > 0f)
		{
			Follow();
		}
	}

	// A press on the popup itself or on its own button (whose click toggles it) does not close it.
	private bool IsOwnPress(GameObject go)
	{
		if (go == null)
		{
			return false;
		}
		var t = go.transform;
		return t.IsChildOf(transform) || (m_Opener != null && t.IsChildOf(m_Opener));
	}

	private void SetShown(float shown)
	{
		m_Shown = Mathf.Clamp01(shown);
		if (m_Content == null)
		{
			return;
		}
		var visible = m_Shown > 0f;
		if (m_Content.gameObject.activeSelf != visible)
		{
			m_Content.gameObject.SetActive(visible);
		}
		var eased = 1f - (1f - m_Shown) * (1f - m_Shown);
		m_Content.localScale = Vector3.one * Mathf.Lerp(0.6f, 1f, eased);
		if (m_Panel != null)
		{
			m_Panel.alpha = eased;
		}
	}

	// The tail's tip sits on top of the button; the body slides sideways to stay on screen, the tail keeps pointing
	// at the button.
	private void Follow()
	{
		var parent = transform.parent;
		if (parent == null || m_Opener == null)
		{
			return;
		}
		var opener = parent.InverseTransformPoint(m_Opener.position);
		var buttonHalf = Cell / 2f * (m_Opener.lossyScale.y / Mathf.Max(0.0001f, parent.lossyScale.y));
		transform.localPosition = new Vector3(Mathf.Round(opener.x), Mathf.Round(opener.y + buttonHalf - 2f), opener.z - 20f);

		var half = m_BodyWidth / 2f;
		var bodyX = 0f;
		var cam = NGUITools.FindCameraForLayer(gameObject.layer);
		if (cam != null)
		{
			var screenLeft = transform.InverseTransformPoint(cam.ViewportToWorldPoint(new Vector3(0f, 0.5f, 0f))).x + ScreenMargin;
			var screenRight = transform.InverseTransformPoint(cam.ViewportToWorldPoint(new Vector3(1f, 0.5f, 0f))).x - ScreenMargin;
			bodyX = Mathf.Max(bodyX, screenLeft + half);
			bodyX = Mathf.Min(bodyX, screenRight - half);
		}
		// keep the tail under the body's straight edge (clear of the rounded ends)
		var reach = half - BodyHeight / 2f - TailSize / 2f;
		bodyX = Mathf.Clamp(bodyX, -reach, reach);
		m_Body.localPosition = new Vector3(Mathf.Round(bodyX), m_Body.localPosition.y, m_Body.localPosition.z);
		m_Tail.localPosition = new Vector3(0f, m_Tail.localPosition.y, m_Tail.localPosition.z);
	}
}

// The popup's volume slider: press or drag anywhere along the track (its collider covers the knob's reach).
public class AudioVolumeSlider : MonoBehaviour
{
	public AudioVolumePopup m_Popup;

	public float m_Width;

	public UITexture m_Fill;

	public Transform m_Knob;

	private bool m_Dragging;

	public void Show(float value)
	{
		value = Mathf.Clamp01(value);
		if (m_Fill != null)
		{
			var width = Mathf.Max(1, Mathf.RoundToInt(m_Width * value));
			m_Fill.width = width;
			m_Fill.uvRect = new Rect(0f, 0f, width / m_Width, 1f);
			m_Fill.enabled = value > 0.001f;
		}
		if (m_Knob != null)
		{
			m_Knob.localPosition = new Vector3(Mathf.Round(-m_Width / 2f + m_Width * value), 0f, -1f);
		}
	}

	private void OnPress(bool pressed)
	{
		if (pressed)
		{
			m_Dragging = true;
			Apply(false);
		}
		else if (m_Dragging)
		{
			m_Dragging = false;
			Apply(true);
		}
	}

	private void OnDrag(Vector2 delta)
	{
		if (m_Dragging)
		{
			Apply(false);
		}
	}

	private void Apply(bool final)
	{
		var cam = UICamera.currentCamera;
		if (cam == null || UICamera.currentTouch == null || m_Popup == null)
		{
			return;
		}
		var touch = UICamera.currentTouch.pos;
		var local = transform.InverseTransformPoint(cam.ScreenToWorldPoint(new Vector3(touch.x, touch.y, 0f)));
		var value = Mathf.Clamp01((local.x + m_Width / 2f) / m_Width);
		// the ends snap, so silence and full volume are easy to hit
		if (value < 0.03f)
		{
			value = 0f;
		}
		else if (value > 0.97f)
		{
			value = 1f;
		}
		m_Popup.OnSliderValue(value, final);
	}
}
