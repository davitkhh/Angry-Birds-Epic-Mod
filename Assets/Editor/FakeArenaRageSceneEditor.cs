using System;
using System.Collections.Generic;
using System.Linq;
using SmoothMoves;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Inspector for FakeArenaRageScene: a frame slider for Red's clip with step buttons, the jump controls, clip pickers for
// Red and the enemy birds, and the Heroic Strike effects. Everything set in play mode (frame, jump, clips, toggles,
// banner parts, effects, moved slots) is written back to the scene when play mode ends, so the chosen moment sticks;
// save the scene to keep it.
[CustomEditor(typeof(FakeArenaRageScene))]
public class FakeArenaRageSceneEditor : Editor
{
	private static readonly Dictionary<string, string[]> s_PrefabClips = new Dictionary<string, string[]>();

	public override void OnInspectorGUI()
	{
		var scene = (FakeArenaRageScene)target;
		serializedObject.Update();
		EditorGUILayout.HelpBox(Application.isPlaying ? "Scrub the frame and jump below. Changes are kept when you stop play mode." : "Press Play to see the scene, then pick the moment here.", MessageType.Info);

		EditorGUILayout.LabelField("Red's rage moment", EditorStyles.boldLabel);
		ClipPopup("m_RedClip", "Red Clip", scene.m_RedClipNames, "RedBird");
		var frameProp = serializedObject.FindProperty("m_RageFrame");
		var count = scene.m_RageFrameCount;
		using (new EditorGUI.DisabledScope(scene.m_PlayLive))
		{
			if (count > 0)
			{
				EditorGUILayout.BeginHorizontal();
				frameProp.floatValue = EditorGUILayout.Slider(new GUIContent("Rage Frame", "Frame of Red's clip (0-" + count + ")"), frameProp.floatValue, 0f, count);
				if (GUILayout.Button("◀", GUILayout.Width(28f)))
				{
					frameProp.floatValue = Mathf.Max(0f, Mathf.Round(frameProp.floatValue) - 1f);
				}
				if (GUILayout.Button("▶", GUILayout.Width(28f)))
				{
					frameProp.floatValue = Mathf.Min(count, Mathf.Round(frameProp.floatValue) + 1f);
				}
				EditorGUILayout.EndHorizontal();
			}
			else
			{
				EditorGUILayout.PropertyField(frameProp, new GUIContent("Rage Frame"));
			}
		}
		if (count > 0)
		{
			var info = count + " frames at " + scene.m_RageFps + " fps";
			if (scene.m_MovementFrame >= 0f)
			{
				info += ". Jump: frames " + scene.m_MovementFrame + "-" + (scene.m_MovementFrame + FakeArenaRageScene.JumpDuration * scene.m_RageFps).ToString("0.#");
			}
			if (scene.m_ImpactFrame >= 0f)
			{
				info += ", impact: frame " + scene.m_ImpactFrame;
			}
			EditorGUILayout.LabelField(info + ".", EditorStyles.miniLabel);
		}
		var follows = serializedObject.FindProperty("m_JumpFollowsAnimation");
		EditorGUILayout.PropertyField(follows, new GUIContent("Jump Follows Frame", follows.tooltip));
		using (new EditorGUI.DisabledScope(follows.boolValue || scene.m_PlayLive))
		{
			EditorGUILayout.PropertyField(serializedObject.FindProperty("m_JumpProgress"), new GUIContent("Jump Progress", "0 = Red's slot, 1 = landed in front of the banner."));
		}
		EditorGUILayout.PropertyField(serializedObject.FindProperty("m_PlayLive"));

		EditorGUILayout.Space();
		EditorGUILayout.LabelField("Enemy team", EditorStyles.boldLabel);
		EnemyBird("Chuck", scene.m_ChuckClipNames, "YellowBird", scene.m_ChuckFrameCount);
		EnemyBird("Bomb", scene.m_BombClipNames, "BlackBird", scene.m_BombFrameCount);
		EnemyBird("Matilda", scene.m_MatildaClipNames, "WhiteBird", scene.m_MatildaFrameCount);
		EditorGUILayout.PropertyField(serializedObject.FindProperty("m_AnimateOthers"));

		EditorGUILayout.Space();
		EditorGUILayout.LabelField("Heroic Strike effects", EditorStyles.boldLabel);
		EditorGUILayout.PropertyField(serializedObject.FindProperty("m_ShowEffects"));
		var effectsFollow = serializedObject.FindProperty("m_EffectsFollowFrame");
		EditorGUILayout.PropertyField(effectsFollow, new GUIContent("Effects Follow Frame", effectsFollow.tooltip));
		using (new EditorGUI.DisabledScope(effectsFollow.boolValue || scene.m_PlayLive))
		{
			var effectsFrame = serializedObject.FindProperty("m_EffectsFrame");
			var effectsCount = scene.m_EffectsFrameCount > 0 ? scene.m_EffectsFrameCount : count;
			if (effectsCount > 0)
			{
				EditorGUILayout.BeginHorizontal();
				effectsFrame.floatValue = EditorGUILayout.Slider(new GUIContent("Effects Frame", effectsFrame.tooltip), effectsFrame.floatValue, 0f, effectsCount);
				if (GUILayout.Button("◀", GUILayout.Width(28f)))
				{
					effectsFrame.floatValue = Mathf.Max(0f, Mathf.Round(effectsFrame.floatValue) - 1f);
				}
				if (GUILayout.Button("▶", GUILayout.Width(28f)))
				{
					effectsFrame.floatValue = Mathf.Min(effectsCount, Mathf.Round(effectsFrame.floatValue) + 1f);
				}
				EditorGUILayout.EndHorizontal();
			}
			else
			{
				EditorGUILayout.PropertyField(effectsFrame, new GUIContent("Effects Frame"));
			}
		}
		EditorGUILayout.PropertyField(serializedObject.FindProperty("m_Effects"), true);
		if (GUILayout.Button("Reset to Heroic Strike's effects"))
		{
			Undo.RecordObject(scene, "Reset effects");
			scene.m_Effects = FakeArenaRageScene.DefaultEffects();
			EditorUtility.SetDirty(scene);
			serializedObject.Update();
		}


		EditorGUILayout.Space();
		EditorGUILayout.LabelField("Enemy banner (applied on Play)", EditorStyles.boldLabel);
		EditorGUILayout.PropertyField(serializedObject.FindProperty("m_BannerFlag"));
		EditorGUILayout.PropertyField(serializedObject.FindProperty("m_BannerFlagColor"));
		EditorGUILayout.PropertyField(serializedObject.FindProperty("m_BannerTip"));
		EditorGUILayout.PropertyField(serializedObject.FindProperty("m_BannerEmblem"));

		EditorGUILayout.Space();
		EditorGUILayout.LabelField("Slots", EditorStyles.boldLabel);
		EditorGUILayout.PropertyField(serializedObject.FindProperty("m_RedSlot"));
		EditorGUILayout.PropertyField(serializedObject.FindProperty("m_ChuckSlot"));
		EditorGUILayout.PropertyField(serializedObject.FindProperty("m_BombSlot"));
		EditorGUILayout.PropertyField(serializedObject.FindProperty("m_MatildaSlot"));
		EditorGUILayout.PropertyField(serializedObject.FindProperty("m_BannerSlot"));
		serializedObject.ApplyModifiedProperties();
		if (Application.isPlaying)
		{
			Repaint();
		}
	}

