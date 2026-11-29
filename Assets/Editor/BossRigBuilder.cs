using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using SmoothMoves;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

// Converts an event boss (legacy mesh-part hierarchy + Mecanim controller) into a SmoothMoves rig that can be edited in
// the SmoothMoves animation editor.
// Request: lines in Temp/BossRig.request, result in Temp/BossRig.log:
//   analyze <Boss>            dry run: bones, sprites, clips, fitted key counts; writes nothing
//   rig <Boss>                sprites + atlases + BoneAnimationData + both prefabs (high and _low) rebuilt as a rig.
//                             ONE-SHOT: refused once MonoBehaviour/<Boss>.asset exists ("rig <Boss> overwrite" recreates
//                             it from the old clips, wiping SmoothMoves edits; the old clips are read from the backup
//                             prefab then, because the live prefab is already the rig).
//   preview <Boss> [clip...]  renders the old prefab (from the backup) and the rig side by side per clip/frame
//                             (Temp/BossRig/*.png, with a mean pixel difference per frame)
//   bisect <Boss>             SmoothMoves' data build only logs "UpdateBoneAnimationData Error: <message>"; this
//                             builds copies of the data per clip and with fewer bones to find what breaks it
// Old prefabs are backed up to ~/Downloads/boss_rig_backup/<Boss>_<time> (with the world map node copies).
// SmoothMoves build rules learned the hard way (2026-11-24):
//   - every bone needs a key with a rotation in every clip (else NRE); a single key makes no curve (curves need 2+)
//   - every bone's FIRST key in a clip sets its texture state (type/atlas/texture) even with useKeyframeType off;
//     TransformOnly = hidden. Loop clips' texture events are stripped after each build (SmoothMovesRigRebuilder)
//   - AddBone takes the parent's DFS index and regenerates the DFS list: look parents up by name each time
//   - tangentMode is ignored, the explicit in/out tangents (per frame) are used; colour keys need blendWeight 1
//   - bone colours come from the highest-layer playing clip only
// What the old prefab had and the rig does:
//   - every Transform outside the kept FX children becomes a bone (same hierarchy, unique names), every MeshRenderer its
//     sprite (cut out of the atlas along the mesh polygon, 1 texel per unit, so the HR atlas density)
//   - controller clips -> SmoothMoves clips of the same name; transform curves are refitted to keys at the old key
//     frames (plus more where needed to stay within a small tolerance); m_IsActive -> show/hide keys; material._Color
//     -> bone color keys (vertex colours, so the rig materials use Unlit/Transparent Colored); world z -> depth
//   - parts with their own looping legacy Animation -> Loop_<part> clips on low layers (BossRigLoops plays them), main
//     clips on the layer above: SmoothMoves takes bone colours from the highest-layer clip only
//   - AnimationEvents: RegisterTrigger(x) -> user trigger tag x (the skill gets it from the BoneAnimation directly);
//     anything else -> Call:<function>:<arg>; the kept FX children's m_IsActive -> Show:/Hide: (BossRigEvents)
// After SmoothMoves edits, rebuild with Tools > SmoothMoves > Build Rig, not with this tool.
public static class BossRigBuilder
{
	private const string RequestFile = "Temp/BossRig.request";

	private const string LogFile = "Temp/BossRig.log";

	private const string PrefabDir = "Assets/Resources/Prefabs/4_Characters/7_Bosses/";

	private const string ColoredShaderGuid = "1c01859d82c73394c9483cc1ee451d86";

	private const string BackupRoot = "Downloads/boss_rig_backup";

	private const int MaxAtlasSize = 2048;

	// One-sided derivative step and jump detection, in frames.
	private const float Delta = 0.02f;

	private class Config
	{
		public string Name;

		// Top-level children kept as plain GameObjects (FX the clips switch on and off), by name prefix.
		public string[] KeepPrefixes;

		// Prefabs holding their own (unpacked) copy of the boss, converted to the same rig: prefab path, path of the boss
		// object inside it, and whether it uses the _low atlas. The world map event nodes embed the boss with their health
		// bar and revive timer as siblings.
		public Node[] Nodes = new Node[0];

		// Objects inside the body that stay plain GameObjects riding on a bone (paths from the boss root): their transform
		// becomes a bone (no sprite, no bones below it) and the object is parented under that bone in the rig
		// (BossRigAttachment). Every ParticleSystem in the body is one too. Hogrider's Portal (its own Animators) and the
		// orb/hand particle FX.
		public string[] Attach = new string[0];

		// The _low prefab's body sits under this child of its root instead of on the root (HogriderBoss_low: "Animation").
		public string LowBody;

		// Sprite texels per world unit. Above 1 the rig is built that much larger (sprites and positions) and the data's
		// importScale shrinks it back: the cut-out sprites are a second resampling of the art, and at 1 texel per unit
		// that visibly softened Hogrider's low-res atlases (2026-11-25).
		public float Density = 1f;
	}

	private class Node
	{
		public string Prefab;

		public string Boss;

		public bool Low;

		// The body sits under this child of the boss object (the Hogrider node's boss copy: "Animation").
		public string Body;
	}

	private const string NodeDir = "Assets/Resources/Prefabs/1_WorldMap/Hotspots/EventBosses/";

	private static readonly Config[] Configs =
	{
		new Config { Name = "TinkerBoss", KeepPrefixes = new[] { "FX_", "SkillFX_" }, Nodes = new[] { new Node { Prefab = NodeDir + "Hotspot_BossNode_TinkerBoss.prefab", Boss = "Character/TinkerBoss", Low = true } } },
		new Config { Name = "KrakenBoss", KeepPrefixes = new[] { "FX_", "SkillFX_" }, Nodes = new[] { new Node { Prefab = NodeDir + "Hotspot_BossNode_KrakenBoss.prefab", Boss = "Character/KrakenBoss", Low = true } } },
		// The Kraken node holds four copies of each tentacle (spawn, idle, hit, defeated) inside its boss.
		new Config { Name = "TentacleA", KeepPrefixes = new[] { "FX_" }, Nodes = TentacleNodes("TentacleA") },
		new Config { Name = "TentacleB", KeepPrefixes = new[] { "FX_" }, Nodes = TentacleNodes("TentacleB") },
		// HogriderBoss_low and the node hold the boss (body under "Animation") with HogriderA/B/C copies as its children.
		new Config { Name = "HogriderBoss", KeepPrefixes = new[] { "FX_", "SkillFX_" }, Attach = new[] { "Portal" }, LowBody = "Animation", Density = 2f, Nodes = new[] { new Node { Prefab = NodeDir + "Hotspot_BossNode_HogriderBoss.prefab", Boss = "Character/HogriderBoss", Body = "Animation", Low = true } } },
		new Config { Name = "HogriderA", KeepPrefixes = new[] { "FX_", "SkillFX_" }, Attach = new[] { "Portal" }, Density = 2f, Nodes = HogriderNodes("HogriderA") },
		new Config { Name = "HogriderB", KeepPrefixes = new[] { "FX_", "SkillFX_" }, Attach = new[] { "Portal" }, Density = 2f, Nodes = HogriderNodes("HogriderB") },
		new Config { Name = "HogriderC", KeepPrefixes = new[] { "FX_", "SkillFX_" }, Attach = new[] { "Portal" }, Density = 2f, Nodes = HogriderNodes("HogriderC") },
	};

	private static Node[] HogriderNodes(string rider)
	{
		return new[]
		{
			new Node { Prefab = PrefabDir + "HogriderBoss_low.prefab", Boss = rider, Low = true },
			new Node { Prefab = NodeDir + "Hotspot_BossNode_HogriderBoss.prefab", Boss = "Character/HogriderBoss/" + rider, Low = true },
		};
	}

	private static Node[] TentacleNodes(string tentacle)
	{
		return new[] { "Spawn", "Idle", "Hit", "Defeated" }.Select(s => new Node { Prefab = NodeDir + "Hotspot_BossNode_KrakenBoss.prefab", Boss = "Character/KrakenBoss/" + tentacle + "_" + s, Low = true }).ToArray();
	}

	// Other prefabs built from a boss rig's data (Tools > SmoothMoves > Build Rig rebuilds them with the boss), as
	// "<prefab path>#<path of the boss copy inside it>" (SmoothMovesRigRebuilder.Build builds that copy's rig).
	public static IEnumerable<string> SharedPrefabs(string rig)
	{
		var config = Configs.FirstOrDefault(c => c.Name == rig);
		return config == null ? Enumerable.Empty<string>() : config.Nodes.Where(n => File.Exists(n.Prefab)).Select(n => n.Prefab + "#" + n.Boss + (n.Body != null ? "/" + n.Body : ""));
	}

	private class Sprite
	{
		public string Name;

		public Mesh Mesh;

		public string TexturePath;

		// X0/Y0/Width/Height are in texels: Density per world unit.
		public float Density = 1f;

		public int X0;

		public int Y0;

		public int Width;

		public int Height;

		public string Path;

		// Slice sprites: the whole skinned mesh (UVs anywhere in it) and how far the sprite reaches past the slice.
		public Mesh Full;

		public int Margin;

		// Slices: the sprite's coordinates are the mesh's turned by -Angle (degrees).
		public float Angle;

		// The part's shader multiplies by vertex colour (Unlit/Transparent Colored, ...VertexColor): baked into the sprite.
		public bool VertexColors;

		public string Guid;

		public int Atlas;
	}

	private class Bone
	{
		public int Index;

		public string Name;

		public string Path;

		public Bone Parent;

		public Transform Source;

		public Renderer Renderer;

		public Mesh Mesh;

		public Material Material;

		public Sprite Sprite;

		public bool HasColorProperty;

		public Color BaseColor = Color.white;

		public bool RendererEnabled;

		public int Queue;

		public int SortingOrder;

		public bool UsesColor;

		// Families owned by a loop clip (keyed there, left out of the main clips).
		public bool LoopPosition;

		public bool LoopRotation;

		public bool LoopScale;

		public float RestAngle;

		public Vector2 RestScale;

		// An extra bone that only carries user trigger tags.
		public bool EventCarrier;

		// The bone of an attachment (Config.Attach, particle systems): transform only, the object rides on it.
		public bool Attachment;

		// Index of the source transform in BoneTransforms (-1 for event carriers). A slice: its skinned renderer's.
		public int TransformIndex = -1;

		// Slice of a SkinnedMeshRenderer (a child bone of the renderer's bone): the BoneTransforms indices of the skin
		// bones, their bind poses, and the weight on each that this slice moves with (summing to 1).
		public int[] SkinBones;

		public Matrix4x4[] BindPoses;

		public float[] SliceWeights;

		// The whole skinned mesh the slice was cut from (its sprite reaches a little past the slice inside it).
		public Mesh FullMesh;

		// A slice's sprite is stored turned by -SpriteAngle (degrees) so the thin band lies along x, keeping its atlas
		// rectangle small; the bone turns it back (SliceMatrix).
		public float SpriteAngle;

		// Per vertex of FullMesh: its weight on each skin bone.
		public float[][] FullWeights;
	}

	private class Pose
	{
		public Vector3 Position;

		public float Angle;

		public Vector2 Scale;

		public bool Visible;

		public float WorldZ;

		// SmoothMoves depth this frame (BuildDepths).
		public int Depth;

		public Color Color;
	}

	private class Channel
	{
		public float[] Values;
	}

	private class Clip
	{
		public string Name;

		public AnimationClip Source;

		public float Speed = 1f;

		public int Frames;

		public float Fps;

		public bool IsLoopPart;

		public int Layer;

		public WrapMode WrapMode;

		// Loop part: the bone whose GameObject held the legacy Animation.
		public Bone Host;

		// Sampled poses by frame * 1000.
		public Dictionary<int, Pose[]> Poses = new Dictionary<int, Pose[]>();

		// Largest distance the two skin bones of a sliced renderer put the same vertex apart (sampling diagnostic).
		public float SkinSpread;

		// Key frames of the old curves per bone: position / rotation+scale / colour.
		public Dictionary<Bone, HashSet<int>> PositionSeeds = new Dictionary<Bone, HashSet<int>>();

		public Dictionary<Bone, HashSet<int>> RotationSeeds = new Dictionary<Bone, HashSet<int>>();

		public Dictionary<Bone, HashSet<int>> ColorSeeds = new Dictionary<Bone, HashSet<int>>();

		// Bones with a curve in this clip, per family (loop parts key only those).
		public HashSet<Bone> AnimatesPosition = new HashSet<Bone>();

		public HashSet<Bone> AnimatesRotation = new HashSet<Bone>();

		public HashSet<Bone> AnimatesScale = new HashSet<Bone>();

		// frame -> control commands (Show:/Hide:/Call:) and skill tags.
		public SortedDictionary<int, List<string>> Commands = new SortedDictionary<int, List<string>>();

		public SortedDictionary<int, List<string>> Tags = new SortedDictionary<int, List<string>>();

		public Pose[] At(float frame)
		{
			return Poses[Mathf.RoundToInt(frame * 1000f)];
		}
	}

	private class Rig
	{
		public Config Config;

		public GameObject Prefab;

		public string PrefabPath;

		public string LowPrefabPath;

		public List<Bone> Bones = new List<Bone>();

		public List<Sprite> Sprites = new List<Sprite>();

		public List<Clip> Clips = new List<Clip>();

		public List<string> Kept = new List<string>();


		public List<Bone> EventBones = new List<Bone>();

		public string SpriteDir
		{
			get { return "Assets/content/4_Characters/7_Bosses/" + Config.Name; }
		}

		public string DataPath
		{
			get { return "Assets/MonoBehaviour/" + Config.Name + ".asset"; }
		}

