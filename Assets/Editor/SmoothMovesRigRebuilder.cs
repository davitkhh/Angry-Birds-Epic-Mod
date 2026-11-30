using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

// Full SmoothMoves rebuild of one rig's prefabs (what the BoneAnimation inspector's "Force Build This" does), without the
// broken references it leaves behind: a build recreates every bone, so references from the rig's own components into the
// bones (CharacterAssetController's MainHandBone, OffHandBone, BodyCenter, BodyRoot...) are re-pointed by bone name.
// Request: write lines to Temp/SmoothMovesRig.request; result in Temp/SmoothMovesRig.log. Lines run in order:
//   depth <data asset path> <bone name> <from> <to>   every keyframe of that bone (all clips) at depth <from> gets <to>
//   build <prefab path>                               rebuilds the prefab from its animation data (data built once per request)
// Edits go through the loaded data asset, so an open SmoothMoves editor sees them. Back up the data, prefabs and
// MonoBehaviour/<Rig>_Resources first; only build rigs whose data is meant to change (the build rewrites the data asset).
public static class SmoothMovesRigRebuilder
{
	private const string RequestFile = "Temp/SmoothMovesRig.request";

	private const string LogFile = "Temp/SmoothMovesRig.log";

	private const BindingFlags Fields = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;

	private const BindingFlags Statics = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;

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
		var builtData = new HashSet<Object>();
		try
		{
			foreach (var line in lines)
			{
				var parts = line.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
				if (parts[0] == "depth" && parts.Length == 5)
				{
					SetDepth(parts[1], parts[2], int.Parse(parts[3]), int.Parse(parts[4]), log);
				}
				else if (parts[0] == "build" && parts.Length == 2)
				{
					Build(parts[1], builtData, log);
				}
				else
				{
					log.AppendLine("unknown request line: " + line);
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

	private static void SetDepth(string dataPath, string boneName, int from, int to, StringBuilder log)
	{
		var data = AssetDatabase.LoadMainAssetAtPath(dataPath);
		if (data == null)
		{
			log.AppendLine("no asset " + dataPath);
			return;
		}
		var so = new SerializedObject(data);
		var boneIndex = -1;
		var boneList = so.FindProperty("boneDataList");
		for (var i = 0; i < boneList.arraySize; i++)
		{
			var bone = boneList.GetArrayElementAtIndex(i);
			if (bone.FindPropertyRelative("boneName").stringValue == boneName)
			{
				// A bone's index is its position in the list.
				boneIndex = i;
			}
		}
		if (boneIndex < 0)
		{
			log.AppendLine("no bone " + boneName + " in " + dataPath);
			return;
		}
		var changed = 0;
		var clips = so.FindProperty("animationClips");
		for (var c = 0; c < clips.arraySize; c++)
		{
			var clip = clips.GetArrayElementAtIndex(c);
			var bones = clip.FindPropertyRelative("bones");
			for (var b = 0; b < bones.arraySize; b++)
			{
				var bone = bones.GetArrayElementAtIndex(b);
				if (bone.FindPropertyRelative("boneDataIndex").intValue != boneIndex)
				{
					continue;
				}
				var keyframes = bone.FindPropertyRelative("keyframes");
				for (var k = 0; k < keyframes.arraySize; k++)
				{
					var depth = keyframes.GetArrayElementAtIndex(k).FindPropertyRelative("depth");
					var value = depth.propertyType == SerializedPropertyType.Float ? Mathf.RoundToInt(depth.floatValue) : depth.intValue;
					if (value != from)
					{
						continue;
					}
					if (depth.propertyType == SerializedPropertyType.Float)
					{
						depth.floatValue = to;
					}
					else
					{
						depth.intValue = to;
					}
					changed++;
					log.AppendLine("  " + clip.FindPropertyRelative("animationName").stringValue + " frame " + keyframes.GetArrayElementAtIndex(k).FindPropertyRelative("frame").intValue + ": " + from + " -> " + to);
				}
			}
		}
		var needsRebuilt = so.FindProperty("needsRebuilt");
		if (needsRebuilt != null && needsRebuilt.propertyType == SerializedPropertyType.Boolean && changed > 0)
		{
			needsRebuilt.boolValue = true;
		}
		so.ApplyModifiedPropertiesWithoutUndo();
		EditorUtility.SetDirty(data);
		AssetDatabase.SaveAssets();
		log.AppendLine(boneName + " (bone " + boneIndex + "): " + changed + " keyframes at depth " + from + " set to " + to);
	}

	// prefabSpec: a prefab path, or "<prefab path>#<child path>" for a prefab holding several rigs (the Kraken world map
	// node: the boss and its tentacle copies), which builds the rig of that child (its "Rig" object when it has one).
	internal static void Build(string prefabSpec, HashSet<Object> builtData, StringBuilder log)
	{
		var hash = prefabSpec.IndexOf('#');
		var prefabPath = hash < 0 ? prefabSpec : prefabSpec.Substring(0, hash);
		var root = PrefabUtility.LoadPrefabContents(prefabPath);
		try
		{
			var scope = hash < 0 ? root.transform : root.transform.Find(prefabSpec.Substring(hash + 1));
			if (scope == null)
			{
				log.AppendLine(prefabSpec + ": no such child, can't build");
				return;
			}
			var rigChild = scope.Find("Rig");
			Component bones;
			if (rigChild != null)
			{
				bones = rigChild.GetComponentsInChildren<Component>(true).First(c => c != null && c.GetType().Name == "BoneAnimation");
			}
			else
			{
				// A prefab holding several boss rigs (HogriderBoss_low: the boss's under Animation/, A/B/C copies as children):
				// the one whose BossRigEvents owner is the scope itself.
				var all = scope.GetComponentsInChildren<Component>(true).Where(c => c != null && c.GetType().Name == "BoneAnimation").ToList();
				bones = all.FirstOrDefault(c => c.GetComponentInParent<BossRigEvents>() == scope.GetComponent<BossRigEvents>()) ?? all.First();
			}
			var data = DataOf(bones);
			if (data != null && bones.GetType().GetField("animationData", Fields).GetValue(bones) as Object == null)
			{
				// animationData cleared but animationDataGUID still right (MerchantPig, 2026-11-29): relink it.
				bones.GetType().GetField("animationData", Fields).SetValue(bones, data);
				log.AppendLine("  animationData relinked from animationDataGUID: " + AssetDatabase.GetAssetPath(data));
			}
			if (data == null)
			{
				// Original _low prefabs have no animationData (and a stale animationDataGUID): use the high sibling's data
				// (YellowBird_low, 2026-11-21).
				data = HighSiblingData(prefabPath);
				if (data != null)
				{
					bones.GetType().GetField("animationData", Fields).SetValue(bones, data);
					log.AppendLine("  animationData taken from the high prefab: " + AssetDatabase.GetAssetPath(data));
				}
			}
			if (data == null)
			{
				log.AppendLine(prefabPath + ": no animation data, can't build");
				return;
			}
			var references = RecordBoneReferences(root, bones.transform);
			var atlasesBefore = ReadAtlases(bones);
			// Boss rig attachments (BossRigAttachment: Portal, particle FX) ride on bones the build may replace: off first.
			// A BoneAnimation on the prefab root (pigs, birds) has no parent and no attachments (PigPirate, 2026-11-29).
			var attachments = bones.transform.parent == null ? new List<BossRigAttachment>() : bones.transform.parent.GetComponentsInChildren<BossRigAttachment>(true).Where(a => a.transform.parent == bones.transform.parent || a.transform.IsChildOf(bones.transform)).ToList();
			foreach (var attachment in attachments)
			{
				attachment.transform.SetParent(bones.transform.parent, false);
			}
			var buildHelper = AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType("SmoothMoves.BuildHelper")).First(t => t != null);
			if (builtData.Add(data))
			{
				var args = new object[] { data, 0f, 1f, 0 };
				buildHelper.GetMethod("UpdateBoneAnimationData", Statics).Invoke(null, args);
				log.AppendLine("built data " + AssetDatabase.GetAssetPath(data) + " (" + args[3] + ")");
			}
			StripLoopEvents(bones.gameObject, data, log);
			buildHelper.GetMethod("UpdateBoneAnimation", Statics).Invoke(null, new object[] { bones });
			// The build can leave animationData null, and then the prefab can't be built again (PigPirate, 2026-11-11).
			var dataField = bones.GetType().GetField("animationData", Fields);
			if (dataField.GetValue(bones) as Object == null)
			{
				dataField.SetValue(bones, data);
				log.AppendLine("  animationData re-assigned");
			}
			log.AppendLine(prefabSpec + ": rebuilt");
			KeepAtlases(root, bones, atlasesBefore, log);
			RestoreBoneReferences(references, bones.transform, log);
			foreach (var attachment in attachments)
			{
				var bone = bones.transform.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == attachment.m_Bone);
				if (bone == null)
				{
					log.AppendLine("  LOST attachment " + attachment.name + ": no bone named " + attachment.m_Bone + " (left next to the rig)");
					continue;
				}
				attachment.transform.SetParent(bone, false);
				attachment.transform.localPosition = Vector3.zero;
				attachment.transform.localRotation = Quaternion.identity;
				attachment.transform.localScale = Vector3.one;
				log.AppendLine("  attached " + attachment.m_Key + " to bone " + attachment.m_Bone);
			}
			PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
			log.AppendLine(prefabSpec + ": saved");
		}
		finally
		{
			PrefabUtility.UnloadPrefabContents(root);
		}
	}

	// Boss rigs (BossRigBuilder): the always-on loop clips BossRigLoops plays under the main clips must not touch textures.
	// SmoothMoves gives every bone's first key in every clip a texture event, which would re-show/hide parts each time a
	// loop restarts, so the built loop clips lose their AnimationEvents (they only carry transforms).
	private static void StripLoopEvents(GameObject root, Object data, StringBuilder log)
	{
		var loops = root.GetComponentsInChildren<BossRigLoops>(true).SelectMany(l => l.m_Clips ?? new string[0]).Distinct().ToList();
		if (loops.Count == 0)
		{
			return;
		}
		var dir = Path.GetDirectoryName(AssetDatabase.GetAssetPath(data)) + "/" + data.name + "_Resources/";
		var mainBindings = new HashSet<string>();
		foreach (var file in Directory.GetFiles(dir, "*.anim"))
		{
			var main = loops.Contains(Path.GetFileNameWithoutExtension(file)) ? null : AssetDatabase.LoadAssetAtPath<AnimationClip>(file.Replace('\\', '/'));
			if (main != null)
			{
				mainBindings.UnionWith(AnimationUtility.GetCurveBindings(main).Select(CurveKey));
			}
		}
		foreach (var name in loops)
		{
			var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(dir + name + ".anim");
			if (clip == null)
			{
				log.AppendLine("  loop clip " + name + " not found in " + dir);
				continue;
			}
			var events = AnimationUtility.GetAnimationEvents(clip);
			if (events.Length > 0)
			{
				AnimationUtility.SetAnimationEvents(clip, new AnimationEvent[0]);
				EditorUtility.SetDirty(clip);
				log.AppendLine("  loop clip " + name + ": " + events.Length + " texture events stripped");
			}
			// The data's loop clips also pose their part's ancestors (so it sits right in the SmoothMoves editor). In game
			// the main clips (keyed 0..end) own those transforms, so a loop keeps only curves no main clip has.
			var shared = AnimationUtility.GetCurveBindings(clip).Where(b => mainBindings.Contains(CurveKey(b))).ToList();
			foreach (var binding in shared)
			{
				AnimationUtility.SetEditorCurve(clip, binding, null);
			}
			if (shared.Count > 0)
			{
				EditorUtility.SetDirty(clip);
				log.AppendLine("  loop clip " + name + ": " + shared.Count + " editor-only pose curves stripped");
			}
		}
		AssetDatabase.SaveAssets();
	}

	private static string CurveKey(EditorCurveBinding binding)
	{
		return binding.path + "|" + binding.type.FullName + "|" + binding.propertyName;
	}

	private static Object HighSiblingData(string prefabPath)
	{
		if (!prefabPath.EndsWith("_low.prefab"))
		{
			return null;
		}
		var high = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath.Substring(0, prefabPath.Length - "_low.prefab".Length) + ".prefab");
		if (high == null)
		{
			return null;
		}
		var bones = high.GetComponentsInChildren<Component>(true).FirstOrDefault(c => c != null && c.GetType().Name == "BoneAnimation");
		return bones == null ? null : DataOf(bones);
	}

