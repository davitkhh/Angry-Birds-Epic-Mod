using System;
using System.Linq;
using UnityEngine;

// How health bars look in battle. The world-map options strip (Install(): a clone of the sound button, right after the
// targeting style button) and the battle pause menu (InstallInPauseMenu(): a clone of its sound button, just above it)
// have a button that steps to the next style on each click. Bars already showing restyle at once (Changed):
//   Hidden    - no health bars in battle at all (birds, pigs, bosses, summons...). The bars still exist and update,
//               HealthBarHider just keeps their panel at alpha 0.
//   NoChunks  - bars without the chunk lines.
//   Minimized - (default) the fewest chunks that still tell the combatants apart: the original chunk count of the
//               weakest combatant alive in the battle becomes 1 chunk, everyone else keeps their difference from it.
//               Re-balanced whenever a new bar spawns (new wave, summon...), never when a combatant dies.
//   Classic   - the original chunks (CharacterHealthBar.ClassicSpacerAmount: one more line per x1.67 max HP).
// The world-map event boss bars (CharacterChunkHealthBar: 2 rows of 10 gems) follow it too, and re-apply as soon as
// the button is clicked (Changed): Hidden hides them, NoChunks swaps the gems for one red fill, Minimized shows one
// row of 10 gems (each 10% of the boss), Classic the 20 gems.
// The choice is a device setting (player prefs key "health_bar_style").
public static class HealthBarStyle
{
	public enum Style
	{
		Hidden = 0,
		NoChunks = 1,
		Minimized = 2,
		Classic = 3
	}

	private const string PrefsKey = "health_bar_style";

	private const Style DefaultStyle = Style.Minimized;

	// sorts right after "2b_TargetingStyleButton" and before "2c_WorldMapGearButton"
	private const string ButtonName = "2bb_HealthBarStyleButton";

	private const int IconSize = 66;

	private static readonly string[] IconTextures =
	{
		"UI/HealthBarStyle_Hidden",
		"UI/HealthBarStyle_NoChunks",
		"UI/HealthBarStyle_Minimized",
		"UI/HealthBarStyle_Classic"
	};

	private static int s_cached = -1;

	// Raised when a button picks another style; every enabled bar restyles itself.
	public static event Action Changed;

	public static Style Current
	{
		get
		{
			if (s_cached < 0)
			{
				var prefs = DIContainerInfrastructure.GetPlayerPrefsService();
				s_cached = prefs != null ? prefs.GetInt(PrefsKey, (int)DefaultStyle) : (int)DefaultStyle;
				if (!Enum.IsDefined(typeof(Style), s_cached))
				{
					s_cached = (int)DefaultStyle;
				}
			}
			return (Style)s_cached;
		}
		set
		{
			s_cached = (int)value;
			var prefs = DIContainerInfrastructure.GetPlayerPrefsService();
			if (prefs != null)
			{
				prefs.SetInt(PrefsKey, s_cached);
			}
			if (Changed != null)
			{
				Changed();
			}
		}
	}

	public static Style Next(Style style)
	{
		var count = Enum.GetValues(typeof(Style)).Length;
		return (Style)(((int)style + 1) % count);
	}

	// Number of chunk lines for a battle bar (view = the combatant's battle view the bar hangs under).
	public static int SpacerAmount(CharacterControllerBattleGroundBase view, float modifiedHealth, out int floor)
	{
		floor = 0;
		var classic = CharacterHealthBar.ClassicSpacerAmount(modifiedHealth);
		switch (Current)
		{
			case Style.Hidden:
			case Style.NoChunks:
				return 0;
			case Style.Minimized:
				floor = MinimizedFloor(view, classic);
				return Mathf.Max(0, classic - floor);
			default:
				return classic;
		}
	}

	// The weakest alive combatant's classic chunk line count in the view's battle.
	public static int MinimizedFloor(CharacterControllerBattleGroundBase view, int own)
	{
		var floor = own;
		var battle = view != null && view.m_BattleMgr != null ? view.m_BattleMgr.Model : null;
		if (battle == null || battle.m_CombatantsPerFaction == null)
		{
			return floor;
		}
		foreach (var combatant in battle.m_CombatantsPerFaction.Values.Where(l => l != null).SelectMany(l => l))
		{
			if (combatant == null || !combatant.IsAlive || combatant.CombatantView == null)
			{
				continue;
			}
			floor = Mathf.Min(floor, CharacterHealthBar.ClassicSpacerAmount(combatant.ModifiedHealth));
		}
		return floor;
	}

