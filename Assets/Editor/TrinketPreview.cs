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
using Object = UnityEngine.Object;

// Edit-mode preview of the bird manager's Trinkets tab: trinket slots (icon, quantity, carrier bird heads) and the
// "Take From?" bubble, built from Window_BirdManager.unity (closed unsaved).
// Request: Temp/TrinketPreview.request. Output: Library/TrinketPreview/TrinketPreview.png + Temp/TrinketPreview.log.
public static class TrinketPreview
{
	private const string RequestFile = "Temp/TrinketPreview.request";

	private const string LogFile = "Temp/TrinketPreview.log";

	private const string ScenePath = "Assets/Scenes/2_Camp/2_Interface/Window_BirdManager.unity";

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
		Directory.CreateDirectory("Library/TrinketPreview");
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

	private static void Render(StringBuilder log)
	{
		if (SceneManager.GetSceneByPath(ScenePath).isLoaded)
		{
			log.AppendLine("Window_BirdManager is open in the editor; close it first");
			return;
		}
		var previousActive = SceneManager.GetActiveScene();
		var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);
		var made = new List<Object>();
		try
		{
			SceneManager.SetActiveScene(scene);
			var window = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<BirdWindowUI>(true)).First();
			for (var t = window.transform; t != null; t = t.parent)
			{
				t.gameObject.SetActive(true);
			}
			foreach (var anim in window.GetComponentsInChildren<Animation>(true))
			{
				foreach (AnimationState state in anim)
				{
					if (state.clip != null && state.clip.name.EndsWith("_Enter"))
					{
						state.clip.SampleAnimation(anim.gameObject, state.clip.length);
					}
				}
			}
			var flags = BindingFlags.NonPublic | BindingFlags.Instance;
			var grid = (UIGrid)typeof(BirdWindowUI).GetField("m_ItemGrid", flags).GetValue(window);
			var slotPrefab = (InventoryItemSlot)typeof(BirdWindowUI).GetField("ItemSlotPrefab", flags).GetValue(window);
			var header = (UILabel)typeof(BirdWindowUI).GetField("m_HeaderNameAndClassName", flags).GetValue(window);
			header.text = "Trinkets";
			foreach (Transform child in grid.transform)
			{
				child.gameObject.SetActive(false);
			}
			var atlas = window.GetComponentsInChildren<UISprite>(true).Select(s => s.atlas).First(a => a != null && a.GetSprite("Target_RedBird") != null && a.GetSprite("Toaster") != null);
			var icon = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Resources/UI/Trinket_GoldTooth.png");
			// (available, owned, carriers)
			var states = new[]
			{
				new { a = 0, o = 3, c = new[] { "Target_RedBird", "Target_YellowBird", "Target_BlueBirds" } },
				new { a = 1, o = 1, c = new string[0] },
				new { a = 0, o = 1, c = new[] { "Target_BlackBird" } },
				new { a = 2, o = 7, c = new[] { "Target_RedBird", "Target_YellowBird", "Target_WhiteBird", "Target_BlackBird", "Target_BlueBirds" } },
			};
			var slots = new List<InventoryItemSlot>();
			for (var i = 0; i < states.Length; i++)
			{
				var slot = (InventoryItemSlot)PrefabUtility.InstantiatePrefab(slotPrefab);
				made.Add(slot.gameObject);
				slot.name = (i + 1).ToString("000") + "_Trinket";
				slot.transform.parent = grid.transform;
				slot.transform.localScale = Vector3.one;
				slot.transform.localPosition = Vector3.zero;
				TrinketSlotView.SetIcon(slot.TrinketIconSprite, icon);
				slot.SetTrinketState(states[i].a, states[i].o, states[i].c, atlas);
				slots.Add(slot);
			}
			grid.Reposition();
			var uiCamera = NGUITools.FindCameraForLayer(window.gameObject.layer);
			if (uiCamera != null)
			{
				uiCamera.aspect = 1366f / 768f;
			}
			// bottom bar instead of the class/equipment info
			var equipmentInfo = (Component)typeof(BirdWindowUI).GetField("m_EquipmentInfo", flags).GetValue(window);
			var enchInfo = (Component)typeof(BirdWindowUI).GetField("m_EnchantableEquipmentInfo", flags).GetValue(window);
			window.m_ClassInfo.gameObject.SetActive(false);
			enchInfo.gameObject.SetActive(false);
			equipmentInfo.gameObject.SetActive(false);
			var bar = TrinketInfoBar.Create(equipmentInfo.gameObject, atlas, null, null);
			slots[0].Select();
			bar.Show("Gold Tooth", icon, 2, 6, true, true);
			Shoot(window.gameObject, "Library/TrinketPreview/TrinketPreview.png", log);
			TrinketTakePopup.Open(window.transform, bar.EquipButton, bar.EquipButtonTop, atlas, header, new[] { "Target_RedBird", "Target_YellowBird", "Target_BlueBirds" }, null, null);
			bar.Show("Gold Tooth", icon, 0, 6, true, false);
			Shoot(window.gameObject, "Library/TrinketPreview/TrinketPreview_1.png", log);
			foreach (var p in window.GetComponentsInChildren<TrinketTakePopup>(true))
			{
				Object.DestroyImmediate(p.gameObject);
			}
			foreach (var w in slots[0].GetComponentsInChildren<UIWidget>(true))
			{
				log.AppendLine("  " + w.name + " d" + w.depth + " " + w.width + "x" + w.height + " pos " + w.transform.localPosition + " panel " + (w.panel != null ? w.panel.name + " d" + w.panel.depth : "null"));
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

	private static void Shoot(GameObject root, string output, StringBuilder log)
	{
		var flags = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;
		foreach (var rect in root.GetComponentsInChildren<UIRect>().OrderBy(r => r is UIPanel ? 0 : 1))
		{
			foreach (var method in new[] { "OnEnable", "Start", "Update" })
			{
				var m = rect.GetType().GetMethod(method, flags, null, Type.EmptyTypes, null);
				if (m != null)
				{
					try { m.Invoke(rect, null); } catch (Exception) { }
				}
			}
		}
		var updateFrame = typeof(UIPanel).GetField("mUpdateFrame", BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance);
		var lateUpdate = typeof(UIPanel).GetMethod("LateUpdate", BindingFlags.NonPublic | BindingFlags.Instance);
		for (var pass = 0; pass < 3 && UIPanel.list.Count > 0; pass++)
		{
			foreach (var panel in UIPanel.list.ToList())
			{
				updateFrame.SetValue(updateFrame.IsStatic ? null : panel, -1);
			}
			lateUpdate.Invoke(UIPanel.list[0], null);
		}
		var camera = NGUITools.FindCameraForLayer(root.layer) ?? root.GetComponentInChildren<Camera>(true);
		if (camera == null)
		{
			log.AppendLine("no camera");
			return;
		}
		var hidden = new List<Renderer>();
		foreach (var drawCall in UIDrawCall.activeList)
		{
			var renderer = drawCall != null ? drawCall.GetComponent<Renderer>() : null;
			if (renderer != null && renderer.enabled && (drawCall.manager == null || !drawCall.manager.transform.IsChildOf(root.transform)))
			{
				renderer.enabled = false;
				hidden.Add(renderer);
			}
		}
		var rt = new RenderTexture(1366, 768, 24);
		var previous = camera.targetTexture;
		var previousColor = camera.backgroundColor;
		var previousClear = camera.clearFlags;
		camera.targetTexture = rt;
		camera.clearFlags = CameraClearFlags.SolidColor;
		camera.backgroundColor = new Color(0.25f, 0.35f, 0.45f, 1f);
		camera.Render();
		camera.targetTexture = previous;
		camera.backgroundColor = previousColor;
		camera.clearFlags = previousClear;
		foreach (var renderer in hidden)
		{
			renderer.enabled = true;
		}
		RenderTexture.active = rt;
		var image = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
		image.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
		image.Apply();
		RenderTexture.active = null;
		File.WriteAllBytes(output, image.EncodeToPNG());
		log.AppendLine("rendered " + output + " from " + camera.name);
		Object.DestroyImmediate(image);
		rt.Release();
		Object.DestroyImmediate(rt);
	}
}
