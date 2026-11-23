using System.Collections.Generic;

namespace ABH.GameDatas.Battle
{
	// Class-specific rage skills: a bird using one of these classes gets this rage instead of its
	// BirdBalancingData.RageSkillIdent / PvPRageSkillIdent. Class NameId -> (rage, PvP rage) skill NameIds.
	public static class ClassRageSkills
	{
		private static readonly Dictionary<string, KeyValuePair<string, string>> Rages = new Dictionary<string, KeyValuePair<string, string>>
		{
			{ "class_stoneguard", new KeyValuePair<string, string>("bird_rage_red_stoneguard", "bird_rage_red_stoneguard_pvp") },
		};

		public static SkillGameData GetRageSkill(BirdGameData bird, bool pvp)
		{
			if (bird == null)
			{
				return null;
			}
			KeyValuePair<string, string> rage;
			if (bird.ClassItem != null && bird.ClassItem.BalancingData != null && Rages.TryGetValue(bird.ClassItem.BalancingData.NameId, out rage))
			{
				return new SkillGameData(pvp ? rage.Value : rage.Key);
			}
			return pvp ? bird.PvPRageSkill : bird.RageSkill;
		}
	}
}
