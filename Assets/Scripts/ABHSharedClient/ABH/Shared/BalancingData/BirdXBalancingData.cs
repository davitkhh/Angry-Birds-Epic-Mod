using System;
using System.Collections.Generic;
using ABH.Shared.Generic;
using ABH.Shared.Models.Generic;
using Chimera.Library.Components.Interfaces;
using ProtoBuf;

namespace ABH.Shared.BalancingData
{
	// The _birdX variants of pigs (pig_minion_rogue_bird3 etc.: weaker copies for battles with fewer birds). They have no
	// PigBalancingData rows of their own: asking for one builds it from the base pig (see BirdXVariants).
	//
	// Two kinds of rows:
	//   Tier rows, NameId "bird1", "bird2", "bird3", "bird4", ...: the default HealthRatio / AttackRatio for every pig at
	//     that tier. Any pig gets every tier that has a row: pig_x_bird4 works as soon as "bird4" exists.
	//   Special cases, NameId = the full variant id ("pig_minion_rogue_bird3", or with a tail such as
	//     "pig_minion_guard_bird2_castle"): applied on top of the tier row. A variant with a tail exists only through its
	//     special case. Base pig and tier come from the NameId (<base>_bird<N>[_tail]) unless BasePigNameId / Variant say.
	//
	// Every field below is optional (null = keep what the base pig / tier has). The pig fields mean the same as in
	// PigBalancingData and replace the base pig's value outright. BaseHealth / BaseAttack replace the ratio result.
	// Health/attack = round(base * ratio), at least 1 when the base stat is above 0.
	[ProtoContract]
	public class BirdXBalancingData : IBalancingData
	{
		[ProtoMember(1)]
		public string NameId { get; set; }

		[ProtoMember(2)]
		public string BasePigNameId { get; set; }

		[ProtoMember(3)]
		public string Variant { get; set; }

		[ProtoMember(4)]
		public double? HealthRatio { get; set; }

		[ProtoMember(5)]
		public double? AttackRatio { get; set; }

		[ProtoMember(6)]
		public string AssetId { get; set; }

		[ProtoMember(7)]
		public string LocaId { get; set; }

		[ProtoMember(8)]
		public string DefaultInventoryNameId { get; set; }

		[ProtoMember(9)]
		public int? BaseHealth { get; set; }

		[ProtoMember(10)]
		public int? BaseAttack { get; set; }

		[ProtoMember(11)]
		public int? PerLevelHealth { get; set; }

		[ProtoMember(12)]
		public int? PerLevelAttack { get; set; }

		[ProtoMember(13)]
		public List<string> SkillNameIds { get; set; }

		[ProtoMember(14)]
		public List<AiCombo> SkillCombos { get; set; }

		[ProtoMember(15)]
		public CharacterSizeType? SizeType { get; set; }

		[ProtoMember(16)]
		public Faction? Faction { get; set; }

		[ProtoMember(17)]
		public Dictionary<string, int> LootTableDefeatBonus { get; set; }

		[ProtoMember(18)]
		public float? SizeScale { get; set; }

		[ProtoMember(19)]
		public int? PigStrength { get; set; }

		[ProtoMember(20)]
		public string PassiveSkillNameId { get; set; }

		[ProtoMember(21)]
		public bool? IgnoreDifficulty { get; set; }
	}
}
