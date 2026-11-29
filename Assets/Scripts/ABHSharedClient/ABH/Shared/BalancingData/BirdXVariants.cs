using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Chimera.Library.Components.Interfaces;
using Chimera.Library.Components.Services;

namespace ABH.Shared.BalancingData
{
	// Builds the PigBalancingData of a _birdX variant (pig_x_bird3, pig_x_bird2_castle, ...) from its base pig and the
	// BirdXBalancingData rows, when the pig has no row of its own. Install hooks it into the balancing service, so every
	// GetBalancingData<PigBalancingData> / TryGetBalancingData call (battle participant tables, skills, code) finds them.
	// A PigBalancingData row with the same NameId still wins: the lookup only comes here when there is none.
	public static class BirdXVariants
	{
		// <base>_bird<N>[_tail]. The base is greedy so pig_minion_guard_fork_bird2_castle is pig_minion_guard_fork + bird2
		// + _castle; "_bird_catcher" has no digit and is never a tier.
		private static readonly Regex Pattern = new Regex("^(.+)_(bird[0-9]+)(_.+)?$");

		[ThreadStatic]
		private static HashSet<string> s_resolving;

		public static void Install(IBalancingDataLoaderService service)
		{
			var impl = service as BalancingDataLoaderServiceProtobufImpl;
			if (impl == null)
			{
				return;
			}
			impl.ResolveMissing = (type, nameId) => type == typeof(PigBalancingData) ? Resolve(service, nameId) : null;
		}

		// True when nameId looks like a _birdX variant (whether or not its base pig and tier exist).
		public static bool IsVariantName(string nameId)
		{
			return !string.IsNullOrEmpty(nameId) && Pattern.IsMatch(nameId);
		}

		public static PigBalancingData Resolve(IBalancingDataLoaderService service, string nameId)
		{
			if (string.IsNullOrEmpty(nameId))
			{
				return null;
			}
			var match = Pattern.Match(nameId);
			BirdXBalancingData special;
			service.TryGetBalancingData(nameId, out special);
			if (!match.Success && special == null)
			{
				return null;
			}
			// A tail (_castle, _1hit, ...) only exists as a special case; a plain <base>_birdN works for every pig.
			if (special == null && match.Groups[3].Success)
			{
				return null;
			}
			var baseId = special != null && !string.IsNullOrEmpty(special.BasePigNameId) ? special.BasePigNameId : match.Success ? match.Groups[1].Value : null;
			var tierId = special != null && !string.IsNullOrEmpty(special.Variant) ? special.Variant : match.Success ? match.Groups[2].Value : null;
			if (string.IsNullOrEmpty(baseId) || baseId == nameId)
			{
				return null;
			}
			BirdXBalancingData tier = null;
			if (!string.IsNullOrEmpty(tierId))
			{
				service.TryGetBalancingData(tierId, out tier);
			}
			if (tier == null && special == null)
			{
				return null;
			}

			if (s_resolving == null)
			{
				s_resolving = new HashSet<string>();
			}
			if (!s_resolving.Add(nameId))
			{
				return null;
			}
			PigBalancingData basePig;
			try
			{
				service.TryGetBalancingData(baseId, out basePig);
			}
			finally
			{
				s_resolving.Remove(nameId);
			}
			if (basePig == null)
			{
				return null;
			}

			var pig = Copy(basePig);
			pig.NameId = nameId;
			var healthRatio = special != null && special.HealthRatio.HasValue ? special.HealthRatio : tier != null ? tier.HealthRatio : null;
			var attackRatio = special != null && special.AttackRatio.HasValue ? special.AttackRatio : tier != null ? tier.AttackRatio : null;
			if (healthRatio.HasValue)
			{
				pig.BaseHealth = Scale(basePig.BaseHealth, healthRatio.Value);
			}
			if (attackRatio.HasValue)
			{
				pig.BaseAttack = Scale(basePig.BaseAttack, attackRatio.Value);
			}
			Apply(pig, tier);
			Apply(pig, special);
			return pig;
		}

		// round(value * ratio), halves up, never below 1 for a positive stat. The Forge's existing.py birdx_stats
		// mirrors this: keep them the same.
		public static int Scale(int value, double ratio)
		{
			if (value <= 0)
			{
				return value;
			}
			return Math.Max(1, (int)Math.Floor(value * ratio + 0.5 + 1e-9));
		}

		private static void Apply(PigBalancingData pig, BirdXBalancingData row)
		{
			if (row == null)
			{
				return;
			}
			if (row.AssetId != null) pig.AssetId = row.AssetId;
			if (row.LocaId != null) pig.LocaId = row.LocaId;
			if (row.DefaultInventoryNameId != null) pig.DefaultInventoryNameId = row.DefaultInventoryNameId;
			if (row.BaseHealth.HasValue) pig.BaseHealth = row.BaseHealth.Value;
			if (row.BaseAttack.HasValue) pig.BaseAttack = row.BaseAttack.Value;
			if (row.PerLevelHealth.HasValue) pig.PerLevelHealth = row.PerLevelHealth.Value;
			if (row.PerLevelAttack.HasValue) pig.PerLevelAttack = row.PerLevelAttack.Value;
			if (row.SkillNameIds != null) pig.SkillNameIds = new List<string>(row.SkillNameIds);
			if (row.SkillCombos != null) pig.SkillCombos = new List<ABH.Shared.Models.Generic.AiCombo>(row.SkillCombos);
			if (row.SizeType.HasValue) pig.SizeType = row.SizeType.Value;
			if (row.Faction.HasValue) pig.Faction = row.Faction.Value;
			if (row.LootTableDefeatBonus != null) pig.LootTableDefeatBonus = new Dictionary<string, int>(row.LootTableDefeatBonus);
			if (row.SizeScale.HasValue) pig.SizeScale = row.SizeScale.Value;
			if (row.PigStrength.HasValue) pig.PigStrength = row.PigStrength.Value;
			if (row.PassiveSkillNameId != null) pig.PassiveSkillNameId = row.PassiveSkillNameId;
			if (row.IgnoreDifficulty.HasValue) pig.IgnoreDifficulty = row.IgnoreDifficulty.Value;
		}

		private static PigBalancingData Copy(PigBalancingData p)
		{
			return new PigBalancingData
			{
				NameId = p.NameId,
				AssetId = p.AssetId,
				LocaId = p.LocaId,
				DefaultInventoryNameId = p.DefaultInventoryNameId,
				BaseHealth = p.BaseHealth,
				BaseAttack = p.BaseAttack,
				PerLevelHealth = p.PerLevelHealth,
				PerLevelAttack = p.PerLevelAttack,
				SkillNameIds = p.SkillNameIds == null ? null : new List<string>(p.SkillNameIds),
				SkillCombos = p.SkillCombos == null ? null : new List<ABH.Shared.Models.Generic.AiCombo>(p.SkillCombos),
				SizeType = p.SizeType,
				Faction = p.Faction,
				LootTableDefeatBonus = p.LootTableDefeatBonus == null ? null : new Dictionary<string, int>(p.LootTableDefeatBonus),
				SizeScale = p.SizeScale,
				PigStrength = p.PigStrength,
				PassiveSkillNameId = p.PassiveSkillNameId,
				IgnoreDifficulty = p.IgnoreDifficulty
			};
		}
	}
}
