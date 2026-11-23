using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using SmoothMoves;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

// Turns the world map workshop hotspot (legacy mesh parts + Workshop_* legacy clips) into a SmoothMoves rig that can be
// edited in the SmoothMoves animation editor.
// Request: write lines to Temp/WorkshopRig.request, result in Temp/WorkshopRig.log. Lines:
//   rig      sprites (from the Hotspots_03 meshes) + atlas + BoneAnimationData + rig prefab, then preview renders.
//            ONE-SHOT: refused once WorkshopHotspot.asset exists; "rig overwrite" recreates it from the old clips,
//            wiping SmoothMoves edits.
//   preview  renders the old parts and the rig (Temp/WorkshopRig_*.png)
//   scene    replaces every Hotspot_*_Workshop's "Workshop" child in WorldMap_Generated with the rig prefab
// After editing the rig in SmoothMoves, rebuild it with Tools > SmoothMoves > Build Rig, not with this tool.
public static class WorkshopRigBuilder
{
	private const string RequestFile = "Temp/WorkshopRig.request";

	private const string LogFile = "Temp/WorkshopRig.log";

	public const string SpriteDir = "Assets/content/1_worldmap/Workshop";

	public const string AtlasPng = "Assets/content/1_worldmap/Workshop/Atlas/WorkshopHotspot_Atlas.png";

	public const string AtlasMaterial = "Assets/Material/WorkshopHotspot_Atlas.mat";

	public const string AtlasAsset = "Assets/MonoBehaviour/WorkshopHotspot_Atlas.asset";

	public const string DataAsset = "Assets/MonoBehaviour/WorkshopHotspot.asset";

	public const string PrefabPath = "Assets/Prefab/WorkshopHotspot.prefab";

	private const string SourceTexture = "Assets/Texture2D/Hotspots_03.png";

	private const string SourceMaterial = "Assets/Material/Hotspots_03.mat";

	private const string ScenePath = "Assets/Scenes/1_WorldMap/1_Scenery/WorldMap_Generated.unity";

	// The rig replaces the old "Workshop" child; its parts were at mesh z -13 (Rear) to -18 (Chimney), shadow 0.
	private const float RigDepth = -15f;

	private const float Fps = 24f;

	private class Part
	{
		public string Name;

		public string Mesh;

		public Vector2 Position;

		public float Rotation;

		public int Depth;

		// Filled by the sprite step.
		public int X0;

		public int Y0;

		public int Width;

		public int Height;

		public string Guid;
	}

	// Depth: higher = further back. Front-to-back order of the old mesh z values: Chimney, Front, Gear, Rear, Shadow.
	private static readonly Part[] Parts =
	{
		new Part { Name = "Chimney", Mesh = "Assets/Mesh/Chimney.asset", Position = new Vector2(-20f, 56f), Rotation = 50f, Depth = 10 },
		new Part { Name = "Front", Mesh = "Assets/Mesh/Front_3.asset", Depth = 20 },
		new Part { Name = "Gear_1", Mesh = "Assets/Mesh/Gear_1.asset", Depth = 30 },
		new Part { Name = "Gear_2", Mesh = "Assets/Mesh/Gear_2.asset", Depth = 30 },
		new Part { Name = "Gear_3", Mesh = "Assets/Mesh/Gear_3.asset", Depth = 30 },
		new Part { Name = "Rear", Mesh = "Assets/Mesh/Rear.asset", Depth = 40 },
		new Part { Name = "Shadow", Mesh = "Assets/Mesh/Shadow_15.asset", Depth = 50 },
	};

