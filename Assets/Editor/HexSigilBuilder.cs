using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Builds the Hex curse's lasting visual, SkillFX_Curse_Hex: a spinning pentagram sigil under the target's feet, in the
// style of SkillFX_Generic_Support_Magic's ring. Texture from ArtSource/Hex/hex_sigil.py (Assets/Texture2D/Hex_Sigil.png).
// Run from the menu, or write Temp/HexSigilBuild.request from a terminal (log in Temp/HexSigilBuild.log, preview
// renders in Temp/HexSigilPreview_*.png).
public static class HexSigilBuilder
{
	private const string RequestFile = "Temp/HexSigilBuild.request";
	private const string LogFile = "Temp/HexSigilBuild.log";

	private const string TexturePath = "Assets/Texture2D/Hex_Sigil.png";
	private const string MaterialPath = "Assets/Material/Hex_Sigil.mat";
	private const string ClipFolder = "Assets/AnimationClip/Hex";
	private const string PrefabPath = "Assets/Resources/Prefabs/5_Skills/7_Curses/SkillFX_Curse_Hex.prefab";

	// Sigil diameter in battle units (the Support_Magic ring is ~290 wide at rest), and the floor squash
	// (Support_Magic: 45 degree tilt x 0.66 = 0.47).
	private const float Diameter = 300f;
	private const float GroundSquash = 0.42f;
	// Behind the character (positive z), a little above its root so the feet stand in it.
	private static readonly Vector3 GroundPosition = new Vector3(0f, 5f, 20f);

	private const string SigilPath = "Ground/Spin/Sigil";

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

	[MenuItem("Tools/Hex Sigil/Build SkillFX_Curse_Hex")]
	public static void Build()
	{
		var texture = ImportTexture();
		var material = CreateMaterial(texture);
		var start = SaveClip(BuildStartClip(), ClipFolder + "/Start.anim");
		var loop = SaveClip(BuildLoopClip(), ClipFolder + "/Loop.anim");
		var end = SaveClip(BuildEndClip(), ClipFolder + "/End.anim");
		var root = BuildHierarchy(material, start, loop, end);
		try
		{
			PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
		}
		finally
		{
			UnityEngine.Object.DestroyImmediate(root);
		}
		AssetDatabase.SaveAssets();
		RenderPreviews(start, loop, end);
		Debug.Log("[HexSigilBuilder] built " + PrefabPath);
	}

	private static Texture2D ImportTexture()
	{
		AssetDatabase.ImportAsset(TexturePath, ImportAssetOptions.ForceSynchronousImport);
		var importer = (TextureImporter)AssetImporter.GetAtPath(TexturePath);
		importer.textureType = TextureImporterType.Default;
		importer.alphaIsTransparency = true;
		importer.mipmapEnabled = false;
		importer.wrapMode = TextureWrapMode.Clamp;
		importer.filterMode = FilterMode.Bilinear;
		importer.maxTextureSize = 512;
		importer.textureCompression = TextureImporterCompression.Uncompressed;
		importer.SaveAndReimport();
		return AssetDatabase.LoadAssetAtPath<Texture2D>(TexturePath);
	}