	// Clip, Loop, and the frame it holds when not looping (slider once play mode has read the clip's length).
	private void EnemyBird(string label, string[] names, string prefabName, int frameCount)
	{
		ClipPopup("m_" + label + "Clip", label + " Clip", names, prefabName);
		var loop = serializedObject.FindProperty("m_" + label + "Loop");
		var frame = serializedObject.FindProperty("m_" + label + "Frame");
		EditorGUI.indentLevel++;
		EditorGUILayout.PropertyField(loop, new GUIContent("Loop", loop.tooltip));
		using (new EditorGUI.DisabledScope(loop.boolValue))
		{
			if (frameCount > 0)
			{
				EditorGUILayout.BeginHorizontal();
				frame.floatValue = EditorGUILayout.Slider(new GUIContent("Frame", label + " holds this frame of the clip (0-" + frameCount + ")"), frame.floatValue, 0f, frameCount);
				if (GUILayout.Button("◀", GUILayout.Width(28f)))
				{
					frame.floatValue = Mathf.Max(0f, Mathf.Round(frame.floatValue) - 1f);
				}
				if (GUILayout.Button("▶", GUILayout.Width(28f)))
				{
					frame.floatValue = Mathf.Min(frameCount, Mathf.Round(frame.floatValue) + 1f);
				}
				EditorGUILayout.EndHorizontal();
			}
			else
			{
				EditorGUILayout.PropertyField(frame, new GUIContent("Frame"));
			}
		}
		EditorGUI.indentLevel--;
	}