	// animationData, or the asset its animationDataGUID names when the reference was cleared.
	private static Object DataOf(Component bones)
	{
		var data = bones.GetType().GetField("animationData", Fields).GetValue(bones) as Object;
		if (data != null)
		{
			return data;
		}
		var guidField = bones.GetType().GetField("animationDataGUID", Fields);
		var guid = guidField == null ? null : guidField.GetValue(bones) as string;
		var path = string.IsNullOrEmpty(guid) ? null : AssetDatabase.GUIDToAssetPath(guid);
		if (string.IsNullOrEmpty(path))
		{
			return null;
		}
		var asset = AssetDatabase.LoadMainAssetAtPath(path);
		return asset != null && asset.GetType().Name == "BoneAnimationData" ? asset : null;
	}

	private static List<Object> ReadAtlases(Component bones)
	{
		var list = new SerializedObject(bones).FindProperty("textureAtlases");
		var result = new List<Object>();
		for (var i = 0; i < list.arraySize; i++)
		{
			result.Add(list.GetArrayElementAtIndex(i).objectReferenceValue);
		}
		return result;
	}

	// A build sets the atlas list (and every trigger frame's atlases) to the high-res atlases the data uses. The prefab's
	// own list wins: a _low prefab gets its X_low counterparts back (trigger frames and renderer materials too), and
	// swap-only atlases added by hand (pirate variants, Forge) are appended again.
	private static void KeepAtlases(GameObject root, Component bones, List<Object> before, StringBuilder log)
	{
		before = before.Where(a => a != null).ToList();
		var swap = new Dictionary<Object, Object>();
		foreach (var atlas in ReadAtlases(bones).Where(a => a != null && !before.Contains(a)))
		{
			var counterpart = before.FirstOrDefault(a => a.name == atlas.name + "_low" || a.name + "_low" == atlas.name);
			if (counterpart != null)
			{
				swap[atlas] = counterpart;
			}
			else
			{
				log.AppendLine("  new atlas from the data: " + atlas.name);
			}
		}
		var so = new SerializedObject(bones);
		var remapped = 0;
		var triggers = so.FindProperty("triggerFrames");
		for (var t = 0; t < triggers.arraySize; t++)
		{
			var frameBones = triggers.GetArrayElementAtIndex(t).FindPropertyRelative("triggerFrameBones");
			for (var b = 0; b < frameBones.arraySize; b++)
			{
				foreach (var field in new[] { "atlas", "originalAtlas" })
				{
					var property = frameBones.GetArrayElementAtIndex(b).FindPropertyRelative(field);
					Object counterpart;
					if (property != null && property.objectReferenceValue != null && swap.TryGetValue(property.objectReferenceValue, out counterpart))
					{
						property.objectReferenceValue = counterpart;
						remapped++;
					}
				}
			}
		}
		var list = so.FindProperty("textureAtlases");
		var atlases = new List<Object>();
		for (var i = 0; i < list.arraySize; i++)
		{
			Object counterpart;
			var atlas = list.GetArrayElementAtIndex(i).objectReferenceValue;
			atlases.Add(atlas != null && swap.TryGetValue(atlas, out counterpart) ? counterpart : atlas);
		}
		var appended = before.Where(a => !atlases.Contains(a)).ToList();
		atlases.AddRange(appended);
		list.arraySize = atlases.Count;
		for (var i = 0; i < atlases.Count; i++)
		{
			list.GetArrayElementAtIndex(i).objectReferenceValue = atlases[i];
		}
		so.ApplyModifiedPropertiesWithoutUndo();
		var materials = swap.ToDictionary(p => new SerializedObject(p.Key).FindProperty("material").objectReferenceValue, p => new SerializedObject(p.Value).FindProperty("material").objectReferenceValue);
		var materialsSwapped = 0;
		foreach (var renderer in root.GetComponentsInChildren<Renderer>(true))
		{
			var shared = renderer.sharedMaterials;
			for (var i = 0; i < shared.Length; i++)
			{
				Object material;
				if (shared[i] != null && materials.TryGetValue(shared[i], out material) && material != null)
				{
					shared[i] = (Material)material;
					materialsSwapped++;
				}
			}
			renderer.sharedMaterials = shared;
		}
		// The BoneAnimation keeps its own material lists. SwapBoneTexture looks up each atlas's material in them ("The
		// material for atlas [X_low] could not be found in this mesh"), so left on the high-res materials every equipment
		// swap on a _low rig fails and the base art shows (bird catchers looked like rogues in battle prep, 2026-11-21).
		var boneSo = new SerializedObject(bones);
		foreach (var field in new[] { "mMaterialSource", "mMaterials" })
		{
			var property = boneSo.FindProperty(field);
			if (property == null || !property.isArray)
			{
				continue;
			}
			for (var i = 0; i < property.arraySize; i++)
			{
				var element = property.GetArrayElementAtIndex(i);
				Object material;
				if (element.objectReferenceValue != null && materials.TryGetValue(element.objectReferenceValue, out material) && material != null)
				{
					element.objectReferenceValue = material;
					materialsSwapped++;
				}
			}
		}
		boneSo.ApplyModifiedPropertiesWithoutUndo();
		if (swap.Count > 0 || appended.Count > 0)
		{
			log.AppendLine("  atlases kept: " + swap.Count + " swapped back (" + remapped + " trigger refs, " + materialsSwapped + " materials), appended " + string.Join(", ", appended.Select(a => a.name).ToArray()));
		}
	}