	// After a bar settled on a floor, the battle's other bars built on a different floor rebuild their lines.
	public static void RebalanceOthers(CharacterControllerBattleGroundBase view, CharacterHealthBar source, int floor)
	{
		if (Current != Style.Minimized || view == null || view.m_BattleMgr == null || view.m_BattleMgr.Model == null)
		{
			return;
		}
		foreach (var combatant in view.m_BattleMgr.Model.m_CombatantsPerFaction.Values.Where(l => l != null).SelectMany(l => l))
		{
			if (combatant == null || combatant.CombatantView == null)
			{
				continue;
			}
			foreach (var bar in combatant.CombatantView.GetComponentsInChildren<CharacterHealthBar>(true))
			{
				if (bar != source && bar.SpacerFloor != floor)
				{
					bar.RefreshSpacers();
				}
			}
		}
	}

	// Clones the sound button into the options strip's grid (sorted by name) and widens the strip's background by one cell.
	public static void Install(OptionsMgr options)
	{
		if (options == null || options.m_SoundButton == null || options.m_ButtonGrid == null)
		{
			return;
		}
		try
		{
			var grid = options.m_ButtonGrid.transform;
			if (grid.Find(ButtonName) != null)
			{
				return;
			}
			var template = options.m_SoundButton.transform.parent;
			CloneButton(template, grid, template.localPosition);
			if (options.m_Background != null)
			{
				var body = options.m_Background.GetComponent<UISprite>();
				if (body != null)
				{
					body.width += Mathf.RoundToInt(options.m_ButtonGrid.cellWidth);
				}
			}
			options.m_ButtonGrid.Reposition();
		}
		catch (Exception ex)
		{
			DebugLog.Error("[HealthBarStyle] Install failed: " + ex);
		}
	}

	// The pause menu's left column: Continue / Retry / World Map hang from the top of the screen, the sound button
	// sits 50 above the bottom. The UI is always 720 high, so a button 100 above the sound button leaves ~115 free
	// below the World Map button. It rides the sound button's enter/leave animation (same parent).
	private const float PauseMenuSpacing = 100f;

	public static void InstallInPauseMenu(BattlePausedPopup popup)
	{
		if (popup == null || popup.m_SoundButton == null)
		{
			return;
		}
		try
		{
			var template = popup.m_SoundButton.transform.parent;
			var parent = template.parent;
			if (parent == null || parent.Find(ButtonName) != null)
			{
				return;
			}
			CloneButton(template, parent, template.localPosition + new Vector3(0f, PauseMenuSpacing, 0f));
		}
		catch (Exception ex)
		{
			DebugLog.Error("[HealthBarStyle] Pause menu install failed: " + ex);
		}
	}

	// A copy of a round button (template = the button's holder) with its "Icon" sprite swapped for the style icon.
	private static void CloneButton(Transform template, Transform parent, Vector3 localPosition)
	{
		var clone = UnityEngine.Object.Instantiate(template.gameObject);
		clone.name = ButtonName;
		clone.transform.parent = parent;
		clone.transform.localScale = template.localScale;
		clone.transform.localRotation = template.localRotation;
		clone.transform.localPosition = localPosition;
		UITexture icon = null;
		foreach (var sprite in clone.GetComponentsInChildren<UISprite>(true))
		{
			if (sprite.name != "Icon")
			{
				continue;
			}
			sprite.enabled = false;
			var go = new GameObject("HealthBarStyleIcon");
			go.layer = sprite.gameObject.layer;
			go.transform.parent = sprite.transform.parent;
			go.transform.localPosition = sprite.transform.localPosition;
			go.transform.localRotation = Quaternion.identity;
			go.transform.localScale = Vector3.one;
			icon = go.AddComponent<UITexture>();
			icon.width = IconSize;
			icon.height = IconSize;
			icon.depth = sprite.depth;
			break;
		}
		ShowIcon(icon);
		var trigger = clone.GetComponentInChildren<UIInputTrigger>(true);
		if (trigger != null)
		{
			trigger.Clicked += () =>
			{
				Current = Next(Current);
				ShowIcon(icon);
			};
		}
	}

	private static void ShowIcon(UITexture icon)
	{
		if (icon == null)
		{
			return;
		}
		icon.mainTexture = Resources.Load<Texture2D>(IconTextures[(int)Current]);
	}
}

// Keeps a health bar invisible while the style is Hidden (and shows it again when the style changes away from it). Runs its LateUpdate before NGUI's panels (which
// draw in their LateUpdate) and after the bar's Show/Hide animations, which animate the same panel alpha.
[DefaultExecutionOrder(-1000)]
public class HealthBarHider : MonoBehaviour
{
	private UIPanel m_Panel;

	private bool m_Hid;

	private void Awake()
	{
		m_Panel = GetComponent<UIPanel>();
	}

	private void LateUpdate()
	{
		if (m_Panel == null)
		{
			return;
		}
		if (HealthBarStyle.Current == HealthBarStyle.Style.Hidden)
		{
			m_Panel.alpha = 0f;
			m_Hid = true;
		}
		else if (m_Hid)
		{
			m_Panel.alpha = 1f;
			m_Hid = false;
		}
	}
}
