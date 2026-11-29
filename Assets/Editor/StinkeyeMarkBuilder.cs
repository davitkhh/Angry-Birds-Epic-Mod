using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Builds Stinkeye's mark on birds, SkillFX_Curse_StinkeyeMark: a big spinning crosshair (StinkeyeMark.cs) with a
// blade at the outer end of each line for empowered marks. Textures from ArtSource/Stinkeye/stinkeye_mark.py
// (geometry constants below must match it).
// Run from the menu, or write Temp/StinkeyeMarkBuild.request from a terminal (log in Temp/StinkeyeMarkBuild.log,
// previews over the bird rigs in Temp/StinkeyeMarkPreview_*.png).
public static class StinkeyeMarkBuilder
{
	private const string RequestFile = "Temp/StinkeyeMarkBuild.request";
	private const string LogFile = "Temp/StinkeyeMarkBuild.log";

	private const string MarkTexture = "Assets/Texture2D/Stinkeye_Mark.png";
	private const string SpikeTexture = "Assets/Texture2D/Stinkeye_Spike.png";
	private const string StreakTexture = "Assets/Texture2D/Stinkeye_Streak.png";
	private const string MarkMaterial = "Assets/Material/Stinkeye_Mark.mat";
	private const string SpikeMaterial = "Assets/Material/Stinkeye_Spike.mat";
	private const string StreakMaterial = "Assets/Material/Stinkeye_Streak.mat";
	private const string MeshPath = "Assets/Mesh/Stinkeye_Meshes.asset";
	private const string ClipFolder = "Assets/AnimationClip/StinkeyeMark";
	public const string PrefabPath = "Assets/Resources/Prefabs/5_Skills/7_Curses/SkillFX_Curse_StinkeyeMark.prefab";

	// stinkeye_mark.py geometry (battle units)
	private const float MarkHalf = 216f;
	private const float LineOut = 210f;
	private const float SpikeHalfWidthUnits = 22f;
	private const float SpikeY0 = -16f;
	private const float SpikeY1 = 42f;
	private const float SpikeLength = 40f;

	[InitializeOnLoadMethod]
	private static void WatchForRequests()
	{
		EditorApplication.update -= Poll;
		EditorApplication.update += Poll;
	}

	private static void Poll()
	{
		if (!File.Exists(RequestFile) || EditorApplication.isCompiling || EditorApplication.isUpdating || EditorApplication.isPlayingOrWillChangePlaymode || Application.isPlaying)
		{
			return;
		}
		File.Delete(RequestFile);
		try
		{
			Build();
			File.WriteAllText(LogFile, "OK " + DateTime.Now.ToString("s") + "\n" + PrefabPath + "\n");
		}
		catch (Exception e)
		{
			File.WriteAllText(LogFile, "FAILED " + e + "\n");
			Debug.LogException(e);
		}
	}

	[MenuItem("Tools/Stinkeye Mark/Build SkillFX_Curse_StinkeyeMark")]
	public static void Build()
	{
		var markMat = CreateMaterial(MarkMaterial, ImportTexture(MarkTexture, 1024));
		var spikeMat = CreateMaterial(SpikeMaterial, ImportTexture(SpikeTexture, 512));
		var streakMat = CreateMaterial(StreakMaterial, ImportTexture(StreakTexture, 128));
		Mesh blade, streak;
		CreateMeshes(out blade, out streak);
		var start = SaveClip(BuildStartClip(), "Start");
		var loop = SaveClip(BuildLoopClip(), "Loop");
		var end = SaveClip(BuildEndClip(), "End");
		var root = BuildHierarchy(markMat, spikeMat, streakMat, blade, streak, start, loop, end);
		try
		{
			PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
		}
		finally
		{
			UnityEngine.Object.DestroyImmediate(root);
		}
		AssetDatabase.SaveAssets();
		RenderPreviews();
		Debug.Log("[StinkeyeMarkBuilder] built " + PrefabPath);
	}

	private static Texture2D ImportTexture(string path, int maxSize)
	{
		AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
		var importer = (TextureImporter)AssetImporter.GetAtPath(path);
		importer.textureType = TextureImporterType.Default;
		importer.alphaIsTransparency = true;
		importer.mipmapEnabled = false;
		importer.wrapMode = TextureWrapMode.Clamp;
		importer.filterMode = FilterMode.Bilinear;
		importer.maxTextureSize = maxSize;
		importer.textureCompression = TextureImporterCompression.Uncompressed;
		importer.SaveAndReimport();
		return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
	}