	private class BoneReference
	{
		public Component Owner;

		public string Path;

		public string BoneName;

		public bool IsGameObject;
	}

	// References from components outside the bone hierarchy (they survive the build) to objects inside it.
	private static List<BoneReference> RecordBoneReferences(GameObject root, Transform boneRoot)
	{
		var result = new List<BoneReference>();
		foreach (var component in root.GetComponentsInChildren<Component>(true))
		{
			if (component == null || component is Transform || component.GetType().Name == "BoneAnimation" || (component.transform != boneRoot && component.transform.IsChildOf(boneRoot)))
			{
				continue;
			}
			var so = new SerializedObject(component);
			var property = so.GetIterator();
			while (property.Next(true))
			{
				if (property.propertyType != SerializedPropertyType.ObjectReference || property.objectReferenceValue == null)
				{
					continue;
				}
				var target = property.objectReferenceValue as Transform;
				var targetObject = property.objectReferenceValue as GameObject;
				var transform = target != null ? target : targetObject != null ? targetObject.transform : null;
				if (transform != null && transform != boneRoot && transform.IsChildOf(boneRoot))
				{
					result.Add(new BoneReference { Owner = component, Path = property.propertyPath, BoneName = transform.name, IsGameObject = targetObject != null });
				}
			}
		}
		return result;
	}

	private static void RestoreBoneReferences(List<BoneReference> references, Transform boneRoot, StringBuilder log)
	{
		foreach (var reference in references)
		{
			if (reference.Owner == null)
			{
				log.AppendLine("  skipped " + reference.Path + " -> " + reference.BoneName + ": its component was replaced by the build");
				continue;
			}
			var so = new SerializedObject(reference.Owner);
			var property = so.FindProperty(reference.Path);
			if (property.objectReferenceValue != null)
			{
				log.AppendLine("  kept " + reference.Owner.GetType().Name + "." + reference.Path + " -> " + reference.BoneName);
				continue;
			}
			var bone = boneRoot.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == reference.BoneName);
			if (bone == null)
			{
				log.AppendLine("  LOST " + reference.Owner.GetType().Name + "." + reference.Path + ": no bone named " + reference.BoneName);
				continue;
			}
			property.objectReferenceValue = reference.IsGameObject ? (Object)bone.gameObject : bone;
			so.ApplyModifiedPropertiesWithoutUndo();
			log.AppendLine("  re-pointed " + reference.Owner.GetType().Name + "." + reference.Path + " -> " + reference.BoneName);
		}
	}
}