	// A dropdown of the rig's clips (read in play mode; in edit mode from the rig prefab), plus a text field for any name.
	private void ClipPopup(string propertyName, string label, string[] names, string prefabName)
	{
		var prop = serializedObject.FindProperty(propertyName);
		if (names == null || names.Length == 0)
		{
			names = PrefabClips(prefabName);
		}
		if (names.Length == 0)
		{
			EditorGUILayout.PropertyField(prop, new GUIContent(label));
			return;
		}
		var options = names.ToList();
		var index = options.IndexOf(prop.stringValue);
		if (index < 0)
		{
			options.Insert(0, prop.stringValue + " (missing)");
			index = 0;
		}
		var picked = EditorGUILayout.Popup(label, index, options.ToArray());
		if (picked != index)
		{
			prop.stringValue = options[picked];
		}
	}

	private static string[] PrefabClips(string prefabName)
	{
		string[] names;
		if (s_PrefabClips.TryGetValue(prefabName, out names))
		{
			return names;
		}
		names = new string[0];
		try
		{
			var prefab = UnityEngine.Resources.Load<GameObject>("Prefabs/4_Characters/1_Birds/" + prefabName);
			var bones = prefab != null ? prefab.GetComponent<BoneAnimation>() : null;
			var animation = prefab != null ? prefab.GetComponent<Animation>() : null;
			if (bones != null && animation != null)
			{
				var list = new List<string>();
				for (var i = 0; i < animation.GetClipCount(); i++)
				{
					var name = bones.GetAnimationClipName(i);
					if (!string.IsNullOrEmpty(name))
					{
						list.Add(name);
					}
				}
				names = list.ToArray();
			}
		}
		catch (Exception)
		{
			names = new string[0];
		}
		s_PrefabClips[prefabName] = names;
		return names;
	}
}

[InitializeOnLoad]
public static class FakeArenaRageScenePlayModeKeeper
{
	private const string StateKey = "FakeArenaRageScene.PlayModeState.v2";

	[Serializable]
	private class SlotPosition
	{
		public string Name;

		public Vector3 LocalPosition;
	}

	[Serializable]
	private class State
	{
		public string Component;

		public List<SlotPosition> Slots = new List<SlotPosition>();
	}

	static FakeArenaRageScenePlayModeKeeper()
	{
		EditorApplication.playModeStateChanged -= OnPlayModeChanged;
		EditorApplication.playModeStateChanged += OnPlayModeChanged;
	}

	private static Transform[] Slots(FakeArenaRageScene scene)
	{
		return new[] { scene.m_RedSlot, scene.m_ChuckSlot, scene.m_BombSlot, scene.m_MatildaSlot, scene.m_BannerSlot };
	}

	private static void OnPlayModeChanged(PlayModeStateChange change)
	{
		if (change == PlayModeStateChange.ExitingPlayMode)
		{
			var scene = UnityEngine.Object.FindObjectOfType<FakeArenaRageScene>();
			if (scene == null)
			{
				SessionState.EraseString(StateKey);
				return;
			}
			if (scene.m_PlayLive)
			{
				scene.m_RageFrame = Mathf.Round(Mathf.Min(scene.m_RageFrame, scene.m_RageFrameCount));
			}
			var state = new State { Component = EditorJsonUtility.ToJson(scene) };
			foreach (var slot in Slots(scene))
			{
				if (slot != null)
				{
					state.Slots.Add(new SlotPosition { Name = slot.name, LocalPosition = slot.localPosition });
				}
			}
			SessionState.SetString(StateKey, JsonUtility.ToJson(state));
		}
		else if (change == PlayModeStateChange.EnteredEditMode)
		{
			var json = SessionState.GetString(StateKey, string.Empty);
			SessionState.EraseString(StateKey);
			var scene = UnityEngine.Object.FindObjectOfType<FakeArenaRageScene>();
			if (string.IsNullOrEmpty(json) || scene == null)
			{
				return;
			}
			var state = JsonUtility.FromJson<State>(json);
			Undo.RecordObject(scene, "Keep play mode values");
			// The slot references are the edit mode objects: keep them, take every value.
			var slots = Slots(scene);
			EditorJsonUtility.FromJsonOverwrite(state.Component, scene);
			scene.m_RedSlot = slots[0];
			scene.m_ChuckSlot = slots[1];
			scene.m_BombSlot = slots[2];
			scene.m_MatildaSlot = slots[3];
			scene.m_BannerSlot = slots[4];
			scene.m_PlayLive = false;
			foreach (var slot in slots)
			{
				var saved = slot != null ? state.Slots.Find(s => s.Name == slot.name) : null;
				if (saved != null && slot.localPosition != saved.LocalPosition)
				{
					Undo.RecordObject(slot, "Keep play mode slot");
					slot.localPosition = saved.LocalPosition;
				}
			}
			EditorUtility.SetDirty(scene);
			EditorSceneManager.MarkSceneDirty(scene.gameObject.scene);
		}
	}
}
