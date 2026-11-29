using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ABH.Shared.BalancingData;
using Chimera.Library.Components.Services;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

// Checks the pig _birdX variants (BirdXBalancingData) the way the game sees them: loads the encoded balancing container,
// installs BirdXVariants and resolves
//   - every pig NameId named in BattleParticipantTableBalancingData (reports the ones that don't resolve),
//   - when the request file holds a path to an old PigBalancingData JSON: every _birdX row in it, compared field by
//     field with what the game now builds.
// Menu: Balancing Data > Check BirdX variants. From the terminal: write Temp/BirdXVariantsCheck.request (empty, or the
// old JSON path) and read Temp/BirdXVariantsCheck.log.
[InitializeOnLoad]
public static class BirdXVariantsCheck
{
	private const string RequestFile = "Temp/BirdXVariantsCheck.request";
	private const string LogFile = "Temp/BirdXVariantsCheck.log";
	private const string ContainerPath = "Assets/StreamingAssets/local/live_SerializedBalancingDataContainer_3.0.1.bytes";

	static BirdXVariantsCheck()
	{
		EditorApplication.update += Poll;
	}

	private static void Poll()
	{
		if (!File.Exists(RequestFile))
		{
			return;
		}
		var request = File.ReadAllText(RequestFile).Trim();
		File.Delete(RequestFile);
		string report;
		try
		{
			report = Run(request);
		}
		catch (Exception e)
		{
			report = "FAILED: " + e;
		}
		File.WriteAllText(LogFile, report);
		Debug.Log("[BirdXVariantsCheck] wrote " + LogFile);
	}

	[MenuItem("Balancing Data/Check BirdX variants")]
	private static void Menu()
	{
		var report = Run(null);
		File.WriteAllText(LogFile, report);
		Debug.Log("[BirdXVariantsCheck]\n" + report);
	}

	private static string Run(string oldPigJsonPath)
	{
		var bytes = DIContainerInfrastructure.GetCompressionService().DecompressIfNecessary(File.ReadAllBytes(ContainerPath)) ?? File.ReadAllBytes(ContainerPath);
		var service = new BalancingDataLoaderServiceProtobufImpl(bytes, DIContainerInfrastructure.GetBalancingDataSerializer().Deserialize, null, msg => Debug.LogError(msg));
		BirdXVariants.Install(service);
		var lines = new List<string>();

		var tiers = service.GetBalancingDataList<BirdXBalancingData>();
		lines.Add("BirdXBalancingData rows in container: " + (tiers == null ? "NONE" : tiers.Count.ToString()));
		lines.Add("PigBalancingData rows in container: " + service.GetBalancingDataList<PigBalancingData>().Count);

		var unresolved = new SortedSet<string>();
		var variantRefs = 0;
		foreach (var table in service.GetBalancingDataList<BattleParticipantTableBalancingData>())
		{
			if (table.BattleParticipants == null)
			{
				continue;
			}
			foreach (var p in table.BattleParticipants)
			{
				if (!BirdXVariants.IsVariantName(p.NameId))
				{
					continue;
				}
				variantRefs++;
				if (service.GetBalancingData<PigBalancingData>(p.NameId) == null)
				{
					unresolved.Add(table.NameId + " -> " + p.NameId);
				}
			}
		}
		lines.Add(string.Format("Battle participant _birdX references: {0}, unresolved: {1}", variantRefs, unresolved.Count));
		lines.AddRange(unresolved.Select(u => "  UNRESOLVED " + u));

		// "show <NameId> [<NameId> ...]": print what the game builds for those pigs.
		if (!string.IsNullOrEmpty(oldPigJsonPath) && oldPigJsonPath.StartsWith("show "))
		{
			foreach (var nameId in oldPigJsonPath.Substring(5).Split(new[] { ' ', '\n' }, StringSplitOptions.RemoveEmptyEntries))
			{
				var pig = service.GetBalancingData<PigBalancingData>(nameId);
				lines.Add(nameId + ": " + (pig == null ? "null" : JsonConvert.SerializeObject(pig)));
			}
			oldPigJsonPath = null;
		}

		if (!string.IsNullOrEmpty(oldPigJsonPath))
		{
			var old = JArray.Parse(File.ReadAllText(oldPigJsonPath));
			int same = 0, total = 0;
			foreach (var row in old.Children<JObject>())
			{
				var nameId = (string)row["NameId"];
				if (!BirdXVariants.IsVariantName(nameId))
				{
					continue;
				}
				total++;
				var built = service.GetBalancingData<PigBalancingData>(nameId);
				if (built == null)
				{
					lines.Add("  MISSING " + nameId);
					continue;
				}
				// Through the same JSON model as the editor encoder, so defaults compare like the JSON does.
				var expected = JObject.FromObject(row.ToObject<PigBalancingData>());
				var actual = JObject.FromObject(built);
				var diffs = expected.Properties().Where(pr => !JToken.DeepEquals(pr.Value, actual[pr.Name])).Select(pr => pr.Name + " " + pr.Value.ToString(Formatting.None) + " -> " + actual[pr.Name].ToString(Formatting.None)).ToList();
				if (diffs.Count == 0)
				{
					same++;
				}
				else
				{
					lines.Add("  DIFF " + nameId + ": " + string.Join("; ", diffs.ToArray()));
				}
			}
			lines.Add(string.Format("Old _birdX rows rebuilt identically: {0}/{1}", same, total));
		}
		return string.Join("\n", lines.ToArray()) + "\n";
	}
}