		public string AtlasName(int i, bool low)
		{
			// "Rig" in the name: the game's own materials are <Boss>_Atlas_NN (the first run clobbered TinkerBoss_Atlas_01.mat).
			return Config.Name + "Rig_Atlas_" + (i + 1).ToString("00") + (low ? "_low" : "");
		}
	}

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
		var lines = File.ReadAllLines(RequestFile);
		File.Delete(RequestFile);
		File.WriteAllText(LogFile, Run(lines));
	}

	// Batch mode (editor closed; Unity wipes Temp/ then): Unity -batchmode -quit -projectPath . -executeMethod
	// BossRigBuilder.Batch -bossRigRequest <request file> -bossRigLog <log file>. Preview PNGs still go to Temp/BossRig,
	// which is gone after exit, so preview in the open editor.
	public static void Batch()
	{
		var args = Environment.GetCommandLineArgs().ToList();
		Func<string, string> arg = name =>
		{
			var i = args.IndexOf(name);
			return i >= 0 && i + 1 < args.Count ? args[i + 1] : null;
		};
		var request = arg("-bossRigRequest");
		var logPath = arg("-bossRigLog");
		if (request == null || !File.Exists(request))
		{
			Debug.LogError("BossRigBuilder.Batch: -bossRigRequest <file> missing");
			return;
		}
		var result = Run(File.ReadAllLines(request));
		if (logPath != null)
		{
			File.WriteAllText(logPath, result);
		}
		Debug.Log(result);
	}

	private static string Run(string[] requestLines)
	{
		var lines = requestLines.Select(l => l.Trim()).Where(l => l.Length > 0).ToArray();
		var log = new StringBuilder();
		try
		{
			foreach (var line in lines)
			{
				var parts = line.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
				if (parts[0] == "mesh" && parts.Length > 1)
				{
					DumpMesh(parts[1], log);
					continue;
				}
				if (parts[0] == "scaletest" && parts.Length > 2)
				{
					ScaleTest(parts[1], float.Parse(parts[2], System.Globalization.CultureInfo.InvariantCulture), log);
					continue;
				}
				if (parts[0] == "controller" && parts.Length > 1)
				{
					DumpController(parts[1], log);
					continue;
				}
				var config = parts.Length > 1 ? Configs.FirstOrDefault(c => c.Name == parts[1]) : null;
				if (config == null)
				{
					log.AppendLine("unknown boss in: " + line + " (known: " + string.Join(", ", Configs.Select(c => c.Name).ToArray()) + ")");
					continue;
				}
				var dataPath = "Assets/MonoBehaviour/" + config.Name + ".asset";
				switch (parts[0])
				{
					case "analyze":
						Analyze(config, SourcePrefab(config, log), log, false);
						break;
					case "rig":
						if (File.Exists(dataPath) && !(parts.Length > 2 && parts[2] == "overwrite"))
						{
							log.AppendLine("REFUSED: " + dataPath + " exists and may hold SmoothMoves edits; use 'rig " + config.Name + " overwrite' to regenerate it from the old clips");
							break;
						}
						var source = SourcePrefab(config, log);
						if (source == null)
						{
							break;
						}
						var rig = Analyze(config, source, log, true);
						if (rig != null)
						{
							Write(rig, log);
						}
						break;
					case "preview":
						Preview(config, parts.Skip(2).ToArray(), log);
						break;
					case "bisect":
						Bisect(dataPath, log);
						break;
					case "verify":
						Verify(dataPath, log);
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
		// The old prefab copied from a backup is only needed during the request.
		if (AssetDatabase.IsValidFolder(TempSourceDir))
		{
			AssetDatabase.DeleteAsset(TempSourceDir);
		}
		return log.ToString();
	}

	// "mesh <asset path>": vertices (position, uv, bone weights), triangles and bind poses of a mesh, for working out how
	// to slice a skinned part.
	private static void DumpMesh(string path, StringBuilder log)
	{
		var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
		if (mesh == null)
		{
			log.AppendLine("no mesh at " + path);
			return;
		}
		log.AppendLine(path + ": " + mesh.vertexCount + " vertices, " + mesh.triangles.Length / 3 + " triangles, bounds " + mesh.bounds + ", " + mesh.bindposes.Length + " bind poses");
		for (var i = 0; i < mesh.bindposes.Length; i++)
		{
			log.AppendLine("  bindpose " + i + ":\n" + mesh.bindposes[i]);
		}
		var v = mesh.vertices;
		var uv = mesh.uv;
		var w = mesh.boneWeights;
		for (var i = 0; i < v.Length; i++)
		{
			log.AppendLine("  v" + i + " " + v[i].ToString("F3") + " uv " + (i < uv.Length ? uv[i].ToString("F4") : "-") + (i < w.Length ? " w " + w[i].boneIndex0 + ":" + w[i].weight0.ToString("F3") + " " + w[i].boneIndex1 + ":" + w[i].weight1.ToString("F3") : ""));
		}
		log.AppendLine("  triangles " + string.Join(" ", mesh.triangles.Select(t => t.ToString()).ToArray()));
	}

	// "controller <asset path>": per clip, the bound paths (with their properties), for seeing what a controller animates.
	private static void DumpController(string path, StringBuilder log)
	{
		var controller = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(path);
		if (controller == null)
		{
			log.AppendLine("no controller at " + path);
			return;
		}
		foreach (var clip in controller.animationClips.Distinct())
		{
			var bindings = AnimationUtility.GetCurveBindings(clip).Concat(AnimationUtility.GetObjectReferenceCurveBindings(clip));
			log.AppendLine(path + " " + clip.name + " (" + clip.length + "s, " + AnimationUtility.GetAnimationEvents(clip).Length + " events):");
			foreach (var g in bindings.GroupBy(b => b.path).OrderBy(g => g.Key))
			{
				log.AppendLine("  " + (g.Key == "" ? "<root>" : g.Key) + ": " + string.Join(", ", g.Select(b => b.type.Name + "." + b.propertyName).Distinct().ToArray()));
			}
		}
	}

	// "scaletest <rig prefab> <importScale>": builds a copy of the rig with that importScale and logs where bones and the
	// mesh end up at Idle frame 0, to see what SmoothMoves' importScale scales.
	private static void ScaleTest(string prefabPath, float scale, StringBuilder log)
	{
		Directory.CreateDirectory(TempSourceDir);
		var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
		var bones = prefab.GetComponentInChildren<BoneAnimation>(true);
		var dataPath = AssetDatabase.GetAssetPath(bones.animationData);
		var testData = TempSourceDir + "/ScaleTest.asset";
		var testPrefab = TempSourceDir + "/ScaleTest.prefab";
		AssetDatabase.CopyAsset(dataPath, testData);
		AssetDatabase.CopyAsset(prefabPath, testPrefab);
		var data = AssetDatabase.LoadAssetAtPath<BoneAnimationData>(testData);
		var so = new SerializedObject(data);
		so.FindProperty("importScale").floatValue = scale;
		so.ApplyModifiedPropertiesWithoutUndo();
		var contents = PrefabUtility.LoadPrefabContents(testPrefab);
		var b = contents.GetComponentInChildren<BoneAnimation>(true);
		b.animationData = data;
		b.animationDataGUID = AssetDatabase.AssetPathToGUID(testData);
		PrefabUtility.SaveAsPrefabAsset(contents, testPrefab);
		PrefabUtility.UnloadPrefabContents(contents);
		SmoothMovesRigRebuilder.Build(testPrefab, new HashSet<Object>(), log);
		var built = AssetDatabase.LoadAssetAtPath<GameObject>(testPrefab);
		var scene = EditorSceneManager.NewPreviewScene();
		try
		{
			var instance = (GameObject)Object.Instantiate(built);
			SceneManager.MoveGameObjectToScene(instance, scene);
			var rigBones = instance.GetComponentInChildren<BoneAnimation>(true);
			foreach (var method in new[] { "Awake", "OnEnable", "Start" })
			{
				var info = typeof(BoneAnimation).GetMethod(method, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
				if (info != null)
				{
					info.Invoke(rigBones, null);
				}
			}
			var anim = rigBones.GetComponent<Animation>();
			anim.GetClip("Idle").SampleAnimation(rigBones.gameObject, 0f);
			foreach (var name in new[] { "Root", "Body", "Orb", "Root_2_Horse_Horse" })
			{
				var t = rigBones.GetComponentsInChildren<Transform>(true).FirstOrDefault(x => x.name == name);
				log.AppendLine("  scale " + scale + " bone " + name + ": world " + (t != null ? t.position.ToString("F2") : "-"));
			}
			var skinned = rigBones.GetComponentInChildren<SkinnedMeshRenderer>(true);
			var baked = new Mesh();
			skinned.BakeMesh(baked);
			log.AppendLine("  scale " + scale + " baked bounds " + baked.bounds + " vertices " + baked.vertexCount);
		}
		finally
		{
			EditorSceneManager.ClosePreviewScene(scene);
			AssetDatabase.DeleteAsset(testPrefab);
			AssetDatabase.DeleteAsset(testData);
		}
	}

	private const string TempSourceDir = "Assets/BossRigSource";

	// ---- source -------------------------------------------------------------------------------------------------------

	// The live prefab while it's still the old one; once converted, the newest backup (copied into Assets/BossRigSource
	// for the request so it can be loaded, deleted afterwards).
	private static GameObject SourcePrefab(Config config, StringBuilder log)
	{
		var livePath = PrefabDir + config.Name + ".prefab";
		var live = AssetDatabase.LoadAssetAtPath<GameObject>(livePath);
		s_SourceIsLive = live != null && live.GetComponent<Animator>() != null;
		// Read from a copy even when the live prefab is still the old one: saving the converted prefab destroys the live
		// asset's objects while the rest of the build still reads them (KrakenBoss, 2026-11-25).
		var backup = s_SourceIsLive ? null : NewestBackup(config);
		if (!s_SourceIsLive && backup == null)
		{
			log.AppendLine(config.Name + ": the prefab is already a rig and there's no backup of the old one");
			return null;
		}
		var path = TempSourceDir + "/" + config.Name + "_Old.prefab";
		Directory.CreateDirectory(TempSourceDir);
		File.Copy(s_SourceIsLive ? livePath : Path.Combine(backup, config.Name + ".prefab"), path, true);
		AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
		log.AppendLine(s_SourceIsLive ? "old prefab copied from " + livePath : "old prefab from backup " + backup);
		return AssetDatabase.LoadAssetAtPath<GameObject>(path);
	}

	// The source prefab is a copy of the still-unconverted live prefab (then the live prefabs get backed up).
	private static bool s_SourceIsLive;

	private static string NewestBackup(Config config)
	{
		var root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), BackupRoot);
		if (!Directory.Exists(root))
		{
			return null;
		}
		return Directory.GetDirectories(root, config.Name + "_*").OrderByDescending(d => d).FirstOrDefault(d => File.Exists(Path.Combine(d, config.Name + ".prefab")));
	}

	// ---- analysis -----------------------------------------------------------------------------------------------------

	private static Rig Analyze(Config config, GameObject prefab, StringBuilder log, bool writeSprites)
	{
		var rig = new Rig { Config = config, Prefab = prefab, PrefabPath = PrefabDir + config.Name + ".prefab", LowPrefabPath = PrefabDir + config.Name + "_low.prefab" };
		CollectBones(rig, log);
		CollectSprites(rig, log, writeSprites);
		CollectClips(rig, log);
		foreach (var clip in rig.Clips)
		{
			EditorUtility.DisplayProgressBar("Boss rig " + config.Name, "sampling " + clip.Name, 0.5f);
			Sample(rig, clip);
		}
		FinishPoses(rig);
		BuildDepths(rig, log);
		foreach (var bone in rig.Bones.Where(b => b.Renderer != null))
		{
			bone.UsesColor = rig.Clips.Any(c => c.Poses.Values.Any(p => !Approximately(p[bone.Index].Color, Color.white)));
		}
		log.AppendLine("bones using colour: " + string.Join(", ", rig.Bones.Where(b => b.UsesColor).Select(b => b.Name).ToArray()));
		foreach (var clip in rig.Clips)
		{
			var keys = 0;
			var maxError = new float[4];
			foreach (var bone in rig.Bones.Where(b => !b.EventCarrier))
			{
				foreach (var family in Families(clip, bone))
				{
					foreach (var channel in family.Value)
					{
						float error;
						keys += Fit(clip, bone, family.Key, channel, out error).Count;
						maxError[family.Key] = Mathf.Max(maxError[family.Key], error);
					}
				}
			}
			log.AppendLine("clip " + clip.Name + (clip.IsLoopPart ? " (loop part, layer " + clip.Layer + ")" : " (layer " + clip.Layer + ", " + clip.WrapMode + ")") + ": " + clip.Frames + " frames at " + clip.Fps + " fps" + (clip.Speed != 1f ? " speed " + clip.Speed : "") + ", " + keys + " channel keys, max fit error pos " + maxError[0].ToString("F3") + " rot " + maxError[1].ToString("F3") + " scale " + maxError[2].ToString("F4") + " colour " + maxError[3].ToString("F4") + (clip.SkinSpread > 0f ? ", skin spread " + clip.SkinSpread.ToString("F1") : "") + ", commands " + string.Join(" ", clip.Commands.Select(c => c.Key + "[" + string.Join(";", c.Value.ToArray()) + "]").ToArray()) + ", tags " + string.Join(" ", clip.Tags.Select(c => c.Key + "[" + string.Join(",", c.Value.ToArray()) + "]").ToArray()));
		}
		return rig;
	}

	private static bool Kept(Config config, Transform t, Transform root)
	{
		return t.parent == root && config.KeepPrefixes.Any(p => t.name.StartsWith(p));
	}

	private static bool IsAttachment(Config config, Transform t, Transform root)
	{
		return t != root && (t.GetComponent<ParticleSystem>() != null || config.Attach.Contains(AnimationUtility.CalculateTransformPath(t, root)));
	}

	// Bones in depth-first order (parents first), parallel to the prefab's transforms.
	private static List<Transform> BoneTransforms(Config config, Transform root)
	{
		var result = new List<Transform>();
		Action<Transform> walk = null;
		walk = t =>
		{
			foreach (Transform child in t)
			{
				if (Kept(config, child, root))
				{
					continue;
				}
				result.Add(child);
				if (!IsAttachment(config, child, root))
				{
					walk(child);
				}
			}
		};
		walk(root);
		return result;
	}

	private static void CollectBones(Rig rig, StringBuilder log)
	{
		var root = rig.Prefab.transform;
		var used = new HashSet<string> { "Root" };
		var byTransform = new Dictionary<Transform, Bone>();
		var transforms = BoneTransforms(rig.Config, root);
		// Names used more than once (A, B, Body, Roof_Front...) get their parent bone's name in front.
		var repeated = new HashSet<string>(transforms.GroupBy(t => t.name).Where(g => g.Count() > 1).Select(g => g.Key));
		foreach (var t in transforms)
		{
			var bone = new Bone { Index = rig.Bones.Count, Source = t, Path = AnimationUtility.CalculateTransformPath(t, root), TransformIndex = transforms.IndexOf(t) };
			byTransform.TryGetValue(t.parent, out bone.Parent);
			var name = t.name.Replace('/', '_');
			if ((used.Contains(name) || repeated.Contains(name)) && bone.Parent != null)
			{
				name = bone.Parent.Name + "_" + name;
			}
			var unique = name;
			for (var n = 2; used.Contains(unique); n++)
			{
				unique = name + "_" + n;
			}
			bone.Name = unique;
			used.Add(unique);
			bone.Attachment = IsAttachment(rig.Config, t, root);
			var renderer = bone.Attachment ? null : t.GetComponent<Renderer>();
			if (renderer is MeshRenderer)
			{
				bone.Renderer = renderer;
				bone.Mesh = t.GetComponent<MeshFilter>().sharedMesh ?? RuntimeQuad(t);
				bone.Material = renderer.sharedMaterial;
				bone.RendererEnabled = renderer.enabled;
				bone.HasColorProperty = bone.Material.HasProperty("_Color");
				bone.BaseColor = bone.HasColorProperty ? bone.Material.color : Color.white;
				bone.Queue = bone.Material.renderQueue;
				bone.SortingOrder = renderer.sortingOrder;
			}
			bone.RestAngle = Decompose(t.localRotation, t.localScale, null, out bone.RestScale);
			rig.Bones.Add(bone);
			byTransform[t] = bone;
			if (renderer is SkinnedMeshRenderer)
			{
				AddSlices(rig, bone, (SkinnedMeshRenderer)renderer, transforms, used, log);
			}
		}
		foreach (Transform child in root)
		{
			if (Kept(rig.Config, child, root))
			{
				rig.Kept.Add(child.name);
			}
		}
		log.AppendLine(rig.Config.Name + ": " + rig.Bones.Count + " bones (" + rig.Bones.Count(b => b.Renderer != null) + " with sprites), kept as GameObjects: " + string.Join(", ", rig.Kept.ToArray()));
		foreach (var bone in rig.Bones)
		{
			log.AppendLine("  bone " + bone.Name + " <- " + bone.Path + (bone.Parent != null ? " (parent " + bone.Parent.Name + ")" : "") + (bone.Mesh != null ? " mesh " + bone.Mesh.name + " / " + bone.Material.name + (bone.HasColorProperty ? " colour " + bone.BaseColor : "") : ""));
		}
	}

	// A CHMeshSprite (the Kraken's Background fill) only builds its quad in Start: build it the same way on a copy.
	private static Mesh RuntimeQuad(Transform t)
	{
		var meshSprite = t.GetComponent<CHMeshSprite>();
		if (meshSprite == null)
		{
			return null;
		}
		var copy = Object.Instantiate(t.gameObject);
		try
		{
			copy.GetComponent<CHMeshSprite>().UpdateSprite();
			var mesh = copy.GetComponent<MeshFilter>().sharedMesh;
			if (mesh != null)
			{
				mesh.name = t.name;
			}
			return mesh;
		}
		finally
		{
			Object.DestroyImmediate(copy);
		}
	}

	// Largest gap (world units) allowed between neighbouring slices at their seam in any sampled frame; the band count
	// follows from it. Slices reach a little past the seam (margin) so small gaps don't show.
	private const float SliceGap = 4f;

	private const int MaxSliceBands = 48;

	// A SkinnedMeshRenderer (the old Kraken/tentacle bodies: two skin bones; Hogrider's coat: three) becomes rigid slices.
	// The blend of n skin bone matrices is M0 + sum over j >= 1 of w_j (Mj - M0), so the mesh is cut along lines of equal
	// weight on each bone j >= 1 into bands, and every non-empty cell of that grid is a child bone of the renderer's bone
	// with its own sprite. Per frame a cell takes the blend at its mean weights (SliceMatrix). Neighbouring cells along j
	// disagree at their seam by (weight step) x (how far apart bone j and bone 0 put that point), so each bone's band
	// count is chosen from that spread over every frame of every clip (SkinTransitionSpread) to keep seams within SliceGap.
	private static void AddSlices(Rig rig, Bone owner, SkinnedMeshRenderer skin, List<Transform> transforms, HashSet<string> used, StringBuilder log)
	{
		var mesh = skin.sharedMesh;
		var skinBones = skin.bones.Select(b => transforms.IndexOf(b)).ToArray();
		var n = skinBones.Length;
		if (n < 2 || skinBones.Any(i => i < 0) || mesh.bindposes.Length != n)
		{
			throw new Exception(owner.Path + ": only skins whose bones (2 or more) are all inside the converted hierarchy can be sliced");
		}
		var weights = mesh.boneWeights.Select(w =>
		{
			var result = new float[n];
			result[w.boneIndex0] += w.weight0;
			result[w.boneIndex1] += w.weight1;
			result[w.boneIndex2] += w.weight2;
			result[w.boneIndex3] += w.weight3;
			var sum = result.Sum();
			return sum > 0f ? result.Select(x => x / sum).ToArray() : result;
		}).ToArray();
		var vertices = mesh.vertices;
		var uvs = mesh.uv;
		var colors = mesh.colors.Length == mesh.vertexCount ? mesh.colors : null;
		var triangles = mesh.triangles;
		var spreads = SkinTransitionSpread(rig, skin, weights);
		// counts[j]: bands along bone j's weight (j >= 1; bone 0 follows from the rest).
		var counts = spreads.Select((spread, j) => j == 0 ? 1 : Mathf.Clamp(Mathf.CeilToInt(spread / SliceGap), 1, MaxSliceBands)).ToArray();
		log.AppendLine("  skin " + owner.Path + ": " + n + " bones; bone j vs bone 0 spread " + string.Join(", ", spreads.Skip(1).Select(x => x.ToString("F1")).ToArray()) + " -> bands " + string.Join(" x ", counts.Skip(1).Select(x => x.ToString()).ToArray()));
		var cells = counts.Skip(1).Aggregate(1, (a, b) => a * b);
		var index = 0;
		for (var cell = 0; cell < cells; cell++)
		{
			// The cell's band per bone j >= 1.
			var bands = new int[n];
			var rest = cell;
			for (var j = 1; j < n; j++)
			{
				bands[j] = rest % counts[j];
				rest /= counts[j];
			}
			var sliceVertices = new List<Vector3>();
			var sliceUvs = new List<Vector2>();
			var sliceColors = new List<Color>();
			var sliceTriangles = new List<int>();
			var weightArea = new float[n];
			var area = 0f;
			for (var i = 0; i < triangles.Length; i += 3)
			{
				// The triangle's corners as (position, uv, colour, weights), clipped to the cell's bounds on every bone j >= 1.
				var polygon = Enumerable.Range(0, 3).Select(c => triangles[i + c]).Select(v => new SliceCorner { Position = vertices[v], Uv = uvs[v], Color = colors != null ? colors[v] : Color.white, Weights = weights[v] }).ToList();
				for (var j = 1; j < n && polygon.Count >= 3; j++)
				{
					var lo = bands[j] == 0 ? float.NegativeInfinity : (float)bands[j] / counts[j];
					var hi = bands[j] == counts[j] - 1 ? float.PositiveInfinity : (float)(bands[j] + 1) / counts[j];
					polygon = ClipByWeight(polygon, j, lo, true);
					polygon = ClipByWeight(polygon, j, hi, false);
				}
				if (polygon.Count < 3)
				{
					continue;
				}
				var first = sliceVertices.Count;
				foreach (var corner in polygon)
				{
					sliceVertices.Add(corner.Position);
					sliceUvs.Add(corner.Uv);
					sliceColors.Add(corner.Color);
				}
				for (var k = 1; k + 1 < polygon.Count; k++)
				{
					sliceTriangles.Add(first);
					sliceTriangles.Add(first + k);
					sliceTriangles.Add(first + k + 1);
					var a = Mathf.Abs(Vector3.Cross(polygon[k].Position - polygon[0].Position, polygon[k + 1].Position - polygon[0].Position).z) * 0.5f;
					area += a;
					for (var j = 0; j < n; j++)
					{
						weightArea[j] += a * (polygon[0].Weights[j] + polygon[k].Weights[j] + polygon[k + 1].Weights[j]) / 3f;
					}
				}
			}
			if (area < 1f)
			{
				continue;
			}
			// Two-bone skins keep their old names (Slice<band>); more bones number the non-empty cells.
			var band = n == 2 ? bands[1] : index;
			index++;
			var name = owner.Name + "_Slice" + band;
			used.Add(name);
			// Turn the piece to lie along x (its principal axis), so its sprite's rectangle is tight.
			var centre = sliceVertices.Aggregate(Vector3.zero, (acc, v) => acc + v) / sliceVertices.Count;
			float sxx = 0f, syy = 0f, sxy = 0f;
			foreach (var v in sliceVertices)
			{
				var d = v - centre;
				sxx += d.x * d.x;
				syy += d.y * d.y;
				sxy += d.x * d.y;
			}
			var angle = 0.5f * Mathf.Atan2(2f * sxy, sxx - syy) * Mathf.Rad2Deg;
			var turn = Quaternion.Euler(0f, 0f, -angle);
			sliceVertices = sliceVertices.Select(v => turn * v).ToList();
			var piece = new Mesh { name = mesh.name + "_Slice" + band, vertices = sliceVertices.ToArray(), uv = sliceUvs.ToArray(), triangles = sliceTriangles.ToArray() };
			if (colors != null)
			{
				piece.colors = sliceColors.ToArray();
			}
			piece.RecalculateBounds();
			var slice = new Bone
			{
				Index = rig.Bones.Count, Name = name, Path = owner.Path + "#slice" + band, Parent = owner, Source = owner.Source, TransformIndex = owner.TransformIndex,
				Renderer = skin, Mesh = piece, Material = skin.sharedMaterial, RendererEnabled = skin.enabled, SortingOrder = skin.sortingOrder,
				SkinBones = skinBones, BindPoses = mesh.bindposes, SliceWeights = weightArea.Select(x => x / area).ToArray(), FullMesh = mesh, SpriteAngle = angle, FullWeights = weights,
			};
			slice.HasColorProperty = slice.Material.HasProperty("_Color");
			slice.BaseColor = slice.HasColorProperty ? slice.Material.color : Color.white;
			slice.Queue = slice.Material.renderQueue;
			slice.RestAngle = Decompose(SliceMatrix(slice, transforms), null, out slice.RestScale);
			rig.Bones.Add(slice);
			log.AppendLine("  slice " + name + ": " + (sliceTriangles.Count / 3) + " triangles, " + area.ToString("F0") + " units^2, weights " + string.Join("/", slice.SliceWeights.Select(x => x.ToString("F3")).ToArray()));
		}
	}

	private class SliceCorner
	{
		public Vector3 Position;

		public Vector2 Uv;

		public Color Color;

		public float[] Weights;
	}

	// Sutherland-Hodgman against one bound on the weight of skin bone j (keep weight >= bound, or <= bound).
	private static List<SliceCorner> ClipByWeight(List<SliceCorner> polygon, int j, float bound, bool keepAbove)
	{
		if (float.IsInfinity(bound) || polygon.Count == 0)
		{
			return polygon;
		}
		Func<SliceCorner, bool> inside = c => keepAbove ? c.Weights[j] >= bound : c.Weights[j] <= bound;
		var result = new List<SliceCorner>();
		for (var i = 0; i < polygon.Count; i++)
		{
			var current = polygon[i];
			var next = polygon[(i + 1) % polygon.Count];
			if (inside(current))
			{
				result.Add(current);
			}
			if (inside(current) != inside(next))
			{
				var t = (bound - current.Weights[j]) / (next.Weights[j] - current.Weights[j]);
				var w = current.Weights.Select((x, k) => Mathf.Lerp(x, next.Weights[k], t)).ToArray();
				w[j] = bound;
				result.Add(new SliceCorner { Position = Vector3.Lerp(current.Position, next.Position, t), Uv = Vector2.Lerp(current.Uv, next.Uv, t), Color = Color.Lerp(current.Color, next.Color, t), Weights = w });
			}
		}
		return result;
	}

	// The skin bones' matrices this frame (bone transform x bind pose).
	private static Matrix4x4[] SkinMatrices(Bone slice, List<Transform> transforms)
	{
		return slice.SkinBones.Select((b, i) => transforms[b].localToWorldMatrix * slice.BindPoses[i]).ToArray();
	}

	// Over every frame of every controller clip, per skin bone j >= 1: the largest distance bone j and bone 0 put a
	// vertex that bone j moves (weight strictly between 0 and 1) apart. A seam between bands dw apart on bone j opens by
	// about dw times that.
	private static float[] SkinTransitionSpread(Rig rig, SkinnedMeshRenderer skin, float[][] weights)
	{
		var mesh = skin.sharedMesh;
		var n = weights.Length == 0 ? 0 : weights[0].Length;
		var spreads = new float[n];
		var bending = Enumerable.Range(0, n).Select(j => mesh.vertices.Where((v, i) => weights[i][j] > 0.001f && weights[i][j] < 0.999f).ToArray()).ToArray();
		if (bending.All(b => b.Length == 0))
		{
			return spreads;
		}
		var bonePaths = skin.bones.Select(b => AnimationUtility.CalculateTransformPath(b, rig.Prefab.transform)).ToArray();
		var controller = rig.Prefab.GetComponent<Animator>().runtimeAnimatorController as AnimatorController;
		var scene = EditorSceneManager.NewPreviewScene();
		try
		{
			var instance = (GameObject)Object.Instantiate(rig.Prefab);
			SceneManager.MoveGameObjectToScene(instance, scene);
			foreach (var r in instance.GetComponentsInChildren<Renderer>(true))
			{
				Object.DestroyImmediate(r);
			}
			foreach (var a in instance.GetComponentsInChildren<Animator>(true))
			{
				Object.DestroyImmediate(a);
			}
			foreach (var a in instance.GetComponentsInChildren<Animation>(true))
			{
				Object.DestroyImmediate(a);
			}
			var bones = bonePaths.Select(p => instance.transform.Find(p)).ToArray();
			foreach (var clip in controller.animationClips.Distinct())
			{
				var fps = clip.frameRate > 0f ? clip.frameRate : 24f;
				var frames = Mathf.Max(1, Mathf.CeilToInt(clip.length * fps));
				for (var f = 0; f <= frames; f++)
				{
					clip.SampleAnimation(instance, Mathf.Min(f / fps, clip.length));
					var m0 = bones[0].localToWorldMatrix * mesh.bindposes[0];
					for (var j = 1; j < n; j++)
					{
						var mj = bones[j].localToWorldMatrix * mesh.bindposes[j];
						foreach (var v in bending[j])
						{
							spreads[j] = Mathf.Max(spreads[j], (mj.MultiplyPoint3x4(v) - m0.MultiplyPoint3x4(v)).magnitude);
						}
					}
				}
			}
		}
		finally
		{
			EditorSceneManager.ClosePreviewScene(scene);
		}
		return spreads;
	}

	// World z of the centre of the skinned mesh's bounds (what the old renderer was depth sorted by).
	private static float SkinnedCentreZ(Bone slice, List<Transform> transforms)
	{
		var matrices = SkinMatrices(slice, transforms);
		var vertices = slice.FullMesh.vertices;
		float min = float.MaxValue, max = float.MinValue;
		for (var i = 0; i < vertices.Length; i++)
		{
			var z = 0f;
			for (var j = 0; j < matrices.Length; j++)
			{
				z += slice.FullWeights[i][j] * matrices[j].MultiplyPoint3x4(vertices[i]).z;
			}
			min = Mathf.Min(min, z);
			max = Mathf.Max(max, z);
		}
		return (min + max) * 0.5f;
	}

	// The xy part of a transform as seen by an orthographic camera looking down z: x/y rows and columns kept, z dropped.
	private static Matrix4x4 Flatten(Matrix4x4 m)
	{
		var result = Matrix4x4.identity;
		result.m00 = m.m00;
		result.m01 = m.m01;
		result.m03 = m.m03;
		result.m10 = m.m10;
		result.m11 = m.m11;
		result.m13 = m.m13;
		return result;
	}

	// A slice's transform relative to its skinned renderer: the skin bones' matrices blended at the slice's weights.
	private static Matrix4x4 SliceMatrix(Bone slice, List<Transform> transforms)
	{
		var matrices = SkinMatrices(slice, transforms);
		var m = new Matrix4x4();
		for (var i = 0; i < 16; i++)
		{
			var value = 0f;
			for (var j = 0; j < matrices.Length; j++)
			{
				value += slice.SliceWeights[j] * matrices[j][i];
			}
			m[i] = value;
		}
		// Relative to the renderer's bone as drawn on screen (both flattened, like every other bone's pose).
		var owner = transforms[slice.TransformIndex].localToWorldMatrix;
		var result = Flatten(owner).inverse * Flatten(m) * Matrix4x4.TRS(Vector3.zero, Quaternion.Euler(0f, 0f, slice.SpriteAngle), Vector3.one);
		result.m23 = m.m23 - owner.m23;
		return result;
	}

	private static float Decompose(Quaternion rotation, Vector3 scale, Pose reference, out Vector2 signedScale)
	{
		return Decompose(Matrix4x4.TRS(Vector3.zero, rotation, scale), reference, out signedScale);
	}

	// Angle (degrees) and signed scale of a local rotation+scale seen in the xy plane. With a reference (the previous
	// sample), picks the equivalent form (angle + 180 with both scales negated, angle +- 360) closest to it, so curves stay
	// continuous; without one, the form with |angle| <= 90.
	private static float Decompose(Matrix4x4 m, Pose reference, out Vector2 signedScale)
	{
		var c1 = new Vector2(m.m00, m.m10);
		var c2 = new Vector2(m.m01, m.m11);
		var angle = Mathf.Atan2(c1.y, c1.x) * Mathf.Rad2Deg;
		var det = c1.x * c2.y - c1.y * c2.x;
		var a = new Vector2(c1.magnitude, Mathf.Sign(det) * c2.magnitude);
		var candidates = new[] { new KeyValuePair<float, Vector2>(angle, a), new KeyValuePair<float, Vector2>(angle + 180f, -a) };
		if (reference == null)
		{
			var best = candidates.OrderBy(c => Mathf.Abs(Mathf.DeltaAngle(0f, c.Key))).First();
			signedScale = best.Value;
			return Mathf.DeltaAngle(0f, best.Key);
		}
		var sameSigns = candidates.Where(c => Mathf.Sign(c.Value.x) == Mathf.Sign(reference.Scale.x) && Mathf.Sign(c.Value.y) == Mathf.Sign(reference.Scale.y)).ToList();
		var pool = sameSigns.Count > 0 ? sameSigns : candidates.ToList();
		var pick = pool.OrderBy(c => Mathf.Abs(Mathf.DeltaAngle(reference.Angle, c.Key))).First();
		signedScale = pick.Value;
		return reference.Angle + Mathf.DeltaAngle(reference.Angle, pick.Key);
	}

	// ---- sprites ------------------------------------------------------------------------------------------------------

	private static void CollectSprites(Rig rig, StringBuilder log, bool write)
	{
		var names = new HashSet<string>();
		var textures = new Dictionary<string, Texture2D>();
		if (write)
		{
			Directory.CreateDirectory(rig.SpriteDir);
		}
		foreach (var bone in rig.Bones.Where(b => b.Mesh != null))
		{
			var texturePath = AssetDatabase.GetAssetPath(bone.Material.mainTexture);
			var sprite = rig.Sprites.FirstOrDefault(s => s.Mesh == bone.Mesh && s.TexturePath == texturePath);
			if (sprite == null)
			{
				var name = bone.Mesh.name;
				for (var n = 2; names.Contains(name); n++)
				{
					name = bone.Mesh.name + "_" + n;
				}
				names.Add(name);
				var v = bone.Mesh.vertices;
				sprite = new Sprite { Name = name, Mesh = bone.Mesh, TexturePath = texturePath, Full = bone.FullMesh, Angle = bone.SpriteAngle, Margin = bone.FullMesh != null ? Mathf.CeilToInt(SliceGap / 2f) + 2 : 0 };
				sprite.VertexColors = (bone.Material.shader.name.Contains("Colored") || bone.Material.shader.name.Contains("VertexColor")) && bone.Mesh.colors.Length == bone.Mesh.vertexCount;
				// Texels (Density per unit); Margin stays in units.
				var density = sprite.Density = rig.Config.Density;
				var marginTexels = Mathf.CeilToInt(sprite.Margin * density);
				sprite.X0 = Mathf.FloorToInt(v.Min(p => p.x) * density) - 1 - marginTexels;
				sprite.Y0 = Mathf.FloorToInt(v.Min(p => p.y) * density) - 1 - marginTexels;
				sprite.Width = Mathf.CeilToInt(v.Max(p => p.x) * density) + 1 + marginTexels - sprite.X0;
				sprite.Height = Mathf.CeilToInt(v.Max(p => p.y) * density) + 1 + marginTexels - sprite.Y0;
				sprite.Path = rig.SpriteDir + "/" + name + ".png";
				rig.Sprites.Add(sprite);
				if (write)
				{
					Texture2D source;
					if (!textures.TryGetValue(texturePath, out source))
					{
						source = new Texture2D(2, 2, TextureFormat.RGBA32, false);
						source.LoadImage(File.ReadAllBytes(texturePath));
						textures[texturePath] = source;
					}
					RasterizeSprite(sprite, source);
				}
			}
			bone.Sprite = sprite;
		}
		foreach (var t in textures.Values)
		{
			Object.DestroyImmediate(t);
		}
		log.AppendLine(rig.Sprites.Count + " sprites, " + rig.Sprites.Sum(s => s.Width * s.Height) + " px");
		// Source art density: atlas texels per world unit of each part (sqrt of texel area / mesh area).
		var densities = new List<KeyValuePair<string, float>>();
		foreach (var sprite in rig.Sprites.Where(sp => sp.Full == null))
		{
			var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(sprite.TexturePath);
			if (texture == null)
			{
				continue;
			}
			var v = sprite.Mesh.vertices;
			var uv = sprite.Mesh.uv;
			var tris = sprite.Mesh.triangles;
			float meshArea = 0f, uvArea = 0f;
			for (var i = 0; i < tris.Length; i += 3)
			{
				meshArea += Mathf.Abs(Vector3.Cross(v[tris[i + 1]] - v[tris[i]], v[tris[i + 2]] - v[tris[i]]).z) * 0.5f;
				var a = uv[tris[i + 1]] - uv[tris[i]];
				var b = uv[tris[i + 2]] - uv[tris[i]];
				uvArea += Mathf.Abs(a.x * b.y - a.y * b.x) * 0.5f * texture.width * texture.height;
			}
			if (meshArea > 1f)
			{
				densities.Add(new KeyValuePair<string, float>(sprite.Name, Mathf.Sqrt(uvArea / meshArea)));
			}
		}
		if (densities.Count > 0)
		{
			var sorted = densities.OrderBy(d => d.Value).ToList();
			log.AppendLine("source texels per unit: min " + sorted.First().Value.ToString("F2") + " (" + sorted.First().Key + "), median " + sorted[sorted.Count / 2].Value.ToString("F2") + ", max " + sorted.Last().Value.ToString("F2") + " (" + sorted.Last().Key + ")");
		}
	}

	// Each part is a polygon mesh cut out of its atlas (1 texel per unit at HR). Every output pixel is mapped through the
	// mesh triangle it falls in (4x4 supersampled), so neighbouring atlas art outside the polygon stays transparent.
	private static void RasterizeSprite(Sprite sprite, Texture2D source)
	{
		var pixels = source.GetPixels();
		var vertices = sprite.Mesh.vertices;
		var uvs = sprite.Mesh.uv;
		var triangles = sprite.Mesh.triangles;
		const int ss = 4;
		var output = new Color[sprite.Width * sprite.Height];
		var fullVertices = sprite.Full != null ? sprite.Full.vertices : null;
		var fullUvs = sprite.Full != null ? sprite.Full.uv : null;
		var fullTriangles = sprite.Full != null ? sprite.Full.triangles : null;
		var colors = sprite.VertexColors ? sprite.Mesh.colors : null;
		var unturn = Quaternion.Euler(0f, 0f, sprite.Angle);
		var fullColors = sprite.VertexColors && sprite.Full != null && sprite.Full.colors.Length == sprite.Full.vertexCount ? sprite.Full.colors : null;
		for (var y = 0; y < sprite.Height; y++)
		{
			for (var x = 0; x < sprite.Width; x++)
			{
				// Slices also take the whole mesh's art within Margin of their own triangles.
				var near = sprite.Full != null && DistanceToMesh(new Vector2(sprite.X0 + x + 0.5f, sprite.Y0 + y + 0.5f) / sprite.Density, vertices, triangles) <= sprite.Margin + 1f;
				var sum = new Color(0f, 0f, 0f, 0f);
				for (var sy = 0; sy < ss; sy++)
				{
					for (var sx = 0; sx < ss; sx++)
					{
						var p = new Vector2(sprite.X0 + x + (sx + 0.5f) / ss, sprite.Y0 + y + (sy + 0.5f) / ss) / sprite.Density;
						Vector2 uv;
						Color tint;
						if (MapToUv(p, vertices, uvs, colors, triangles, out uv, out tint) || (near && DistanceToMesh(p, vertices, triangles) <= sprite.Margin && MapToUv(unturn * p, fullVertices, fullUvs, fullColors, fullTriangles, out uv, out tint)))
						{
							var texel = SamplePremultiplied(pixels, source.width, source.height, uv);
							sum += new Color(texel.r * tint.r * tint.a, texel.g * tint.g * tint.a, texel.b * tint.b * tint.a, texel.a * tint.a);
						}
					}
				}
				sum /= ss * ss;
				output[y * sprite.Width + x] = sum.a > 1e-5f ? new Color(sum.r / sum.a, sum.g / sum.a, sum.b / sum.a, sum.a) : new Color(0f, 0f, 0f, 0f);
			}
		}
		var texture = new Texture2D(sprite.Width, sprite.Height, TextureFormat.RGBA32, false);
		texture.SetPixels(output);
		texture.Apply();
		File.WriteAllBytes(sprite.Path, texture.EncodeToPNG());
		Object.DestroyImmediate(texture);
		AssetDatabase.ImportAsset(sprite.Path, ImportAssetOptions.ForceSynchronousImport);
		ConfigureTexture(sprite.Path, true);
		sprite.Guid = AssetDatabase.AssetPathToGUID(sprite.Path);
	}

	private static float DistanceToMesh(Vector2 p, Vector3[] v, int[] t)
	{
		var best = float.MaxValue;
		for (var i = 0; i < t.Length; i++)
		{
			Vector2 a = v[t[i]], b = v[t[i % 3 == 2 ? i - 2 : i + 1]];
			var ab = b - a;
			var s = ab.sqrMagnitude < 1e-9f ? 0f : Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
			best = Mathf.Min(best, (a + s * ab - p).magnitude);
		}
		return best;
	}

	// UV (and vertex colour, white without colours) at p inside the mesh.
	private static bool MapToUv(Vector2 p, Vector3[] v, Vector2[] uv, Color[] colors, int[] t, out Vector2 result, out Color color)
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
				color = colors == null ? Color.white : l1 * colors[t[i]] + l2 * colors[t[i + 1]] + l3 * colors[t[i + 2]];
				return true;
			}
		}
		result = Vector2.zero;
		color = Color.white;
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
		importer.maxTextureSize = MaxAtlasSize;
		importer.SaveAndReimport();
	}

	// ---- clips --------------------------------------------------------------------------------------------------------

	private static void CollectClips(Rig rig, StringBuilder log)
	{
		var root = rig.Prefab.transform;
		// Loop parts: legacy Animations inside the converted hierarchy.
		foreach (var bone in rig.Bones)
		{
			var legacy = bone.SkinBones != null || bone.EventCarrier || bone.Attachment ? null : bone.Source.GetComponent<Animation>();
			if (legacy == null || legacy.clip == null)
			{
				continue;
			}
			var clip = new Clip { Name = "Loop_" + bone.Name, Source = legacy.clip, IsLoopPart = true, Host = bone, WrapMode = WrapMode.Loop };
			rig.Clips.Add(clip);
			log.AppendLine("loop part " + bone.Path + ": " + legacy.clip.name + " (" + legacy.clip.length + " s, wrap " + legacy.clip.wrapMode + ", autoplay " + legacy.playAutomatically + ")");
		}
		var loops = rig.Clips.Count;
		for (var i = 0; i < loops; i++)
		{
			rig.Clips[i].Layer = i;
		}
		var animator = rig.Prefab.GetComponent<Animator>();
		var controller = animator.runtimeAnimatorController as AnimatorController;
		foreach (var state in controller.layers[0].stateMachine.states.Select(s => s.state))
		{
			var source = state.motion as AnimationClip;
			if (source == null)
			{
				log.AppendLine("state " + state.name + ": no clip, skipped");
				continue;
			}
			if (source.name != state.name)
			{
				log.AppendLine("NOTE state " + state.name + " plays clip " + source.name + "; the code asks for clips by name, so the rig clip is " + source.name);
			}
			var clip = new Clip { Name = source.name, Source = source, Speed = state.speed, Layer = loops };
			clip.WrapMode = source.isLooping ? WrapMode.Loop : source.name == "Defeated" || source.name == "SetDefeated" ? WrapMode.ClampForever : WrapMode.Once;
			rig.Clips.Add(clip);
		}
		foreach (var clip in rig.Clips)
		{
			clip.Fps = clip.Source.frameRate > 0f ? clip.Source.frameRate : 24f;
			clip.Frames = Mathf.Max(1, Mathf.RoundToInt(clip.Source.length / Mathf.Abs(clip.Speed) * clip.Fps));
			var host = clip.IsLoopPart ? clip.Host.Source : root;
			foreach (var binding in AnimationUtility.GetCurveBindings(clip.Source))
			{
				var target = binding.path.Length == 0 ? host : host.Find(binding.path);
				if (target == null)
				{
					continue;
				}
				var curve = AnimationUtility.GetEditorCurve(clip.Source, binding);
				var frames = new HashSet<int>(curve.keys.Select(k => Frame(clip, k.time)));
				if (!clip.IsLoopPart && binding.type == typeof(GameObject) && binding.propertyName == "m_IsActive" && (Kept(rig.Config, target, root) || IsAttachment(rig.Config, target, root)))
				{
					continue;
				}
				var p = binding.propertyName;
				var bone = rig.Bones.FirstOrDefault(b => b.Source == target);
				if (bone == null)
				{
					continue;
				}
				if (binding.type == typeof(Transform))
				{
					if (p.StartsWith("m_LocalPosition"))
					{
						Seeds(clip.PositionSeeds, bone).UnionWith(frames);
						clip.AnimatesPosition.Add(bone);
					}
					else if (p.StartsWith("m_LocalRotation") || p.Contains("ulerAngles"))
					{
						Seeds(clip.RotationSeeds, bone).UnionWith(frames);
						clip.AnimatesRotation.Add(bone);
					}
					else if (p.StartsWith("m_LocalScale"))
					{
						Seeds(clip.RotationSeeds, bone).UnionWith(frames);
						clip.AnimatesScale.Add(bone);
					}
				}
				else if (p.StartsWith("material._Color"))
				{
					Seeds(clip.ColorSeeds, bone).UnionWith(frames);
				}
			}
			if (clip.IsLoopPart)
			{
				foreach (var binding in AnimationUtility.GetCurveBindings(clip.Source).Where(b => b.type != typeof(Transform)))
				{
					log.AppendLine("WARNING loop part " + clip.Name + " animates " + binding.path + " " + binding.type.Name + "." + binding.propertyName + ", not converted (loops carry transforms only)");
				}
				foreach (var bone in clip.AnimatesPosition)
				{
					bone.LoopPosition = true;
				}
				foreach (var bone in clip.AnimatesRotation)
				{
					bone.LoopRotation = true;
				}
				foreach (var bone in clip.AnimatesScale)
				{
					bone.LoopScale = true;
				}
			}
			if (AnimationUtility.GetObjectReferenceCurveBindings(clip.Source).Length > 0)
			{
				log.AppendLine("WARNING " + clip.Name + " has object reference curves (sprite/material swaps), not converted: " + string.Join(", ", AnimationUtility.GetObjectReferenceCurveBindings(clip.Source).Select(b => b.path + "." + b.propertyName).ToArray()));
			}
		}
		// Main clips must not fight the loops over the same property.
		foreach (var clip in rig.Clips.Where(c => !c.IsLoopPart))
		{
			foreach (var bone in clip.AnimatesPosition.Where(b => b.LoopPosition).Concat(clip.AnimatesRotation.Where(b => b.LoopRotation || b.LoopScale)).Concat(clip.AnimatesScale.Where(b => b.LoopRotation || b.LoopScale)).Distinct())
			{
				log.AppendLine("WARNING " + clip.Name + " animates " + bone.Path + " which a loop part also animates; the loop wins");
			}
		}
		CollectEvents(rig, log);
	}

	private static HashSet<int> Seeds(Dictionary<Bone, HashSet<int>> seeds, Bone bone)
	{
		HashSet<int> set;
		if (!seeds.TryGetValue(bone, out set))
		{
			set = new HashSet<int>();
			seeds[bone] = set;
		}
		return set;
	}

	private static int Frame(Clip clip, float time)
	{
		return Mathf.Clamp(Mathf.RoundToInt(time / Mathf.Abs(clip.Speed) * clip.Fps), 0, clip.Frames);
	}

	private static void CollectEvents(Rig rig, StringBuilder log)
	{
		var root = rig.Prefab.transform;
		// Kept children that any main clip switches: every main clip sets them at frame 0 (to its own curve's value, or
		// the prefab default when it has no curve: the controller writes defaults).
		var toggled = new HashSet<string>();
		var missing = new HashSet<string>();
		foreach (var clip in rig.Clips.Where(c => !c.IsLoopPart))
		{
			foreach (var binding in AnimationUtility.GetCurveBindings(clip.Source).Where(b => b.type == typeof(GameObject) && b.propertyName == "m_IsActive"))
			{
				var target = root.Find(binding.path);
				if (target != null && (Kept(rig.Config, target, root) || IsAttachment(rig.Config, target, root)))
				{
					// Kept children by name, attachments by their path (BossRigEvents finds them through BossRigAttachment).
					toggled.Add(binding.path);
				}
				else if (target == null && !binding.path.Contains("/"))
				{
					// Not in the battle prefab but in an embedded copy (the world map node's Projectile, FX_Hit): set
					// where a clip's own curve says so; no default reset, its default isn't known here.
					missing.Add(binding.path);
				}
			}
		}
		foreach (var clip in rig.Clips)
		{
			if (!clip.IsLoopPart)
			{
				foreach (var name in toggled.Concat(missing))
				{
					var binding = AnimationUtility.GetCurveBindings(clip.Source).FirstOrDefault(b => b.type == typeof(GameObject) && b.propertyName == "m_IsActive" && b.path == name);
					if (binding.propertyName == null)
					{
						if (toggled.Contains(name))
						{
							Command(clip, 0, (root.Find(name).gameObject.activeSelf ? "Show:" : "Hide:") + name);
						}
						continue;
					}
					var curve = AnimationUtility.GetEditorCurve(clip.Source, binding);
					var last = -1;
					for (var f = 0; f <= clip.Frames; f++)
					{
						var on = curve.Evaluate(f / clip.Fps * Mathf.Abs(clip.Speed)) > 0.5f ? 1 : 0;
						if (on != last)
						{
							Command(clip, f, (on == 1 ? "Show:" : "Hide:") + name);
							last = on;
						}
					}
				}
			}
			foreach (var e in AnimationUtility.GetAnimationEvents(clip.Source))
			{
				var frame = Frame(clip, e.time);
				if (e.functionName == "RegisterTrigger")
				{
					List<string> tags;
					if (!clip.Tags.TryGetValue(frame, out tags))
					{
						tags = new List<string>();
						clip.Tags[frame] = tags;
					}
					tags.Add(e.stringParameter);
				}
				else
				{
					if (e.intParameter != 0 || e.floatParameter != 0f || e.objectReferenceParameter != null)
					{
						log.AppendLine("WARNING " + clip.Name + " event " + e.functionName + " has a non-string parameter, only the string is kept");
					}
					Command(clip, frame, "Call:" + e.functionName + (string.IsNullOrEmpty(e.stringParameter) ? "" : ":" + e.stringParameter));
				}
			}
		}
		var carriers = rig.Clips.Count == 0 ? 0 : rig.Clips.Max(c => c.Tags.Count == 0 ? 0 : c.Tags.Max(t => t.Value.Count));
		for (var i = 0; i < carriers; i++)
		{
			var bone = new Bone { Index = rig.Bones.Count, Name = i == 0 ? "Events" : "Events_" + (i + 1), EventCarrier = true, RestScale = Vector2.one };
			rig.Bones.Add(bone);
			rig.EventBones.Add(bone);
		}
	}

	private static void Command(Clip clip, int frame, string command)
	{
		List<string> list;
		if (!clip.Commands.TryGetValue(frame, out list))
		{
			list = new List<string>();
			clip.Commands[frame] = list;
		}
		list.Add(command);
	}

	// ---- sampling -----------------------------------------------------------------------------------------------------

	private static void Sample(Rig rig, Clip clip)
	{
		var scene = EditorSceneManager.NewPreviewScene();
		try
		{
			var instance = (GameObject)Object.Instantiate(rig.Prefab);
			SceneManager.MoveGameObjectToScene(instance, scene);
			foreach (var a in instance.GetComponentsInChildren<Animator>(true))
			{
				Object.DestroyImmediate(a);
			}
			foreach (var a in instance.GetComponentsInChildren<Animation>(true))
			{
				Object.DestroyImmediate(a);
			}
			// Renderers go, so sampling can't touch materials; colours are evaluated from the curves below.
			foreach (var r in instance.GetComponentsInChildren<Renderer>(true).Where(r => r is MeshRenderer || r is SkinnedMeshRenderer))
			{
				Object.DestroyImmediate(r);
			}
			var transforms = BoneTransforms(rig.Config, instance.transform);
			var host = clip.IsLoopPart ? transforms[clip.Host.TransformIndex].gameObject : instance;
			var colorCurves = new AnimationCurve[rig.Bones.Count, 4];
			foreach (var binding in AnimationUtility.GetCurveBindings(clip.Source).Where(b => b.propertyName.StartsWith("material._Color.")))
			{
				var target = binding.path.Length == 0 ? host.transform : host.transform.Find(binding.path);
				// A skinned renderer's colour goes to all its slices.
				foreach (var sprite in rig.Bones.Where(b => b.Renderer != null && b.HasColorProperty && b.TransformIndex >= 0 && b.TransformIndex == transforms.IndexOf(target)))
				{
					var channel = "rgba".IndexOf(binding.propertyName[binding.propertyName.Length - 1]);
					colorCurves[sprite.Index, channel] = AnimationUtility.GetEditorCurve(clip.Source, binding);
				}
			}
			var frames = new SortedSet<int>();
			for (var f = 0; f <= clip.Frames; f++)
			{
				frames.Add(f * 1000);
				if (f > 0)
				{
					frames.Add(Mathf.RoundToInt((f - Delta) * 1000f));
				}
				if (f < clip.Frames)
				{
					frames.Add(Mathf.RoundToInt((f + Delta) * 1000f));
				}
			}
			foreach (var key in frames)
			{
				var frame = key / 1000f;
				var time = frame / clip.Fps * Mathf.Abs(clip.Speed);
				clip.Source.SampleAnimation(host, time);
				var poses = new Pose[rig.Bones.Count];
				for (var i = 0; i < rig.Bones.Count; i++)
				{
					var bone = rig.Bones[i];
					if (bone.EventCarrier)
					{
						poses[i] = new Pose { Scale = Vector2.one, Color = Color.white };
						continue;
					}
					var t = transforms[bone.TransformIndex];
					Pose pose;
					if (bone.SkinBones != null)
					{
						var m = SliceMatrix(bone, transforms);
						pose = new Pose { Position = m.GetColumn(3) };
						pose.Angle = Decompose(m, null, out pose.Scale);
						// Unity sorted the whole skinned renderer by its bounds centre, so every slice takes that one depth.
						pose.WorldZ = SkinnedCentreZ(bone, transforms);
					}
					else
					{
						// The rig's bones only turn about z: take this bone's transform relative to its parent bone as seen on
						// screen (both world matrices flattened to xy), so tilts about x/y anywhere above (and the z offsets they
						// swing sideways) land where Unity drew them. z: the world z difference.
						var parentWorld = bone.Parent != null ? transforms[bone.Parent.TransformIndex].localToWorldMatrix : instance.transform.localToWorldMatrix;
						var local = Flatten(parentWorld).inverse * Flatten(t.localToWorldMatrix);
						pose = new Pose { Position = new Vector3(local.m03, local.m13, t.localToWorldMatrix.m23 - parentWorld.m23) };
						// Raw decomposition now; made continuous in FinishPoses.
						pose.Angle = Decompose(local, null, out pose.Scale);
						pose.WorldZ = bone.Mesh != null ? t.localToWorldMatrix.MultiplyPoint3x4(bone.Mesh.bounds.center).z : 0f;
					}
					pose.Visible = bone.Mesh != null && bone.RendererEnabled && t.gameObject.activeInHierarchy;
					var color = bone.BaseColor;
					for (var c = 0; c < 4; c++)
					{
						if (colorCurves[i, c] != null)
						{
							color[c] = colorCurves[i, c].Evaluate(time);
						}
					}
					pose.Color = color;
					poses[i] = pose;
				}
				clip.Poses[key] = poses;
				// Skin spread: how far apart the two skin bones put the same vertex (world units), the gap scale for slices.
				foreach (var slice in rig.Bones.Where(b => b.SkinBones != null && b.Name.EndsWith("_Slice0")))
				{
					var matrices = SkinMatrices(slice, transforms);
					foreach (var v in slice.FullMesh.vertices)
					{
						for (var j = 1; j < matrices.Length; j++)
						{
							clip.SkinSpread = Mathf.Max(clip.SkinSpread, (matrices[j].MultiplyPoint3x4(v) - matrices[0].MultiplyPoint3x4(v)).magnitude);
						}
					}
				}
			}
		}
		finally
		{
			EditorSceneManager.ClosePreviewScene(scene);
		}
	}

	// Angles/scales in the form closest to the previous sample, starting from the rest pose's form.
	private static void FinishPoses(Rig rig)
	{
		foreach (var clip in rig.Clips)
		{
			var keys = clip.Poses.Keys.OrderBy(k => k).ToList();
			for (var i = 0; i < rig.Bones.Count; i++)
			{
				var reference = new Pose { Angle = rig.Bones[i].RestAngle, Scale = rig.Bones[i].RestScale };
				foreach (var key in keys)
				{
					var pose = clip.Poses[key][i];
					var rotation = Quaternion.Euler(0f, 0f, pose.Angle);
					var scale = new Vector3(pose.Scale.x, pose.Scale.y, 1f);
					Vector2 s;
					pose.Angle = Decompose(rotation, scale, reference, out s);
					pose.Scale = s;
					reference = pose;
				}
			}
		}
	}

	// Draw order: the old parts were separate transparent renderers, sorted by queue, sorting order, then camera depth
	// (world z). Every (z, bone) pair that ever shows gets a rank; higher SmoothMoves depth = further back. Equal z: the
	// later bone in the hierarchy in front.
	// Per frame, every sprite bone (shown or not, so a part switching on doesn't shift the others) is ranked by what Unity
	// sorted the old renderers by: render queue, sorting order, then world z (nearer first); higher SmoothMoves depth =
	// further back. A bone's depth then only changes where the order really changes. A global (z, bone) ranking gave
	// Hogrider, whose whole body moves in z, a new depth on almost every bone every frame (127k ranks, 2026-11-25).
	private static void BuildDepths(Rig rig, StringBuilder log)
	{
		var sprites = rig.Bones.Where(b => b.Mesh != null && !b.EventCarrier).Select(b => b.Index).ToList();
		var orders = new HashSet<string>();
		var reorders = 0;
		foreach (var clip in rig.Clips)
		{
			string last = null;
			foreach (var pair in clip.Poses.OrderBy(p => p.Key))
			{
				var poses = pair.Value;
				var ordered = sprites.OrderByDescending(i => rig.Bones[i].Queue).ThenByDescending(i => rig.Bones[i].SortingOrder).ThenBy(i => ZKey(poses[i].WorldZ)).ThenByDescending(i => i).ToList();
				for (var r = 0; r < ordered.Count; r++)
				{
					poses[ordered[r]].Depth = (r + 1) * 10;
				}
				var order = string.Join(",", ordered.Select(i => i.ToString()).ToArray());
				orders.Add(order);
				if (last != null && order != last)
				{
					reorders++;
				}
				last = order;
			}
		}
		log.AppendLine("depth: " + sprites.Count + " sprite bones, " + orders.Count + " distinct orders, " + reorders + " order changes between sampled frames");
		var reference = Reference(rig);
		log.AppendLine("depth order front to back (Idle frame 0): " + string.Join(", ", sprites.OrderBy(i => reference[i].Depth).Select(i => rig.Bones[i].Name + "@" + reference[i].WorldZ.ToString("F2")).ToArray()));
	}

	private static int ZKey(float z)
	{
		return Mathf.RoundToInt(z * 100f);
	}

	private static int Depth(Rig rig, Pose pose, int bone)
	{
		return pose.Depth;
	}

	// ---- fitting ------------------------------------------------------------------------------------------------------

	private const int FamilyPosition = 0;

	private const int FamilyRotation = 1;

	private const int FamilyScale = 2;

	private const int FamilyColor = 3;

	private static readonly float[] Tolerance = { 0.25f, 0.25f, 0.003f, 0.01f };

	// Change within Delta frames that counts as a jump (a step in the old curve).
	private static readonly float[] JumpThreshold = { 2f, 3f, 0.05f, 0.1f };

	private class FitKey
	{
		public int Frame;

		public float Value;

		public float In;

		public float Out;
	}

	// Channels per family this clip keys for a bone: index -> getter.
	private static Dictionary<int, List<Func<Pose, float>>> Families(Clip clip, Bone bone)
	{
		var result = new Dictionary<int, List<Func<Pose, float>>>();
		var position = clip.IsLoopPart ? clip.AnimatesPosition.Contains(bone) : !bone.LoopPosition;
		var rotation = clip.IsLoopPart ? clip.AnimatesRotation.Contains(bone) || clip.AnimatesScale.Contains(bone) : !(bone.LoopRotation || bone.LoopScale);
		if (position)
		{
			result[FamilyPosition] = new List<Func<Pose, float>> { p => p.Position.x, p => p.Position.y, p => p.Position.z };
		}
		if (rotation)
		{
			result[FamilyRotation] = new List<Func<Pose, float>> { p => p.Angle };
			result[FamilyScale] = new List<Func<Pose, float>> { p => p.Scale.x, p => p.Scale.y };
		}
		if (!clip.IsLoopPart && bone.UsesColor)
		{
			result[FamilyColor] = new List<Func<Pose, float>> { p => p.Color.r, p => p.Color.g, p => p.Color.b, p => p.Color.a };
		}
		return result;
	}

	private static HashSet<int> SeedsFor(Clip clip, Bone bone, int family)
	{
		HashSet<int> seeds;
		var dictionary = family == FamilyPosition ? clip.PositionSeeds : family == FamilyColor ? clip.ColorSeeds : clip.RotationSeeds;
		return dictionary.TryGetValue(bone, out seeds) ? seeds : new HashSet<int>();
	}

	// Hermite keys reproducing the sampled channel: keys at 0, the last frame and the old curve's key frames, tangents from
	// one-sided derivatives; a step becomes a one-frame linear ramp; then keys are added at the worst frame until every
	// frame is within tolerance.
	// Intervals [f-1, f] holding a step.
	private static HashSet<int> Steps(Clip clip, Bone bone, int family, Func<Pose, float> channel)
	{
		Func<float, float> v = f => channel(clip.At(f)[bone.Index]);
		var jump = JumpThreshold[family];
		var steps = new HashSet<int>();
		for (var f = 1; f <= clip.Frames; f++)
		{
			if (Mathf.Abs(v(f) - v(f - Delta)) > jump || Mathf.Abs(v(f - 1 + Delta) - v(f - 1)) > jump)
			{
				steps.Add(f);
			}
		}
		return steps;
	}

	// The key at a frame: sampled value, one-sided derivatives (linear across a step interval).
	private static FitKey MakeKey(Clip clip, Bone bone, Func<Pose, float> channel, HashSet<int> steps, int f)
	{
		var n = clip.Frames;
		Func<float, float> v = x => channel(clip.At(x)[bone.Index]);
		var key = new FitKey { Frame = f, Value = v(f) };
		key.In = f > 0 ? (steps.Contains(f) ? v(f) - v(f - 1) : (v(f) - v(f - Delta)) / Delta) : float.NaN;
		key.Out = f < n ? (steps.Contains(f + 1) ? v(f + 1) - v(f) : (v(f + Delta) - v(f)) / Delta) : float.NaN;
		if (float.IsNaN(key.In))
		{
			key.In = float.IsNaN(key.Out) ? 0f : key.Out;
		}
		if (float.IsNaN(key.Out))
		{
			key.Out = key.In;
		}
		return key;
	}

	private static List<FitKey> Fit(Clip clip, Bone bone, int family, Func<Pose, float> channel, out float maxError)
	{
		var n = clip.Frames;
		Func<float, float> v = f => channel(clip.At(f)[bone.Index]);
		var steps = Steps(clip, bone, family, channel);
		var frames = new SortedSet<int> { 0, n };
		frames.UnionWith(SeedsFor(clip, bone, family).Where(f => f >= 0 && f <= n));
		foreach (var f in steps)
		{
			frames.Add(f - 1);
			frames.Add(f);
		}
		Func<int, FitKey> make = f => MakeKey(clip, bone, channel, steps, f);
		var keys = frames.Select(make).ToList();
		maxError = 0f;
		for (var iteration = 0; iteration < 400; iteration++)
		{
			var worst = -1;
			var worstError = Tolerance[family];
			for (var k = 0; k + 1 < keys.Count; k++)
			{
				for (var f = keys[k].Frame + 1; f < keys[k + 1].Frame; f++)
				{
					var error = Mathf.Abs(Hermite(keys[k], keys[k + 1], f) - v(f));
					if (error > worstError)
					{
						worstError = error;
						worst = f;
					}
				}
			}
			if (worst < 0)
			{
				break;
			}
			keys.Add(make(worst));
			keys = keys.OrderBy(k => k.Frame).ToList();
		}
		for (var k = 0; k + 1 < keys.Count; k++)
		{
			for (var f = keys[k].Frame + 1; f < keys[k + 1].Frame; f++)
			{
				maxError = Mathf.Max(maxError, Mathf.Abs(Hermite(keys[k], keys[k + 1], f) - v(f)));
			}
		}
		return keys;
	}

	private static float Hermite(FitKey a, FitKey b, float frame)
	{
		var h = b.Frame - a.Frame;
		var s = (frame - a.Frame) / h;
		var s2 = s * s;
		var s3 = s2 * s;
		return (2f * s3 - 3f * s2 + 1f) * a.Value + (s3 - 2f * s2 + s) * h * a.Out + (-2f * s3 + 3f * s2) * b.Value + (s3 - s2) * h * b.In;
	}

	private static bool Approximately(Color a, Color b)
	{
		return Mathf.Abs(a.r - b.r) < 0.002f && Mathf.Abs(a.g - b.g) < 0.002f && Mathf.Abs(a.b - b.b) < 0.002f && Mathf.Abs(a.a - b.a) < 0.002f;
	}

	// ---- writing ------------------------------------------------------------------------------------------------------

	private static void Write(Rig rig, StringBuilder log)
	{
		s_BuiltData.Clear();
		Backup(rig, log);
		var atlases = BuildAtlases(rig, log);
		BuildData(rig, atlases, log);
		BuildPrefab(rig, rig.PrefabPath, null, false, atlases, log);
		if (File.Exists(rig.LowPrefabPath))
		{
			BuildPrefab(rig, rig.LowPrefabPath, null, true, atlases, log, rig.Config.LowBody);
		}
		foreach (var node in rig.Config.Nodes)
		{
			BuildPrefab(rig, node.Prefab, node.Boss, node.Low, atlases, log, node.Body);
		}
		AssetDatabase.SaveAssets();
		log.AppendLine("done. Old prefabs backed up; preview with 'preview " + rig.Config.Name + "'");
	}

	private static void Backup(Rig rig, StringBuilder log)
	{
		if (!s_SourceIsLive)
		{
			log.AppendLine("source is a backup copy; the live prefabs are rigs already and aren't backed up again");
			return;
		}
		var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), BackupRoot, rig.Config.Name + "_" + DateTime.Now.ToString("yyyyMMdd_HHmmss"));
		Directory.CreateDirectory(dir);
		foreach (var path in new[] { rig.PrefabPath, rig.LowPrefabPath }.Concat(rig.Config.Nodes.Select(n => n.Prefab)).Distinct().Where(File.Exists))
		{
			File.Copy(path, Path.Combine(dir, Path.GetFileName(path)), true);
			File.Copy(path + ".meta", Path.Combine(dir, Path.GetFileName(path) + ".meta"), true);
		}
		log.AppendLine("backup " + dir);
	}

	private class AtlasSet
	{
		public List<TextureAtlas> High = new List<TextureAtlas>();

		public List<TextureAtlas> Low = new List<TextureAtlas>();

		public List<Material> HighMaterials = new List<Material>();

		public List<Material> LowMaterials = new List<Material>();
	}

	private static AtlasSet BuildAtlases(Rig rig, StringBuilder log)
	{
		var set = new AtlasSet();
		var groups = new List<List<Sprite>> { rig.Sprites.OrderByDescending(s => s.Width * s.Height).ToList() };
		var shader = AssetDatabase.LoadAssetAtPath<Shader>(AssetDatabase.GUIDToAssetPath(ColoredShaderGuid));
		var atlasDir = rig.SpriteDir + "/Atlas";
		Directory.CreateDirectory(atlasDir);
		for (var g = 0; g < groups.Count; g++)
		{
			var group = groups[g];
			var textures = group.Select(s =>
			{
				var t = new Texture2D(2, 2, TextureFormat.RGBA32, false);
				t.LoadImage(File.ReadAllBytes(s.Path));
				return t;
			}).ToArray();
			var atlasTexture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
			var rects = atlasTexture.PackTextures(textures, 2, MaxAtlasSize, false);
			var fits = rects != null && rects.Select((r, i) => Mathf.RoundToInt(r.width * atlasTexture.width) >= textures[i].width && Mathf.RoundToInt(r.height * atlasTexture.height) >= textures[i].height).All(x => x);
			foreach (var t in textures)
			{
				Object.DestroyImmediate(t);
			}
			if (!fits)
			{
				Object.DestroyImmediate(atlasTexture);
				if (group.Count < 2)
				{
					throw new Exception("sprite " + group[0].Name + " doesn't fit a " + MaxAtlasSize + " atlas");
				}
				// Split by area, alternating so both halves get big and small sprites.
				groups[g] = group.Where((s, i) => i % 2 == 0).ToList();
				groups.Insert(g + 1, group.Where((s, i) => i % 2 == 1).ToList());
				g--;
				continue;
			}
			var highPng = atlasDir + "/" + rig.AtlasName(g, false) + ".png";
			var lowPng = atlasDir + "/" + rig.AtlasName(g, true) + ".png";
			File.WriteAllBytes(highPng, atlasTexture.EncodeToPNG());
			var low = Downscale(atlasTexture);
			File.WriteAllBytes(lowPng, low.EncodeToPNG());
			log.AppendLine("atlas " + highPng + " " + atlasTexture.width + "x" + atlasTexture.height + ", low " + low.width + "x" + low.height + ", " + group.Count + " sprites");
			Object.DestroyImmediate(atlasTexture);
			Object.DestroyImmediate(low);
			foreach (var png in new[] { highPng, lowPng })
			{
				AssetDatabase.ImportAsset(png, ImportAssetOptions.ForceSynchronousImport);
				ConfigureTexture(png, false);
			}
			for (var lowRes = 0; lowRes < 2; lowRes++)
			{
				var name = rig.AtlasName(g, lowRes == 1);
				var materialPath = "Assets/Material/" + name + ".mat";
				var material = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
				if (material != null && material.mainTexture != null && !AssetDatabase.GetAssetPath(material.mainTexture).StartsWith(atlasDir))
				{
					throw new Exception(materialPath + " exists and isn't this builder's (its texture is " + AssetDatabase.GetAssetPath(material.mainTexture) + "); refusing to overwrite it");
				}
				if (material == null)
				{
					material = new Material(shader);
					AssetDatabase.CreateAsset(material, materialPath);
				}
				material.shader = shader;
				material.mainTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(lowRes == 1 ? lowPng : highPng);
				EditorUtility.SetDirty(material);
				var atlasPath = "Assets/MonoBehaviour/" + name + ".asset";
				var atlas = AssetDatabase.LoadAssetAtPath<TextureAtlas>(atlasPath);
				if (atlas != null && atlas.texturePaths != null && atlas.texturePaths.Any(t => !t.StartsWith(rig.SpriteDir)))
				{
					throw new Exception(atlasPath + " exists and isn't this builder's; refusing to overwrite it");
				}
				if (atlas == null)
				{
					atlas = ScriptableObject.CreateInstance<TextureAtlas>();
					AssetDatabase.CreateAsset(atlas, atlasPath);
				}
				atlas.material = material;
				atlas.uvs = rects.ToList();
				atlas.textureGUIDs = group.Select(s => s.Guid).ToList();
				// Sizes are texels (world units x Density; the data's importScale = 1 / Density); the _low atlas is the same layout
				// at half the texels.
				atlas.textureSizes = group.Select(s => new Vector2(s.Width, s.Height)).ToList();
				// The pivot is the part's own transform origin (mesh 0,0) as an offset from the sprite centre in sprite
				// sizes (sign as checked by the workshop rig's preview).
				atlas.defaultPivotOffsets = group.Select(s => new Vector2(-(s.X0 + s.Width * 0.5f) / s.Width, -(s.Y0 + s.Height * 0.5f) / s.Height)).ToList();
				atlas.textureNames = group.Select(s => s.Name).ToList();
				atlas.texturePaths = group.Select(s => s.Path).ToList();
				atlas.lastBuildID = DateTime.Now.ToString("yyyyMMddHHmmssfff");
				atlas.needsRebuilt = 0;
				atlas.dataVersion = 4;
				atlas.maxAtlasSize = MaxAtlasSize;
				atlas.padding = 2;
				atlas.forceSquare = false;
				EditorUtility.SetDirty(atlas);
				(lowRes == 1 ? set.Low : set.High).Add(atlas);
				(lowRes == 1 ? set.LowMaterials : set.HighMaterials).Add(material);
			}
			foreach (var s in group)
			{
				s.Atlas = g;
			}
		}
		AssetDatabase.SaveAssets();
		return set;
	}

	private static Texture2D Downscale(Texture2D source)
	{
		var w = Mathf.Max(1, source.width / 2);
		var h = Mathf.Max(1, source.height / 2);
		var src = source.GetPixels();
		var dst = new Color[w * h];
		for (var y = 0; y < h; y++)
		{
			for (var x = 0; x < w; x++)
			{
				var sum = new Color(0f, 0f, 0f, 0f);
				for (var dy = 0; dy < 2; dy++)
				{
					for (var dx = 0; dx < 2; dx++)
					{
						var c = src[Mathf.Min(source.height - 1, y * 2 + dy) * source.width + Mathf.Min(source.width - 1, x * 2 + dx)];
						sum += new Color(c.r * c.a, c.g * c.a, c.b * c.a, c.a);
					}
				}
				sum /= 4f;
				dst[y * w + x] = sum.a > 1e-5f ? new Color(sum.r / sum.a, sum.g / sum.a, sum.b / sum.a, sum.a) : new Color(0f, 0f, 0f, 0f);
			}
		}
		var result = new Texture2D(w, h, TextureFormat.RGBA32, false);
		result.SetPixels(dst);
		result.Apply();
		return result;
	}

	// ---- animation data -----------------------------------------------------------------------------------------------

	private static readonly HashSet<KeyframeSM> s_Prepared = new HashSet<KeyframeSM>();

	private static void BuildData(Rig rig, AtlasSet atlases, StringBuilder log)
	{
		s_Prepared.Clear();
		var data = AssetDatabase.LoadAssetAtPath<BoneAnimationData>(rig.DataPath);
		var created = data == null;
		if (created)
		{
			data = ScriptableObject.CreateInstance<BoneAnimationData>();
		}
		data.boneDataList = new List<BoneData>();
		data.dfsBoneNodeList = new List<DFSBoneNode>();
		data.animationClips = new List<AnimationClipSM>();
		data.textureAtlasDictionary = new TextureAtlasDictionary { keys = atlases.High.Select(a => a.name).ToList(), data = atlases.High.ToList() };
		data.meshColor = Color.white;
		data.importScale = 1f / rig.Config.Density;
		data.dataVersion = 8;
		Call(data, "CreateRootBone");
		// AddBone takes the parent's DFS node index and regenerates the DFS list, which shifts the indices of bones added
		// earlier, so the parent is looked up by name each time.
		foreach (var bone in rig.Bones)
		{
			data.AddBone(data.GetBoneNodeIndexFromName(bone.Parent != null ? bone.Parent.Name : "Root"), bone.Name);
		}
		foreach (var bone in rig.Bones)
		{
			var parent = data.GetBoneData(data.GetBoneDataIndex(data.GetBoneNodeIndexFromName(bone.Name)));
			if (parent == null || parent.boneName != bone.Name)
			{
				throw new Exception("bone " + bone.Name + " not found after adding");
			}
		}
		Call(data, "GenerateDFSList");
		data.GenerateBoneTransformPaths();

		foreach (var clip in rig.Clips)
		{
			data.AddAnimationClip(clip.Name);
			var index = data.animationClips.Count - 1;
			var sm = data.animationClips[index];
			// Frames are already in played time (state speed applied when sampling).
			sm.fps = clip.Fps;
			sm.wrapMode = clip.WrapMode;
			sm.mix = false;
			sm.layer = clip.Layer;
			sm.blendWeight = 1f;
			WriteClip(rig, data, index, clip, atlases);
		}
		foreach (var c in data.animationClips)
		{
			c.SetMaxKeyframe();
		}
		data.RecalculateTextureIndices();
		data.needsRebuilt = true;
		if (created)
		{
			AssetDatabase.CreateAsset(data, rig.DataPath);
		}
		EditorUtility.SetDirty(data);
		AssetDatabase.SaveAssets();
		log.AppendLine("data " + rig.DataPath + (created ? " created" : " rewritten") + ": " + data.animationClips.Count + " clips, " + data.animationClips.Sum(c => c.bones.Sum(b => b.keyframes.Count)) + " keyframes");
	}

	private static void WriteClip(Rig rig, BoneAnimationData data, int index, Clip clip, AtlasSet atlases)
	{
		var n = clip.Frames;
		// The build needs every bone keyed (with a rotation) in every clip, and reads each bone's FIRST key as a texture
		// state (type, atlas, texture) even with useKeyframeType off. Main clips give every bone an explicit frame-0
		// state; loop parts key every bone at frame 0 too, but their texture events are stripped after each build
		// (SmoothMovesRigRebuilder, for the clips BossRigLoops lists), so only the main clips drive textures.
		foreach (var bone in rig.Bones)
		{
			Key(data, index, bone.Name, 0);
		}
		// Root: identity, no image.
		foreach (var f in new[] { 0, n })
		{
			var root = Key(data, index, "Root", f);
			SetVector(root.localPosition3, Vector3.zero, Vector3.zero, Vector3.zero, true, true, true);
			SetFloat(root.localRotation, 0f, 0f, 0f);
			SetVector(root.localScale3, Vector3.one, Vector3.zero, Vector3.zero, true, true, true);
		}
		var root0 = Key(data, index, "Root", 0);
		root0.useKeyframeType = true;
		root0.keyframeType = KeyframeSM.KEYFRAME_TYPE.TransformOnly;
		// The SmoothMoves editor sizes sprites by imageScale from the keys even where nothing sets it (the runtime build
		// ignores it): unset it's 0 and the whole rig is invisible in the editor.
		foreach (var name in new[] { "Root" }.Concat(rig.Bones.Select(b => b.Name)))
		{
			var key = Key(data, index, name, 0);
			key.imageScale.val = Vector2.one;
			key.imageScale.useX = key.imageScale.useY = true;
		}
		if (!clip.IsLoopPart)
		{
			foreach (var pair in clip.Commands)
			{
				var key = Key(data, index, "Root", pair.Key);
				key.userTriggerCallback = true;
				key.userTriggerTag = string.Join(";", pair.Value.ToArray());
			}
			foreach (var pair in clip.Tags)
			{
				for (var i = 0; i < pair.Value.Count; i++)
				{
					var key = Key(data, index, rig.EventBones[i].Name, pair.Key);
					key.userTriggerCallback = true;
					key.userTriggerTag = pair.Value[i];
				}
			}
		}
		foreach (var bone in rig.Bones)
		{
			if (bone.EventCarrier)
			{
				foreach (var f in clip.IsLoopPart ? new[] { 0 } : new[] { 0, n })
				{
					var key = Key(data, index, bone.Name, f);
					SetVector(key.localPosition3, Vector3.zero, Vector3.zero, Vector3.zero, true, true, true);
					SetFloat(key.localRotation, 0f, 0f, 0f);
					SetVector(key.localScale3, Vector3.one, Vector3.zero, Vector3.zero, true, true, true);
				}
				var carrier0 = Key(data, index, bone.Name, 0);
				carrier0.useKeyframeType = true;
				carrier0.keyframeType = KeyframeSM.KEYFRAME_TYPE.TransformOnly;
				continue;
			}
			var families = Families(clip, bone);
			foreach (var family in families)
			{
				var fitted = family.Value.Select(channel =>
				{
					float error;
					return Fit(clip, bone, family.Key, channel, out error);
				}).ToList();
				if (family.Key == FamilyColor)
				{
					// One colour key holds all four channels: key every channel at the union of the frames any needed.
					var frames = new SortedSet<int>(fitted.SelectMany(k => k.Select(x => x.Frame)));
					var steps = family.Value.Select(channel => Steps(clip, bone, family.Key, channel)).ToArray();
					foreach (var f in frames)
					{
						var key = Key(data, index, bone.Name, f);
						var t = family.Value.Select((channel, c) => MakeKey(clip, bone, channel, steps[c], f)).ToArray();
						key.color.use = true;
						key.color.val = new Color(t[0].Value, t[1].Value, t[2].Value, t[3].Value);
						key.color.blendWeight = 1f;
						key.color.inTangentBlendWeight = key.color.outTangentBlendWeight = 0f;
						key.color.inTangentR = t[0].In;
						key.color.outTangentR = t[0].Out;
						key.color.inTangentG = t[1].In;
						key.color.outTangentG = t[1].Out;
						key.color.inTangentB = t[2].In;
						key.color.outTangentB = t[2].Out;
						key.color.inTangentA = t[3].In;
						key.color.outTangentA = t[3].Out;
					}
					continue;
				}
				for (var c = 0; c < fitted.Count; c++)
				{
					foreach (var k in fitted[c])
					{
						var key = Key(data, index, bone.Name, k.Frame);
						switch (family.Key)
						{
							case FamilyPosition:
								// Built Density times larger; importScale brings it back.
								SetAxis(key.localPosition3, c, k.Value * rig.Config.Density, k.In * rig.Config.Density, k.Out * rig.Config.Density);
								break;
							case FamilyRotation:
								SetFloat(key.localRotation, k.Value, k.In, k.Out);
								break;
							case FamilyScale:
								SetAxis(key.localScale3, c, k.Value, k.In, k.Out);
								// z scale stays 1 (keyed with x so the curve exists in every clip).
								if (c == 0)
								{
									SetAxis(key.localScale3, 2, 1f, 0f, 0f);
								}
								break;
						}
					}
				}
			}
			// Loop part: like a SmoothMoves Blink clip, it shows only its own part (the host bone and everything under it).
			// That part and its ancestors hold the families the loop doesn't own at the reference pose (Idle frame 0) with
			// two keys, so the part sits where it belongs in the SmoothMoves editor; every other bone keeps the single
			// default key and stays hidden. In game none of the extra keys count: StripLoopEvents strips the texture events
			// and every curve a main clip also has, leaving only the loop's own curves.
			if (clip.IsLoopPart && (InSubtree(bone, clip.Host) || InSubtree(clip.Host, bone)))
			{
				var reference = Reference(rig)[bone.Index];
				foreach (var f in new[] { 0, n })
				{
					var key = Key(data, index, bone.Name, f);
					if (!families.ContainsKey(FamilyPosition))
					{
						SetVector(key.localPosition3, reference.Position * rig.Config.Density, Vector3.zero, Vector3.zero, true, true, true);
					}
					if (!families.ContainsKey(FamilyRotation))
					{
						SetFloat(key.localRotation, reference.Angle, 0f, 0f);
						SetVector(key.localScale3, new Vector3(reference.Scale.x, reference.Scale.y, 1f), Vector3.zero, Vector3.zero, true, true, true);
					}
				}
				var image = Key(data, index, bone.Name, 0);
				image.useKeyframeType = true;
				if (bone.Sprite == null || !reference.Visible || !InSubtree(bone, clip.Host))
				{
					image.keyframeType = KeyframeSM.KEYFRAME_TYPE.TransformOnly;
					continue;
				}
				image.keyframeType = KeyframeSM.KEYFRAME_TYPE.Image;
				image.useAtlas = true;
				image.atlas = atlases.High[bone.Sprite.Atlas];
				image.useTextureGUID = true;
				image.textureGUID = bone.Sprite.Guid;
				image.usePivotOffset = true;
				image.pivotOffset = Vector2.zero;
				image.useDefaultPivot = true;
				image.useDepth = true;
				image.depth = Depth(rig, reference, bone.Index);
				continue;
			}
			// A family this clip doesn't animate (left to a loop) gets a
			// single DEFAULT key at frame 0 (position 0, rotation 0, scale 1): the build needs it (a bone without a
			// rotation key breaks it), a single key makes no curve (curves need 2+ keys) so whichever clip owns the family
			// still drives it, and the SmoothMoves editor only flags single keys that aren't at the default (the yellow
			// "needs two or more keyframes" icon).
			var k0 = Key(data, index, bone.Name, 0);
			if (!k0.localPosition3.useX)
			{
				SetVector(k0.localPosition3, Vector3.zero, Vector3.zero, Vector3.zero, true, true, true);
			}
			if (!k0.localRotation.use)
			{
				SetFloat(k0.localRotation, 0f, 0f, 0f);
			}
			if (!k0.localScale3.useX)
			{
				SetVector(k0.localScale3, Vector3.one, Vector3.zero, Vector3.zero, true, true, true);
			}
			if (clip.IsLoopPart || bone.Sprite == null)
			{
				k0.useKeyframeType = true;
				k0.keyframeType = KeyframeSM.KEYFRAME_TYPE.TransformOnly;
				continue;
			}
			// Image keys: show (texture + depth) / hide, at frame 0 and wherever visibility or depth changes.
			var lastState = int.MinValue;
			for (var f = 0; f <= n; f++)
			{
				var pose = clip.At(f)[bone.Index];
				var state = pose.Visible ? Depth(rig, pose, bone.Index) : -1;
				if (state == lastState)
				{
					continue;
				}
				lastState = state;
				var key = Key(data, index, bone.Name, f);
				key.useKeyframeType = true;
				if (!pose.Visible)
				{
					key.keyframeType = KeyframeSM.KEYFRAME_TYPE.TransformOnly;
					continue;
				}
				key.keyframeType = KeyframeSM.KEYFRAME_TYPE.Image;
				key.useAtlas = true;
				key.atlas = atlases.High[bone.Sprite.Atlas];
				key.useTextureGUID = true;
				key.textureGUID = bone.Sprite.Guid;
				key.usePivotOffset = true;
				key.pivotOffset = Vector2.zero;
				key.useDefaultPivot = true;
				key.useDepth = true;
				key.depth = state;
			}
		}
	}

	// bone is ancestor (or the same bone) or below it.
	private static bool InSubtree(Bone bone, Bone ancestor)
	{
		for (var b = bone; b != null; b = b.Parent)
		{
			if (b == ancestor)
			{
				return true;
			}
		}
		return false;
	}

	// The pose loop clips show for the parts they don't move: Idle frame 0 (else the first main clip's).
	private static Pose[] Reference(Rig rig)
	{
		var main = rig.Clips.Where(c => !c.IsLoopPart).ToList();
		var clip = main.FirstOrDefault(c => c.Name == "Idle") ?? main.First();
		return clip.At(0);
	}

	private static void Call(object target, string method)
	{
		target.GetType().GetMethod(method, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).Invoke(target, null);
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

	private static void SetFloat(KeyframeFloatCurveParameter p, float value, float inTangent, float outTangent)
	{
		p.val = value;
		p.inTangent = inTangent;
		p.outTangent = outTangent;
		p.tangentMode = 0;
		p.use = true;
	}

	private static void SetAxis(KeyframeVector3CurveParameter p, int axis, float value, float inTangent, float outTangent)
	{
		var val = p.val;
		val[axis] = value;
		p.val = val;
		switch (axis)
		{
			case 0:
				p.inTangentX = inTangent;
				p.outTangentX = outTangent;
				p.tangentModeX = 0;
				p.useX = true;
				break;
			case 1:
				p.inTangentY = inTangent;
				p.outTangentY = outTangent;
				p.tangentModeY = 0;
				p.useY = true;
				break;
			default:
				p.inTangentZ = inTangent;
				p.outTangentZ = outTangent;
				p.tangentModeZ = 0;
				p.useZ = true;
				break;
		}
	}

	private static void SetVector(KeyframeVector3CurveParameter p, Vector3 value, Vector3 inTangent, Vector3 outTangent, bool x, bool y, bool z)
	{
		for (var axis = 0; axis < 3; axis++)
		{
			if (axis == 0 ? x : axis == 1 ? y : z)
			{
				SetAxis(p, axis, value[axis], inTangent[axis], outTangent[axis]);
			}
		}
	}

	// ---- prefabs ------------------------------------------------------------------------------------------------------

	// bossPath: the boss object inside the prefab (null = the prefab root); bodyPath: the child of it holding the body
	// (null = the boss object itself). The rig goes where the body was.
	private static void BuildPrefab(Rig rig, string path, string bossPath, bool low, AtlasSet atlases, StringBuilder log, string bodyPath = null)
	{
		var data = AssetDatabase.LoadAssetAtPath<BoneAnimationData>(rig.DataPath);
		var loops = rig.Clips.Where(c => c.IsLoopPart).Select(c => c.Name).ToArray();
		// The converted parts: the old top-level body transforms (everything else under the boss stays).
		var converted = new HashSet<string>(rig.Bones.Where(b => b.Parent == null && !b.EventCarrier).Select(b => b.Source.name)) { "Rig" };
		var prefabRoot = PrefabUtility.LoadPrefabContents(path);
		var oldRefs = new Dictionary<string, string>();
		try
		{
			var bossTransform = bossPath == null ? prefabRoot.transform : prefabRoot.transform.Find(bossPath);
			if (bossTransform == null)
			{
				log.AppendLine(path + ": no " + bossPath + ", skipped");
				return;
			}
			var root = bossTransform.gameObject;
			var body = bodyPath == null ? root.transform : root.transform.Find(bodyPath);
			if (body == null)
			{
				log.AppendLine(path + ": no body " + bodyPath + " under " + (bossPath ?? "the root") + ", skipped");
				return;
			}
			var animator = root.GetComponent<Animator>();
			if (animator != null)
			{
				Object.DestroyImmediate(animator);
			}
			// References from the root's components into the old body (MainHandBone, BodyCenter...), by path, read from the
			// old prefab (the live one may be a half-built rig already).
			foreach (var component in rig.Prefab.GetComponents<Component>().Where(c => c != null && !(c is Transform)))
			{
				var so = new SerializedObject(component);
				var it = so.GetIterator();
				while (it.Next(true))
				{
					if (it.propertyType != SerializedPropertyType.ObjectReference || it.objectReferenceValue == null)
					{
						continue;
					}
					var target = it.objectReferenceValue as Transform ?? (it.objectReferenceValue is GameObject ? ((GameObject)it.objectReferenceValue).transform : null);
					if (target != null && target != rig.Prefab.transform && target.IsChildOf(rig.Prefab.transform))
					{
						var targetPath = AnimationUtility.CalculateTransformPath(target, rig.Prefab.transform);
						var bone = rig.Bones.FirstOrDefault(b => b.Path == targetPath);
						if (bone != null)
						{
							oldRefs[component.GetType().Name + "|" + it.propertyPath] = bone.Name;
						}
					}
				}
			}
			// Kept children that this copy has inside the body instead (the node tentacles' FX_Roots anchors) move up to the
			// boss root first, keeping their world placement, so the root's references to them survive.
			foreach (var kept in rig.Kept.Where(k => root.transform.Find(k) == null))
			{
				var nested = body.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == kept && t != body && converted.Contains(TopChild(t, body).name));
				if (nested != null)
				{
					log.AppendLine("  " + Path.GetFileName(path) + (bossPath != null ? " " + bossPath : "") + ": moved " + AnimationUtility.CalculateTransformPath(nested, root.transform) + " up to the boss root");
					nested.SetParent(root.transform, true);
				}
			}
			// Attachments leave the body first: parked next to the rig, the rig build puts them under their bones.
			foreach (var bone in rig.Bones.Where(b => b.Attachment))
			{
				// A rebuilt rig ("rig <Boss> overwrite"): the attachment already rides on the old rig's bone.
				var attached = body.Find(bone.Path) ?? body.GetComponentsInChildren<BossRigAttachment>(true).Where(a => a.m_Key == bone.Path).Select(a => a.transform).FirstOrDefault();
				if (attached == null)
				{
					log.AppendLine("  " + Path.GetFileName(path) + (bossPath != null ? " " + bossPath : "") + ": no " + bone.Path + " to attach, skipped");
					continue;
				}
				var marker = attached.GetComponent<BossRigAttachment>() ?? attached.gameObject.AddComponent<BossRigAttachment>();
				marker.m_Bone = bone.Name;
				marker.m_Key = bone.Path;
				attached.SetParent(body, false);
				log.AppendLine("  " + Path.GetFileName(path) + (bossPath != null ? " " + bossPath : "") + ": " + bone.Path + " attached to bone " + bone.Name);
			}
			foreach (var child in body.Cast<Transform>().ToList())
			{
				if (converted.Contains(child.name) && child.GetComponent<BossRigAttachment>() == null)
				{
					Object.DestroyImmediate(child.gameObject);
				}
			}
			var rigObject = new GameObject("Rig");
			rigObject.layer = root.layer;
			rigObject.transform.SetParent(body, false);
			rigObject.transform.SetSiblingIndex(0);
			var bones = rigObject.AddComponent<BoneAnimation>();
			bones.animationData = data;
			bones.animationDataGUID = AssetDatabase.AssetPathToGUID(rig.DataPath);
			rigObject.AddComponent<BossRigLoops>().m_Clips = loops;
			var events = root.GetComponent<BossRigEvents>() ?? root.AddComponent<BossRigEvents>();
			events.m_Rig = bones;
			PrefabUtility.SaveAsPrefabAsset(prefabRoot, path);
		}
		finally
		{
			PrefabUtility.UnloadPrefabContents(prefabRoot);
		}
		var scope = bossPath == null ? bodyPath : bodyPath == null ? bossPath : bossPath + "/" + bodyPath;
		SmoothMovesRigRebuilder.Build(scope == null ? path : path + "#" + scope, s_BuiltData, log);
		prefabRoot = PrefabUtility.LoadPrefabContents(path);
		try
		{
			var root = bossPath == null ? prefabRoot : prefabRoot.transform.Find(bossPath).gameObject;
			var rigObject = (bodyPath == null ? root.transform : root.transform.Find(bodyPath)).Find("Rig").gameObject;
			var bones = rigObject.GetComponent<BoneAnimation>();
			var anim = rigObject.GetComponent<Animation>();
			bones.mDefaultAnimationName = "Idle";
			anim.clip = anim.GetClip("Idle");
			anim.playAutomatically = true;
			anim.cullingType = AnimationCullingType.AlwaysAnimate;
			foreach (var t in rigObject.GetComponentsInChildren<Transform>(true))
			{
				t.gameObject.layer = root.layer;
			}
			if (low)
			{
				RemapToLow(bones, atlases, log);
				var renderer = rigObject.GetComponent<SkinnedMeshRenderer>();
				if (renderer != null)
				{
					RemapToLow(renderer, atlases, log);
				}
			}
			var byName = rigObject.GetComponentsInChildren<Transform>(true).GroupBy(t => t.name).ToDictionary(g => g.Key, g => g.First());
			foreach (var component in root.GetComponents<Component>().Where(c => c != null && !(c is Transform)))
			{
				var so = new SerializedObject(component);
				var changed = false;
				foreach (var pair in oldRefs.Where(p => p.Key.StartsWith(component.GetType().Name + "|")))
				{
					var property = so.FindProperty(pair.Key.Substring(pair.Key.IndexOf('|') + 1));
					Transform bone;
					if (property != null && byName.TryGetValue(pair.Value, out bone))
					{
						property.objectReferenceValue = property.objectReferenceValue is GameObject ? (Object)bone.gameObject : bone;
						changed = true;
						log.AppendLine("  " + Path.GetFileName(path) + " " + component.GetType().Name + "." + property.propertyPath + " -> bone " + pair.Value);
					}
				}
				var boneAnimation = so.FindProperty("m_BoneAnimation");
				if (boneAnimation != null && component is AssetControllerWithBoneAnimationBase)
				{
					boneAnimation.objectReferenceValue = bones;
					changed = true;
				}
				if (changed)
				{
					so.ApplyModifiedPropertiesWithoutUndo();
				}
			}
			log.AppendLine(path + ": clips " + string.Join(", ", anim.Cast<AnimationState>().Select(s => s.name + " (" + s.clip.length.ToString("F0") + ")").ToArray()));
			PrefabUtility.SaveAsPrefabAsset(prefabRoot, path);
		}
		finally
		{
			PrefabUtility.UnloadPrefabContents(prefabRoot);
		}
	}

	private static readonly HashSet<Object> s_BuiltData = new HashSet<Object>();

	private static Transform TopChild(Transform t, Transform root)
	{
		while (t.parent != null && t.parent != root)
		{
			t = t.parent;
		}
		return t;
	}

	// The build points the _low rig at the HR atlases/materials; swap every such reference for its _low twin.
	private static void RemapToLow(Object target, AtlasSet atlases, StringBuilder log)
	{
		var so = new SerializedObject(target);
		var it = so.GetIterator();
		var count = 0;
		while (it.Next(true))
		{
			if (it.propertyType != SerializedPropertyType.ObjectReference || it.objectReferenceValue == null)
			{
				continue;
			}
			var atlas = atlases.High.IndexOf(it.objectReferenceValue as TextureAtlas);
			if (atlas >= 0)
			{
				it.objectReferenceValue = atlases.Low[atlas];
				count++;
				continue;
			}
			var material = atlases.HighMaterials.IndexOf(it.objectReferenceValue as Material);
			if (material >= 0)
			{
				it.objectReferenceValue = atlases.LowMaterials[material];
				count++;
			}
		}
		so.ApplyModifiedPropertiesWithoutUndo();
		log.AppendLine("  " + target.GetType().Name + ": " + count + " atlas/material references -> _low");
	}

	// The SmoothMoves editor's clip check (AnimationHelper.GenerateAnimationCurves, which needs its window open): a bone
	// property with exactly one key that isn't at the default (position/rotation 0, scale/imageScale 1) sets the clip's
	// animationNeedsTwoKeyframes, the yellow icon in the clip list. Also reports first keys without imageScale 1, which
	// the editor draws at size 0.
	private static void Verify(string dataPath, StringBuilder log)
	{
		var data = AssetDatabase.LoadAssetAtPath<BoneAnimationData>(dataPath);
		var flagged = 0;
		foreach (var clip in data.animationClips)
		{
			var problems = new List<string>();
			foreach (var clipBone in clip.bones)
			{
				var name = data.boneDataList[clipBone.boneDataIndex].boneName;
				var keys = clipBone.keyframes;
				Action<string, Func<KeyframeSM, bool>, Func<KeyframeSM, float>, float> check = (property, used, value, def) =>
				{
					var set = keys.Where(k => used(k)).ToList();
					if (set.Count == 1 && Mathf.Abs(value(set[0]) - def) > 1e-6f)
					{
						problems.Add(name + "." + property);
					}
				};
				check("pos.x", k => k.localPosition3 != null && k.localPosition3.useX, k => k.localPosition3.val.x, 0f);
				check("pos.y", k => k.localPosition3 != null && k.localPosition3.useY, k => k.localPosition3.val.y, 0f);
				check("pos.z", k => k.localPosition3 != null && k.localPosition3.useZ, k => k.localPosition3.val.z, 0f);
				check("rot", k => k.localRotation != null && k.localRotation.use, k => k.localRotation.val, 0f);
				check("scale.x", k => k.localScale3 != null && k.localScale3.useX, k => k.localScale3.val.x, 1f);
				check("scale.y", k => k.localScale3 != null && k.localScale3.useY, k => k.localScale3.val.y, 1f);
				check("scale.z", k => k.localScale3 != null && k.localScale3.useZ, k => k.localScale3.val.z, 1f);
				check("imageScale.x", k => k.imageScale != null && k.imageScale.useX, k => k.imageScale.val.x, 1f);
				check("imageScale.y", k => k.imageScale != null && k.imageScale.useY, k => k.imageScale.val.y, 1f);
				if (keys.Count > 0 && !(keys[0].imageScale != null && keys[0].imageScale.useX && keys[0].imageScale.val == Vector2.one))
				{
					problems.Add(name + " first key without imageScale 1");
				}
			}
			if (problems.Count > 0)
			{
				flagged++;
			}
			log.AppendLine(clip.animationName + ": " + (problems.Count == 0 ? "ok" : problems.Count + " problems: " + string.Join(", ", problems.Take(8).ToArray()) + (problems.Count > 8 ? " ..." : "")));
		}
		log.AppendLine(flagged + " of " + data.animationClips.Count + " clips flagged");
	}

	// ---- build debugging ----------------------------------------------------------------------------------------------

	// SmoothMoves' data build only logs "UpdateBoneAnimationData Error: <message>". Builds single-clip copies of the data
	// (temporary assets) to find the clip, then the bone, that breaks it.
	private static void Bisect(string dataPath, StringBuilder log)
	{
		var data = AssetDatabase.LoadAssetAtPath<BoneAnimationData>(dataPath);
		var build = AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType("SmoothMoves.BuildHelper")).First(t => t != null).GetMethod("UpdateBoneAnimationData", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
		string error = null;
		Application.LogCallback callback = (condition, stack, type) =>
		{
			if (condition.Contains("UpdateBoneAnimationData Error"))
			{
				error = condition;
			}
		};
		const string dir = "Assets/BossRigBisectTmp";
		Application.logMessageReceived += callback;
		try
		{
			AssetDatabase.DeleteAsset(dir);
			AssetDatabase.CreateFolder("Assets", "BossRigBisectTmp");
			Func<Action<BoneAnimationData>, string> attempt = edit =>
			{
				var copy = Object.Instantiate(data);
				edit(copy);
				AssetDatabase.DeleteAsset(dir + "/Bisect.asset");
				AssetDatabase.CreateAsset(copy, dir + "/Bisect.asset");
				error = null;
				build.Invoke(null, new object[] { copy, 0f, 1f, 0 });
				return error;
			};
			log.AppendLine("whole data: " + (attempt(d => { }) ?? "ok"));
			// Bone count: keep the first k bones (data order) of the last clip; the first k that fails names the bone.
			var last = data.animationClips.Count - 1;
			for (var keep = 1; keep < data.boneDataList.Count; keep++)
			{
				var count = keep;
				var result = attempt(d =>
				{
					d.animationClips = new List<AnimationClipSM> { d.animationClips[last] };
					while (d.boneDataList.Count > count + 1)
					{
						d.RemoveBone(d.GetBoneNodeIndexFromName(d.boneDataList[d.boneDataList.Count - 1].boneName));
					}
					d.GenerateBoneTransformPaths();
				});
				if (result != null)
				{
					log.AppendLine("first failing bone (clip " + data.animationClips[last].animationName + "): " + data.boneDataList[count].boneName + ": " + result);
					break;
				}
			}
			for (var c = 0; c < data.animationClips.Count; c++)
			{
				var clipIndex = c;
				var result = attempt(d => d.animationClips = new List<AnimationClipSM> { d.animationClips[clipIndex] });
				log.AppendLine("clip " + data.animationClips[c].animationName + ": " + (result ?? "ok"));
			}
		}
		finally
		{
			Application.logMessageReceived -= callback;
			AssetDatabase.DeleteAsset(dir);
		}
	}

	// ---- preview ------------------------------------------------------------------------------------------------------

	// Old prefab (Mecanim clip + its loop parts sampled at the same time) next to the rig (BoneAnimation played to the
	// same frame, its trigger events fired by hand so textures/visibility/depth match) at 0, 1/3, 2/3 and the end of each
	// clip: Temp/BossRig/<Boss>_<clip>_<frame>.png (old left, rig right) plus a mean pixel difference.
	private static void Preview(Config config, string[] clipNames, StringBuilder log)
	{
		var old = SourcePrefab(config, log);
		var rigPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabDir + config.Name + ".prefab");
		if (old == null || rigPrefab == null || rigPrefab.transform.Find("Rig") == null)
		{
			log.AppendLine("preview needs the old prefab (or its backup) and the rig");
			return;
		}
		Directory.CreateDirectory("Temp/BossRig");
		var controller = old.GetComponent<Animator>().runtimeAnimatorController as AnimatorController;
		var states = controller.layers[0].stateMachine.states.Select(s => s.state).Where(s => s.motion is AnimationClip).ToList();
		var loops = BoneTransforms(config, old.transform).Select(t => t.GetComponent<Animation>()).Where(a => a != null && a.clip != null).ToList();
		var scene = EditorSceneManager.NewPreviewScene();
		var clones = new List<Material>();
		try
		{
			// A fresh old instance per clip: the controller wrote defaults for whatever a state doesn't animate, sampling
			// doesn't, so a reused instance keeps the previous clip's leftovers (Defeated's hidden parts in Cheer).
			GameObject oldInstance = null;
			List<Animation> oldLoops = null;
			Action freshOld = () =>
			{
				if (oldInstance != null)
				{
					Object.DestroyImmediate(oldInstance);
				}
				oldInstance = (GameObject)Object.Instantiate(old);
				SceneManager.MoveGameObjectToScene(oldInstance, scene);
				Object.DestroyImmediate(oldInstance.GetComponent<Animator>());
				foreach (var r in oldInstance.GetComponentsInChildren<Renderer>(true))
				{
					var materials = r.sharedMaterials.Select(m => m != null ? new Material(m) : null).ToArray();
					clones.AddRange(materials.Where(m => m != null));
					r.sharedMaterials = materials;
				}
				foreach (var t in oldInstance.transform.Cast<Transform>().Where(t => Kept(config, t, t.parent)).ToList())
				{
					t.gameObject.SetActive(false);
				}
				oldLoops = BoneTransforms(config, oldInstance.transform).Select(t => t.GetComponent<Animation>()).Where(a => a != null && a.clip != null).ToList();
			};
			freshOld();
			var rigInstance = (GameObject)Object.Instantiate(rigPrefab);
			SceneManager.MoveGameObjectToScene(rigInstance, scene);
			foreach (var behaviour in rigInstance.GetComponentsInChildren<MonoBehaviour>(true).Where(m => !(m is BoneAnimation)))
			{
				behaviour.enabled = false;
			}
			var bones = rigInstance.GetComponentInChildren<BoneAnimation>();
			foreach (var method in new[] { "Awake", "OnEnable", "Start" })
			{
				var info = typeof(BoneAnimation).GetMethod(method, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
				if (info != null)
				{
					info.Invoke(bones, null);
				}
			}
			var skinned = rigInstance.GetComponentInChildren<SkinnedMeshRenderer>();
			skinned.forceMatrixRecalculationPerRender = true;
			var anim = bones.GetComponent<Animation>();
			var fire = typeof(BoneAnimation).GetMethod("AnimationEvent_Triggered", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
			var updateColors = typeof(BoneAnimation).GetMethod("UpdateColors", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
			// Compare the bodies only: the kept FX children are the same objects in both.
			foreach (var t in rigInstance.transform.Cast<Transform>().Where(t => Kept(config, t, t.parent)).ToList())
			{
				t.gameObject.SetActive(false);
			}
			rigInstance.SetActive(false);
			// Frame the camera on the boss's collider box (BossAssetController.ColliderSize/Offset), with a margin.
			var controllerSo = new SerializedObject(old.GetComponents<MonoBehaviour>().First(m => m is AssetControllerWithBoneAnimationBase));
			var colliderSize = controllerSo.FindProperty("ColliderSize").vector3Value;
			var colliderOffset = controllerSo.FindProperty("ColliderOffset").vector3Value;
			var bounds = new Bounds(new Vector3(colliderOffset.x, colliderOffset.y, 0f), new Vector3(colliderSize.x, colliderSize.y, 1f) * 1.25f);
			foreach (var state in states)
			{
				var source = (AnimationClip)state.motion;
				if (clipNames.Length > 0 && !clipNames.Contains(source.name))
				{
					continue;
				}
				var fps = source.frameRate > 0f ? source.frameRate : 24f;
				var n = Mathf.Max(1, Mathf.RoundToInt(source.length / Mathf.Abs(state.speed) * fps));
				freshOld();
				foreach (var frame in new[] { 0, n / 3, 2 * n / 3, Mathf.Max(0, n - 1) }.Distinct())
				{
					var time = frame / fps;
					// Old: defaults first (fresh pose per frame is overkill; the clip writes all it animates).
					source.SampleAnimation(oldInstance, time * Mathf.Abs(state.speed));
					foreach (var loop in oldLoops)
					{
						loop.clip.SampleAnimation(loop.gameObject, time % loop.clip.length);
					}
					var oldPixels = Render(scene, bounds, oldInstance.layer);
					oldInstance.SetActive(false);
					rigInstance.SetActive(true);
					// Rig: loops on their layers, the clip on top, triggers up to this frame fired in order.
					anim.Stop();
					foreach (var loopState in anim.Cast<AnimationState>().Where(s => s.name.StartsWith("Loop_")).ToList())
					{
						anim.Play(loopState.name, PlayMode.StopSameLayer);
						loopState.time = time * fps % loopState.length;
					}
					var clipState = anim[source.name];
					anim.Play(source.name, PlayMode.StopSameLayer);
					clipState.time = Mathf.Min(frame, clipState.length);
					foreach (var e in AnimationUtility.GetAnimationEvents(clipState.clip).Where(e => e.time <= frame + 0.001f).OrderBy(e => e.time))
					{
						fire.Invoke(bones, new object[] { e });
					}
					anim.Sample();
					if (updateColors != null)
					{
						updateColors.Invoke(bones, null);
					}
					var rigPixels = Render(scene, bounds, oldInstance.layer);
					rigInstance.SetActive(false);
					oldInstance.SetActive(true);
					var diff = 0f;
					for (var i = 0; i < oldPixels.Length; i++)
					{
						diff += Mathf.Abs(oldPixels[i].r - rigPixels[i].r) + Mathf.Abs(oldPixels[i].g - rigPixels[i].g) + Mathf.Abs(oldPixels[i].b - rigPixels[i].b);
					}
					diff /= oldPixels.Length * 3f;
					var image = new Texture2D(PreviewSize * 2, PreviewSize, TextureFormat.RGB24, false);
					image.SetPixels(0, 0, PreviewSize, PreviewSize, oldPixels);
					image.SetPixels(PreviewSize, 0, PreviewSize, PreviewSize, rigPixels);
					image.Apply();
					var file = "Temp/BossRig/" + config.Name + "_" + source.name + "_" + frame + ".png";
					File.WriteAllBytes(file, image.EncodeToPNG());
					Object.DestroyImmediate(image);
					log.AppendLine(source.name + " frame " + frame + "/" + n + ": mean diff " + (diff * 255f).ToString("F2") + " /255 -> " + file);
				}
			}
		}
		finally
		{
			EditorSceneManager.ClosePreviewScene(scene);
			foreach (var m in clones)
			{
				Object.DestroyImmediate(m);
			}
		}
	}

	private const int PreviewSize = 600;

	private static Color[] Render(Scene scene, Bounds bounds, int layer)
	{
		var cameraObject = new GameObject("PreviewCamera", typeof(Camera));
		SceneManager.MoveGameObjectToScene(cameraObject, scene);
		var cam = cameraObject.GetComponent<Camera>();
		cam.scene = scene;
		cam.orthographic = true;
		cam.orthographicSize = Mathf.Max(bounds.extents.x, bounds.extents.y);
		cam.transform.position = new Vector3(bounds.center.x, bounds.center.y, bounds.center.z - 2000f);
		cam.nearClipPlane = 1f;
		cam.farClipPlane = 5000f;
		cam.cullingMask = ~0;
		cam.clearFlags = CameraClearFlags.SolidColor;
		cam.backgroundColor = new Color(0.55f, 0.75f, 0.5f, 1f);
		var rt = new RenderTexture(PreviewSize, PreviewSize, 24, RenderTextureFormat.ARGB32);
		cam.targetTexture = rt;
		cam.Render();
		RenderTexture.active = rt;
		var tex = new Texture2D(PreviewSize, PreviewSize, TextureFormat.RGB24, false);
		tex.ReadPixels(new Rect(0, 0, PreviewSize, PreviewSize), 0, 0);
		RenderTexture.active = null;
		var pixels = tex.GetPixels();
		cam.targetTexture = null;
		Object.DestroyImmediate(rt);
		Object.DestroyImmediate(tex);
		Object.DestroyImmediate(cameraObject);
		return pixels;
	}
}
