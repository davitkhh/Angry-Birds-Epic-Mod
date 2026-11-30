using System.Diagnostics;
using System.IO;
using UnityEditor;
using UnityEngine;
using Debug = UnityEngine.Debug;

// Tools > Bacon Draft > Render Card Art: runs ArtSource/BaconDraft/make_cards.py (card front/back, name ribbons for
// the pool in BaconDraft.cs, prompts, the arena button icon), imports the images, and sets their texture options
// (clamped, alpha is transparency) so card edges don't bleed.
public static class BaconDraftCardArtMenu
{
	private const string Script = "ArtSource/BaconDraft/make_cards.py";

	private const string OutputFolder = "Assets/Resources/BaconDraft";

	[MenuItem("Tools/Bacon Draft/Render Card Art")]
	public static void RenderCardArt()
	{
		var projectRoot = Path.GetDirectoryName(Application.dataPath);
		if (!File.Exists(Path.Combine(projectRoot, Script)))
		{
			Debug.LogError("[BaconDraft] Card art script not found: " + Script);
			return;
		}
		var start = new ProcessStartInfo
		{
			FileName = Application.platform == RuntimePlatform.WindowsEditor ? "python" : "python3",
			Arguments = "\"" + Script + "\"",
			WorkingDirectory = projectRoot,
			UseShellExecute = false,
			RedirectStandardOutput = true,
			RedirectStandardError = true,
			CreateNoWindow = true
		};
		string output;
		string errors;
		int exitCode;
		try
		{
			EditorUtility.DisplayProgressBar("Bacon Draft", "Rendering card art...", 0.3f);
			using (var process = Process.Start(start))
			{
				output = process.StandardOutput.ReadToEnd();
				errors = process.StandardError.ReadToEnd();
				process.WaitForExit();
				exitCode = process.ExitCode;
			}
		}
		catch (System.Exception e)
		{
			EditorUtility.ClearProgressBar();
			Debug.LogError("[BaconDraft] Couldn't run python: " + e.Message);
			return;
		}
		if (exitCode != 0)
		{
			EditorUtility.ClearProgressBar();
			Debug.LogError("[BaconDraft] Card art script failed (exit " + exitCode + "):\n" + errors + "\n" + output);
			return;
		}
		EditorUtility.DisplayProgressBar("Bacon Draft", "Importing card art...", 0.7f);
		AssetDatabase.Refresh();
		var fixedCount = FixTextureSettings();
		EditorUtility.ClearProgressBar();
		var written = output.Split('\n').Length - 1;
		Debug.Log("[BaconDraft] Rendered " + written + " card art images" + (fixedCount > 0 ? ", set texture options on " + fixedCount : string.Empty) + ".\n" + output);
	}

	private static int FixTextureSettings()
	{
		var count = 0;
		foreach (var guid in AssetDatabase.FindAssets("t:Texture2D", new[] { OutputFolder }))
		{
			var path = AssetDatabase.GUIDToAssetPath(guid);
			var importer = AssetImporter.GetAtPath(path) as TextureImporter;
			if (importer == null || (importer.wrapMode == TextureWrapMode.Clamp && importer.alphaIsTransparency))
			{
				continue;
			}
			importer.wrapMode = TextureWrapMode.Clamp;
			importer.alphaIsTransparency = true;
			importer.SaveAndReimport();
			count++;
		}
		return count;
	}
}
