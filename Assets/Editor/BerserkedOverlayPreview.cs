using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// Preview of the Berserked counter in the pig character overlay (InfoOverlays.unity), edit mode, mock values.
// Request: Temp/BerserkedOverlayPreview.request. Output: Temp/BerserkedOverlayPreview_<bonus>.png (+ .log). Scene closed unsaved.
public static class BerserkedOverlayPreview
{
	private const string RequestFile = "Temp/BerserkedOverlayPreview.request";

	private const string LogFile = "Temp/BerserkedOverlayPreview.log";

	private const string ScenePath = "Assets/Scenes/0_Generic/1_Interface/InfoOverlays.unity";

	private const BindingFlags Fields = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;

	[InitializeOnLoadMethod]
	private static void Init()
	{
		EditorApplication.update -= Poll;
		EditorApplication.update += Poll;
	}

	private static void Poll()
	{
		if (!File.Exists(RequestFile) || EditorApplication.isCompiling || EditorApplication.isUpdating || EditorApplication.isPlayingOrWillChangePlaymode)
		{
			return;
		}
		File.Delete(RequestFile);
		var log = new StringBuilder();
		try
		{
			Render(log);
		}
		catch (Exception e)
		{
			log.AppendLine("EXCEPTION " + e);
		}
		File.WriteAllText(LogFile, log.ToString());
	}

	private static T Get<T>(object o, string field) where T : class
	{
		return o.GetType().GetField(field, Fields).GetValue(o) as T;
	}

	private static void Render(StringBuilder log)
	{
		var previousActive = SceneManager.GetActiveScene();
		if (SceneManager.GetSceneByPath(ScenePath).isLoaded)
		{
			log.AppendLine("InfoOverlays is open in the editor; close it first");
			return;
		}
		var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);
		try
		{
			SceneManager.SetActiveScene(scene);
			var overlay = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<CharacterOverlay>(true)).First(o => o.name == "InfoOverlay_Character");
			for (var t = overlay.transform; t != null; t = t.parent)
			{
				t.gameObject.SetActive(true);
			}
			var animation = overlay.GetComponent<Animation>();
			var enter = animation != null ? animation.GetClip("InfoOverlay_Enter") : null;
			if (enter != null)
			{
				enter.SampleAnimation(overlay.gameObject, enter.length);
			}
			Get<UILabel>(overlay, "m_Header").text = "Voodoo Berserker";
			Get<UILabel>(overlay, "m_HealthText").text = "203/290";
			var power = Get<UILabel>(overlay, "m_PowerLevelText");
			power.gameObject.SetActive(false);
			var powerIcon = Get<GameObject>(overlay, "m_PowerLevelIcon");
			if (powerIcon != null)
			{
				powerIcon.SetActive(false);
			}
			Get<UISprite>(overlay, "m_HealthBar").fillAmount = 0.7f;
			overlay.m_EffectsRoot.gameObject.SetActive(false);
			var row = Get<Transform>(overlay, "m_HealthBarTransform");
			row.localPosition = new Vector3(0f, 225f, 0f);
			foreach (var w in row.GetComponentsInChildren<UIWidget>(true))
			{
				log.AppendLine("row widget " + w.name + " " + w.GetType().Name + " active " + w.gameObject.activeInHierarchy + " x " + row.InverseTransformPoint(w.worldCorners[0]).x + ".." + row.InverseTransformPoint(w.worldCorners[2]).x + " depth " + w.depth);
			}
			var blinds = Get<List<SkillBlind>>(overlay, "m_SkillBlinds");
			for (var i = 0; i < blinds.Count; i++)
			{
				Get<UILabel>(blinds[i], "m_SkillName").text = i == 0 ? "Nom Nom" : "Berserked";
				Get<UILabel>(blinds[i], "m_SkillDescription").text = "Deals 28 damage.";
				Get<UISprite>(blinds[i], "m_Background").color = (Color)Get<object>(blinds[i], i == 0 ? "m_OffensiveColor" : "m_PassiveColor");
				if (blinds[i].ChargeProgressTemplate != null)
				{
					blinds[i].ChargeProgressTemplate.SetActive(false);
				}
			}
			foreach (var bonus in new[] { 0, 30, 145 })
			{
				var label = BerserkedUI.ShowValue(row, power, bonus);
				log.AppendLine("counter " + bonus + " at " + (label != null ? label.transform.parent.localPosition.ToString() : "none"));
				AmmoOverlayPreview.RenderOverlay(overlay, "Temp/BerserkedOverlayPreview_" + bonus + ".png", log);
			}
		}
		finally
		{
			if (previousActive.IsValid())
			{
				SceneManager.SetActiveScene(previousActive);
			}
			EditorSceneManager.CloseScene(scene, true);
		}
	}
}
