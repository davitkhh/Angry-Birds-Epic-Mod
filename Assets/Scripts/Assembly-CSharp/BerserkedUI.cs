using System.Linq;
using ABH.GameDatas.Battle.Skills;
using ABH.GameDatas.Interfaces;
using UnityEngine;

// "[horned skull]: 30%" counter left of the health bar in the tap-and-hold character overlay, for combatants with the
// Berserked passive (IncreaseDamageByHealthLost). Icon = Resources/UI/BerserkedIcon (ArtSource/BerserkedIcon/make_icon.py),
// drawn in the attack strip red (SkillBlind m_OffensiveColor) and Shade; colon and number are in Shade.
public static class BerserkedUI
{
	public const string RootName = "BerserkedCounter";

	public static readonly Color Shade = new Color32(0xA8, 0x33, 0x36, 0xFF);

	private const float IconBox = 28f;

	private const int FontSize = 22;

	private const float Gap = 8f;

	private static Texture2D s_Icon;

	public static Texture2D Icon
	{
		get
		{
			if (s_Icon == null)
			{
				s_Icon = Resources.Load<Texture2D>("UI/BerserkedIcon");
			}
			return s_Icon;
		}
	}

	public static string Format(float bonus)
	{
		return ": " + Mathf.RoundToInt(bonus) + "%";
	}

	// Shows (or removes) the counter in the health row. Returns the label so the overlay can keep it up to date.
	public static UILabel Show(Transform row, UILabel style, ICombatant combatant)
	{
		float bonus;
		return IncreaseDamageByHealthLost.TryGetBonus(combatant, out bonus) ? ShowValue(row, style, bonus) : ShowValue(row, style, null);
	}

	public static UILabel ShowValue(Transform row, UILabel style, float? bonus)
	{
		if (row == null)
		{
			return null;
		}
		var old = row.Find(RootName);
		if (old != null)
		{
			old.name = RootName + "_Destroyed";
			old.gameObject.SetActive(false);
			if (Application.isPlaying)
			{
				Object.Destroy(old.gameObject);
			}
			else
			{
				Object.DestroyImmediate(old.gameObject);
			}
		}
		if (!bonus.HasValue || Icon == null)
		{
			return null;
		}
		// Right edge: just left of the leftmost thing in the row (the heart in front of the bar)
		var widgets = row.GetComponentsInChildren<UIWidget>(false).Where(w => w.enabled && w.width > 0 && !(w is UILabel)).ToList();
		var left = widgets.Count > 0 ? widgets.Min(w => row.InverseTransformPoint(w.worldCorners[0]).x) : -100f;
		var root = new GameObject(RootName).transform;
		root.gameObject.layer = row.gameObject.layer;
		root.parent = row;
		root.localRotation = Quaternion.identity;
		root.localScale = Vector3.one;
		var depth = style != null ? style.depth : 10;
		var label = AmmoUI.CreateLabel(root, style, Format(bonus.Value), Shade, UIWidget.Pivot.Left, FontSize, depth, "Value");
		label.effectStyle = UILabel.Effect.None;
		var icon = AmmoUI.CreateIcon(root, new AmmoUI.IconSource { Texture = Icon, Uv = new Rect(0f, 0f, 1f, 1f), Size = new Vector2(Icon.width, Icon.height) }, IconBox, depth, "Icon");
		icon.cachedTransform.localPosition = new Vector3(IconBox * 0.5f, 0f, 0f);
		label.cachedTransform.localPosition = new Vector3(IconBox + 1f, 1f, 0f);
		root.gameObject.AddComponent<BerserkedCounter>().Init(label);
		root.localPosition = new Vector3(Mathf.Round(left - Gap - (IconBox + 1f + label.printedSize.x)), 0f, 0f);
		return label;
	}
}

// Keeps the counter's right edge in place when the number gets longer.
public class BerserkedCounter : MonoBehaviour
{
	private UILabel m_Label;

	public void Init(UILabel label)
	{
		m_Label = label;
	}

	public void SetBonus(float bonus)
	{
		if (m_Label == null)
		{
			return;
		}
		var text = BerserkedUI.Format(bonus);
		if (m_Label.text == text)
		{
			return;
		}
		var before = m_Label.printedSize.x;
		m_Label.text = text;
		var grow = m_Label.printedSize.x - before;
		transform.localPosition -= new Vector3(Mathf.Round(grow), 0f, 0f);
	}
}
