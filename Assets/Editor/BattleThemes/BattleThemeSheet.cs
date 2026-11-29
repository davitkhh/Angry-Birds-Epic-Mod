using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// Applies Assets/Editor/BattleThemes/BattleThemeSheet.json: every battle theme's song file, Root.unity audio asset
// (GenericAssetProvider.AssetInfos) and sound cue (SoundManager.Sounds) are named from its Suffix through the sheet's
// patterns, and balancing JSON references to the cue follow. BattleThemeSheet.applied.json remembers the names each
// theme Key had last time, which is what lets a changed Suffix rename everything instead of creating a new theme.
//
// Runs when the sheet is saved/imported, from Tools > Battle Themes > Apply Sheet, from Temp/BattleThemes.request in an
// open editor, or in batchmode: -executeMethod BattleThemeSheet.ApplyBatch
public class BattleThemeSheet : AssetPostprocessor
{
	private const string SheetPath = "Assets/Editor/BattleThemes/BattleThemeSheet.json";

	private const string AppliedPath = "Assets/Editor/BattleThemes/BattleThemeSheet.applied.json";

	private const string RootScenePath = "Assets/Scenes/Root.unity";

	private const string RequestFile = "Temp/BattleThemes.request";

	private const string ResourcesPrefix = "Assets/Resources/";

	private static readonly string[] AudioExtensions = { ".ogg", ".wav", ".mp3" };

	[Serializable]
	private class Theme
	{
		public string Key;

		public string Suffix;
	}

	[Serializable]
	private class Sheet
	{
		public string Folder;

		public string FilePattern;

		public string AssetPattern;

		public string CuePattern;

		public string TemplateCue;

		public List<Theme> Themes = new List<Theme>();
	}

	[Serializable]
	private class AppliedTheme
	{
		public string Key;

		public string File;

		public string Asset;

		public string Cue;
	}

	[Serializable]
	private class Applied
	{
		public string _readme = "Written by BattleThemeSheet.cs: the names each theme Key had when the sheet was last applied. Do not edit.";

		public List<AppliedTheme> Themes = new List<AppliedTheme>();
	}

	private const string PendingKey = "BattleThemeSheet.Pending";

	[InitializeOnLoadMethod]
	private static void Watch()
	{
		EditorApplication.update -= Poll;
		EditorApplication.update += Poll;
	}

	private static void Poll()
	{
		if (SessionState.GetBool(PendingKey, false) && !EditorApplication.isCompiling && !EditorApplication.isUpdating && !EditorApplication.isPlayingOrWillChangePlaymode)
		{
			SessionState.SetBool(PendingKey, false);
			Apply();
			return;
		}
		if (!File.Exists(RequestFile) || EditorApplication.isCompiling || EditorApplication.isUpdating || EditorApplication.isPlayingOrWillChangePlaymode)
		{
			return;
		}
		try
		{
			File.Delete(RequestFile);
		}
		catch (IOException)
		{
			return;
		}
		Apply();
	}

