using System.Collections.Generic;
using System.Linq;
using ABH.GameDatas;
using UnityEngine;

// Gold tooth trinket (Trinkets.GoldTooth): up to Trinkets.MaxPerBird(GoldTooth) = 6 per bird (Trinkets.cs is owned by the trinket UI work).
// - Battle: every chance parameter of the wearer's skills (any SkillParameters key containing "chance") gains
//   ChanceBonusPerTooth percentage points per tooth, capped at 100 (2 teeth: 50% -> 54%, 75% -> 79%). Effects a skill
//   applies take their chances from those parameters, so their rolls rise too. 0% chances stay 0 (no roll exists).
//   Not: equipment perk procs (not abilities), "improve_..." aura amounts (they raise someone else's stat).
// - Visual: GoldTeethVisual paints the teeth into the bird's beak sprites, tooth 1..N in TeethOrder.
public static class GoldTeeth
{
	public const float ChanceBonusPerTooth = 2f;

	// How many gold teeth this bird wears. Only the player's own birds wear trinkets: an opponent (PvP) or a showcase
	// ally with the same NameId must not pick up the player's teeth, so the model has to be one of the player's birds.
	public static int Count(BirdGameData bird)
	{
		var player = DIContainerInfrastructure.GetCurrentPlayer();
		if (bird == null || player == null || player.Birds == null || !player.Birds.Contains(bird))
		{
			return 0;
		}
		return Mathf.Clamp(Trinkets.EquippedCount(bird, Trinkets.GoldTooth), 0, Trinkets.MaxPerBird(Trinkets.GoldTooth));
	}

	public static float ChanceBonus(BirdGameData bird)
	{
		return Count(bird) * ChanceBonusPerTooth;
	}

	public static bool IsChanceParameter(string key)
	{
		if (string.IsNullOrEmpty(key))
		{
			return false;
		}
		var lower = key.ToLowerInvariant();
		return lower.Contains("chance") && !lower.StartsWith("improve_");
	}

	// Copy of the parameters with every chance raised by bonus (percentage points), or null when nothing changes.
	public static Dictionary<string, float> BoostChances(Dictionary<string, float> parameters, float bonus)
	{
		if (parameters == null || bonus <= 0f || !parameters.Any(p => IsChanceParameter(p.Key) && p.Value > 0f && p.Value < 100f))
		{
			return null;
		}
		var boosted = new Dictionary<string, float>(parameters);
		foreach (var pair in parameters)
		{
			if (IsChanceParameter(pair.Key) && pair.Value > 0f)
			{
				boosted[pair.Key] = Mathf.Min(100f, pair.Value + bonus);
			}
		}
		return boosted;
	}
}
