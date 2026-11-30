using System;

namespace ABH.Shared.Generic
{
	// What a battle star asks for. Regular = the usual score threshold for that star's position.
	// Every other type replaces that one star's score requirement with a condition checked during/after the battle.
	public enum StarConditionType
	{
		Regular,
		// Enter the battle with at most Value birds (friend birds count)
		OnlyXBirds,
		// Defeat at most Value pigs while a bird's attack move (not rage) is being used
		MaxAttackKills,
		// The bird NameId (empty / "all" = every bird) never drops below Value% health; Value 0 = never loses health
		KeepHealthAbove,
		// Birds lose at most Value health in total (0 = none at all)
		MaxDamageTaken,
		// Win before the birds' turn has ended Value times
		TurnsUnder,
		// Every wave cleared before the birds' turn has ended Value times in it
		WaveTurnsUnder,
		// The bird NameId (empty / "all" = all birds together) uses its support move at most Value times;
		// a negative Value turns it around: more than -Value times
		MaxSupportUses,
		// Same for attack moves
		MaxAttackUses
	}

	// One star of a battle (BattleBalancingData.Stars, index 0 = first star).
	// Value / NameId are the condition's parameters; what they mean depends on Type.
	public class StarCondition
	{
		public StarConditionType Type { get; set; }

		public int Value { get; set; }

		public string NameId { get; set; }
	}
}