	private static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom)
	{
		if (Application.isBatchMode || !imported.Contains(SheetPath))
		{
			return;
		}
		// Applied from Poll: a delayCall would be lost if this refresh ends in a domain reload.
		SessionState.SetBool(PendingKey, true);
		if (EditorApplication.isPlayingOrWillChangePlaymode)
		{
			Debug.LogWarning("[BattleThemeSheet] Sheet changed during play mode; it will be applied when play mode ends.");
		}
	}

	[MenuItem("Tools/Battle Themes/Apply Sheet")]
	public static void Apply()
	{
		var log = new StringBuilder();
		try
		{
			ApplyInternal(log);
		}
		catch (Exception e)
		{
			log.AppendLine("FAILED: " + e);
		}
		Debug.Log("[BattleThemeSheet]\n" + log);
		Directory.CreateDirectory("Temp");
		File.WriteAllText("Temp/BattleThemes.log", log.ToString());
	}

	public static void ApplyBatch()
	{
		Apply();
	}

	private static string Fill(string pattern, string suffix)
	{
		return pattern.Replace("{Suffix}", suffix);
	}

	private static void ApplyInternal(StringBuilder log)
	{
		var sheet = JsonUtility.FromJson<Sheet>(File.ReadAllText(SheetPath));
		var applied = File.Exists(AppliedPath) ? JsonUtility.FromJson<Applied>(File.ReadAllText(AppliedPath)) : new Applied();
		string folder = sheet.Folder.TrimEnd('/');
		if (!folder.StartsWith(ResourcesPrefix))
		{
			throw new Exception("Folder must be under " + ResourcesPrefix + " (the audio provider loads from Resources): " + folder);
		}

		var keys = new HashSet<string>();
		foreach (var theme in sheet.Themes)
		{
			if (string.IsNullOrEmpty(theme.Key) || string.IsNullOrEmpty(theme.Suffix) || !keys.Add(theme.Key))
			{
				throw new Exception("Every theme needs a unique Key and a Suffix (problem at Key '" + theme.Key + "').");
			}
		}

		Scene root = OpenRoot(out bool openedHere, out bool wasDirty);
		SoundManager soundManager = FindInScene<SoundManager>(root).FirstOrDefault();
		List<GenericAssetProvider> providers = FindInScene<GenericAssetProvider>(root).ToList();
		if (soundManager == null)
		{
			throw new Exception("No SoundManager in " + RootScenePath);
		}

		bool sceneChanged = false;
		var cueRenames = new Dictionary<string, string>();
		var newApplied = new Applied();

		foreach (var theme in sheet.Themes)
		{
			string fileBase = folder + "/" + Fill(sheet.FilePattern, theme.Suffix);
			string assetId = Fill(sheet.AssetPattern, theme.Suffix);
			string cueId = Fill(sheet.CuePattern, theme.Suffix);
			AppliedTheme old = applied.Themes.FirstOrDefault(t => t.Key == theme.Key);
			log.AppendLine("Theme '" + theme.Key + "' -> " + fileBase + ".*, asset " + assetId + ", cue " + cueId);

			// 1. Song file (MoveAsset keeps the GUID and .meta import settings).
			string file = null;
			if (old != null && File.Exists(old.File))
			{
				string target = fileBase + Path.GetExtension(old.File);
				if (old.File != target)
				{
					EnsureFolder(folder);
					string error = AssetDatabase.MoveAsset(old.File, target);
					if (!string.IsNullOrEmpty(error))
					{
						throw new Exception("Moving " + old.File + " -> " + target + ": " + error);
					}
					log.AppendLine("  file " + old.File + " -> " + target);
				}
				file = target;
			}
			else
			{
				file = AudioExtensions.Select(ext => fileBase + ext).FirstOrDefault(File.Exists);
			}
			if (file == null)
			{
				log.AppendLine("  WARNING: no song file " + fileBase + ".ogg; skipped (drop the file in and apply again).");
				if (old != null)
				{
					newApplied.Themes.Add(old);
				}
				continue;
			}
			string resourcePath = file.Substring(ResourcesPrefix.Length);
			resourcePath = resourcePath.Substring(0, resourcePath.Length - Path.GetExtension(resourcePath).Length);
			string extension = Path.GetExtension(file).TrimStart('.');

			// 2. Audio asset entry in whichever provider has it (or the template cue's provider for a new theme).
			Sound template = soundManager.Sounds.FirstOrDefault(s => s.NameId == sheet.TemplateCue);
			EditorAssetInfo info = null;
			GenericAssetProvider owner = null;
			foreach (var provider in providers)
			{
				info = provider.AssetInfos.FirstOrDefault(a => a.NameId == assetId || (old != null && a.NameId == old.Asset));
				if (info != null)
				{
					owner = provider;
					break;
				}
			}
			if (info == null)
			{
				string templateAsset = template != null ? template.AssetNames.FirstOrDefault() : null;
				owner = providers.FirstOrDefault(p => p.AssetInfos.Any(a => a.NameId == templateAsset));
				if (owner == null)
				{
					throw new Exception("No provider found for a new asset: template cue '" + sheet.TemplateCue + "' or its asset is missing.");
				}
				info = new EditorAssetInfo { NameId = assetId, Path = resourcePath, Extension = extension };
				Undo.RecordObject(owner, "Battle theme sheet");
				owner.AssetInfos.Add(info);
				EditorUtility.SetDirty(owner);
				sceneChanged = true;
				log.AppendLine("  added asset " + assetId + " (" + resourcePath + ") to provider " + owner.name);
			}
			else if (info.NameId != assetId || info.Path != resourcePath || info.Extension != extension)
			{
				Undo.RecordObject(owner, "Battle theme sheet");
				log.AppendLine("  asset " + info.NameId + " (" + info.Path + ") -> " + assetId + " (" + resourcePath + ")");
				info.NameId = assetId;
				info.Path = resourcePath;
				info.Extension = extension;
				EditorUtility.SetDirty(owner);
				sceneChanged = true;
			}

			// 3. Sound cue.
			Sound cue = soundManager.Sounds.FirstOrDefault(s => s.NameId == cueId) ?? (old != null ? soundManager.Sounds.FirstOrDefault(s => s.NameId == old.Cue) : null);
			Undo.RecordObject(soundManager, "Battle theme sheet");
			if (cue == null)
			{
				if (template == null)
				{
					throw new Exception("Template cue '" + sheet.TemplateCue + "' not found in SoundManager.");
				}
				cue = new Sound
				{
					NameId = cueId,
					AssetNames = new List<string> { assetId },
					ChannelId = template.ChannelId,
					Muted = template.Muted,
					Volume = template.Volume,
					Params = template.Params.Select(p => new SoundParameter { Type = p.Type, Value = p.Value }).ToList(),
					AssetPrioritiy = template.AssetPrioritiy,
				};
				soundManager.Sounds.Add(cue);
				sceneChanged = true;
				log.AppendLine("  added cue " + cueId + " (settings from " + sheet.TemplateCue + ")");
			}
			else
			{
				if (cue.NameId != cueId)
				{
					log.AppendLine("  cue " + cue.NameId + " -> " + cueId);
					cueRenames[cue.NameId] = cueId;
					cue.NameId = cueId;
					sceneChanged = true;
				}
				for (int i = 0; i < cue.AssetNames.Count; i++)
				{
					if (old != null && cue.AssetNames[i] == old.Asset && old.Asset != assetId)
					{
						cue.AssetNames[i] = assetId;
						sceneChanged = true;
					}
				}
				if (!cue.AssetNames.Contains(assetId))
				{
					cue.AssetNames.Add(assetId);
					sceneChanged = true;
				}
			}
			EditorUtility.SetDirty(soundManager);

			newApplied.Themes.Add(new AppliedTheme { Key = theme.Key, File = file, Asset = assetId, Cue = cueId });
		}

		foreach (var dropped in applied.Themes.Where(t => !keys.Contains(t.Key)))
		{
			log.AppendLine("Theme '" + dropped.Key + "' was removed from the sheet; its file, asset and cue were left as they are (" + dropped.Cue + ").");
		}

		if (sceneChanged)
		{
			EditorSceneManager.MarkSceneDirty(root);
			if (openedHere || !wasDirty)
			{
				EditorSceneManager.SaveScene(root);
				log.AppendLine("Saved " + RootScenePath);
			}
			else
			{
				log.AppendLine("Root.unity had unsaved edits of yours, so it was changed but NOT saved: save it (Ctrl+S).");
			}
		}
		if (openedHere && SceneManager.sceneCount > 1)
		{
			EditorSceneManager.CloseScene(root, true);
		}

		RenameBalancingReferences(cueRenames, log);
		WarnCodeReferences(cueRenames, applied, newApplied, log);

		File.WriteAllText(AppliedPath, JsonUtility.ToJson(newApplied, true) + "\n");
		AssetDatabase.Refresh();
		log.AppendLine("Done.");
	}

	private static Scene OpenRoot(out bool openedHere, out bool wasDirty)
	{
		Scene root = SceneManager.GetSceneByPath(RootScenePath);
		if (root.IsValid() && root.isLoaded)
		{
			openedHere = false;
			wasDirty = root.isDirty;
			return root;
		}
		openedHere = true;
		wasDirty = false;
		bool single = Application.isBatchMode || SceneManager.sceneCount == 0;
		return EditorSceneManager.OpenScene(RootScenePath, single ? OpenSceneMode.Single : OpenSceneMode.Additive);
	}

	private static IEnumerable<T> FindInScene<T>(Scene scene) where T : Component
	{
		return scene.GetRootGameObjects().SelectMany(go => go.GetComponentsInChildren<T>(true));
	}

	private static void EnsureFolder(string folder)
	{
		if (AssetDatabase.IsValidFolder(folder))
		{
			return;
		}
		string parent = Path.GetDirectoryName(folder).Replace('\\', '/');
		EnsureFolder(parent);
		AssetDatabase.CreateFolder(parent, Path.GetFileName(folder));
	}

	// Balancing data names cues (battle SoundAssetId etc.), so renamed cues are replaced as whole JSON strings.
	private static void RenameBalancingReferences(Dictionary<string, string> cueRenames, StringBuilder log)
	{
		if (cueRenames.Count == 0)
		{
			return;
		}
		bool normal = false;
		bool events = false;
		string eventFolder = Path.GetFullPath(BalancingDataContainerHelper.EventBalancingDataJsonPath);
		string locaFolder = Path.GetFullPath(BalancingDataContainerHelper.LocaJsonPath);
		foreach (string path in Directory.GetFiles(BalancingDataContainerHelper.BalancingDataJsonPath, "*.json", SearchOption.AllDirectories))
		{
			string full = Path.GetFullPath(path);
			if (full.StartsWith(locaFolder))
			{
				continue;
			}
			string text = File.ReadAllText(path);
			string updated = text;
			foreach (var rename in cueRenames)
			{
				updated = Regex.Replace(updated, "\"" + Regex.Escape(rename.Key) + "\"", "\"" + rename.Value + "\"");
			}
			if (updated == text)
			{
				continue;
			}
			File.WriteAllText(path, updated);
			log.AppendLine("Updated cue references in " + path);
			if (full.StartsWith(eventFolder))
			{
				events = true;
			}
			else
			{
				normal = true;
			}
		}
		if (normal)
		{
			BalancingDataContainerHelper.CreateNonEventContainerFromJsons();
			log.AppendLine("Re-encoded the balancing container.");
		}
		if (events)
		{
			BalancingDataContainerHelper.CreateEventContainerFromJsons();
			log.AppendLine("Re-encoded the event balancing container.");
		}
	}

	// Scripts are not rewritten; any that still name an old asset/cue are listed so they can be fixed by hand.
	private static void WarnCodeReferences(Dictionary<string, string> cueRenames, Applied before, Applied after, StringBuilder log)
	{
		var oldNames = new HashSet<string>(cueRenames.Keys);
		foreach (var was in before.Themes)
		{
			var now = after.Themes.FirstOrDefault(t => t.Key == was.Key);
			if (now != null && now.Asset != was.Asset)
			{
				oldNames.Add(was.Asset);
			}
		}
		if (oldNames.Count == 0)
		{
			return;
		}
		foreach (string path in Directory.GetFiles("Assets/Scripts", "*.cs", SearchOption.AllDirectories))
		{
			string text = File.ReadAllText(path);
			foreach (string name in oldNames)
			{
				if (text.Contains("\"" + name + "\""))
				{
					log.AppendLine("WARNING: " + path + " still uses \"" + name + "\".");
				}
			}
		}
	}
}