	private static Material CreateMaterial(Texture2D texture)
	{
		var material = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
		if (material == null)
		{
			material = new Material(Shader.Find("Unlit/Transparent Color"));
			AssetDatabase.CreateAsset(material, MaterialPath);
		}
		material.shader = Shader.Find("Unlit/Transparent Color");
		material.mainTexture = texture;
		material.SetColor("_Color", Color.white);
		EditorUtility.SetDirty(material);
		return material;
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

	private static AnimationClip NewClip(string name)
	{
		var clip = new AnimationClip { name = name, legacy = true, frameRate = 24f };
		return clip;
	}

	// Ground scale as a multiple of its rest size (1, GroundSquash)
	private static void SetGroundScale(AnimationClip clip, params float[] timeScalePairs)
	{
		var ys = (float[])timeScalePairs.Clone();
		for (var i = 1; i < ys.Length; i += 2)
		{
			ys[i] *= GroundSquash;
		}
		clip.SetCurve("Ground", typeof(Transform), "localScale.x", Curve(timeScalePairs));
		clip.SetCurve("Ground", typeof(Transform), "localScale.y", Curve(ys));
		clip.SetCurve("Ground", typeof(Transform), "localScale.z", Curve(0f, 1f));
	}

	private static void SetAlpha(AnimationClip clip, params float[] timeAlphaPairs)
	{
		// All four channels: a clip animating only .a hands the renderer a property block with r/g/b = 0,
		// and the sigil renders black in game.
		var last = timeAlphaPairs[timeAlphaPairs.Length - 2];
		foreach (var channel in new[] { "r", "g", "b" })
		{
			clip.SetCurve(SigilPath, typeof(MeshRenderer), "material._Color." + channel, Curve(0f, 1f, last, 1f));
		}
		clip.SetCurve(SigilPath, typeof(MeshRenderer), "material._Color.a", Curve(timeAlphaPairs));
	}

	// Pops open like the Support_Magic ring, slightly overshooting.
	private static AnimationClip BuildStartClip()
	{
		var clip = NewClip("Start");
		clip.wrapMode = WrapMode.Once;
		SetGroundScale(clip, 0f, 0.001f, 0.25f, 1.15f, 0.4166667f, 1f);
		SetAlpha(clip, 0f, 0f, 0.2083333f, 1f, 0.4166667f, 1f);
		return clip;
	}

	// Slow glow pulse while the curse lasts.
	private static AnimationClip BuildLoopClip()
	{
		var clip = NewClip("Loop");
		clip.wrapMode = WrapMode.Loop;
		SetGroundScale(clip, 0f, 1f, 2f, 1f);
		SetAlpha(clip, 0f, 1f, 1f, 0.75f, 2f, 1f);
		return clip;
	}

	// Cleansed / ran out: widens and fades.
	private static AnimationClip BuildEndClip()
	{
		var clip = NewClip("End");
		clip.wrapMode = WrapMode.Once;
		SetGroundScale(clip, 0f, 1f, 0.375f, 1.35f);
		SetAlpha(clip, 0f, 1f, 0.375f, 0f);
		return clip;
	}

	private static AnimationClip SaveClip(AnimationClip clip, string path)
	{
		if (!AssetDatabase.IsValidFolder(ClipFolder))
		{
			AssetDatabase.CreateFolder("Assets/AnimationClip", "Hex");
		}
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

	private static GameObject BuildHierarchy(Material material, AnimationClip start, AnimationClip loop, AnimationClip end)
	{
		var root = new GameObject("SkillFX_Curse_Hex");
		var fx = root.AddComponent<BattleFXController>();
		fx.m_DestroyTime = 0f;
		fx.LineRendererOffset = new Vector3(0f, -10f, 0f);
		var animation = root.AddComponent<Animation>();
		animation.playAutomatically = false;
		animation.AddClip(start, "Start");
		animation.AddClip(loop, "Loop");
		animation.AddClip(end, "End");
		animation.clip = start;

		var ground = new GameObject("Ground").transform;
		ground.SetParent(root.transform, false);
		ground.localPosition = GroundPosition;
		ground.localScale = new Vector3(0.001f, 0.001f * GroundSquash, 1f);

		var spin = new GameObject("Spin").transform;
		spin.SetParent(ground, false);
		spin.gameObject.AddComponent<HexSigilSpin>();

		var sigil = new GameObject("Sigil");
		sigil.transform.SetParent(spin, false);
		sigil.transform.localScale = new Vector3(Diameter, Diameter, 1f);
		sigil.AddComponent<MeshFilter>().sharedMesh = Resources.GetBuiltinResource<Mesh>("Quad.fbx");
		var renderer = sigil.AddComponent<MeshRenderer>();
		renderer.sharedMaterial = material;
		renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
		renderer.receiveShadows = false;
		renderer.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
		renderer.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;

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

	// Edit-mode renders of the prefab at a few clip times, in a preview scene, onto a grass-ish background.
	private static void RenderPreviews(AnimationClip start, AnimationClip loop, AnimationClip end)
	{
		var scene = EditorSceneManager.NewPreviewScene();
		var rt = new RenderTexture(512, 320, 24, RenderTextureFormat.ARGB32);
		try
		{
			var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
			var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
			instance.transform.position = Vector3.zero;
			var camGo = new GameObject("PreviewCamera");
			EditorSceneManager.MoveGameObjectToScene(camGo, scene);
			var cam = camGo.AddComponent<Camera>();
			cam.scene = scene;
			cam.orthographic = true;
			cam.orthographicSize = 120f;
			cam.transform.position = new Vector3(0f, 10f, -500f);
			cam.nearClipPlane = 1f;
			cam.farClipPlane = 2000f;
			cam.clearFlags = CameraClearFlags.SolidColor;
			cam.backgroundColor = new Color(0.36f, 0.43f, 0.28f, 1f);
			cam.cullingMask = ~0;
			cam.targetTexture = rt;
			var spin = instance.GetComponentInChildren<HexSigilSpin>().transform;
			Shoot(cam, rt, instance, start, 0.25f, spin, 0f, "start");
			Shoot(cam, rt, instance, loop, 0f, spin, 20f, "loop");
			Shoot(cam, rt, instance, loop, 1f, spin, 50f, "loop_dim");
			Shoot(cam, rt, instance, end, 0.2f, spin, 60f, "end");
		}
		finally
		{
			RenderTexture.active = null;
			UnityEngine.Object.DestroyImmediate(rt);
			EditorSceneManager.ClosePreviewScene(scene);
		}
	}

	private static void Shoot(Camera cam, RenderTexture rt, GameObject instance, AnimationClip clip, float time, Transform spin, float angle, string name)
	{
		clip.SampleAnimation(instance, time);
		spin.localRotation = Quaternion.Euler(0f, 0f, -angle);
		// SampleAnimation doesn't drive material curves in edit mode: apply them by hand, the way the game does
		// (a channel the clip doesn't animate comes out 0)
		var color = new float[4];
		var channels = new[] { "r", "g", "b", "a" };
		for (var i = 0; i < 4; i++)
		{
			var curve = AnimationUtility.GetEditorCurve(clip, EditorCurveBinding.FloatCurve(SigilPath, typeof(MeshRenderer), "material._Color." + channels[i]));
			color[i] = curve != null ? curve.Evaluate(time) : 0f;
		}
		var renderer = instance.GetComponentInChildren<MeshRenderer>();
		var block = new MaterialPropertyBlock();
		block.SetColor("_Color", new Color(color[0], color[1], color[2], color[3]));
		renderer.SetPropertyBlock(block);
		cam.Render();
		RenderTexture.active = rt;
		var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGBA32, false);
		tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
		tex.Apply();
		File.WriteAllBytes("Temp/HexSigilPreview_" + name + ".png", tex.EncodeToPNG());
		UnityEngine.Object.DestroyImmediate(tex);
	}
}