	// Bones (all children of Root). The Gear bone flips through Gear_1..3 (the old Gear_Idle clip).
	private static readonly string[] Bones = { "Shadow", "Rear", "Gear", "Front", "Chimney" };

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
		var lines = File.ReadAllLines(RequestFile).Select(l => l.Trim()).Where(l => l.Length > 0).ToArray();
		File.Delete(RequestFile);
		var log = new StringBuilder();
		try
		{
			foreach (var line in lines)
			{
				switch (line)
				{
					case "rig":
						if (File.Exists(DataAsset))
						{
							log.AppendLine("REFUSED: " + DataAsset + " exists and may hold SmoothMoves edits; use 'rig overwrite' to regenerate it from the old clips");
							break;
						}
						goto case "rig overwrite";
					case "rig overwrite":
						BuildSprites(log);
						BuildAtlas(log);
						BuildData(log);
						BuildPrefab(log);
						Preview(log);
						break;
					case "preview":
						Preview(log);
						break;
					case "scene":
						PatchScene(log);
						break;
					case "intense-smoke":
						BuildIntenseSmoke(log);
						break;
					default:
						log.AppendLine("unknown request line: " + line);
						break;
				}
			}
		}
		catch (Exception e)
		{
			log.AppendLine("EXCEPTION " + e);
		}
		EditorUtility.ClearProgressBar();
		File.WriteAllText(LogFile, log.ToString());
	}

	// ---- sprites ---------------------------------------------------------------------------------------------------

	// Each old part is a polygon mesh cut out of Hotspots_03 (the chimney is stored rotated). Every part is redrawn into
	// its own upright PNG at 1 pixel per world unit by mapping each output pixel through the mesh triangle it falls in
	// (4x4 supersampled), so pixels outside the polygon (neighbouring atlas art) stay transparent.
	private static void BuildSprites(StringBuilder log)
	{
		Directory.CreateDirectory(SpriteDir);
		var source = new Texture2D(2, 2, TextureFormat.RGBA32, false);
		source.LoadImage(File.ReadAllBytes(SourceTexture));
		var pixels = source.GetPixels();
		foreach (var part in Parts)
		{
			var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(part.Mesh);
			var vertices = mesh.vertices;
			var uvs = mesh.uv;
			var triangles = mesh.triangles;
			part.X0 = Mathf.FloorToInt(vertices.Min(v => v.x)) - 1;
			part.Y0 = Mathf.FloorToInt(vertices.Min(v => v.y)) - 1;
			part.Width = Mathf.CeilToInt(vertices.Max(v => v.x)) + 1 - part.X0;
			part.Height = Mathf.CeilToInt(vertices.Max(v => v.y)) + 1 - part.Y0;
			const int ss = 4;
			var output = new Color[part.Width * part.Height];
			for (var y = 0; y < part.Height; y++)
			{
				for (var x = 0; x < part.Width; x++)
				{
					var sum = new Color(0f, 0f, 0f, 0f);
					for (var sy = 0; sy < ss; sy++)
					{
						for (var sx = 0; sx < ss; sx++)
						{
							var p = new Vector2(part.X0 + x + (sx + 0.5f) / ss, part.Y0 + y + (sy + 0.5f) / ss);
							Vector2 uv;
							if (MapToUv(p, vertices, uvs, triangles, out uv))
							{
								sum += SamplePremultiplied(pixels, source.width, source.height, uv);
							}
						}
					}
					sum /= ss * ss;
					output[y * part.Width + x] = sum.a > 1e-5f ? new Color(sum.r / sum.a, sum.g / sum.a, sum.b / sum.a, sum.a) : new Color(0f, 0f, 0f, 0f);
				}
			}
			var texture = new Texture2D(part.Width, part.Height, TextureFormat.RGBA32, false);
			texture.SetPixels(output);
			texture.Apply();
			var path = SpritePath(part);
			File.WriteAllBytes(path, texture.EncodeToPNG());
			Object.DestroyImmediate(texture);
			AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
			ConfigureTexture(path, true);
			part.Guid = AssetDatabase.AssetPathToGUID(path);
			log.AppendLine("sprite " + path + " " + part.Width + "x" + part.Height + " origin at pixel (" + -part.X0 + ", " + -part.Y0 + ") from bottom-left");
		}
		Object.DestroyImmediate(source);
	}

	private static string SpritePath(Part part)
	{
		return SpriteDir + "/Workshop_" + part.Name + ".png";
	}

	private static bool MapToUv(Vector2 p, Vector3[] v, Vector2[] uv, int[] t, out Vector2 result)
	{
		for (var i = 0; i < t.Length; i += 3)
		{
			Vector2 a = v[t[i]], b = v[t[i + 1]], c = v[t[i + 2]];
			var d = (b.y - c.y) * (a.x - c.x) + (c.x - b.x) * (a.y - c.y);
			if (Mathf.Abs(d) < 1e-9f)
			{
				continue;
			}
			var l1 = ((b.y - c.y) * (p.x - c.x) + (c.x - b.x) * (p.y - c.y)) / d;
			var l2 = ((c.y - a.y) * (p.x - c.x) + (a.x - c.x) * (p.y - c.y)) / d;
			var l3 = 1f - l1 - l2;
			if (l1 >= -1e-5f && l2 >= -1e-5f && l3 >= -1e-5f)
			{
				result = l1 * uv[t[i]] + l2 * uv[t[i + 1]] + l3 * uv[t[i + 2]];
				return true;
			}
		}
		result = Vector2.zero;
		return false;
	}

	private static Color SamplePremultiplied(Color[] pixels, int width, int height, Vector2 uv)
	{
		var x = uv.x * width - 0.5f;
		var y = uv.y * height - 0.5f;
		var x0 = Mathf.FloorToInt(x);
		var y0 = Mathf.FloorToInt(y);
		var fx = x - x0;
		var fy = y - y0;
		Func<int, int, Color> texel = (tx, ty) =>
		{
			var c = pixels[Mathf.Clamp(ty, 0, height - 1) * width + Mathf.Clamp(tx, 0, width - 1)];
			return new Color(c.r * c.a, c.g * c.a, c.b * c.a, c.a);
		};
		return Color.Lerp(Color.Lerp(texel(x0, y0), texel(x0 + 1, y0), fx), Color.Lerp(texel(x0, y0 + 1), texel(x0 + 1, y0 + 1), fx), fy);
	}

	private static void ConfigureTexture(string path, bool readable)
	{
		var importer = (TextureImporter)AssetImporter.GetAtPath(path);
		importer.textureType = TextureImporterType.Default;
		importer.mipmapEnabled = false;
		importer.wrapMode = TextureWrapMode.Clamp;
		importer.filterMode = FilterMode.Bilinear;
		importer.textureCompression = TextureImporterCompression.Uncompressed;
		importer.alphaIsTransparency = true;
		importer.npotScale = TextureImporterNPOTScale.None;
		importer.isReadable = readable;
		importer.maxTextureSize = 2048;
		importer.SaveAndReimport();
	}

	// ---- atlas -----------------------------------------------------------------------------------------------------

	private static void BuildAtlas(StringBuilder log)
	{
		Directory.CreateDirectory(Path.GetDirectoryName(AtlasPng));
		var textures = Parts.Select(p =>
		{
			var t = new Texture2D(2, 2, TextureFormat.RGBA32, false);
			t.LoadImage(File.ReadAllBytes(SpritePath(p)));
			return t;
		}).ToArray();
		var atlasTexture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
		var rects = atlasTexture.PackTextures(textures, 2, 512, false);
		File.WriteAllBytes(AtlasPng, atlasTexture.EncodeToPNG());
		log.AppendLine("atlas " + AtlasPng + " " + atlasTexture.width + "x" + atlasTexture.height);
		Object.DestroyImmediate(atlasTexture);
		foreach (var t in textures)
		{
			Object.DestroyImmediate(t);
		}
		AssetDatabase.ImportAsset(AtlasPng, ImportAssetOptions.ForceSynchronousImport);
		ConfigureTexture(AtlasPng, false);

		var material = AssetDatabase.LoadAssetAtPath<Material>(AtlasMaterial);
		if (material == null)
		{
			material = new Material(AssetDatabase.LoadAssetAtPath<Material>(SourceMaterial));
			AssetDatabase.CreateAsset(material, AtlasMaterial);
		}
		material.mainTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(AtlasPng);
		EditorUtility.SetDirty(material);

		var atlas = AssetDatabase.LoadAssetAtPath<TextureAtlas>(AtlasAsset);
		if (atlas == null)
		{
			atlas = ScriptableObject.CreateInstance<TextureAtlas>();
			AssetDatabase.CreateAsset(atlas, AtlasAsset);
		}
		atlas.material = material;
		atlas.uvs = rects.ToList();
		atlas.textureGUIDs = Parts.Select(p => p.Guid).ToList();
		atlas.textureSizes = Parts.Select(p => new Vector2(p.Width, p.Height)).ToList();
		// The pivot is the part's own transform origin (mesh local 0,0), given as its offset from the sprite's centre in
		// sprite sizes. The sign is the one SmoothMoves draws with (checked by the preview's quad bounds).
		atlas.defaultPivotOffsets = Parts.Select(p => PivotOffset(p)).ToList();
		atlas.textureNames = Parts.Select(p => Path.GetFileNameWithoutExtension(SpritePath(p))).ToList();
		atlas.texturePaths = Parts.Select(SpritePath).ToList();
		atlas.lastBuildID = DateTime.Now.ToString("yyyyMMddHHmmssfff");
		atlas.needsRebuilt = 0;
		atlas.dataVersion = 4;
		atlas.maxAtlasSize = 512;
		atlas.padding = 2;
		atlas.forceSquare = false;
		EditorUtility.SetDirty(atlas);
		AssetDatabase.SaveAssets();
		for (var i = 0; i < Parts.Length; i++)
		{
			log.AppendLine("  " + atlas.textureNames[i] + " uv " + rects[i] + " pivot offset " + atlas.defaultPivotOffsets[i].ToString("F4"));
		}
	}

	private static Vector2 PivotOffset(Part p)
	{
		var center = new Vector2(p.X0 + p.Width * 0.5f, p.Y0 + p.Height * 0.5f);
		return new Vector2(-center.x / p.Width, -center.y / p.Height) * PivotSign;
	}

	// +1 if SmoothMoves places the pivot at centre + offset * size; flipped if the preview shows mirrored placement.
	private static float PivotSign
	{
		get
		{
			return EditorPrefs.GetFloat("WorkshopRigBuilder.PivotSign", 1f);
		}
	}

	// ---- animation data ----------------------------------------------------------------------------------------------

	private static TextureAtlas s_Atlas;

	private static readonly HashSet<KeyframeSM> s_Prepared = new HashSet<KeyframeSM>();

	private static void BuildData(StringBuilder log)
	{
		s_Atlas = AssetDatabase.LoadAssetAtPath<TextureAtlas>(AtlasAsset);
		s_Prepared.Clear();
		var data = AssetDatabase.LoadAssetAtPath<BoneAnimationData>(DataAsset);
		var created = data == null;
		if (created)
		{
			data = ScriptableObject.CreateInstance<BoneAnimationData>();
		}
		data.boneDataList = new List<BoneData>();
		data.dfsBoneNodeList = new List<DFSBoneNode>();
		data.animationClips = new List<AnimationClipSM>();
		data.textureAtlasDictionary = new TextureAtlasDictionary { keys = new List<string> { s_Atlas.name }, data = new List<TextureAtlas> { s_Atlas } };
		data.meshColor = Color.white;
		data.importScale = 1f;
		data.dataVersion = 8;
		Call(data, "CreateRootBone");
		foreach (var bone in Bones)
		{
			data.AddBone(data.GetBoneNodeIndexFromName("Root"), bone);
		}
		Call(data, "GenerateDFSList");
		data.GenerateBoneTransformPaths();

		// Workshop_Idle_Inactive (default, loops 3 s): the old clip's chimney sway; smoke via the user trigger.
		var clip = AddClip(data, "Workshop_Idle_Inactive", WrapMode.Loop);
		BasePose(data, clip, "Gear_1", "FX_Smoke_Inactive");
		// The old rotation keys were quaternions; z angle = 2 atan2(qz, qw), slope = 2 (qw dqz - qz dqw).
		RotationKey(data, clip, "Chimney", 0, 0.42261827f, 0.90630776f, 0.022191525f, -0.010361195f);
		RotationKey(data, clip, "Chimney", 31, 0.42902896f, 0.90329075f, -0.029065875f, 0.013804449f);
		RotationKey(data, clip, "Chimney", 66, 0.41616327f, 0.9092899f, 0.02814812f, -0.012882447f);
		RotationKey(data, clip, "Chimney", 72, 0.42261827f, 0.90630776f, 0.022202719f, -0.010339954f);
		ScaleKey(data, clip, "Chimney", 0, new Vector2(1f, 1f), Vector2.zero);
		ScaleKey(data, clip, "Chimney", 36, new Vector2(1f, 0.95f), Vector2.zero);
		ScaleKey(data, clip, "Chimney", 72, new Vector2(1f, 1f), Vector2.zero);

		// Workshop_Idle_Active (loops 0.75 s): chimney puff + the gear flipbook (old Gear_Idle: 12 fps, 3 frames).
		clip = AddClip(data, "Workshop_Idle_Active", WrapMode.Loop);
		BasePose(data, clip, "Gear_1", "FX_Smoke_Active");
		ScaleKey(data, clip, "Chimney", 0, new Vector2(1f, 1f), new Vector2(1.4702657f, -1.4698591f));
		ScaleKey(data, clip, "Chimney", 4, new Vector2(1.1f, 0.9f), Vector2.zero);
		ScaleKey(data, clip, "Chimney", 6, new Vector2(0.9f, 1.2f), Vector2.zero);
		ScaleKey(data, clip, "Chimney", 12, new Vector2(1f, 1.2f), Vector2.zero);
		ScaleKey(data, clip, "Chimney", 18, new Vector2(1f, 1f), new Vector2(0f, -0.9704106f));
		for (var frame = 2; frame <= 18; frame += 2)
		{
			TextureKey(data, clip, "Gear", frame, FindPart("Gear_" + (frame / 2 % 3 + 1)));
		}

		// Workshop_SetActive (once, 0.5 s): the unlock pop of the whole workshop.
		clip = AddClip(data, "Workshop_SetActive", WrapMode.Once);
		BasePose(data, clip, "Gear_1", null);
		ScaleKey(data, clip, "Root", 0, new Vector2(1f, 1f), new Vector2(5.0644403f, 5.0644403f));
		ScaleKey(data, clip, "Root", 2, new Vector2(1.2f, 1.2f), Vector2.zero);
		ScaleKey(data, clip, "Root", 6, new Vector2(0.9f, 0.9f), Vector2.zero);
		ScaleKey(data, clip, "Root", 9, new Vector2(1.05f, 1.05f), Vector2.zero);
		ScaleKey(data, clip, "Root", 12, new Vector2(1f, 1f), Vector2.zero);

		foreach (var c in data.animationClips)
		{
			c.SetMaxKeyframe();
			log.AppendLine("clip " + c.animationName + ": maxFrame " + c.maxFrame + ", " + c.bones.Sum(b => b.keyframes.Count) + " keyframes");
		}
		data.RecalculateTextureIndices();
		data.needsRebuilt = true;
		if (created)
		{
			AssetDatabase.CreateAsset(data, DataAsset);
		}
		EditorUtility.SetDirty(data);
		AssetDatabase.SaveAssets();
		log.AppendLine("data " + DataAsset + (created ? " created" : " rewritten"));
	}

	private static void Call(object target, string method)
	{
		target.GetType().GetMethod(method, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic).Invoke(target, null);
	}

	private static Part FindPart(string name)
	{
		return Parts.First(p => p.Name == name);
	}

	private static int AddClip(BoneAnimationData data, string name, WrapMode wrapMode)
	{
		data.AddAnimationClip(name);
		var index = data.animationClips.Count - 1;
		var clip = data.animationClips[index];
		clip.fps = Fps;
		clip.wrapMode = wrapMode;
		clip.mix = false;
		clip.layer = 0;
		clip.blendWeight = 1f;
		return index;
	}

	private static KeyframeSM Key(BoneAnimationData data, int clip, string bone, int frame)
	{
		var node = data.GetBoneNodeIndexFromName(bone);
		var dataIndex = data.GetBoneDataIndex(node);
		var key = data.GetKeyframe(clip, dataIndex, frame) ?? data.AddKeyframe(clip, node, frame, AnimationClipBone.KEYFRAME_COPY_MODE.None, AnimationClipBone.DEFAULT_SETTING.Blank) ?? data.GetKeyframe(clip, dataIndex, frame);
		if (!s_Prepared.Add(key))
		{
			return key;
		}
		// New clips come with blank frame-0 keys and "Blank" keys have no curve parameter objects. Create them, then
		// switch every property off so the callers turn on only what this key sets (a scale key must not pin rotation).
		if (key.localPosition == null)
		{
			key.localPosition = new KeyframeVector2CurveParameter(Vector2.zero);
		}
		if (key.localPosition3 == null)
		{
			key.localPosition3 = new KeyframeVector3CurveParameter(Vector3.zero);
		}
		if (key.localRotation == null)
		{
			key.localRotation = new KeyframeFloatCurveParameter();
		}
		if (key.localScale3 == null)
		{
			key.localScale3 = new KeyframeVector3CurveParameter(Vector3.zero);
		}
		if (key.imageScale == null)
		{
			key.imageScale = new KeyframeVector2CurveParameter(Vector2.zero);
		}
		if (key.color == null)
		{
			key.color = new KeyframeColorCurveParameter(Color.white);
		}
		if (key.collider == null)
		{
			key.collider = new ColliderSM();
		}
		key.userTriggerCallback = false;
		key.userTriggerTag = string.Empty;
		key.useKeyframeType = false;
		key.localPosition.useX = key.localPosition.useY = false;
		key.localPosition3.useX = key.localPosition3.useY = key.localPosition3.useZ = false;
		key.localRotation.use = false;
		key.localScale3.useX = key.localScale3.useY = key.localScale3.useZ = false;
		key.imageScale.useX = key.imageScale.useY = false;
		key.color.use = false;
		key.useAtlas = false;
		key.useTextureGUID = false;
		key.usePivotOffset = false;
		key.useDepth = false;
		key.useCollider = false;
		return key;
	}

	// Frame 0 of every clip keys every bone fully: transform, texture, depth.
	private static void BasePose(BoneAnimationData data, int clip, string gearTexture, string smokeTrigger)
	{
		var root = Key(data, clip, "Root", 0);
		SetTransform(root, Vector2.zero, 0f, Vector2.one);
		root.useKeyframeType = true;
		root.keyframeType = KeyframeSM.KEYFRAME_TYPE.TransformOnly;
		if (smokeTrigger != null)
		{
			root.userTriggerCallback = true;
			root.userTriggerTag = smokeTrigger;
		}
		foreach (var bone in Bones)
		{
			var part = bone == "Gear" ? FindPart(gearTexture) : FindPart(bone);
			var key = Key(data, clip, bone, 0);
			SetTransform(key, part.Position, part.Rotation, Vector2.one);
			SetTexture(key, part);
		}
	}

	private static void SetTransform(KeyframeSM key, Vector2 position, float rotation, Vector2 scale)
	{
		key.localPosition.useX = false;
		key.localPosition.useY = false;
		key.localPosition3.val = new Vector3(position.x, position.y, 0f);
		key.localPosition3.useX = key.localPosition3.useY = key.localPosition3.useZ = true;
		Flat(key.localPosition3);
		key.localRotation.val = rotation;
		key.localRotation.inTangent = key.localRotation.outTangent = 0f;
		key.localRotation.tangentMode = 0;
		key.localRotation.use = true;
		key.localScale3.val = new Vector3(scale.x, scale.y, 1f);
		key.localScale3.useX = key.localScale3.useY = key.localScale3.useZ = true;
		Flat(key.localScale3);
		key.imageScale.val = Vector2.one;
		key.imageScale.useX = key.imageScale.useY = true;
		key.color.val = Color.white;
		key.color.use = true;
	}

	private static void Flat(KeyframeVector3CurveParameter p)
	{
		p.inTangentX = p.outTangentX = p.inTangentY = p.outTangentY = p.inTangentZ = p.outTangentZ = 0f;
		p.tangentModeX = p.tangentModeY = p.tangentModeZ = 0;
	}

	private static void SetTexture(KeyframeSM key, Part part)
	{
		key.useKeyframeType = true;
		key.keyframeType = KeyframeSM.KEYFRAME_TYPE.Image;
		key.useAtlas = true;
		key.atlas = s_Atlas;
		key.useTextureGUID = true;
		key.textureGUID = part.Guid;
		key.usePivotOffset = true;
		key.pivotOffset = Vector2.zero;
		key.useDefaultPivot = true;
		key.useDepth = true;
		key.depth = part.Depth;
	}

	private static void TextureKey(BoneAnimationData data, int clip, string bone, int frame, Part part)
	{
		SetTexture(Key(data, clip, bone, frame), part);
	}

	// Slopes are per second in the old clips; SmoothMoves curves run in frames.
	private static void ScaleKey(BoneAnimationData data, int clip, string bone, int frame, Vector2 scale, Vector2 slopePerSecond)
	{
		var key = Key(data, clip, bone, frame);
		key.localScale3.val = new Vector3(scale.x, scale.y, 1f);
		key.localScale3.useX = key.localScale3.useY = key.localScale3.useZ = true;
		Flat(key.localScale3);
		key.localScale3.inTangentX = key.localScale3.outTangentX = slopePerSecond.x / Fps;
		key.localScale3.inTangentY = key.localScale3.outTangentY = slopePerSecond.y / Fps;
	}

	private static void RotationKey(BoneAnimationData data, int clip, string bone, int frame, float qz, float qw, float dqz, float dqw)
	{
		var key = Key(data, clip, bone, frame);
		key.localRotation.val = 2f * Mathf.Atan2(qz, qw) * Mathf.Rad2Deg;
		var slope = 2f * (qw * dqz - qz * dqw) / (qz * qz + qw * qw) * Mathf.Rad2Deg;
		key.localRotation.inTangent = key.localRotation.outTangent = slope / Fps;
		key.localRotation.tangentMode = 0;
		key.localRotation.use = true;
	}

	// ---- prefab ----------------------------------------------------------------------------------------------------

	private static void BuildPrefab(StringBuilder log)
	{
		var data = AssetDatabase.LoadAssetAtPath<BoneAnimationData>(DataAsset);
		if (AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath) == null)
		{
			var go = new GameObject("Workshop");
			var bones = go.AddComponent<BoneAnimation>();
			bones.animationData = data;
			bones.animationDataGUID = AssetDatabase.AssetPathToGUID(DataAsset);
			go.AddComponent<TriggerParticleSystemByBoneAnimation>();
			PrefabUtility.SaveAsPrefabAsset(go, PrefabPath);
			Object.DestroyImmediate(go);
			log.AppendLine("prefab " + PrefabPath + " created");
		}
		SmoothMovesRigRebuilder.Build(PrefabPath, new HashSet<Object>(), log);
		var root = PrefabUtility.LoadPrefabContents(PrefabPath);
		try
		{
			root.name = "Workshop";
			var bones = root.GetComponent<BoneAnimation>();
			bones.mDefaultAnimationName = "Workshop_Idle_Inactive";
			var anim = root.GetComponent<Animation>();
			// The hotspot used to autoplay Workshop_Idle_Inactive from its own Animation.
			anim.clip = anim.GetClip("Workshop_Idle_Inactive");
			anim.playAutomatically = true;
			anim.cullingType = AnimationCullingType.BasedOnRenderers;
			if (root.GetComponent<TriggerParticleSystemByBoneAnimation>() == null)
			{
				root.AddComponent<TriggerParticleSystemByBoneAnimation>();
			}
			log.AppendLine("clips on the rig: " + string.Join(", ", anim.Cast<AnimationState>().Select(s => s.name + " (" + s.clip.length + ")").ToArray()));
			PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
		}
		finally
		{
			PrefabUtility.UnloadPrefabContents(root);
		}
	}

	// ---- preview ---------------------------------------------------------------------------------------------------

	// Renders the old mesh parts and the rig's frame-0 pose of each clip side by side, and logs each part's drawn
	// bounds in both, so placement/pivots can be checked.
	private static void Preview(StringBuilder log)
	{
		var scene = EditorSceneManager.NewPreviewScene();
		try
		{
			var old = new GameObject("Old");
			SceneManager.MoveGameObjectToScene(old, scene);
			var hotspotMaterial = AssetDatabase.LoadAssetAtPath<Material>(SourceMaterial);
			foreach (var part in Parts.Where(p => p.Name != "Gear_2" && p.Name != "Gear_3"))
			{
				var go = new GameObject(part.Name, typeof(MeshFilter), typeof(MeshRenderer));
				go.transform.SetParent(old.transform, false);
				go.transform.localPosition = part.Position;
				go.transform.localRotation = Quaternion.Euler(0f, 0f, part.Rotation);
				go.GetComponent<MeshFilter>().sharedMesh = AssetDatabase.LoadAssetAtPath<Mesh>(part.Mesh);
				go.GetComponent<MeshRenderer>().sharedMaterial = hotspotMaterial;
				var b = go.GetComponent<MeshRenderer>().bounds;
				log.AppendLine("old " + part.Name + " bounds x " + b.min.x.ToString("F1") + ".." + b.max.x.ToString("F1") + " y " + b.min.y.ToString("F1") + ".." + b.max.y.ToString("F1"));
			}
			Render(scene, "Temp/WorkshopRig_old.png");
			Object.DestroyImmediate(old);

			var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
			var rig = (GameObject)Object.Instantiate(prefab);
			SceneManager.MoveGameObjectToScene(rig, scene);
			foreach (var behaviour in rig.GetComponentsInChildren<MonoBehaviour>(true).Where(m => !(m is BoneAnimation)))
			{
				behaviour.enabled = false;
			}
			var bones = rig.GetComponent<BoneAnimation>();
			foreach (var method in new[] { "Awake", "OnEnable", "Start" })
			{
				var info = typeof(BoneAnimation).GetMethod(method, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
				if (info != null)
				{
					info.Invoke(bones, null);
				}
			}
			var renderer = rig.GetComponentInChildren<SkinnedMeshRenderer>();
			renderer.forceMatrixRecalculationPerRender = true;
			var anim = rig.GetComponent<Animation>();
			foreach (var state in anim.Cast<AnimationState>().ToList())
			{
				anim.Play(state.name);
				state.time = 0f;
				anim.Sample();
				var baked = new Mesh();
				renderer.BakeMesh(baked);
				var v = baked.vertices;
				var report = new StringBuilder();
				for (var q = 0; q + 3 < v.Length; q += 4)
				{
					var min = Vector3.Min(Vector3.Min(v[q], v[q + 1]), Vector3.Min(v[q + 2], v[q + 3]));
					var max = Vector3.Max(Vector3.Max(v[q], v[q + 1]), Vector3.Max(v[q + 2], v[q + 3]));
					if (max.x - min.x > 0.01f)
					{
						report.Append(" [x " + min.x.ToString("F1") + ".." + max.x.ToString("F1") + " y " + min.y.ToString("F1") + ".." + max.y.ToString("F1") + "]");
					}
				}
				log.AppendLine("rig " + state.name + " quads:" + report);
				Object.DestroyImmediate(baked);
				Render(scene, "Temp/WorkshopRig_" + state.name + ".png");
				anim.Stop();
			}
			log.AppendLine("bones: " + string.Join(", ", rig.GetComponentsInChildren<Transform>(true).Select(t => t.name + "@" + ((Vector2)t.localPosition).ToString("F1") + "/" + t.localEulerAngles.z.ToString("F1")).ToArray()));
		}
		finally
		{
			EditorSceneManager.ClosePreviewScene(scene);
		}
	}

	private static void Render(Scene scene, string path)
	{
		var cameraObject = new GameObject("PreviewCamera", typeof(Camera));
		SceneManager.MoveGameObjectToScene(cameraObject, scene);
		var cam = cameraObject.GetComponent<Camera>();
		cam.scene = scene;
		cam.orthographic = true;
		cam.orthographicSize = 75f;
		cam.transform.position = new Vector3(-15f, 35f, -500f);
		cam.nearClipPlane = 1f;
		cam.farClipPlane = 1000f;
		cam.clearFlags = CameraClearFlags.SolidColor;
		cam.backgroundColor = new Color(0.55f, 0.75f, 0.5f, 1f);
		var rt = new RenderTexture(300, 300, 24, RenderTextureFormat.ARGB32);
		cam.targetTexture = rt;
		cam.Render();
		RenderTexture.active = rt;
		var tex = new Texture2D(300, 300, TextureFormat.RGB24, false);
		tex.ReadPixels(new Rect(0, 0, 300, 300), 0, 0);
		RenderTexture.active = null;
		File.WriteAllBytes(path, tex.EncodeToPNG());
		cam.targetTexture = null;
		Object.DestroyImmediate(rt);
		Object.DestroyImmediate(tex);
		Object.DestroyImmediate(cameraObject);
	}

	// ---- intense smoke ---------------------------------------------------------------------------------------------

	private const string SmokeDir = "Assets/Resources/Prefabs/1_WorldMap/FX/Hotspots/Workshop/";

	// FX_Smoke_Intense (user trigger tag of the same name): FX_Smoke_Active emitting 4x as often and 2.5x as fast
	// (velocity over lifetime and its speed limit), with room for the extra particles.
	private static void BuildIntenseSmoke(StringBuilder log)
	{
		var path = SmokeDir + "FX_Smoke_Intense.prefab";
		if (File.Exists(path))
		{
			AssetDatabase.DeleteAsset(path);
		}
		AssetDatabase.CopyAsset(SmokeDir + "FX_Smoke_Active.prefab", path);
		var root = PrefabUtility.LoadPrefabContents(path);
		try
		{
			root.name = "FX_Smoke_Intense";
			foreach (var ps in root.GetComponentsInChildren<ParticleSystem>(true))
			{
				var main = ps.main;
				var emission = ps.emission;
				var velocity = ps.velocityOverLifetime;
				var limit = ps.limitVelocityOverLifetime;
				log.AppendLine(ps.name + " before: rate " + emission.rateOverTimeMultiplier + ", max " + main.maxParticles + ", velocity " + velocity.xMultiplier + "/" + velocity.yMultiplier + ", limit " + (limit.enabled ? limit.limitMultiplier.ToString() : "off") + ", lifetime " + main.startLifetimeMultiplier);
				emission.rateOverTimeMultiplier *= 4f;
				main.maxParticles = Mathf.Max(main.maxParticles * 5, 40);
				main.prewarm = false;
				velocity.xMultiplier *= 2.5f;
				velocity.yMultiplier *= 2.5f;
				velocity.zMultiplier *= 2.5f;
				if (limit.enabled)
				{
					limit.limitMultiplier *= 2.5f;
					limit.limitXMultiplier *= 2.5f;
					limit.limitYMultiplier *= 2.5f;
					limit.limitZMultiplier *= 2.5f;
				}
				log.AppendLine(ps.name + " after: rate " + emission.rateOverTimeMultiplier + ", max " + main.maxParticles + ", velocity " + velocity.xMultiplier + "/" + velocity.yMultiplier + ", limit " + (limit.enabled ? limit.limitMultiplier.ToString() : "off"));
			}
			PrefabUtility.SaveAsPrefabAsset(root, path);
		}
		finally
		{
			PrefabUtility.UnloadPrefabContents(root);
		}
		log.AppendLine("saved " + path);
	}

	// ---- scene -----------------------------------------------------------------------------------------------------

	private static void PatchScene(StringBuilder log)
	{
		var scene = SceneManager.GetSceneByPath(ScenePath);
		var wasLoaded = scene.IsValid() && scene.isLoaded;
		if (wasLoaded && scene.isDirty)
		{
			log.AppendLine("ABORT: " + ScenePath + " is open with unsaved changes; save or close it first");
			return;
		}
		if (!wasLoaded)
		{
			scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);
		}
		var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
		var patched = 0;
		foreach (var hotspot in scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<HotSpotWorldMapViewBase>(true)).Where(h => h.name.StartsWith("Hotspot_") && h.name.EndsWith("_Workshop")))
		{
			var old = hotspot.transform.Find("Workshop");
			if (old == null)
			{
				log.AppendLine(hotspot.name + ": no Workshop child, skipped");
				continue;
			}
			if (PrefabUtility.GetCorrespondingObjectFromSource(old.gameObject) == prefab)
			{
				log.AppendLine(hotspot.name + ": already the rig");
				continue;
			}
			var sibling = old.GetSiblingIndex();
			var localPosition = old.localPosition;
			Object.DestroyImmediate(old.gameObject);
			var rig = (GameObject)PrefabUtility.InstantiatePrefab(prefab, hotspot.transform);
			rig.name = "Workshop";
			rig.transform.SetSiblingIndex(sibling);
			rig.transform.localPosition = new Vector3(localPosition.x, localPosition.y, RigDepth);
			rig.transform.localRotation = Quaternion.identity;
			rig.transform.localScale = Vector3.one;
			rig.layer = hotspot.gameObject.layer;
			foreach (var t in rig.GetComponentsInChildren<Transform>(true))
			{
				t.gameObject.layer = hotspot.gameObject.layer;
			}

			var so = new SerializedObject(hotspot);
			so.FindProperty("m_AnimationHost").objectReferenceValue = rig.GetComponent<Animation>();
			so.ApplyModifiedPropertiesWithoutUndo();
			// The old clips lived on the hotspot's own Animation; the gear Animation it triggered is gone with the parts.
			var legacy = hotspot.GetComponent<Animation>();
			if (legacy != null)
			{
				Object.DestroyImmediate(legacy);
			}
			var trigger = hotspot.GetComponent<TriggerAnimationByAnimation>();
			if (trigger != null)
			{
				trigger.m_AnimationsToPlay = trigger.m_AnimationsToPlay.Where(a => a != null).ToList();
			}
			patched++;
			log.AppendLine(hotspot.name + ": rig in place");
		}
		EditorSceneManager.MarkSceneDirty(scene);
		EditorSceneManager.SaveScene(scene);
		if (!wasLoaded)
		{
			EditorSceneManager.CloseScene(scene, true);
		}
		log.AppendLine("scene saved, " + patched + " hotspots patched");
	}
}