	private static Material CreateMaterial(string path, Texture2D texture)
	{
		var shader = Shader.Find("Unlit/Transparent Color");
		var material = AssetDatabase.LoadAssetAtPath<Material>(path);
		if (material == null)
		{
			material = new Material(shader);
			AssetDatabase.CreateAsset(material, path);
		}
		material.shader = shader;
		material.mainTexture = texture;
		material.SetColor("_Color", Color.white);
		EditorUtility.SetDirty(material);
		return material;
	}

	private static Mesh Quad(string name, float x0, float x1, float y0, float y1)
	{
		var mesh = new Mesh { name = name };
		mesh.vertices = new[] { new Vector3(x0, y0, 0f), new Vector3(x1, y0, 0f), new Vector3(x0, y1, 0f), new Vector3(x1, y1, 0f) };
		mesh.uv = new[] { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f) };
		mesh.triangles = new[] { 0, 2, 1, 2, 3, 1 };
		mesh.RecalculateNormals();
		mesh.RecalculateBounds();
		return mesh;
	}

	// Blade: pivot at its base (the line's outer end), in battle units. Streak: head at the origin, tail at +1.
	private static void CreateMeshes(out Mesh blade, out Mesh streak)
	{
		var newBlade = Quad("Stinkeye_Blade", -SpikeHalfWidthUnits, SpikeHalfWidthUnits, SpikeY0, SpikeY1);
		var newStreak = Quad("Stinkeye_Streak", -0.12f, 0.12f, -0.1f, 1f);
		var assets = AssetDatabase.LoadAllAssetsAtPath(MeshPath).OfType<Mesh>().ToList();
		if (assets.Count == 0)
		{
			AssetDatabase.CreateAsset(newBlade, MeshPath);
			AssetDatabase.AddObjectToAsset(newStreak, MeshPath);
			blade = newBlade;
			streak = newStreak;
		}
		else
		{
			// the main asset (blade) takes the file's name: tell them apart by main / sub asset
			var main = (Mesh)AssetDatabase.LoadMainAssetAtPath(MeshPath);
			blade = main;
			streak = assets.First(m => m != main);
			EditorUtility.CopySerialized(newBlade, blade);
			EditorUtility.CopySerialized(newStreak, streak);
			blade.name = "Stinkeye_Blade";
			streak.name = "Stinkeye_Streak";
			EditorUtility.SetDirty(blade);
			EditorUtility.SetDirty(streak);
		}
		AssetDatabase.SaveAssets();
	}

	private static AnimationCurve Curve(params float[] timeValuePairs)
	{
		var keys = new Keyframe[timeValuePairs.Length / 2];
		for (var i = 0; i < keys.Length; i++)
		{
			keys[i] = new Keyframe(timeValuePairs[i * 2], timeValuePairs[i * 2 + 1]);
		}
		var curve = new AnimationCurve(keys);
		for (var i = 0; i < keys.Length; i++)
		{
			AnimationUtility.SetKeyLeftTangentMode(curve, i, AnimationUtility.TangentMode.ClampedAuto);
			AnimationUtility.SetKeyRightTangentMode(curve, i, AnimationUtility.TangentMode.ClampedAuto);
		}
		return curve;
	}

	private static AnimationClip NewClip(string name, WrapMode wrap)
	{
		return new AnimationClip { name = name, legacy = true, frameRate = 30f, wrapMode = wrap };
	}

	private static void SetPop(AnimationClip clip, params float[] timeScalePairs)
	{
		clip.SetCurve("Pop", typeof(Transform), "localScale.x", Curve(timeScalePairs));
		clip.SetCurve("Pop", typeof(Transform), "localScale.y", Curve(timeScalePairs));
		clip.SetCurve("Pop", typeof(Transform), "localScale.z", Curve(0f, 1f));
	}

	private static void SetFade(AnimationClip clip, params float[] timeFadePairs)
	{
		clip.SetCurve("", typeof(StinkeyeMark), "m_Fade", Curve(timeFadePairs));
	}

	// Locks on: closes in from wider, fading in
	private static AnimationClip BuildStartClip()
	{
		var clip = NewClip("Start", WrapMode.Once);
		SetPop(clip, 0f, 1.6f, 0.2f, 0.95f, 0.3f, 1f);
		SetFade(clip, 0f, 0f, 0.12f, 1f, 0.3f, 1f);
		return clip;
	}

	private static AnimationClip BuildLoopClip()
	{
		var clip = NewClip("Loop", WrapMode.Loop);
		SetPop(clip, 0f, 1f, 1f, 1f);
		SetFade(clip, 0f, 1f, 1f, 1f);
		return clip;
	}

	// Mark gone: widens and fades
	private static AnimationClip BuildEndClip()
	{
		var clip = NewClip("End", WrapMode.Once);
		SetPop(clip, 0f, 1f, 0.3f, 1.3f);
		SetFade(clip, 0f, 1f, 0.3f, 0f);
		return clip;
	}

	private static AnimationClip SaveClip(AnimationClip clip, string name)
	{
		if (!AssetDatabase.IsValidFolder(ClipFolder))
		{
			AssetDatabase.CreateFolder("Assets/AnimationClip", "StinkeyeMark");
		}
		var path = ClipFolder + "/" + name + ".anim";
		var existing = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
		if (existing != null)
		{
			EditorUtility.CopySerialized(clip, existing);
			existing.name = clip.name;
			EditorUtility.SetDirty(existing);
			return existing;
		}
		AssetDatabase.CreateAsset(clip, path);
		return clip;
	}

	private static MeshRenderer AddRenderer(GameObject go, Mesh mesh, Material material)
	{
		go.AddComponent<MeshFilter>().sharedMesh = mesh;
		var renderer = go.AddComponent<MeshRenderer>();
		renderer.sharedMaterial = material;
		renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
		renderer.receiveShadows = false;
		renderer.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
		renderer.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
		return renderer;
	}

	private static GameObject BuildHierarchy(Material markMat, Material spikeMat, Material streakMat, Mesh blade, Mesh streak, AnimationClip start, AnimationClip loop, AnimationClip end)
	{
		var root = new GameObject("SkillFX_Curse_StinkeyeMark");
		var mark = root.AddComponent<StinkeyeMark>();
		var animation = root.AddComponent<Animation>();
		animation.playAutomatically = false;
		animation.AddClip(start, "Start");
		animation.AddClip(loop, "Loop");
		animation.AddClip(end, "End");
		animation.clip = start;

		var pop = new GameObject("Pop").transform;
		pop.SetParent(root.transform, false);
		var spin = new GameObject("Spin").transform;
		spin.SetParent(pop, false);

		var ring = new GameObject("Crosshair");
		ring.transform.SetParent(spin, false);
		ring.transform.localScale = new Vector3(MarkHalf * 2f, MarkHalf * 2f, 1f);
		var tinted = new List<Renderer> { AddRenderer(ring, Resources.GetBuiltinResource<Mesh>("Quad.fbx"), markMat) };

		// +y, -x, -y, +x: each pivot's +y points out along its line
		var spikes = new List<Transform>();
		for (var i = 0; i < 4; i++)
		{
			var pivot = new GameObject("Spike_" + i).transform;
			pivot.SetParent(spin, false);
			var angle = 90f * i;
			var dir = Quaternion.Euler(0f, 0f, angle) * Vector3.up;
			// in front of the crosshair so the blade's base covers the line's end
			pivot.localPosition = dir * LineOut + new Vector3(0f, 0f, -0.5f);
			pivot.localRotation = Quaternion.Euler(0f, 0f, angle);
			pivot.localScale = new Vector3(1f, 0f, 1f);
			var bladeGo = new GameObject("Blade");
			bladeGo.transform.SetParent(pivot, false);
			tinted.Add(AddRenderer(bladeGo, blade, spikeMat));
			pivot.gameObject.SetActive(false);
			spikes.Add(pivot);
		}

		mark.m_Spin = spin;
		mark.m_Tinted = tinted.ToArray();
		mark.m_Spikes = spikes.ToArray();
		mark.m_SpikeLength = SpikeLength;
		mark.m_Size = 0.85f;
		mark.m_DepthOffset = -300f;
		mark.m_StreakMesh = streak;
		mark.m_StreakMaterial = streakMat;
		SetLayer(root, 9);
		return root;
	}

	private static void SetLayer(GameObject go, int layer)
	{
		go.layer = layer;
		foreach (Transform child in go.transform)
		{
			SetLayer(child.gameObject, layer);
		}
	}

	// Edit-mode renders: the mark on each bird rig (on its BodyCenter, as in battle) at a few moments, plus a strip of
	// the empowered spikes growing.
	private static void RenderPreviews()
	{
		var scene = EditorSceneManager.NewPreviewScene();
		var rt = new RenderTexture(560, 560, 24, RenderTextureFormat.ARGB32);
		try
		{
			var camGo = new GameObject("PreviewCamera");
			EditorSceneManager.MoveGameObjectToScene(camGo, scene);
			var cam = camGo.AddComponent<Camera>();
			cam.scene = scene;
			cam.orthographic = true;
			cam.orthographicSize = 280f;
			cam.nearClipPlane = 1f;
			cam.farClipPlane = 4000f;
			cam.clearFlags = CameraClearFlags.SolidColor;
			cam.backgroundColor = new Color(0.36f, 0.43f, 0.28f, 1f);
			cam.cullingMask = ~0;
			cam.targetTexture = rt;
			var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
			foreach (var bird in new[] { "RedBird", "YellowBird", "BlueBirds", "WhiteBird", "BlackBird" })
			{
				var rigPrefab = Resources.Load<GameObject>("Prefabs/4_Characters/1_Birds/" + bird);
				var rig = (GameObject)PrefabUtility.InstantiatePrefab(rigPrefab, scene);
				rig.transform.position = Vector3.zero;
				foreach (var c in rig.GetComponentsInChildren<MonoBehaviour>(true).Where(m => m != null && m.GetType().Name == "BoneAnimation"))
				{
					foreach (var name in new[] { "Awake", "OnEnable", "Start" })
					{
						var mi = c.GetType().GetMethod(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
						if (mi != null)
						{
							mi.Invoke(c, null);
						}
					}
				}
				var cac = rig.GetComponentInChildren<CharacterAssetController>();
				var anchor = cac && cac.BodyCenter ? cac.BodyCenter : rig.transform;
				var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
				instance.transform.SetParent(anchor, false);
				var mark = instance.GetComponent<StinkeyeMark>();
				mark.Awake();
				cam.transform.position = new Vector3(anchor.position.x, anchor.position.y, -1500f);
				Simulate(mark, 0.2f);
				Shoot(cam, rt, bird + "_regular_kick");
				Simulate(mark, 2f);
				Shoot(cam, rt, bird + "_regular");
				if (bird == "RedBird")
				{
					mark.SetEmpowered(true);
					foreach (var t in new[] { 0.25f, 0.3f, 0.12f, 0.06f, 0.07f, 0.15f, 0.4f })
					{
						Simulate(mark, t);
						Shoot(cam, rt, bird + "_empower_" + Mathf.RoundToInt(TotalEmpower(t) * 1000f));
					}
				}
				else
				{
					mark.SetEmpowered(true);
					Simulate(mark, 2f);
				}
				Shoot(cam, rt, bird + "_empowered");
				UnityEngine.Object.DestroyImmediate(rig);
				s_EmpowerTime = 0f;
			}
		}
		finally
		{
			RenderTexture.active = null;
			UnityEngine.Object.DestroyImmediate(rt);
			EditorSceneManager.ClosePreviewScene(scene);
		}
	}

	private static float s_EmpowerTime;

	private static float TotalEmpower(float add)
	{
		s_EmpowerTime += add;
		return s_EmpowerTime;
	}

	private static void Simulate(StinkeyeMark mark, float seconds)
	{
		const float dt = 1f / 60f;
		for (var t = 0f; t < seconds - 0.0001f; t += dt)
		{
			mark.Step(dt);
		}
		mark.LateUpdate();
	}

	private static void Shoot(Camera cam, RenderTexture rt, string name)
	{
		cam.Render();
		RenderTexture.active = rt;
		var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
		tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
		tex.Apply();
		File.WriteAllBytes("Temp/StinkeyeMarkPreview_" + name + ".png", tex.EncodeToPNG());
		UnityEngine.Object.DestroyImmediate(tex);
	}
}
