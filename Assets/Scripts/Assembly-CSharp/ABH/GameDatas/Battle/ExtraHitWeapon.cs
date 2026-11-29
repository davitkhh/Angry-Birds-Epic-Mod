using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEngine;

namespace ABH.GameDatas.Battle
{
	// Weapons whose WeaponAttributes carry "extra_hits" (Red's Set_05 sword, the standalone sword_09) add that many hits
	// to the wielder's attack and rage skills and spread the same total damage evenly over them: 1 x 115% becomes
	// 2 x 57.5%, the Samurai's 3 x 50% becomes 4 x 37.5%. Not a perk, just a property of the weapon.
	// BirdCombatant.GetSkill builds per-bird skill copies with the rewritten attack_count / damage_in_percent, so the
	// hit loop in AttackSkillTemplate.DoAction, the health bar preview and the skill texts all follow on their own.
	public static class ExtraHitWeapon
	{
		public const string AttributeKey = "extra_hits";

		// Put on the rewritten skill copy (value = extra hits), so the skill text knows to show the hit count.
		public const string MarkerParam = "weapon_extra_hits";

		private static readonly Regex FirstDamageNumber = new Regex(@"\[ff0000\](?!\d+x )(\d+)", RegexOptions.IgnoreCase);

		public static int GetExtraHits(BirdGameData bird)
		{
			if (bird == null || bird.MainHandItem == null || bird.MainHandItem.BalancingData == null || bird.MainHandItem.BalancingData.WeaponAttributes == null)
			{
				return 0;
			}
			float value;
			bird.MainHandItem.BalancingData.WeaponAttributes.TryGetValue(AttributeKey, out value);
			return Mathf.Max(0, Mathf.RoundToInt(value));
		}

		// The skill's parameters with the extra hits added and the damage spread, or null when nothing changes.
		public static Dictionary<string, float> Spread(Dictionary<string, float> parameters, int extraHits)
		{
			if (extraHits <= 0 || parameters == null || parameters.ContainsKey("nodamage") || parameters.ContainsKey(MarkerParam))
			{
				return null;
			}
			float count;
			if (!parameters.TryGetValue("attack_count", out count) || count < 1f)
			{
				count = 1f;
			}
			float percent;
			if (!parameters.TryGetValue("damage_in_percent", out percent))
			{
				percent = 100f;
			}
			var hits = count + extraHits;
			var share = count / hits;
			var spread = new Dictionary<string, float>(parameters);
			spread["attack_count"] = hits;
			spread["damage_in_percent"] = percent * share;
			float extraOnTarget;
			if (spread.TryGetValue("extra_damage_in_percent_on_target", out extraOnTarget))
			{
				// added to every hit's percent, so it is spread too
				spread["extra_damage_in_percent_on_target"] = extraOnTarget * share;
			}
			spread[MarkerParam] = extraHits;
			return spread;
		}

		// "Deals 57 damage" -> "Deals 2x 57 damage" for texts that don't show the hit count themselves
		// (the Samurai's "{value_4}x {value_1}" already reads "4x 37").
		public static string DecorateDescription(SkillBattleDataBase skill, string text)
		{
			if (skill == null || skill.Model == null || string.IsNullOrEmpty(text) || !skill.Model.SkillParameters.ContainsKey(MarkerParam))
			{
				return text;
			}
			float count;
			if (!skill.Model.SkillParameters.TryGetValue("attack_count", out count) || count < 2f)
			{
				return text;
			}
			if (Regex.IsMatch(text, @"\[ff0000\]" + Mathf.RoundToInt(count) + "x ", RegexOptions.IgnoreCase))
			{
				return text;
			}
			return FirstDamageNumber.Replace(text, m => "[ff0000]" + Mathf.RoundToInt(count) + "x " + m.Groups[1].Value, 1);
		}
	}
}
