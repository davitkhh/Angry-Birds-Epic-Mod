using System;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// Builds Assets/Scenes/9_Showcase/FakeArena_RedRage.unity: a copy of Battleground_Arena_01 without its battle manager,
// plus a FakeArenaRage object (FakeArenaRageScene) and slots under 3_Characters where a PvP battle would put the cast:
// enemy Chuck / Bomb / Matilda (two columns, top to bottom), the enemy banner on Banner_Pigs, and Red on the bird side.
// The slot positions follow BattleMgrBase.PlaceCharacter's PvP layout for this arena (without its random x shift).
// Menu item, or touch Temp/FakeArenaRageBuild.request (refuses to overwrite an existing scene; delete it first).
public static class FakeArenaRageSceneBuilder
{
	private const string SourcePath = "Assets/Scenes/3_Battlegrounds/1_Scenery/12_Arena/Battleground_Arena_01.unity";

	private const string Folder = "Assets/Scenes/9_Showcase";

	private const string ScenePath = Folder + "/FakeArena_RedRage.unity";

	private const string RequestFile = "Temp/FakeArenaRageBuild.request";

	private const string LogFile = "Temp/FakeArenaRageBuild.log";

	private static readonly StringBuilder s_Log = new StringBuilder();

	[InitializeOnLoadMethod]
	private static void WatchForRequests()
	{
		EditorApplication.update -= PollRequest;
		EditorApplication.update += PollRequest;
	}

	private static void PollRequest()
	{
		if (!File.Exists(RequestFile) || EditorApplication.isCompiling || EditorApplication.isUpdating || EditorApplication.isPlaying || EditorApplication.isPlayingOrWillChangePlaymode)
		{
			return;
		}
		File.Delete(RequestFile);
		Build();
	}

	[MenuItem("Tools/Showcase/Build Fake Arena Red Rage Scene")]
	public static void Build()
	{
		s_Log.Length = 0;
		try
		{
			BuildInternal();
		}
		catch (Exception e)
		{
			Log("error: " + e);
		}
		File.WriteAllText(LogFile, s_Log.ToString());
		Debug.Log("[FakeArenaRageSceneBuilder]\n" + s_Log);
	}

	private static void Log(string line)
	{
		s_Log.AppendLine(line);
	}

	private static void BuildInternal()
	{
		if (File.Exists(ScenePath))
		{
			Log("not built: " + ScenePath + " already exists (delete it to rebuild)");
			return;
		}
		if (!AssetDatabase.IsValidFolder(Folder))
		{
			AssetDatabase.CreateFolder("Assets/Scenes", "9_Showcase");
		}
		if (!AssetDatabase.CopyAsset(SourcePath, ScenePath))
		{
			Log("error: could not copy " + SourcePath);
			return;
		}
		var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);
		try
		{
			Dress(scene);
			EditorSceneManager.SaveScene(scene);
			Log("saved " + ScenePath);
		}
		finally
		{
			EditorSceneManager.CloseScene(scene, true);
		}
	}

	private static void Dress(Scene scene)
	{
		var all = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<Transform>(true)).ToList();
		// No battle: the manager, its debug UI and input, and the battle cutscene hooks would all wait for one.
		var removed = 0;
		foreach (var behaviour in all.SelectMany(t => t.GetComponents<MonoBehaviour>()).ToList())
		{
			if (behaviour == null)
			{
				continue;
			}
			var typeName = behaviour.GetType().Name;
			if (behaviour is BattleMgrBase || typeName == "DebugBattleUI" || typeName == "TouchInputHandler" || typeName == "ExecuteBattleActionTree")
			{
				UnityEngine.Object.DestroyImmediate(behaviour);
				removed++;
			}
		}
		Log("removed " + removed + " battle components");
		var characters = all.FirstOrDefault(t => t.name == "3_Characters" && t.parent != null && t.parent.name == "BattlegroundSetup");
		var bannerPigs = all.FirstOrDefault(t => t.name == "Banner_Pigs");
		if (characters == null || bannerPigs == null)
		{
			throw new Exception("3_Characters or Banner_Pigs not found");
		}
		var root = new GameObject("FakeArenaRage");
		SceneManager.MoveGameObjectToScene(root, scene);
		var fake = root.AddComponent<FakeArenaRageScene>();
		// Plane coordinates under 3_Characters (x, 0, depth). Area_Birds (-290, 458) / Area_Pigs (290, 457), 300 x 746
		// after the plane tilt: three PvP columns 100 apart (Bomb in front, Chuck above Matilda behind her, banner on
		// Banner_Pigs), Red alone in the bird area's front column.
		fake.m_RedSlot = Slot(characters, "Slot_Red", new Vector3(-215f, 0f, 513f));
		fake.m_ChuckSlot = Slot(characters, "Slot_Chuck", new Vector3(290f, 0f, 670f));
		fake.m_BombSlot = Slot(characters, "Slot_Bomb", new Vector3(190f, 0f, 512f));
		fake.m_MatildaSlot = Slot(characters, "Slot_Matilda", new Vector3(290f, 0f, 355f));
		fake.m_BannerSlot = Slot(characters, "Slot_Banner", bannerPigs.localPosition);
		Log("slots placed under " + characters.name + "; banner at " + bannerPigs.localPosition);
		EditorSceneManager.MarkSceneDirty(scene);
	}

	private static Transform Slot(Transform parent, string name, Vector3 localPosition)
	{
		var slot = new GameObject(name).transform;
		slot.SetParent(parent, false);
		slot.localPosition = localPosition;
		return slot;
	}
}
