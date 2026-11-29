using ABH.GameDatas.Battle;
using ABH.GameDatas.Interfaces;
using UnityEngine;

// A bird's rage name strip (tap-and-hold blinds and PaperTargeting's papers) shows how full the side's rage is, the
// way ammo strips show their ammo (AmmoPlateBar): the strip's own colour fills it from the left as far as the rage
// goes, the empty part is the paler AmmoUI.LapColor(colour, 0). Follows the rage live and the plate's width (papers
// resize). Only in battle (the combatant needs a battle view).
public class RagePlateBar : MonoBehaviour
{
	public const string FillName = "RageFill";

	private UISprite m_Plate;

	private UISprite m_Fill;

	private Color m_BaseColor;

	private ICombatant m_User;

	public static bool IsRageSkill(SkillBattleDataBase skill, ICombatant invoker)
	{
		return skill != null && invoker is BirdCombatant && invoker.GetSkill(2) == skill;
	}

	public static float GetRage01(ICombatant user)
	{
		var view = user != null ? user.CombatantView : null;
		if (view == null || view.m_BattleMgr == null || view.m_BattleMgr.Model == null)
		{
			return -1f;
		}
		return Mathf.Clamp01(view.m_BattleMgr.Model.GetFactionRage(user.CombatantFaction) / 100f);
	}

	public static void ShowOnSkillPlate(UISprite plate, SkillBattleDataBase skill, ICombatant invoker)
	{
		if (plate == null || !IsRageSkill(skill, invoker) || GetRage01(invoker) < 0f)
		{
			return;
		}
		var header = plate.cachedTransform.parent;
		var fill = AmmoUI.BuildPlateFill(header, plate);
		fill.gameObject.name = FillName;
		var bar = header.GetComponent<RagePlateBar>() ?? header.gameObject.AddComponent<RagePlateBar>();
		bar.Init(plate, fill, invoker);
	}

	public void Init(UISprite plate, UISprite fill, ICombatant user)
	{
		m_Plate = plate;
		m_Fill = fill;
		m_BaseColor = plate.color;
		m_User = user;
		enabled = true;
		Apply();
	}

	public void Stop()
	{
		if (m_Plate != null && m_User != null)
		{
			m_Plate.color = m_BaseColor;
		}
		m_User = null;
		m_Fill = null;
		enabled = false;
	}

	private void LateUpdate()
	{
		Apply();
	}

	private void Apply()
	{
		if (m_Plate == null || m_User == null)
		{
			return;
		}
		var rage = GetRage01(m_User);
		if (rage < 0f)
		{
			return;
		}
		var full = rage >= 0.999f;
		var color = full ? m_BaseColor : AmmoUI.LapColor(m_BaseColor, 0);
		color.a = m_BaseColor.a;
		m_Plate.color = color;
		if (m_Fill == null)
		{
			return;
		}
		// The fill keeps to the plate's left edge (the plate may be re-pivoted / resized after the build)
		var plateLeft = m_Plate.cachedTransform.localPosition.x - m_Plate.pivotOffset.x * m_Plate.width;
		var fillPos = m_Fill.cachedTransform.localPosition;
		m_Fill.cachedTransform.localPosition = new Vector3(plateLeft, fillPos.y, fillPos.z);
		var width = Mathf.RoundToInt(m_Plate.width * rage);
		m_Fill.enabled = !full && width >= 2;
		m_Fill.width = Mathf.Max(2, width);
		m_Fill.height = m_Plate.height;
		m_Fill.color = m_BaseColor;
	}
}
